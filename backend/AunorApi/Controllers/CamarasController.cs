using AunorApi.Data;
using AunorApi.DTOs;
using AunorApi.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AunorApi.Controllers;

// Marca manual de una caída (cámaras y postes SOS): Tipo = Real | FallaLectura | Mantenimiento (null = no cambiarlo)
public record CaidaMarcaRequest(string? Tipo, string? Motivo);

[ApiController]
[Route("api/camaras")]
[Authorize]
public class CamarasController(AppDbContext db, IConfiguration config) : ControllerBase
{
    // Admin → Configuración → Cámaras (Gmail): prueba la conexión con lo que está guardado.
    // grupo = monitoreo (por defecto) o puentes: prueba solo las cuentas de ese grupo.
    [HttpPost("probar")]
    [Authorize(Roles = "admin")]
    public async Task<IActionResult> Probar([FromQuery] string? grupo, CancellationToken ct)
    {
        var g = grupo == "puentes" ? "puentes" : "monitoreo";
        var a = await CamaraWorkerService.LeerAjustesAsync(db, config);
        var cuentas = a.Cuentas.Where(c => c.Grupo == g).ToList();
        if (cuentas.Count == 0)
            return BadRequest(new { ok = false, message = g == "puentes"
                ? "Guarda primero los correos de puentes y sus contraseñas de aplicación."
                : "Guarda primero la cuenta de Gmail y su contraseña de aplicación." });
        var resultados = new List<(bool Ok, string Mensaje)>();
        foreach (var c in cuentas) resultados.Add(await CamaraWorkerService.ProbarAsync(c, a, ct));
        var ok = resultados.All(r => r.Ok);
        var body = new { ok, message = string.Join(" ", resultados.Select(r => r.Mensaje)) };
        return ok ? Ok(body) : BadRequest(body);
    }

    // Historial de caídas de cámaras por correo (más de 90 min sin correo). grupo = monitoreo | puentes (vacío = ambos).
    // Horas en UTC (con Z); la caída abierta (fin null) es la que sigue en curso.
    [HttpGet("caidas")]
    public async Task<IActionResult> Caidas([FromQuery] int dias = 30, [FromQuery] string? grupo = null, [FromQuery] string? camara = null)
    {
        var desde = DateTime.UtcNow.AddDays(-Math.Clamp(dias, 1, 366));
        var q = db.CamarasCaidas.AsNoTracking().Where(c => c.Fin == null || c.Fin >= desde);
        if (!string.IsNullOrWhiteSpace(grupo)) q = q.Where(c => c.Grupo == grupo);
        if (!string.IsNullOrWhiteSpace(camara)) q = q.Where(c => c.Camara == camara);
        var ahora = DateTime.UtcNow;
        var filas = await q.OrderByDescending(c => c.Inicio).Take(2000).ToListAsync();
        return Ok(filas.Select(c => new
        {
            c.Id, c.Grupo, c.Camara,
            etiqueta = c.Grupo == "puentes" ? "PTE_" + c.Camara : "CAM_MON_" + c.Camara,
            inicio = DateTime.SpecifyKind(c.Inicio, DateTimeKind.Utc),
            fin = c.Fin is { } f ? DateTime.SpecifyKind(f, DateTimeKind.Utc) : (DateTime?)null,
            enCurso = c.Fin is null,
            duracionMin = (int)((c.Fin ?? ahora) - c.Inicio).TotalMinutes,
            c.Tipo, c.Motivo,
        }));
    }

    // Corrige a mano el tipo de una caída (Real | FallaLectura | Mantenimiento) y anota la causa encontrada.
    // Mantenimiento ya no lo cambia el cálculo automático.
    [HttpPut("caidas/{id:int}")]
    [Authorize(Roles = "admin,ti")]
    public async Task<IActionResult> MarcarCaida(int id, [FromBody] CaidaMarcaRequest r, [FromServices] AuditService audit)
    {
        if (r.Tipo is not null && !CaidasReglas.Tipos.Contains(r.Tipo)) return BadRequest(new { error = "Tipo: Real, FallaLectura o Mantenimiento" });
        var c = await db.CamarasCaidas.FindAsync(id);
        if (c is null) return NotFound();
        c.Tipo = r.Tipo ?? c.Tipo;
        c.Motivo = CaidasReglas.Motivo(r.Motivo);
        await db.SaveChangesAsync();
        await audit.RegistrarAsync("CAMARA_CAIDA_MARCADA", $"camara_caida:{id}", $"{c.Grupo} {c.Camara}: {c.Tipo}");
        return Ok(new { c.Id, c.Tipo, c.Motivo });
    }

    [HttpGet]
    public async Task<IActionResult> List()
    {
        var rows = await db.CamarasHeartbeat
            .OrderBy(c => c.Camara)
            .ToListAsync();

        var now = DateTime.UtcNow;
        var result = rows.Select(c =>
        {
            int? min = c.UltimoEmail.HasValue
                ? (int)(now - c.UltimoEmail.Value).TotalMinutes
                : null;
            bool online = c.UltimoEmail.HasValue && min <= CamaraWorkerService.OnlineMin;
            return new CamaraStatusDto(c.Id, c.Camara, c.UltimoEmail, min, online);
        });

        return Ok(result);
    }
}
