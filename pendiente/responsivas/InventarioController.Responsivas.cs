using System.Text.Json;
using AunorApi.Models;
using AunorApi.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AunorApi.Controllers;

public record InvResponsivaRequest(string? Observaciones);
public record InvDevuelto(int ActivoId, string? Observacion);
// Cese: la persona deja la empresa. OtrosPara: quién recibe lo que tenía a cargo y no va en responsiva
public record InvEntregaRequest(InvDevuelto[]? Equipos, string? Observaciones, bool Cese = false, int? OtrosPara = null);

// Historial de responsables, responsivas (lo que una persona tiene asignado a título personal)
// y actas de entrega (lo que devuelve).
public partial class InventarioController
{
    const int MaxBytesFirmado = 5 * 1024 * 1024;

    // Registra el cambio de responsable. No guarda: va en la misma transacción que el activo
    async Task AnotarCambio(InvActivo a, int? anterior, string motivo, string? observacion = null)
    {
        if (anterior == a.PersonaId) return;
        var ahora = DateTime.Now;
        if (anterior is { } antes) await CerrarAsignacion(a.Id, antes, motivo, observacion, ahora);
        if (a.PersonaId is { } nuevo)
            db.InvAsignaciones.Add(new InvAsignacion { Activo = a, PersonaId = nuevo, Desde = ahora, UsuarioId = UsuarioId });
    }

    async Task CerrarAsignacion(int activoId, int personaId, string motivo, string? observacion, DateTime ahora)
    {
        var abiertas = await db.InvAsignaciones.Where(x => x.ActivoId == activoId && x.Hasta == null).ToListAsync();
        // Un activo asignado antes de llevar historial: se anota sin fecha de inicio
        if (abiertas.Count == 0)
        {
            var previa = new InvAsignacion { ActivoId = activoId, PersonaId = personaId, UsuarioId = UsuarioId };
            db.InvAsignaciones.Add(previa);
            abiertas.Add(previa);
        }
        foreach (var x in abiertas) { x.Hasta = ahora; x.MotivoFin = motivo; x.Observacion = observacion; }
    }

    // Todo lo que la persona tiene a su cargo hoy
    Task<List<InvActivo>> ACargoDe(int personaId) => db.InvActivos.Include(x => x.Categoria)
        .Where(x => x.PersonaId == personaId && !x.Eliminado && x.Estado != "Retired")
        .OrderBy(x => x.Codigo).ToListAsync();

    static bool VaEnResponsiva(InvActivo a) => a.EnResponsiva ?? a.Categoria.EnResponsiva;

    static InvEquipoDocumento Foto(InvActivo a, string? observacion = null) =>
        new(a.Id, a.Codigo, a.Categoria.Nombre, a.Nombre, a.Marca, a.Modelo, a.Serie, a.NumeroLinea, observacion);

    static List<InvEquipoDocumento> Leer(string json) => JsonSerializer.Deserialize<List<InvEquipoDocumento>>(json) ?? [];

    static string Estado(List<InvEquipoDocumento> actuales, string? vigente)
    {
        if (vigente is null) return actuales.Count > 0 ? "SinGenerar" : "SinEquipos";
        return JsonSerializer.Serialize(actuales) == vigente ? "AlDia" : "PorActualizar";
    }

    [HttpGet("responsivas")]
    public async Task<IActionResult> Responsivas()
    {
        var activos = await db.InvActivos.AsNoTracking().Include(x => x.Categoria)
            .Where(x => x.PersonaId != null && !x.Eliminado && x.Estado != "Retired").OrderBy(x => x.Codigo).ToListAsync();
        // Sin los bytes del PDF firmado
        var docs = await db.InvDocumentos.AsNoTracking()
            .Select(x => new { x.Id, x.PersonaId, x.Tipo, x.Numero, x.Version, x.Fecha, x.Cerrada, x.Equipos, Firmada = x.FirmadoNombre != null })
            .ToListAsync();
        var personas = await db.InvPersonas.AsNoTracking().OrderBy(x => x.Apellidos).ThenBy(x => x.Nombres).ToListAsync();
        var porPersona = activos.ToLookup(x => x.PersonaId!.Value);

        return Ok(personas.Select(p =>
        {
            var suyos = porPersona[p.Id].ToList();
            var equipos = suyos.Where(VaEnResponsiva).Select(a => Foto(a)).ToList();
            var vigente = docs.Where(d => d.PersonaId == p.Id && d.Tipo == "Responsiva" && !d.Cerrada).MaxBy(d => d.Version);
            return new
            {
                personaId = p.Id, nombre = NombreCompleto(p), p.Area, p.Activo,
                equipos = equipos.Count, otros = suyos.Count - equipos.Count,
                documento = vigente is null ? null : InvDocumento.CodigoDe(vigente.Tipo, vigente.Numero, vigente.Version),
                fecha = vigente?.Fecha, firmada = vigente?.Firmada ?? false,
                estado = Estado(equipos, vigente?.Equipos),
                documentos = docs.Count(d => d.PersonaId == p.Id),
            };
        }).Where(x => x.equipos > 0 || x.documentos > 0));
    }

    [HttpGet("responsivas/persona/{personaId:int}")]
    public async Task<IActionResult> ResponsivaDe(int personaId)
    {
        var p = await db.InvPersonas.AsNoTracking().FirstOrDefaultAsync(x => x.Id == personaId);
        if (p is null) return NotFound();
        var suyos = await ACargoDe(personaId);
        var equipos = suyos.Where(VaEnResponsiva).Select(a => Foto(a)).ToList();
        var docs = await db.InvDocumentos.AsNoTracking().Where(x => x.PersonaId == personaId)
            .OrderByDescending(x => x.Fecha).ThenByDescending(x => x.Id)
            .Select(x => new { x.Id, x.Tipo, x.Numero, x.Version, x.Fecha, x.Cerrada, x.Equipos, x.Observaciones, x.FirmadoNombre })
            .ToListAsync();
        var vigente = docs.Where(d => d.Tipo == "Responsiva" && !d.Cerrada).MaxBy(d => d.Version);

        return Ok(new
        {
            personaId, nombre = NombreCompleto(p), p.Activo, p.EsGrupo,
            estado = Estado(equipos, vigente?.Equipos),
            equipos,
            otros = suyos.Where(a => !VaEnResponsiva(a)).Select(a => Foto(a)),
            documentos = docs.Select(d => new
            {
                d.Id, d.Tipo, codigo = InvDocumento.CodigoDe(d.Tipo, d.Numero, d.Version), d.Fecha, d.Observaciones,
                vigente = d.Id == vigente?.Id, equipos = Leer(d.Equipos).Count, firmado = d.FirmadoNombre,
            }),
            historial = await Historial(x => x.PersonaId == personaId),
        });
    }

    async Task<List<object>> Historial(System.Linq.Expressions.Expression<Func<InvAsignacion, bool>> filtro)
    {
        var filas = await db.InvAsignaciones.AsNoTracking().Where(filtro)
            .Include(x => x.Persona).Include(x => x.Activo).ThenInclude(a => a.Categoria).ToListAsync();
        // Lo vigente primero; después, lo que terminó más tarde
        return filas.OrderByDescending(x => x.Hasta ?? DateTime.MaxValue).ThenByDescending(x => x.Id).Select(x => (object)new
        {
            x.Id, x.ActivoId, codigo = x.Activo.Codigo, equipo = x.Activo.Nombre, categoria = x.Activo.Categoria.Nombre,
            x.PersonaId, persona = NombreCompleto(x.Persona), x.Desde, x.Hasta, x.MotivoFin, x.Observacion,
        }).ToList();
    }

    [HttpGet("activos/{id:int}/historial")]
    public async Task<IActionResult> HistorialDeActivo(int id) => Ok(await Historial(x => x.ActivoId == id));

    // Genera la responsiva de una persona, o una versión nueva si sus equipos cambiaron
    [HttpPost("responsivas/persona/{personaId:int}")]
    public async Task<IActionResult> GenerarResponsiva(int personaId, [FromBody] InvResponsivaRequest r)
    {
        var p = await db.InvPersonas.AsNoTracking().FirstOrDefaultAsync(x => x.Id == personaId);
        if (p is null) return NotFound();
        if (!p.Activo) return Mal("La persona está de baja");
        if (r.Observaciones?.Length > 1000) return Mal("Las observaciones admiten hasta 1000 caracteres");
        var equipos = (await ACargoDe(personaId)).Where(VaEnResponsiva).Select(a => Foto(a)).ToList();
        if (equipos.Count == 0) return Mal("No tiene equipos que vayan en la responsiva");

        var json = JsonSerializer.Serialize(equipos);
        var vigente = await db.InvDocumentos.AsNoTracking()
            .Where(x => x.PersonaId == personaId && x.Tipo == "Responsiva" && !x.Cerrada)
            .OrderByDescending(x => x.Version).Select(x => new { x.Numero, x.Version, x.Equipos }).FirstOrDefaultAsync();
        if (vigente?.Equipos == json) return Mal("La responsiva ya está al día");

        var doc = new InvDocumento
        {
            Tipo = "Responsiva", PersonaId = personaId, Fecha = DateTime.Now, Equipos = json,
            Numero = vigente?.Numero ?? await SiguienteNumero("Responsiva"), Version = (vigente?.Version ?? 0) + 1,
            Observaciones = Limpio(r.Observaciones), CreadoPorUsuarioId = UsuarioId,
        };
        db.InvDocumentos.Add(doc);
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateException) { return Mal("Alguien generó un documento al mismo tiempo. Vuelve a intentarlo"); }
        await audit.RegistrarAsync("INVENTARIO_RESPONSIVA", $"persona:{personaId}", doc.Codigo);
        return Ok(new { doc.Id, doc.Codigo });
    }

    async Task<int> SiguienteNumero(string tipo) =>
        (await db.InvDocumentos.Where(x => x.Tipo == tipo).MaxAsync(x => (int?)x.Numero) ?? 0) + 1;

    // Acta de entrega: lo devuelto queda sin responsable
    [HttpPost("responsivas/persona/{personaId:int}/entrega")]
    public async Task<IActionResult> Entrega(int personaId, [FromBody] InvEntregaRequest r)
    {
        var p = await db.InvPersonas.FirstOrDefaultAsync(x => x.Id == personaId);
        if (p is null) return NotFound();
        if (r.Observaciones?.Length > 1000) return Mal("Las observaciones admiten hasta 1000 caracteres");
        var devueltos = r.Equipos ?? [];
        if (devueltos.Any(d => d.Observacion?.Length > 300)) return Mal("La observación de cada equipo admite hasta 300 caracteres");
        if (devueltos.Select(d => d.ActivoId).Distinct().Count() != devueltos.Length) return Mal("Hay un equipo repetido");

        var suyos = await ACargoDe(personaId);
        var personales = suyos.Where(VaEnResponsiva).ToDictionary(a => a.Id);
        if (devueltos.Length == 0) return Mal("Marca al menos un equipo devuelto");
        if (devueltos.Any(d => !personales.ContainsKey(d.ActivoId))) return Mal("Uno de los equipos ya no está en su responsiva. Vuelve a abrirla");
        if (r.OtrosPara is { } destino && (destino == personaId || !await db.InvPersonas.AnyAsync(x => x.Id == destino && x.Activo)))
            return Mal("Elige otra persona vigente para los equipos a su cargo");

        var motivo = r.Cese ? "Cese" : "Devuelto";
        var fotos = new List<InvEquipoDocumento>();
        foreach (var d in devueltos)
        {
            var a = personales[d.ActivoId];
            fotos.Add(Foto(a, Limpio(d.Observacion)));
            a.PersonaId = null; a.ModificadoEn = DateTime.Now;
            await AnotarCambio(a, personaId, motivo, Limpio(d.Observacion));
        }

        // Al cesar, lo que tenía a cargo sin ir en responsiva pasa a otro responsable (o queda sin él)
        if (r.Cese)
        {
            foreach (var a in suyos.Where(a => !VaEnResponsiva(a)))
            {
                a.PersonaId = r.OtrosPara; a.ModificadoEn = DateTime.Now;
                await AnotarCambio(a, personaId, motivo);
            }
            p.Activo = false;
        }

        // La responsiva se cierra cuando ya no queda nada personal, o la persona se va
        if (r.Cese || fotos.Count == personales.Count)
            foreach (var x in await db.InvDocumentos.Where(x => x.PersonaId == personaId && x.Tipo == "Responsiva" && !x.Cerrada).ToListAsync())
                x.Cerrada = true;

        var doc = new InvDocumento
        {
            Tipo = "Entrega", PersonaId = personaId, Fecha = DateTime.Now, Numero = await SiguienteNumero("Entrega"), Version = 1,
            Equipos = JsonSerializer.Serialize(fotos.OrderBy(x => x.Codigo).ToList()), Observaciones = Limpio(r.Observaciones), CreadoPorUsuarioId = UsuarioId,
        };
        db.InvDocumentos.Add(doc);
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateException) { return Mal("Alguien generó un documento al mismo tiempo. Vuelve a intentarlo"); }
        await audit.RegistrarAsync("INVENTARIO_ENTREGA", $"persona:{personaId}", $"{doc.Codigo} · {fotos.Count} equipos{(r.Cese ? " · cese" : "")}");
        return Ok(new { doc.Id, doc.Codigo });
    }

    [HttpGet("responsivas/documentos/{id:int}/pdf")]
    public async Task<IActionResult> DocumentoPdf(int id)
    {
        var d = await db.InvDocumentos.AsNoTracking().Include(x => x.Persona).ThenInclude(p => p.Sede).FirstOrDefaultAsync(x => x.Id == id);
        if (d is null) return NotFound();
        return File(ResponsivaPdf.Generar(d, Leer(d.Equipos)), "application/pdf", $"{d.Codigo.Replace(' ', '_')}.pdf");
    }

    [HttpPost("responsivas/documentos/{id:int}/firmado")]
    [RequestSizeLimit(MaxBytesFirmado + 64 * 1024)]   // margen para el envoltorio del formulario
    public async Task<IActionResult> SubirFirmado(int id, IFormFile? archivo)
    {
        if (archivo is null || archivo.Length == 0) return Mal("Elige el PDF firmado");
        if (archivo.Length > MaxBytesFirmado) return Mal("El archivo supera los 5 MB");
        var d = await db.InvDocumentos.FirstOrDefaultAsync(x => x.Id == id);
        if (d is null) return NotFound();
        using var ms = new MemoryStream();
        await archivo.CopyToAsync(ms);
        var bytes = ms.ToArray();
        if (!bytes.AsSpan().StartsWith("%PDF"u8)) return Mal("El archivo debe ser un PDF");
        var nombre = Path.GetFileName(archivo.FileName);
        d.Firmado = bytes;
        d.FirmadoNombre = nombre.Length > 200 ? nombre[^200..] : nombre;
        await db.SaveChangesAsync();
        await audit.RegistrarAsync("INVENTARIO_FIRMADO_SUBIDO", $"documento:{id}", d.Codigo);
        return Ok(new { ok = true });
    }

    [HttpGet("responsivas/documentos/{id:int}/firmado")]
    public async Task<IActionResult> DescargarFirmado(int id)
    {
        var d = await db.InvDocumentos.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        return d?.Firmado is null ? NotFound() : File(d.Firmado, "application/pdf", d.FirmadoNombre);
    }
}
