using System.Globalization;
using AunorApi.Data;
using AunorApi.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using A = AunorApi.Services.AnalisisCaidas;

namespace AunorApi.Controllers;

// Pantalla "Análisis de caídas". desde/hasta = días (yyyy-MM-dd, hora de Lima; hasta incluido; por defecto los últimos
// 30 días). sistemas y tipos = listas separadas por coma (vacío = todos los sistemas; tipos por defecto: Real).
[ApiController]
[Route("api/analisis-caidas")]
[Authorize]
public class AnalisisCaidasController(AppDbContext db) : ControllerBase
{
    record Filtro(DateTime Desde, DateTime Hasta, HashSet<string> Sistemas, HashSet<string> Tipos);

    static Filtro Leer(string? desde, string? hasta, string? sistemas, string? tipos)
    {
        static DateTime? Dia(string? s) =>
            DateTime.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
        static HashSet<string> Lista(string? s) => (s ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet();
        var h = (Dia(hasta) ?? DateTime.Today).AddDays(1);
        var d = Dia(desde) ?? h.AddDays(-30);
        if (d >= h) d = h.AddDays(-1);
        if ((h - d).TotalDays > 366) d = h.AddDays(-366);
        var t = Lista(tipos);
        return new Filtro(d, h, Lista(sistemas), t.Count > 0 ? t : [CaidasReglas.Real]);
    }

    async Task<(List<A.Caida> Caidas, List<A.Sistema> Sistemas)> Cargar(Filtro f)
    {
        var (caidas, sistemas) = await A.CargarAsync(db, f.Desde, f.Hasta, HttpContext.RequestAborted);
        if (f.Sistemas.Count == 0) return (caidas, sistemas);
        return (caidas.Where(c => f.Sistemas.Contains(c.Sistema)).ToList(), sistemas.Where(s => f.Sistemas.Contains(s.Nombre)).ToList());
    }

    [HttpGet]
    public async Task<IActionResult> Get([FromQuery] string? desde, [FromQuery] string? hasta, [FromQuery] string? sistemas, [FromQuery] string? tipos)
    {
        var f = Leer(desde, hasta, sistemas, tipos);
        var (caidas, sis) = await Cargar(f);
        var r = A.Analizar(caidas, sis, f.Desde, f.Hasta, DateTime.Now, f.Tipos);
        var ahora = DateTime.Now;
        return Ok(new
        {
            r.Desde, r.Hasta, sistemas = A.Sistemas, tiposElegidos = f.Tipos, tipos = r.Tipos,
            r.Resumen, r.PorHoraDia, r.PorDia, r.Reincidentes, r.Simultaneas,
            detalle = caidas.Where(c => f.Tipos.Contains(c.Tipo)).OrderByDescending(c => c.Inicio).Take(1000).Select(c => new
            {
                c.Sistema, c.Equipo, c.Ubicacion, c.Inicio, c.Fin, c.Tipo, c.Motivo, c.Fuente, c.Id,
                duracionMin = (int)((c.Fin ?? ahora) - c.Inicio).TotalMinutes,
            }),
        });
    }

    [HttpGet("csv")]
    public async Task<IActionResult> Csv([FromQuery] string? desde, [FromQuery] string? hasta, [FromQuery] string? sistemas, [FromQuery] string? tipos)
    {
        var f = Leer(desde, hasta, sistemas, tipos);
        var (caidas, _) = await Cargar(f);
        var ahora = DateTime.Now;
        var csv = CsvExport.Build(
            ["Sistema", "Equipo", "Ubicación", "Inicio", "Fin", "Duración (min)", "Tipo", "Motivo", "Día de la semana", "Hora de inicio"],
            caidas.Where(c => f.Tipos.Contains(c.Tipo)).OrderBy(c => c.Inicio).Select(c => new object?[]
            {
                c.Sistema, c.Equipo, c.Ubicacion, c.Inicio, c.Fin, (int)((c.Fin ?? ahora) - c.Inicio).TotalMinutes, c.Tipo, c.Motivo,
                c.Inicio.ToString("dddd", new CultureInfo("es-PE")), c.Inicio.Hour,
            }));
        return File(csv, "text/csv", $"caidas_{f.Desde:yyyyMMdd}_{f.Hasta.AddDays(-1):yyyyMMdd}.csv");
    }
}
