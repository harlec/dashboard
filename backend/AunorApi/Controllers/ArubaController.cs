using AunorApi.Data;
using AunorApi.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AunorApi.Controllers;

// Estado de los switches según Aruba Central (ArubaCentralService), cruzado con los Equipos de tipo Switch:
// coinciden por IP o porque la descripción del equipo lleva la serie del switch.
[ApiController]
[Route("api/aruba")]
[Authorize]
public class ArubaController(AppDbContext db, ArubaCentralService aruba, GreenLakeService greenlake, MerakiService meraki) : ControllerBase
{
    [HttpGet("switches")]
    public async Task<IActionResult> Switches()
    {
        var equipos = await db.Equipos.AsNoTracking().Where(e => e.Activo && e.TipoEquipo.Nombre == "Switch")
            .Select(e => new { e.Id, e.Nombre, e.Ip, e.Descripcion }).ToListAsync();
        var switches = aruba.Switches;
        var usados = new HashSet<string>();
        var porEquipo = equipos.Select(e =>
        {
            var s = switches.FirstOrDefault(x => !string.IsNullOrEmpty(x.Ip) && x.Ip == e.Ip)
                 ?? switches.FirstOrDefault(x => e.Descripcion != null && e.Descripcion.Contains(x.Serial, StringComparison.OrdinalIgnoreCase));
            if (s is null) return null;
            usados.Add(s.Serial);
            return new { equipoId = e.Id, equipo = e.Nombre, aruba = Proyectar(s) };
        }).Where(x => x != null).ToList();

        return Ok(new
        {
            configurado = aruba.Configurado,
            sincronizadoEn = aruba.SincronizadoEn,
            error = aruba.Error,
            total = switches.Count,
            porEquipo,
            // En Aruba pero sin equipo en Admin: para darlos de alta o corregir su IP
            sinEquipo = switches.Where(s => !usados.Contains(s.Serial)).OrderBy(s => s.Nombre).Select(Proyectar),
        });
    }

    [HttpPost("probar")]
    [Authorize(Roles = "admin")]
    public async Task<IActionResult> Probar(CancellationToken ct)
    {
        var (ok, mensaje) = await aruba.ProbarAsync(ct);
        if (!ok) return BadRequest(new { ok, message = mensaje });
        var ips = await db.Equipos.AsNoTracking().Where(e => e.Activo && e.TipoEquipo.Nombre == "Switch").Select(e => e.Ip).ToListAsync();
        var coinciden = aruba.Switches.Count(s => s.Ip != null && ips.Contains(s.Ip));
        return Ok(new { ok, message = $"{mensaje}. {coinciden} coinciden por IP con los switches de Equipos." });
    }

    // Prueba la credencial de la plataforma GreenLake (distinta de la de Central)
    [HttpPost("probar-greenlake")]
    [Authorize(Roles = "admin")]
    public async Task<IActionResult> ProbarGreenLake(CancellationToken ct)
    {
        try
        {
            var d = await greenlake.DispositivosAsync(ct, forzar: true);
            if (d is null) return BadRequest(new { ok = false, message = "Faltan datos: guarda la URL del emisor, el Client ID y el Client Secret de GreenLake" });
            var conGarantia = d.Values.Count(x => x.GarantiaFin != null);
            var deAruba = aruba.Switches.Count(s => d.ContainsKey(s.Serial));
            return Ok(new { ok = true, message = $"Conectado a HPE GreenLake: {d.Count} dispositivos ({conGarantia} con garantía informada); {deAruba} de los {aruba.Switches.Count} switches de Aruba Central están ahí." });
        }
        catch (Exception ex) when (ex is InvalidOperationException or HttpRequestException)
        {
            return BadRequest(new { ok = false, message = ex.Message });
        }
    }

    // Prueba la API key de Meraki (Admin → Configuración → Meraki)
    [HttpPost("probar-meraki")]
    [Authorize(Roles = "admin")]
    public async Task<IActionResult> ProbarMeraki(CancellationToken ct)
    {
        var (ok, mensaje) = await meraki.ProbarAsync(ct);
        return ok ? Ok(new { ok, message = mensaje }) : BadRequest(new { ok, message = mensaje });
    }

    static object Proyectar(ArubaSwitch s) => new
    {
        s.Serial, s.Nombre, s.Ip, s.Estado, enLinea = s.EnLinea, s.Modelo, s.Firmware, s.UptimeMs, s.Sitio, s.Salud, s.VistoEn,
    };
}
