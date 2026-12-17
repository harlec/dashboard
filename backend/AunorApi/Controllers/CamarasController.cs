using AunorApi.Data;
using AunorApi.DTOs;
using AunorApi.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AunorApi.Controllers;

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
