using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using AunorApi.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using R = AunorApi.Services.InventarioReglas;

namespace AunorApi.Controllers;

// CMDB: conteos por clase (pestañas), detalle bajo demanda ("Ver más") y retiro.
// "Instalado en" y "Corre en" salen de InstaladoEnId / HostId (las columnas mandan); el resto de relaciones, de InvRelacion.
public partial class InventarioController
{
    static readonly string[] RelacionesDeColumna = ["instalado_en", "corre_en"];

    // Valor de un atributo que vive en una columna propia de InvActivo
    static string? Columna(InvActivo a, string clave) => clave switch
    {
        "marca" => a.Marca, "modelo" => a.Modelo, "serie" => a.Serie, "hostname" => a.Hostname, "ip" => a.Ip, "mac" => a.Mac,
        "dominio" => a.Dominio, "codigoInventario" => a.CodigoInventario, "numeroLinea" => a.NumeroLinea, "operador" => a.Operador,
        "planTarifario" => a.PlanTarifario, "centroCosto" => a.CentroCosto,
        "fechaCompra" => Fecha(a.FechaCompra), "garantiaFin" => Fecha(a.GarantiaFin),
        "costo" => a.Costo is { } c ? $"{c.ToString("N2", CultureInfo.GetCultureInfo("es-PE"))} {a.Moneda}" : null,
        "virtualizacion" => a.Virtualizacion is { } v ? R.Virtualizaciones.GetValueOrDefault(v, v) : null,
        _ => null,
    };

    static string? Fecha(DateTime? f) => f?.ToString("dd/MM/yyyy");

    // Columnas que se muestran aunque la clase no las defina, si tienen valor
    static readonly (string Clave, string Etiqueta)[] Extras =
    [
        ("marca", "Marca"), ("modelo", "Modelo"), ("serie", "Serie"), ("hostname", "Hostname"), ("ip", "IP"), ("mac", "MAC"),
        ("dominio", "Dominio"), ("virtualizacion", "Tipo de servidor"), ("codigoInventario", "Código de inventario"),
        ("numeroLinea", "Número"), ("operador", "Operador"), ("planTarifario", "Plan"), ("centroCosto", "Centro de costo"), ("costo", "Costo"),
    ];

    [HttpGet("activos/conteos")]
    public async Task<IActionResult> Conteos(
        [FromQuery] string? q, [FromQuery] int? sedeId, [FromQuery] int? categoriaId, [FromQuery] string? estado,
        [FromQuery] int? personaId, [FromQuery] string? criticidad, [FromQuery] string? alerta)
    {
        var porClase = await Filtrar(q, null, sedeId, categoriaId, estado, personaId, null, null, criticidad, alerta)
            .GroupBy(x => x.Categoria.ClaseId).Select(g => new { claseId = g.Key, total = g.Count() }).ToListAsync();
        return Ok(new { total = porClase.Sum(x => x.total), porClase });
    }

    [HttpGet("activos/{id:int}/detalle")]
    public async Task<IActionResult> Detalle(int id)
    {
        var a = await db.InvActivos.AsNoTracking().Include(x => x.Categoria).Include(x => x.Sede).Include(x => x.Zona).Include(x => x.Persona)
            .FirstOrDefaultAsync(x => x.Id == id && !x.Eliminado);
        if (a is null) return NotFound();

        var clase = a.Categoria.ClaseId is { } cid ? await db.InvClases.AsNoTracking().FirstOrDefaultAsync(x => x.Id == cid) : null;
        var json = a.Atributos is null ? null : JsonNode.Parse(a.Atributos) as JsonObject;

        // Activos vecinos: dónde está instalado / dónde corre, y lo que tiene instalado / aloja
        var ids = new[] { a.InstaladoEnId, a.HostId }.Where(x => x != null).Select(x => x!.Value).ToList();
        var vecinos = await db.InvActivos.AsNoTracking().Where(x => !x.Eliminado && (ids.Contains(x.Id) || x.InstaladoEnId == id || x.HostId == id))
            .Select(x => new { x.Id, x.Codigo, x.Nombre, x.ZonaTexto, x.InstaladoEnId, x.HostId }).ToListAsync();
        object Ref(int vid, string etiqueta)
        {
            var v = vecinos.First(x => x.Id == vid);
            return new { etiqueta, id = (int?)v.Id, v.Codigo, v.Nombre, texto = v.ZonaTexto, relacionId = (int?)null };
        }
        var relaciones = new List<object>();
        if (a.InstaladoEnId is { } ins && vecinos.Any(x => x.Id == ins)) relaciones.Add(Ref(ins, "Instalado en"));
        if (a.HostId is { } host && vecinos.Any(x => x.Id == host)) relaciones.Add(Ref(host, "Corre en"));
        relaciones.AddRange(vecinos.Where(x => x.InstaladoEnId == id).OrderBy(x => x.Nombre).Select(x => Ref(x.Id, "Tiene instalado")));
        relaciones.AddRange(vecinos.Where(x => x.HostId == id).OrderBy(x => x.Nombre).Select(x => Ref(x.Id, "Aloja")));

        var otras = await db.InvRelaciones.AsNoTracking().Include(x => x.Tipo)
            .Where(x => (x.OrigenId == id || x.DestinoId == id) && !RelacionesDeColumna.Contains(x.Tipo.Clave)).ToListAsync();
        var otrosIds = otras.Select(x => x.OrigenId == id ? x.DestinoId : x.OrigenId).Where(x => x != null).Select(x => x!.Value).Distinct().ToList();
        var otrosActivos = await db.InvActivos.AsNoTracking().Where(x => otrosIds.Contains(x.Id) && !x.Eliminado)
            .ToDictionaryAsync(x => x.Id, x => new { x.Codigo, x.Nombre, x.ZonaTexto });
        foreach (var r in otras)
        {
            var directa = r.OrigenId == id;
            var otro = directa ? r.DestinoId : r.OrigenId;
            var etiqueta = directa ? r.Tipo.Directo : r.Tipo.Inverso;
            if (otro is { } oid && otrosActivos.TryGetValue(oid, out var o))
                relaciones.Add(new { etiqueta, id = (int?)oid, o.Codigo, o.Nombre, texto = o.ZonaTexto, relacionId = (int?)r.Id });
            else if (directa && r.DestinoTexto is not null)
                relaciones.Add(new { etiqueta, id = (int?)null, Codigo = (string?)null, Nombre = r.DestinoTexto, texto = (string?)null, relacionId = (int?)r.Id });
        }

        // Atributos de la clase, en su orden; después las columnas con valor que la clase no define
        var atributos = new List<object>();
        var vistos = new HashSet<string>();
        if (clase is not null && JsonNode.Parse(clase.AtributosDef) is JsonArray def)
        {
            foreach (var d in def.OfType<JsonObject>().OrderBy(x => (int?)x["orden"] ?? 99))
            {
                var clave = (string?)d["clave"] ?? "";
                var origen = (string?)d["origen"] ?? "json";
                vistos.Add(clave);
                string? valor = origen switch
                {
                    "col" => Columna(a, clave),
                    "rel" when clave == "instalado_en" && a.InstaladoEnId is { } p && vecinos.FirstOrDefault(x => x.Id == p) is { } pv => $"{pv.Codigo} · {pv.Nombre}",
                    "rel" => null,
                    _ => json?[clave] is { } n ? n.ToString() : null,
                };
                if ((string?)d["tipo"] == "bool" && valor is not null) valor = valor is "true" or "True" ? "Sí" : "No";
                atributos.Add(new { clave, etiqueta = (string?)d["etiqueta"] ?? clave, valor });
            }
        }
        foreach (var (clave, etiqueta) in Extras)
            if (!vistos.Contains(clave) && Columna(a, clave) is { } v) atributos.Add(new { clave, etiqueta, valor = (string?)v });

        var ultimo = await db.InvHistorial.AsNoTracking().Where(x => x.ActivoId == id).OrderByDescending(x => x.Fecha)
            .Select(x => new { x.Accion, x.Usuario, x.Fecha }).FirstOrDefaultAsync();

        return Ok(new
        {
            a.Id, a.Codigo, clase = clase?.Nombre,
            atributos, relaciones,
            ciclo = new
            {
                adquisicion = Fecha(a.FechaCompra), garantiaHasta = Fecha(a.GarantiaFin), alta = Fecha(a.CreadoEn),
                ultimoCambio = ultimo is null ? new { texto = "Modificación", fecha = Fecha(a.ModificadoEn), usuario = (string?)null }
                                              : new { texto = ultimo.Accion, fecha = Fecha(ultimo.Fecha), usuario = (string?)ultimo.Usuario },
                incidenciasAbiertas = (int?)null,   // sin vínculo con Incidencias todavía
            },
            a.Notas,
            monitoreo = await Monitoreo(a),
        });
    }

    // Retirar = fin del ciclo de vida: el CI se conserva (no se borra) y queda en el historial
    [HttpPost("activos/{id:int}/retirar")]
    public async Task<IActionResult> Retirar(int id)
    {
        var a = await db.InvActivos.FirstOrDefaultAsync(x => x.Id == id && !x.Eliminado);
        if (a is null) return NotFound();
        if (a.Estado == R.Retirado) return Ok(new { a.Id, a.Codigo });
        if (await EquiposEn(id) is > 0 and var dentro)
            return Mal($"Tiene {dentro} equipo(s) o línea(s) instalados: muévelos o retíralos antes");
        var antes = a.Estado;
        a.Estado = R.Retirado; a.ModificadoEn = DateTime.Now;
        a.Pendientes = null; a.Revision = R.QuitarRevision(a.Revision, ["estado"]);
        RegistrarHistorial(a.Id, "retiro", new Dictionary<string, string?[]> { ["estado"] = [antes, R.Retirado] });
        await MarcarDuplicados(a.Id, a.NumeroLinea, a.Serie);
        await db.SaveChangesAsync();
        await audit.RegistrarAsync("INVENTARIO_RETIRADO", $"activo:{id}", a.Codigo);
        return Ok(new { a.Id, a.Codigo });
    }

    // "Posible duplicado" = otro CI vigente con el mismo número de línea o la misma serie. Se recalcula para el
    // activo y para todos los que comparten (o compartían) esos valores. Lo retirado o eliminado no cuenta.
    async Task MarcarDuplicados(int activoId, params string?[] valores)
    {
        var vals = valores.Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => v!).Distinct().ToList();
        var afectados = await db.InvActivos.Where(x => x.Id == activoId
            || (x.NumeroLinea != null && vals.Contains(x.NumeroLinea)) || (x.Serie != null && vals.Contains(x.Serie))).ToListAsync();
        // Incluye los cambios aún no guardados de este pedido (EF devuelve las mismas instancias en seguimiento)
        static bool Vigente(InvActivo x) => !x.Eliminado && x.Estado != R.Retirado;
        foreach (var x in afectados)
            x.PosibleDuplicado = Vigente(x) && afectados.Any(o => o.Id != x.Id && Vigente(o)
                && ((x.NumeroLinea != null && o.NumeroLinea == x.NumeroLinea) || (!string.IsNullOrWhiteSpace(x.Serie) && o.Serie == x.Serie)));
    }

    void RegistrarHistorial(int activoId, string accion, object? detalle) => db.InvHistorial.Add(new InvHistorial
    {
        ActivoId = activoId, Usuario = NombreUsuario, Accion = accion, Fecha = DateTime.Now,
        Detalle = detalle is null ? null : JsonSerializer.Serialize(detalle),
    });
}
