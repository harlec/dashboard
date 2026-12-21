using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using AunorApi.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using R = AunorApi.Services.InventarioReglas;

namespace AunorApi.Controllers;

public record InvEstadoRequest(string? Estado);
public record InvCustodioRequest(int? PersonaId, string? Area);
public record InvRelacionRequest(string? Tipo, int? DestinoId, string? DestinoTexto);

// Fase 4 CMDB: atributos de la clase (JSON), historial de cambios, acciones rápidas y relaciones
public partial class InventarioController
{
    // ─────────────── Atributos de la clase que no tienen columna propia (InvActivo.Atributos) ───────────────
    async Task<List<JsonObject>> DefinicionDe(int categoriaId)
    {
        var def = await db.InvCategorias.AsNoTracking().Where(c => c.Id == categoriaId)
            .Join(db.InvClases, c => c.ClaseId, k => k.Id, (c, k) => k.AtributosDef).FirstOrDefaultAsync();
        return def is null ? [] : (JsonNode.Parse(def) as JsonArray ?? []).OfType<JsonObject>().ToList();
    }

    // Valida y escribe los atributos JSON recibidos. Conserva los que no vienen; un valor vacío los borra.
    async Task<string?> AplicarAtributos(InvActivo a, Dictionary<string, JsonElement>? recibidos)
    {
        if (recibidos is null) return null;
        var def = (await DefinicionDe(a.CategoriaId)).Where(d => (string?)d["origen"] == "json").ToDictionary(d => (string)d["clave"]!);
        var json = (a.Atributos is null ? null : JsonNode.Parse(a.Atributos) as JsonObject) ?? new JsonObject();
        foreach (var (clave, valor) in recibidos)
        {
            if (!def.TryGetValue(clave, out var d)) continue;          // de otra clase: se ignora
            var etiqueta = (string?)d["etiqueta"] ?? clave;
            var texto = valor.ValueKind switch
            {
                JsonValueKind.Null or JsonValueKind.Undefined => null,
                JsonValueKind.String => valor.GetString()?.Trim(),
                _ => valor.GetRawText(),
            };
            if (string.IsNullOrEmpty(texto)) { json.Remove(clave); continue; }
            if (texto.Length > 200) return $"{etiqueta}: admite hasta 200 caracteres";
            switch ((string?)d["tipo"])
            {
                case "numero":
                    if (!decimal.TryParse(texto, NumberStyles.Number, CultureInfo.InvariantCulture, out var n)) return $"{etiqueta}: debe ser un número";
                    json[clave] = n; break;
                case "fecha":
                    if (!DateTime.TryParseExact(texto[..Math.Min(10, texto.Length)], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var f))
                        return $"{etiqueta}: fecha inválida";
                    json[clave] = f.ToString("yyyy-MM-dd"); break;
                case "bool":
                    json[clave] = texto is "true" or "True" or "1" or "Sí" or "si"; break;
                case "lista" when d["opciones"] is JsonArray ops && !ops.Any(o => (string?)o == texto):
                    return $"{etiqueta}: elige una de las opciones";
                default:
                    json[clave] = texto; break;
            }
        }
        a.Atributos = json.Count == 0 ? null : json.ToJsonString();
        return null;
    }

    // ─────────────── Historial ───────────────
    static Dictionary<string, string?> Foto(InvActivo a)
    {
        var f = new Dictionary<string, string?>
        {
            ["nombre"] = a.Nombre, ["categoria"] = a.CategoriaId.ToString(), ["sede"] = a.SedeId.ToString(), ["zona"] = a.ZonaId?.ToString(),
            ["ubicacion"] = a.ZonaTexto, ["custodio"] = a.PersonaId?.ToString(), ["custodioArea"] = a.CustodioArea,
            ["estado"] = a.Estado, ["criticidad"] = a.Criticidad, ["marca"] = a.Marca, ["modelo"] = a.Modelo, ["serie"] = a.Serie,
            ["hostname"] = a.Hostname, ["ip"] = a.Ip, ["mac"] = a.Mac, ["codigoInventario"] = a.CodigoInventario,
            ["fechaCompra"] = Fecha(a.FechaCompra), ["garantiaFin"] = Fecha(a.GarantiaFin),
            ["costo"] = a.Costo?.ToString(CultureInfo.InvariantCulture), ["moneda"] = a.Moneda, ["notas"] = a.Notas,
            ["dominio"] = a.Dominio, ["virtualizacion"] = a.Virtualizacion, ["host"] = a.HostId?.ToString(),
            ["centroCosto"] = a.CentroCosto, ["numeroLinea"] = a.NumeroLinea, ["plan"] = a.PlanTarifario,
            ["instaladoEn"] = a.InstaladoEnId?.ToString(), ["operador"] = a.Operador,
        };
        if (a.Atributos is not null && JsonNode.Parse(a.Atributos) is JsonObject j)
            foreach (var (k, v) in j) f[$"atributos.{k}"] = v?.ToString();
        return f;
    }

    // Lo que cambió entre dos fotos, con nombres legibles en lugar de ids
    async Task<Dictionary<string, string?[]>> Diferencias(Dictionary<string, string?> antes, Dictionary<string, string?> despues)
    {
        var cambios = antes.Keys.Union(despues.Keys)
            .Where(k => antes.GetValueOrDefault(k) != despues.GetValueOrDefault(k))
            .ToDictionary(k => k, k => new[] { antes.GetValueOrDefault(k), despues.GetValueOrDefault(k) });
        int? Id(string? s) => int.TryParse(s, out var i) ? i : null;
        async Task Nombres(string clave, Func<List<int>, Task<Dictionary<int, string>>> buscar)
        {
            if (!cambios.TryGetValue(clave, out var par)) return;
            var ids = par.Select(Id).Where(x => x != null).Select(x => x!.Value).ToList();
            var nombres = await buscar(ids);
            cambios[clave] = par.Select(s => Id(s) is { } i ? nombres.GetValueOrDefault(i, s) : s).ToArray();
        }
        await Nombres("categoria", ids => db.InvCategorias.Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Nombre));
        await Nombres("sede", ids => db.InvSedes.Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Nombre));
        await Nombres("zona", ids => db.InvZonas.Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Nombre));
        await Nombres("custodio", ids => db.InvPersonas.Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Apellidos + " " + x.Nombres));
        await Nombres("instaladoEn", ids => db.InvActivos.Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Codigo + " · " + x.Nombre));
        await Nombres("host", ids => db.InvActivos.Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Codigo));
        return cambios;
    }

    // Un cambio solo de estado o solo de custodio se registra con su propia acción
    static string AccionDe(IReadOnlyCollection<string> claves) =>
        claves.All(k => k == "estado") ? (claves.Count == 0 ? "edicion" : "cambio_estado")
        : claves.All(k => k is "custodio" or "custodioArea") ? "reasignacion" : "edicion";

    async Task RegistrarCambios(InvActivo a, Dictionary<string, string?> antes)
    {
        var cambios = await Diferencias(antes, Foto(a));
        if (cambios.Count > 0) RegistrarHistorial(a.Id, AccionDe(cambios.Keys), cambios);
        a.Revision = R.QuitarRevision(a.Revision, cambios.Keys);     // corregir el dato cierra su aviso
    }

    [HttpGet("activos/{id:int}/historial")]
    public async Task<IActionResult> Historial(int id) => Ok(await db.InvHistorial.AsNoTracking().Where(x => x.ActivoId == id)
        .OrderByDescending(x => x.Fecha).ThenByDescending(x => x.Id).Take(200)
        .Select(x => new { x.Id, x.Fecha, x.Usuario, x.Accion, x.Detalle }).ToListAsync());

    // ─────────────── Acciones rápidas del menú ⋯ ───────────────
    [HttpPost("activos/{id:int}/estado")]
    public async Task<IActionResult> CambiarEstado(int id, [FromBody] InvEstadoRequest r)
    {
        var a = await db.InvActivos.Include(x => x.Categoria).FirstOrDefaultAsync(x => x.Id == id && !x.Eliminado);
        if (a is null) return NotFound();
        if (r.Estado is null || !R.Estados.ContainsKey(r.Estado)) return Mal("Estado inválido");
        if (r.Estado == R.Retirado) return await Retirar(id);
        var antes = Foto(a);
        a.Estado = r.Estado; a.ModificadoEn = DateTime.Now;
        a.Pendientes = R.Pendientes(a, a.Categoria);
        await RegistrarCambios(a, antes);
        await MarcarDuplicados(a.Id, a.NumeroLinea, a.Serie);
        await db.SaveChangesAsync();
        await audit.RegistrarAsync("INVENTARIO_MODIFICADO", $"activo:{id}", $"{a.Codigo} estado {r.Estado}");
        return Ok(new { a.Id, a.Codigo });
    }

    [HttpPost("activos/{id:int}/custodio")]
    public async Task<IActionResult> Reasignar(int id, [FromBody] InvCustodioRequest r)
    {
        var a = await db.InvActivos.FirstOrDefaultAsync(x => x.Id == id && !x.Eliminado);
        if (a is null) return NotFound();
        if (r.PersonaId is { } p && !await db.InvPersonas.AnyAsync(x => x.Id == p)) return Mal("La persona no existe");
        if (Limpio(r.Area)?.Length > 80) return Mal("El área admite hasta 80 caracteres");
        var antes = Foto(a);
        a.PersonaId = r.PersonaId; a.CustodioArea = r.PersonaId is null ? Limpio(r.Area) : null; a.ModificadoEn = DateTime.Now;
        await RegistrarCambios(a, antes);
        await db.SaveChangesAsync();
        await audit.RegistrarAsync("INVENTARIO_MODIFICADO", $"activo:{id}", $"{a.Codigo} custodio");
        return Ok(new { a.Id, a.Codigo });
    }

    // ─────────────── Relaciones (las que no son "instalado en" ni "corre en") ───────────────
    [HttpGet("relaciones/tipos")]
    public async Task<IActionResult> TiposRelacion() => Ok(await db.InvRelacionTipos.AsNoTracking()
        .Where(x => !RelacionesDeColumna.Contains(x.Clave)).OrderBy(x => x.Directo)
        .Select(x => new { x.Clave, x.Directo, x.Inverso }).ToListAsync());

    // Todos los CI vigentes, para elegir el destino de una relación
    [HttpGet("activos/opciones")]
    public async Task<IActionResult> OpcionesActivos() => Ok(await db.InvActivos.AsNoTracking()
        .Where(x => !x.Eliminado && x.Estado != R.Retirado).OrderBy(x => x.Codigo)
        .Select(x => new { x.Id, x.Codigo, x.Nombre }).ToListAsync());

    [HttpPost("activos/{id:int}/relaciones")]
    public async Task<IActionResult> AgregarRelacion(int id, [FromBody] InvRelacionRequest r)
    {
        var a = await db.InvActivos.FirstOrDefaultAsync(x => x.Id == id && !x.Eliminado);
        if (a is null) return NotFound();
        var tipo = await db.InvRelacionTipos.FirstOrDefaultAsync(x => x.Clave == r.Tipo);
        if (tipo is null || RelacionesDeColumna.Contains(tipo.Clave)) return Mal("Elige el tipo de relación");
        var texto = Limpio(r.DestinoTexto);
        if (r.DestinoId is null && texto is null) return Mal("Elige el CI relacionado o escribe a qué se relaciona");
        if (texto?.Length > 150) return Mal("El texto admite hasta 150 caracteres");
        if (r.DestinoId is { } d)
        {
            if (d == id) return Mal("Un CI no se relaciona consigo mismo");
            if (!await db.InvActivos.AnyAsync(x => x.Id == d && !x.Eliminado)) return Mal("El CI relacionado no existe");
            if (await db.InvRelaciones.AnyAsync(x => x.OrigenId == id && x.DestinoId == d && x.TipoId == tipo.Id)) return Mal("Esa relación ya existe");
        }
        var destino = r.DestinoId is { } did ? await db.InvActivos.Where(x => x.Id == did).Select(x => x.Codigo + " · " + x.Nombre).FirstAsync() : texto;
        db.InvRelaciones.Add(new InvRelacion { OrigenId = id, DestinoId = r.DestinoId, DestinoTexto = r.DestinoId is null ? texto : null, TipoId = tipo.Id, CreadoEn = DateTime.Now });
        a.ModificadoEn = DateTime.Now;
        RegistrarHistorial(id, "edicion", new Dictionary<string, string?[]> { [$"relacion.{tipo.Clave}"] = [null, destino] });
        await db.SaveChangesAsync();
        return Ok(new { ok = true });
    }

    [HttpDelete("activos/{id:int}/relaciones/{relacionId:int}")]
    public async Task<IActionResult> QuitarRelacion(int id, int relacionId)
    {
        var rel = await db.InvRelaciones.Include(x => x.Tipo).FirstOrDefaultAsync(x => x.Id == relacionId && (x.OrigenId == id || x.DestinoId == id));
        if (rel is null) return NotFound();
        if (RelacionesDeColumna.Contains(rel.Tipo.Clave)) return Mal("Esa relación se cambia desde el formulario (Instalado en / Host)");
        var destino = rel.DestinoId is { } d ? await db.InvActivos.Where(x => x.Id == d).Select(x => x.Codigo + " · " + x.Nombre).FirstOrDefaultAsync() : rel.DestinoTexto;
        db.InvRelaciones.Remove(rel);
        RegistrarHistorial(rel.OrigenId, "edicion", new Dictionary<string, string?[]> { [$"relacion.{rel.Tipo.Clave}"] = [destino, null] });
        await db.SaveChangesAsync();
        return NoContent();
    }
}
