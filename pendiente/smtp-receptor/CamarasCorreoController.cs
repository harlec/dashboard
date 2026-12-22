using System.Security.Cryptography;
using System.Text;
using AunorApi.Data;
using AunorApi.Hubs;
using AunorApi.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;

namespace AunorApi.Controllers;

// Lo que el receptor SMTP propio (contenedor smtp-receptor) sacó de un correo de cámara
public record CorreoCamaraRequest(string? Texto, string? Asunto, string? Remitente, DateTime? FechaCorreoUtc);

// Entrada del receptor SMTP propio: las cámaras mandan su correo a nuestro servidor (en vez de a Gmail), el receptor lo
// valida y extrae el texto, y lo entrega aquí. Se procesa igual que un correo leído de Gmail (CamaraWorkerService).
// Sin sesión: se exige la clave compartida SMTP_RECEPTOR_KEY en el header X-Api-Key; sin clave configurada todo se rechaza.
[ApiController]
[Route("api/interno/camaras")]
[AllowAnonymous]
public class CamarasCorreoController(AppDbContext db, IHubContext<MonitorHub> hub, IConfiguration config,
    ILogger<CamarasCorreoController> log) : ControllerBase
{
    const int MaxTexto = 64_000;

    bool ClaveValida()
    {
        var esperada = config["SMTP_RECEPTOR_KEY"];
        if (string.IsNullOrEmpty(esperada)) return false;
        var dada = Request.Headers["X-Api-Key"].FirstOrDefault() ?? "";
        return CryptographicOperations.FixedTimeEquals(
            SHA256.HashData(Encoding.UTF8.GetBytes(dada)), SHA256.HashData(Encoding.UTF8.GetBytes(esperada)));
    }

    // POST /api/interno/camaras/correo  (header X-Api-Key)
    [HttpPost("correo")]
    [RequestSizeLimit(256_000)]
    public async Task<IActionResult> Correo([FromBody] CorreoCamaraRequest req, CancellationToken ct)
    {
        if (!ClaveValida()) return StatusCode(StatusCodes.Status403Forbidden, new { error = "Clave inválida" });
        if (string.IsNullOrWhiteSpace(req.Texto)) return BadRequest(new { error = "Falta el texto del correo" });

        var texto = req.Texto.Length > MaxTexto ? req.Texto[..MaxTexto] : req.Texto;
        var ahora = DateTime.UtcNow;
        // Hora del correo: la que dio el receptor si es creíble (no más de 1 día de diferencia), si no la de llegada
        var fecha = req.FechaCorreoUtc is { } f && Math.Abs((f.ToUniversalTime() - ahora).TotalHours) <= 24 ? f.ToUniversalTime() : ahora;

        var r = await CamaraWorkerService.RegistrarCorreoAsync(db, texto, req.Asunto, req.Remitente, fecha, null, ct);
        if (r is not { } rep) return Ok(new { registrado = false });

        await CamaraWorkerService.GuardarCorreosAsync(db, [rep], ct);
        await CamaraWorkerService.AvisarAsync(hub, rep, ct);
        log.LogInformation("Correo de cámara por SMTP propio: {Grupo} {Camara} {Fecha:u}", rep.Grupo, rep.Equipo, rep.Fecha);
        return Ok(new { registrado = true, grupo = rep.Grupo, camara = rep.Equipo, fecha = rep.Fecha });
    }
}
