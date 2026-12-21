using System.Globalization;
using System.Text.Json.Nodes;
using AunorApi.Models;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using R = AunorApi.Services.InventarioReglas;

namespace AunorApi.Controllers;

// Exportación a Excel con los mismos filtros de la pantalla.
//   Con una clase elegida: una hoja con las columnas de esa clase.
//   En "Todos": una hoja por clase (y "Sin clase" si hace falta), más una hoja Resumen con los filtros.
// Lo que un activo tenga con valor y su clase no defina va al final de su hoja: no se pierde nada.
public partial class InventarioController
{
    // Columna de Excel: título y cómo sacar el valor (texto, fecha o número)
    record ColumnaXls(string Titulo, Func<InvActivo, object?> Valor);

    [HttpGet("exportar")]
    public async Task<IActionResult> Exportar(
        [FromQuery] string? q, [FromQuery] string? tipo, [FromQuery] int? sedeId, [FromQuery] int? categoriaId,
        [FromQuery] string? estado, [FromQuery] int? personaId, [FromQuery] string? operador,
        [FromQuery] int? claseId, [FromQuery] string? criticidad, [FromQuery] string? alerta = null)
    {
        var filas = await ConRelaciones(Filtrar(q, tipo, sedeId, categoriaId, estado, personaId, operador, claseId, criticidad, alerta))
            .OrderBy(x => x.Codigo).Take(20000).ToListAsync();
        var clases = await db.InvClases.AsNoTracking().OrderBy(x => x.Orden).ToListAsync();
        var hosts = await CodigosDeHost(filas);
        var contenedores = await Contenedores(filas);

        using var wb = new XLWorkbook();
        var porClase = filas.GroupBy(a => a.Categoria.ClaseId).ToDictionary(g => g.Key ?? 0, g => g.ToList());
        var elegida = claseId is { } cid ? clases.FirstOrDefault(c => c.Id == cid) : null;

        if (elegida is null)
        {
            var resumen = wb.Worksheets.Add("Resumen");
            resumen.Cell(1, 1).Value = "Inventario de TI";
            resumen.Cell(1, 1).Style.Font.Bold = true; resumen.Cell(1, 1).Style.Font.FontSize = 14;
            resumen.Cell(2, 1).Value = $"Exportado el {DateTime.Now:dd/MM/yyyy HH:mm} por {NombreUsuario}";
            resumen.Cell(3, 1).Value = $"Filtros: {await DescribirFiltros(q, sedeId, categoriaId, estado, personaId, criticidad)}{(string.IsNullOrWhiteSpace(alerta) ? "" : " · con alertas")}";
            resumen.Cell(5, 1).Value = "Hoja"; resumen.Cell(5, 2).Value = "Elementos";
            resumen.Range(5, 1, 5, 2).Style.Font.Bold = true;
            var r = 6;
            foreach (var c in clases.Where(c => porClase.ContainsKey(c.Id)))
            {
                HojaDeClase(wb, Nombre31(c.Nombre), c.AtributosDef, porClase[c.Id], hosts, contenedores);
                resumen.Cell(r, 1).Value = c.Nombre; resumen.Cell(r++, 2).Value = porClase[c.Id].Count;
            }
            if (porClase.TryGetValue(0, out var sinClase))
            {
                HojaDeClase(wb, "Sin clase", "[]", sinClase, hosts, contenedores);
                resumen.Cell(r, 1).Value = "Sin clase"; resumen.Cell(r++, 2).Value = sinClase.Count;
            }
            resumen.Cell(r, 1).Value = "Total"; resumen.Cell(r, 2).Value = filas.Count; resumen.Range(r, 1, r, 2).Style.Font.Bold = true;
            resumen.Column(1).Width = 28; resumen.Column(2).Width = 12;
        }
        else
            HojaDeClase(wb, Nombre31(elegida.Nombre), elegida.AtributosDef, filas, hosts, contenedores);

        if (wb.Worksheets.Count == 0) wb.Worksheets.Add("Inventario").Cell(1, 1).Value = "Ningún CI coincide con los filtros";

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        await audit.RegistrarAsync("INVENTARIO_EXPORTADO", null, $"{filas.Count} activos{(elegida is null ? "" : $" ({elegida.Nombre})")}");
        var sufijo = elegida is null ? "" : $"_{elegida.Clave}";
        return File(ms.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"inventario{sufijo}_{DateTime.Now:yyyyMMdd_HHmm}.xlsx");
    }

    static string Nombre31(string s) => new string(s.Where(c => !"[]*?/\\:".Contains(c)).ToArray()) is var n && n.Length > 31 ? n[..31] : n;

    async Task<string> DescribirFiltros(string? q, int? sedeId, int? categoriaId, string? estado, int? personaId, string? criticidad)
    {
        var partes = new List<string>();
        if (!string.IsNullOrWhiteSpace(q)) partes.Add($"búsqueda “{q.Trim()}”");
        if (categoriaId is { } c) partes.Add($"categoría {await db.InvCategorias.Where(x => x.Id == c).Select(x => x.Nombre).FirstOrDefaultAsync()}");
        if (sedeId is { } s) partes.Add($"sede {await db.InvSedes.Where(x => x.Id == s).Select(x => x.Nombre).FirstOrDefaultAsync()}");
        partes.Add(string.IsNullOrWhiteSpace(estado) ? "vigentes (sin retirados)" : estado == EstadoTodos ? "incluye retirados" : $"estado {estado}");
        if (!string.IsNullOrWhiteSpace(criticidad)) partes.Add($"criticidad {criticidad}");
        if (personaId == 0) partes.Add("sin custodio");
        else if (personaId is { } p) partes.Add($"custodio {await db.InvPersonas.Where(x => x.Id == p).Select(x => x.Apellidos + " " + x.Nombres).FirstOrDefaultAsync()}");
        return string.Join(" · ", partes);
    }

    // Valor de una columna propia como objeto de Excel (fechas y montos con su tipo)
    static object? ColumnaXlsValor(InvActivo a, string clave) => clave switch
    {
        "fechaCompra" => a.FechaCompra, "garantiaFin" => a.GarantiaFin, "costo" => a.Costo,
        _ => Columna(a, clave),
    };

    void HojaDeClase(XLWorkbook wb, string nombre, string atributosDef, List<InvActivo> filas,
        Dictionary<int, string> hosts, Dictionary<int, string> contenedores)
    {
        var def = (JsonNode.Parse(atributosDef) as JsonArray ?? []).OfType<JsonObject>().OrderBy(d => (int?)d["orden"] ?? 99).ToList();
        var json = filas.ToDictionary(a => a.Id, a => a.Atributos is null ? null : JsonNode.Parse(a.Atributos) as JsonObject);

        var cols = new List<ColumnaXls>
        {
            new("Código", a => a.Codigo), new("Nombre", a => a.Nombre), new("Categoría", a => a.Categoria.Nombre),
        };
        var vistos = new HashSet<string>();
        foreach (var d in def)
        {
            var clave = (string)d["clave"]!; var etiqueta = (string?)d["etiqueta"] ?? clave; var tipo = (string?)d["tipo"];
            vistos.Add(clave);
            cols.Add((string?)d["origen"] switch
            {
                "col" => new(etiqueta, a => ColumnaXlsValor(a, clave)),
                "rel" when clave == "instalado_en" => new(etiqueta, a => a.InstaladoEnId is { } e ? contenedores.GetValueOrDefault(e) : null),
                "rel" => new(etiqueta, _ => null),
                _ => new(etiqueta, a => json[a.Id]?[clave] is { } n ? tipo switch
                {
                    "fecha" when DateTime.TryParse(n.ToString(), CultureInfo.InvariantCulture, DateTimeStyles.None, out var f) => f,
                    "numero" when decimal.TryParse(n.ToString(), NumberStyles.Number, CultureInfo.InvariantCulture, out var m) => m,
                    "bool" => n.ToString() is "true" or "True" ? "Sí" : "No",
                    _ => n.ToString(),
                } : null),
            });
        }
        cols.AddRange([
            new("Sede", a => a.Sede.Nombre),
            new("Ubicación", a => string.Join(" · ", new[] { a.Zona?.Nombre, a.ZonaTexto }.Where(z => z != null))),
            new("Custodio", a => a.Persona is null ? a.CustodioArea : $"{a.Persona.Apellidos} {a.Persona.Nombres}".Trim()),
            new("Estado", a => a.Estado), new("Criticidad", a => a.Criticidad),
        ]);
        // Lo que la clase no define pero algún activo de la hoja tiene: al final, para no perder datos
        if (!vistos.Contains("instalado_en") && filas.Any(a => a.InstaladoEnId != null))
            cols.Add(new("Instalado en", a => a.InstaladoEnId is { } e ? contenedores.GetValueOrDefault(e) : null));
        if (filas.Any(a => a.HostId != null)) cols.Add(new("Host físico", a => a.HostId is { } h ? hosts.GetValueOrDefault(h) : null));
        foreach (var (clave, etiqueta) in Extras.Concat([("fechaCompra", "Fecha de compra"), ("garantiaFin", "Fin de garantía")]))
            if (!vistos.Contains(clave) && filas.Any(a => Columna(a, clave) != null)) cols.Add(new(etiqueta, a => ColumnaXlsValor(a, clave)));
        if (filas.Any(a => a.Costo != null) && (vistos.Contains("costo") || Extras.Any(e => e.Clave == "costo")))
            cols.Add(new("Moneda", a => a.Costo is null ? null : a.Moneda));
        var otrasJson = filas.SelectMany(a => json[a.Id]?.Select(k => k.Key) ?? []).Distinct().Where(k => !vistos.Contains(k)).OrderBy(k => k).ToList();
        foreach (var k in otrasJson) cols.Add(new(k, a => json[a.Id]?[k]?.ToString()));
        cols.AddRange([
            new("Posible duplicado", a => a.PosibleDuplicado ? "Sí" : null),
            new("Datos faltantes", a => a.Pendientes is null ? null : string.Join(", ", a.Pendientes.Split(',').Select(k => R.NombrePendiente.GetValueOrDefault(k, k)))),
            new("Por revisar", a => a.Revision is null ? null : string.Join(" / ", R.LeerRevision(a.Revision).Select(n => n.Nota))),
            new("Alta", a => a.CreadoEn), new("Última modificación", a => a.ModificadoEn), new("Notas", a => a.Notas),
        ]);

        var ws = wb.Worksheets.Add(nombre);
        for (var c = 0; c < cols.Count; c++) ws.Cell(1, c + 1).Value = cols[c].Titulo;
        var head = ws.Range(1, 1, 1, cols.Count);
        head.Style.Font.Bold = true; head.Style.Fill.BackgroundColor = XLColor.FromHtml("#1F4E5F"); head.Style.Font.FontColor = XLColor.White;
        for (var i = 0; i < filas.Count; i++)
            for (var c = 0; c < cols.Count; c++)
            {
                var celda = ws.Cell(i + 2, c + 1);
                switch (cols[c].Valor(filas[i]))
                {
                    case null: break;
                    case DateTime f: celda.Value = f; celda.Style.DateFormat.Format = f.TimeOfDay == TimeSpan.Zero ? "dd/MM/yyyy" : "dd/MM/yyyy HH:mm"; break;
                    case decimal m: celda.Value = m; celda.Style.NumberFormat.Format = "#,##0.00"; break;
                    case var v: celda.Value = v.ToString(); break;
                }
            }
        ws.SheetView.FreezeRows(1);
        if (filas.Count > 0) ws.Range(1, 1, filas.Count + 1, cols.Count).SetAutoFilter();
        ws.Columns().AdjustToContents(1, Math.Min(filas.Count + 1, 300), 8, 50);
    }
}
