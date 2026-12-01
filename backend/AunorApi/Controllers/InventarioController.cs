using System.Security.Claims;
using AunorApi.Data;
using AunorApi.Models;
using AunorApi.Services;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using R = AunorApi.Services.InventarioReglas;

namespace AunorApi.Controllers;

public record InvActivoRequest(
    string? Nombre, int CategoriaId, int SedeId, int? ZonaId, int? PersonaId, string? Estado, string? Criticidad,
    string? Marca, string? Modelo, string? Serie, string? Hostname, string? Ip, string? Mac, string? CodigoInventario,
    DateTime? FechaCompra, DateTime? GarantiaFin, string? Notas, int? Correlativo = null);

public record InvPersonaRequest(
    string? Apellidos, string? Nombres, string? CodigoSap, string? Area, string? Puesto, string? Correo, int? SedeId, bool? Activo,
    bool? EsGrupo = null, string? Integrantes = null);

// Cuerpo único para los catálogos (sedes, zonas, categorías)
public record InvCatalogoRequest(string? Codigo, string? Nombre, string? Tipo, int? SedeId, bool? Activo);

// Inventario de activos. Roles "ti" y "admin" registran; solo "admin" cambia los catálogos.
[ApiController]
[Route("api/inventario")]
[Authorize(Roles = "admin,ti")]
public class InventarioController(AppDbContext db, AuditService audit) : ControllerBase
{
    int UsuarioId => int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : 0;

    static string? Limpio(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    IActionResult Mal(string m) => BadRequest(new { error = m });

    [HttpGet("catalogos")]
    public async Task<IActionResult> Catalogos() => Ok(new
    {
        sedes = await db.InvSedes.AsNoTracking().OrderBy(x => x.Nombre).Select(x => new { x.Id, x.Codigo, x.Nombre, x.Activo }).ToListAsync(),
        zonas = await db.InvZonas.AsNoTracking().OrderBy(x => x.Codigo).Select(x => new { x.Id, x.SedeId, x.Codigo, x.Nombre, x.Activo }).ToListAsync(),
        categorias = await db.InvCategorias.AsNoTracking().OrderBy(x => x.Tipo).ThenBy(x => x.Nombre).Select(x => new { x.Id, x.Tipo, x.Codigo, x.Nombre, x.Activo }).ToListAsync(),
        tipos = R.PrefijoTipo.Select(t => new { id = t.Key, prefijo = t.Value }),
        estados = R.Estados.Select(e => new { id = e.Key, nombre = e.Value }),
        criticidades = R.Criticidades.Select(e => new { id = e.Key, nombre = e.Value }),
    });

    // ─────────────────────────── Identificador ───────────────────────────
    async Task<(string? Error, string Prefijo, InvCategoria? Cat)> PrefijoDe(int categoriaId, int sedeId, int? zonaId)
    {
        var cat = await db.InvCategorias.FirstOrDefaultAsync(x => x.Id == categoriaId);
        if (cat is null) return ("Elige la categoría", "", null);
        var sede = await db.InvSedes.FirstOrDefaultAsync(x => x.Id == sedeId);
        if (sede is null) return ("Elige la sede", "", null);
        InvZona? zona = null;
        if (zonaId is { } z)
        {
            zona = await db.InvZonas.FirstOrDefaultAsync(x => x.Id == z && x.SedeId == sedeId);
            if (zona is null) return ("La zona no pertenece a la sede elegida", "", null);
        }
        return (null, R.Prefijo(cat.Tipo, sede.Codigo, cat.Codigo, zona?.Codigo), cat);
    }

    // Incluye los eliminados: un código ya usado no se vuelve a entregar
    async Task<int> SiguienteCorrelativo(string prefijo) =>
        R.Siguiente(prefijo, await db.InvActivos.Where(x => x.Codigo.StartsWith(prefijo + "-")).Select(x => x.Codigo).ToListAsync());

    [HttpGet("siguiente-codigo")]
    public async Task<IActionResult> SiguienteCodigo([FromQuery] int categoriaId, [FromQuery] int sedeId, [FromQuery] int? zonaId)
    {
        var (error, prefijo, _) = await PrefijoDe(categoriaId, sedeId, zonaId);
        if (error is not null) return Mal(error);
        var n = await SiguienteCorrelativo(prefijo);
        return Ok(new { codigo = R.Armar(prefijo, n), correlativo = n });
    }

    // ─────────────────────────── Activos ───────────────────────────
    IQueryable<InvActivo> Filtrar(string? q, string? tipo, int? sedeId, int? categoriaId, string? estado, int? personaId)
    {
        var r = db.InvActivos.AsNoTracking().Where(x => !x.Eliminado);
        if (!string.IsNullOrWhiteSpace(tipo))   r = r.Where(x => x.Categoria.Tipo == tipo);
        if (sedeId is { } s)                    r = r.Where(x => x.SedeId == s);
        if (categoriaId is { } c)               r = r.Where(x => x.CategoriaId == c);
        if (!string.IsNullOrWhiteSpace(estado)) r = r.Where(x => x.Estado == estado);
        if (personaId is { } p)                 r = r.Where(x => x.PersonaId == p);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var t = q.Trim();
            r = r.Where(x => x.Codigo.Contains(t) || x.Nombre.Contains(t)
                || (x.Serie != null && x.Serie.Contains(t)) || (x.Hostname != null && x.Hostname.Contains(t))
                || (x.Ip != null && x.Ip.Contains(t)) || (x.CodigoInventario != null && x.CodigoInventario.Contains(t)));
        }
        return r;
    }

    static IQueryable<InvActivo> ConRelaciones(IQueryable<InvActivo> q) =>
        q.Include(x => x.Categoria).Include(x => x.Sede).Include(x => x.Zona).Include(x => x.Persona);

    static object Proyectar(InvActivo x) => new
    {
        x.Id, x.Codigo, x.Nombre, x.CategoriaId, categoria = x.Categoria.Nombre, tipo = x.Categoria.Tipo,
        x.SedeId, sede = x.Sede.Nombre, x.ZonaId, zona = x.Zona?.Nombre,
        x.PersonaId, persona = x.Persona is null ? null : $"{x.Persona.Apellidos} {x.Persona.Nombres}".Trim(),
        x.Estado, x.Criticidad, x.Marca, x.Modelo, x.Serie, x.Hostname, x.Ip, x.Mac, x.CodigoInventario,
        x.FechaCompra, x.GarantiaFin, x.Notas,
    };

    [HttpGet("activos")]
    public async Task<IActionResult> Activos(
        [FromQuery] string? q, [FromQuery] string? tipo, [FromQuery] int? sedeId, [FromQuery] int? categoriaId,
        [FromQuery] string? estado, [FromQuery] int? personaId, [FromQuery] int page = 1, [FromQuery] int pageSize = 20)
    {
        pageSize = Math.Clamp(pageSize, 1, 100); page = Math.Max(1, page);
        var query = Filtrar(q, tipo, sedeId, categoriaId, estado, personaId);
        var total = await query.CountAsync();
        var filas = await ConRelaciones(query).OrderByDescending(x => x.CreadoEn).ThenByDescending(x => x.Id)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();
        return Ok(new { total, page, pageSize, items = filas.Select(Proyectar) });
    }

    // Devuelve el primer error de validación o null
    async Task<string?> Validar(InvActivoRequest r)
    {
        var nombre = r.Nombre?.Trim() ?? "";
        if (nombre.Length is 0 or > 150) return "El nombre es obligatorio (máx. 150)";
        if (r.Estado is not null && !R.Estados.ContainsKey(r.Estado)) return "Estado inválido";
        if (r.Criticidad is not null && !R.Criticidades.ContainsKey(r.Criticidad)) return "Criticidad inválida";
        if (new[] { r.Marca, r.Modelo, r.Serie, r.Hostname, r.CodigoInventario }.Any(s => s?.Length > 100)) return "Marca, modelo, serie, hostname y código de inventario admiten hasta 100 caracteres";
        if (r.Ip?.Length > 45 || r.Mac?.Length > 45) return "IP y MAC admiten hasta 45 caracteres";
        if (r.Notas?.Length > 1000) return "Las notas admiten hasta 1000 caracteres";
        if (r.PersonaId is { } p && !await db.InvPersonas.AnyAsync(x => x.Id == p)) return "La persona no existe";
        return null;
    }

    static void Copiar(InvActivo a, InvActivoRequest r)
    {
        a.Nombre = r.Nombre!.Trim();
        a.PersonaId = r.PersonaId;
        a.Estado = r.Estado ?? a.Estado; a.Criticidad = r.Criticidad ?? a.Criticidad;
        a.Marca = Limpio(r.Marca); a.Modelo = Limpio(r.Modelo); a.Serie = Limpio(r.Serie);
        a.Hostname = Limpio(r.Hostname); a.Ip = Limpio(r.Ip); a.Mac = Limpio(r.Mac);
        a.CodigoInventario = Limpio(r.CodigoInventario);
        a.FechaCompra = r.FechaCompra?.Date; a.GarantiaFin = r.GarantiaFin?.Date;
        a.Notas = Limpio(r.Notas);
    }

    // Dos equipos con la misma serie y marca suelen ser un alta repetida
    async Task<string?> SerieRepetida(InvActivoRequest r, int? exceptoId)
    {
        var serie = Limpio(r.Serie);
        if (serie is null) return null;
        var marca = Limpio(r.Marca);
        var otro = await db.InvActivos.Where(x => !x.Eliminado && x.Serie == serie && x.Marca == marca && x.Id != exceptoId)
            .Select(x => x.Codigo).FirstOrDefaultAsync();
        return otro is null ? null : $"Ese número de serie ya está registrado en {otro}";
    }

    [HttpPost("activos")]
    public async Task<IActionResult> Crear([FromBody] InvActivoRequest r)
    {
        if (await Validar(r) is { } e) return Mal(e);
        var (error, prefijo, cat) = await PrefijoDe(r.CategoriaId, r.SedeId, r.ZonaId);
        if (error is not null) return Mal(error);
        if (!cat!.Activo || !await db.InvSedes.AnyAsync(x => x.Id == r.SedeId && x.Activo)) return Mal("La sede o la categoría están desactivadas");
        if (r.Correlativo is { } c && (c < 1 || c > R.MaxCorrelativo)) return Mal($"El correlativo debe estar entre 1 y {R.MaxCorrelativo}");
        if (await SerieRepetida(r, null) is { } rep) return Mal(rep);

        var ahora = DateTime.Now;
        var activo = new InvActivo { CategoriaId = r.CategoriaId, SedeId = r.SedeId, ZonaId = r.ZonaId, CreadoPorUsuarioId = UsuarioId, CreadoEn = ahora, ModificadoEn = ahora };
        Copiar(activo, r);

        // El índice único protege de dos altas simultáneas; si chocan, se toma el siguiente número
        for (var intento = 1; ; intento++)
        {
            activo.Codigo = R.Armar(prefijo, r.Correlativo ?? await SiguienteCorrelativo(prefijo));
            if (await db.InvActivos.AnyAsync(x => x.Codigo == activo.Codigo)) return Mal($"El código {activo.Codigo} ya existe");
            if (intento == 1) db.InvActivos.Add(activo);
            try { await db.SaveChangesAsync(); break; }
            catch (DbUpdateException) when (intento < 3 && r.Correlativo is null) { }
        }
        await audit.RegistrarAsync("INVENTARIO_ALTA", $"activo:{activo.Id}", activo.Codigo);
        return Created($"/api/inventario/activos/{activo.Id}", new { activo.Id, activo.Codigo });
    }

    // Sede, zona y categoría se pueden corregir, pero el código impreso no cambia
    [HttpPut("activos/{id:int}")]
    public async Task<IActionResult> Editar(int id, [FromBody] InvActivoRequest r)
    {
        var activo = await db.InvActivos.FirstOrDefaultAsync(x => x.Id == id && !x.Eliminado);
        if (activo is null) return NotFound();
        if (await Validar(r) is { } e) return Mal(e);
        var (error, _, _) = await PrefijoDe(r.CategoriaId, r.SedeId, r.ZonaId);
        if (error is not null) return Mal(error);
        if (await SerieRepetida(r, id) is { } rep) return Mal(rep);

        activo.CategoriaId = r.CategoriaId; activo.SedeId = r.SedeId; activo.ZonaId = r.ZonaId;
        Copiar(activo, r);
        activo.ModificadoEn = DateTime.Now;
        await db.SaveChangesAsync();
        await audit.RegistrarAsync("INVENTARIO_MODIFICADO", $"activo:{id}", activo.Codigo);
        return Ok(new { activo.Id, activo.Codigo });
    }

    [HttpDelete("activos/{id:int}")]
    public async Task<IActionResult> Eliminar(int id)
    {
        var activo = await db.InvActivos.FirstOrDefaultAsync(x => x.Id == id && !x.Eliminado);
        if (activo is null) return NotFound();
        activo.Eliminado = true; activo.ModificadoEn = DateTime.Now;
        await db.SaveChangesAsync();
        await audit.RegistrarAsync("INVENTARIO_ELIMINADO", $"activo:{id}", activo.Codigo);
        return NoContent();
    }

    // ─────────────────────────── Dashboard / exportación ───────────────────────────
    [HttpGet("resumen")]
    public async Task<IActionResult> Resumen()
    {
        var hoy = DateTime.Today;
        var filas = await db.InvActivos.AsNoTracking().Where(x => !x.Eliminado)
            .Select(x => new { x.Estado, x.Criticidad, x.PersonaId, x.GarantiaFin, Tipo = x.Categoria.Tipo, Categoria = x.Categoria.Nombre, Sede = x.Sede.Nombre })
            .ToListAsync();
        static object[] Conteo(IEnumerable<string> claves) =>
            claves.GroupBy(k => k).OrderByDescending(g => g.Count()).ThenBy(g => g.Key)
                  .Select(g => (object)new { nombre = g.Key, total = g.Count() }).ToArray();
        var vigentes = filas.Where(x => x.Estado != "Retired").ToList();
        return Ok(new
        {
            total = vigentes.Count,
            retirados = filas.Count - vigentes.Count,
            criticos = vigentes.Count(x => x.Criticidad == "Critical"),
            sinResponsable = vigentes.Count(x => x.PersonaId == null),
            garantiaVencida = vigentes.Count(x => x.GarantiaFin < hoy),
            garantiaPorVencer = vigentes.Count(x => x.GarantiaFin >= hoy && x.GarantiaFin <= hoy.AddDays(90)),
            porSede = Conteo(vigentes.Select(x => x.Sede)),
            porTipo = Conteo(vigentes.Select(x => x.Tipo)),
            porCategoria = Conteo(vigentes.Select(x => x.Categoria)),
            porEstado = Conteo(filas.Select(x => R.Estados.GetValueOrDefault(x.Estado, x.Estado))),
        });
    }

    [HttpGet("exportar")]
    public async Task<IActionResult> Exportar(
        [FromQuery] string? q, [FromQuery] string? tipo, [FromQuery] int? sedeId, [FromQuery] int? categoriaId,
        [FromQuery] string? estado, [FromQuery] int? personaId)
    {
        var filas = await ConRelaciones(Filtrar(q, tipo, sedeId, categoriaId, estado, personaId))
            .OrderBy(x => x.Codigo).Take(20000).ToListAsync();

        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Inventario");
        string[] cab = ["Código", "Nombre", "Tipo", "Categoría", "Sede", "Zona", "Responsable", "Estado", "Criticidad", "Marca", "Modelo",
                        "Serie", "Hostname", "IP", "MAC", "Cód. inventario", "Fecha compra", "Fin garantía", "Notas"];
        for (var i = 0; i < cab.Length; i++) ws.Cell(1, i + 1).Value = cab[i];
        var head = ws.Range(1, 1, 1, cab.Length);
        head.Style.Font.Bold = true; head.Style.Fill.BackgroundColor = XLColor.FromHtml("#1F4E5F"); head.Style.Font.FontColor = XLColor.White;
        for (var i = 0; i < filas.Count; i++)
        {
            var a = filas[i]; var row = i + 2;
            string?[] textos = [a.Codigo, a.Nombre, a.Categoria.Tipo, a.Categoria.Nombre, a.Sede.Nombre, a.Zona?.Nombre,
                a.Persona is null ? null : $"{a.Persona.Apellidos} {a.Persona.Nombres}".Trim(),
                R.Estados.GetValueOrDefault(a.Estado, a.Estado), R.Criticidades.GetValueOrDefault(a.Criticidad, a.Criticidad),
                a.Marca, a.Modelo, a.Serie, a.Hostname, a.Ip, a.Mac, a.CodigoInventario];
            for (var c = 0; c < textos.Length; c++) ws.Cell(row, c + 1).Value = textos[c] ?? "";
            if (a.FechaCompra is { } fc) { ws.Cell(row, 17).Value = fc; ws.Cell(row, 17).Style.DateFormat.Format = "dd/MM/yyyy"; }
            if (a.GarantiaFin is { } gf) { ws.Cell(row, 18).Value = gf; ws.Cell(row, 18).Style.DateFormat.Format = "dd/MM/yyyy"; }
            ws.Cell(row, 19).Value = a.Notas ?? "";
        }
        ws.SheetView.FreezeRows(1);
        ws.Columns().AdjustToContents(1, 1, 50);

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        await audit.RegistrarAsync("INVENTARIO_EXPORTADO", null, $"{filas.Count} activos");
        return File(ms.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"inventario_{DateTime.Now:yyyyMMdd_HHmm}.xlsx");
    }

    // ─────────────────────────── Personas ───────────────────────────
    [HttpGet("personas")]
    public async Task<IActionResult> Personas() => Ok(await db.InvPersonas.AsNoTracking()
        .OrderBy(x => x.Apellidos).ThenBy(x => x.Nombres)
        .Select(x => new
        {
            x.Id, x.EsGrupo, x.Integrantes, x.Apellidos, x.Nombres, x.CodigoSap, x.Area, x.Puesto, x.Correo, x.SedeId, x.Activo,
            sede = x.Sede != null ? x.Sede.Nombre : null,
            activos = db.InvActivos.Count(a => a.PersonaId == x.Id && !a.Eliminado),
        }).ToListAsync());

    [HttpPost("personas")]
    public Task<IActionResult> CrearPersona([FromBody] InvPersonaRequest r) => GuardarPersona(null, r);

    [HttpPut("personas/{id:int}")]
    public Task<IActionResult> EditarPersona(int id, [FromBody] InvPersonaRequest r) => GuardarPersona(id, r);

    async Task<IActionResult> GuardarPersona(int? id, InvPersonaRequest r)
    {
        var apellidos = r.Apellidos?.Trim() ?? ""; var nombres = r.Nombres?.Trim() ?? "";
        if (new[] { r.CodigoSap, r.Area, r.Puesto, r.Correo }.Any(s => s?.Length > 100)) return Mal("Los campos admiten hasta 100 caracteres");
        if (r.SedeId is { } s && !await db.InvSedes.AnyAsync(x => x.Id == s)) return Mal("Sede inválida");
        var p = id is null ? new InvPersona() : await db.InvPersonas.FindAsync(id);
        if (p is null) return NotFound();
        var esGrupo = r.EsGrupo ?? p.EsGrupo;
        if (esGrupo)
        {
            if (apellidos.Length is 0 or > 100) return Mal("Escribe el nombre del puesto (máx. 100)");
            if (r.Integrantes?.Length > 2000) return Mal("Los integrantes admiten hasta 2000 caracteres");
            nombres = "";
        }
        else if (apellidos.Length is 0 or > 100 || nombres.Length is 0 or > 100)
            return Mal("Apellidos y nombres son obligatorios (máx. 100)");
        p.EsGrupo = esGrupo; p.Integrantes = esGrupo ? Limpio(r.Integrantes) : null;
        p.Apellidos = apellidos; p.Nombres = nombres; p.CodigoSap = Limpio(r.CodigoSap); p.Area = Limpio(r.Area);
        p.Puesto = Limpio(r.Puesto); p.Correo = Limpio(r.Correo); p.SedeId = r.SedeId; p.Activo = r.Activo ?? p.Activo;
        if (id is null) db.InvPersonas.Add(p);
        await db.SaveChangesAsync();
        await audit.RegistrarAsync(id is null ? "INVENTARIO_PERSONA_CREADA" : "INVENTARIO_PERSONA_MODIFICADA", $"persona:{p.Id}", $"{apellidos} {nombres}");
        return Ok(new { p.Id });
    }

    // ─────────────────────────── Catálogos (solo admin) ───────────────────────────
    [HttpPost("catalogos/{catalogo}")]
    [Authorize(Roles = "admin")]
    public Task<IActionResult> CrearCatalogo(string catalogo, [FromBody] InvCatalogoRequest r) => GuardarCatalogo(catalogo, null, r);

    [HttpPut("catalogos/{catalogo}/{id:int}")]
    [Authorize(Roles = "admin")]
    public Task<IActionResult> EditarCatalogo(string catalogo, int id, [FromBody] InvCatalogoRequest r) => GuardarCatalogo(catalogo, id, r);

    async Task<IActionResult> GuardarCatalogo(string catalogo, int? id, InvCatalogoRequest r)
    {
        var codigo = R.LimpiarCodigo(r.Codigo);
        var nombre = r.Nombre?.Trim() ?? "";
        if (!R.CodigoValido(codigo)) return Mal("El código debe tener de 1 a 4 letras o números, sin espacios ni guiones");
        if (nombre.Length is 0 or > 100) return Mal("El nombre es obligatorio (máx. 100)");

        switch (catalogo)
        {
            case "sedes":
            {
                if (await db.InvSedes.AnyAsync(x => x.Codigo == codigo && x.Id != id)) return Mal("Ya existe una sede con ese código");
                var e = id is null ? new InvSede() : await db.InvSedes.FindAsync(id);
                if (e is null) return NotFound();
                e.Codigo = codigo; e.Nombre = nombre; e.Activo = r.Activo ?? e.Activo;
                if (id is null) db.InvSedes.Add(e);
                break;
            }
            case "zonas":
            {
                if (codigo == R.SinZona) return Mal($"“{R.SinZona}” está reservado para los activos sin zona");
                var e = id is null ? new InvZona() : await db.InvZonas.FindAsync(id);
                if (e is null) return NotFound();
                var sedeId = id is null ? r.SedeId ?? 0 : e.SedeId;     // una zona no cambia de sede
                if (!await db.InvSedes.AnyAsync(x => x.Id == sedeId)) return Mal("Elige la sede de la zona");
                if (await db.InvZonas.AnyAsync(x => x.SedeId == sedeId && x.Codigo == codigo && x.Id != id)) return Mal("Esa sede ya tiene una zona con ese código");
                e.SedeId = sedeId; e.Codigo = codigo; e.Nombre = nombre; e.Activo = r.Activo ?? e.Activo;
                if (id is null) db.InvZonas.Add(e);
                break;
            }
            case "categorias":
            {
                var e = id is null ? new InvCategoria() : await db.InvCategorias.FindAsync(id);
                if (e is null) return NotFound();
                var tipo = r.Tipo ?? e.Tipo;
                if (!R.PrefijoTipo.ContainsKey(tipo)) return Mal("Elige el tipo");
                if (id is not null && tipo != e.Tipo && await db.InvActivos.AnyAsync(x => x.CategoriaId == id))
                    return Mal("No se puede cambiar el tipo de una categoría con activos");
                if (await db.InvCategorias.AnyAsync(x => x.Tipo == tipo && x.Codigo == codigo && x.Id != id)) return Mal("Ya existe una categoría con ese código en ese tipo");
                e.Tipo = tipo; e.Codigo = codigo; e.Nombre = nombre; e.Activo = r.Activo ?? e.Activo;
                if (id is null) db.InvCategorias.Add(e);
                break;
            }
            default: return NotFound();
        }
        await db.SaveChangesAsync();
        await audit.RegistrarAsync("INVENTARIO_CATALOGO", $"{catalogo}:{id}", $"{codigo} {nombre}");
        return Ok(new { ok = true });
    }
}
