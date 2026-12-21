using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using AunorApi.Data;
using AunorApi.Models;
using AunorApi.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using R = AunorApi.Services.PostesSosReglas;

namespace AunorApi.Controllers;

public record PosteSosRequest(int? Numero, string? TelefonoSms, string? NumeroLlamada, bool? Activo);

// Postes SOS. Tres endpoints GET los consume la APK del celular dedicado (token en PostesSos:ApiToken, sin sesión);
// el resto sirve a la pantalla "Postes SOS" y exige la sesión normal de Sigma.
[ApiController]
[Route("api/postes-sos")]
[Authorize]
public partial class PostesSosController(
    AppDbContext db, IConfiguration config, AuditService audit, ILogger<PostesSosController> log) : ControllerBase
{
    const int MaxMensaje = 2000;

    [GeneratedRegex(@"^[+\d\s-]{0,20}$")] private static partial Regex RxTelefono();

    PostesSosOpciones Opciones => config.GetSection("PostesSos").Get<PostesSosOpciones>() ?? new();
    IActionResult Mal(string m) => BadRequest(new { error = m });
    static string? Limpio(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    static string Fecha(DateTime d) => d.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
    bool VeContactos => User.IsInRole("admin") || User.IsInRole("ti");

    // ─────────────────────────── Token (solo los 3 endpoints de la APK) ───────────────────────────
    // Se acepta en el header X-Api-Key o en ?k=. Comparación en tiempo constante; sin token configurado todo se rechaza.
    bool TokenValido()
    {
        var esperado = config["PostesSos:ApiToken"];
        if (string.IsNullOrEmpty(esperado)) return false;
        var dado = Request.Headers["X-Api-Key"].FirstOrDefault() ?? Request.Query["k"].FirstOrDefault() ?? "";
        return CryptographicOperations.FixedTimeEquals(
            SHA256.HashData(Encoding.UTF8.GetBytes(dado)), SHA256.HashData(Encoding.UTF8.GetBytes(esperado)));
    }
    IActionResult Prohibido() => StatusCode(StatusCodes.Status403Forbidden, new { error = "Token inválido" });

    // GET /api/postes-sos/heartbeat?mensaje=...&sender=...&k=TOKEN
    [HttpGet("heartbeat")]
    [AllowAnonymous]
    public async Task<IActionResult> Heartbeat([FromQuery] string? mensaje, [FromQuery] string? sender)
    {
        if (!TokenValido()) return Prohibido();
        if (string.IsNullOrWhiteSpace(mensaje) || string.IsNullOrWhiteSpace(sender)) return Mal("Faltan parámetros: mensaje y sender");
        if (mensaje.Length > MaxMensaje || sender.Trim().Length > 20) return Mal("mensaje o sender demasiado largos");

        var lectura = R.Parsear(mensaje);
        if (lectura.Poste is not { } numero)
            return UnprocessableEntity(new { error = "No se pudo extraer el número de poste" });
        var p = await db.PostesSos.FindAsync(numero);
        if (p is null) return NotFound(new { error = $"Poste {numero} no encontrado" });

        // El latido más reciente manda (otro origen, como un lector de correo, puede escribir el mismo campo)
        var ahora = DateTime.Now;
        if (p.UltimoSms is null || ahora >= p.UltimoSms) p.UltimoSms = ahora;
        p.TelefonoSms = sender.Trim();
        p.UltimoSmsTexto = R.NormalizarSaltos(mensaje).Trim();
        p.Senal = lectura.Senal; p.Bateria = lectura.Bateria;
        p.BatMax = lectura.BatMax; p.BatMin = lectura.BatMin;
        p.LlamadaIntentos = 0; p.NoConfirmadoDesde = null;
        db.PostesSosSms.Add(new PosteSosSms
        {
            PosteNumero = numero, Fecha = ahora, Telefono = sender.Trim(), Senal = lectura.Senal,
            Bateria = lectura.Bateria, BatMin = lectura.BatMin, BatMax = lectura.BatMax,
        });
        await db.SaveChangesAsync();
        log.LogInformation("Poste SOS {Poste}: heartbeat (señal {Senal}, batería {Bateria})", numero, lectura.Senal, lectura.Bateria);

        return Ok(new
        {
            success = true, poste = numero.ToString(CultureInfo.InvariantCulture),
            senal = lectura.Senal?.ToString(CultureInfo.InvariantCulture) ?? "",
            bateria = lectura.Bateria?.ToString("0.0", CultureInfo.InvariantCulture) ?? "",
            fecha = Fecha(ahora),
        });
    }

    // GET /api/postes-sos/llamadas-pendientes?k=TOKEN
    [HttpGet("llamadas-pendientes")]
    [AllowAnonymous]
    public async Task<IActionResult> LlamadasPendientes()
    {
        if (!TokenValido()) return Prohibido();
        var o = Opciones; var ahora = DateTime.Now;
        var activos = await db.PostesSos.AsNoTracking().Where(x => x.Activo).ToListAsync();
        await CargarPerfiles(db, activos, o);
        var postes = activos
            .Where(p => R.RequiereLlamada(p, ahora, o))
            .OrderBy(p => p.LlamadaFecha ?? DateTime.MinValue).ThenBy(p => p.Numero)    // primero a los que llevan más sin verificarse
            .Take(Math.Max(1, o.MaxPorCiclo))
            .Select(p => new { poste = p.Numero.ToString(CultureInfo.InvariantCulture), numero = R.NumeroParaLlamar(p)! })
            .ToList();
        return Ok(new { postes });
    }

    // GET /api/postes-sos/llamadas-resultado?poste=22&dur=12&k=TOKEN   (dur = segundos conectado; 0 = no contestó)
    [HttpGet("llamadas-resultado")]
    [AllowAnonymous]
    public async Task<IActionResult> LlamadaResultado([FromQuery] string? poste, [FromQuery] string? dur)
    {
        if (!TokenValido()) return Prohibido();
        if (!int.TryParse(poste, NumberStyles.None, CultureInfo.InvariantCulture, out var numero)
            || !int.TryParse(dur, NumberStyles.None, CultureInfo.InvariantCulture, out var segundos))
            return Mal("Faltan parámetros: poste y dur (números enteros)");
        var p = await db.PostesSos.FindAsync(numero);
        if (p is null) return NotFound(new { error = $"Poste {numero} no encontrado" });

        segundos = Math.Min(segundos, 3600);
        var ahora = DateTime.Now;
        R.RegistrarLlamada(p, segundos, ahora, Opciones);
        var ok = p.LlamadaOk == true;
        db.PostesSosLlamadas.Add(new PosteSosLlamada { PosteNumero = numero, Fecha = ahora, DuracionSeg = segundos, Ok = ok });
        await db.SaveChangesAsync();
        log.LogInformation("Poste SOS {Poste}: llamada de {Seg}s ({Resultado})", numero, segundos, ok ? "contestó" : "sin respuesta");
        return Ok(new { success = true, poste = numero.ToString(CultureInfo.InvariantCulture), ok = ok ? 1 : 0 });
    }

    // Perfil de respuesta de cada poste con sus últimas llamadas contestadas (30 días): ver PostesSosReglas.Perfil
    internal static async Task CargarPerfiles(AppDbContext db, IReadOnlyCollection<PosteSos> postes, PostesSosOpciones o)
    {
        var numeros = postes.Select(p => p.Numero).ToList();
        var desde = DateTime.Now.AddDays(-30);
        var llamadas = await db.PostesSosLlamadas.AsNoTracking().Where(x => x.Ok && x.Fecha >= desde && numeros.Contains(x.PosteNumero))
            .Select(x => new { x.PosteNumero, x.Fecha, x.DuracionSeg }).ToListAsync();
        var porPoste = llamadas.GroupBy(x => x.PosteNumero).ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.Fecha).Select(x => x.DuracionSeg));
        foreach (var p in postes) p.FraccionCortas = porPoste.TryGetValue(p.Numero, out var d) ? R.Perfil(d, o) : null;
    }

    // ─────────────────────────── Pantalla (sesión normal) ───────────────────────────
    object Proyectar(PosteSos p, DateTime ahora, PostesSosOpciones o, bool contactos) => new
    {
        p.Numero, p.Activo,
        estado = R.Codigo(R.Estado(p, ahora, o)),
        probable = R.SinComunicacionProbable(p, ahora, o),
        p.UltimoSms, minSinSms = p.UltimoSms is { } u ? (int)(ahora - u).TotalMinutes : (int?)null,
        p.Senal, p.Bateria,
        p.LlamadaFecha, p.LlamadaOk, p.LlamadaDuracionSeg, p.LlamadaIntentos,
        minDesdeLlamada = p.LlamadaFecha is { } l ? (int)(ahora - l).TotalMinutes : (int?)null,
        sinTelefono = R.NumeroParaLlamar(p) is null,
        perfil = p.FraccionCortas is not { } f ? null : f < 0.5 ? "lento" : "rapido",
        telefonoSms = contactos ? p.TelefonoSms : null,
        numeroLlamada = contactos ? p.NumeroLlamada : null,
    };

    [HttpGet]
    public async Task<IActionResult> Listar()
    {
        var o = Opciones; var ahora = DateTime.Now;
        var postes = await db.PostesSos.AsNoTracking().OrderBy(x => x.Numero).ToListAsync();
        await CargarPerfiles(db, postes, o);
        var vigentes = postes.Where(p => p.Activo).Select(p => R.Estado(p, ahora, o)).ToList();
        return Ok(new
        {
            ahora = Fecha(ahora),
            umbralSinSmsMin = o.UmbralSinSmsMin,
            resumen = new
            {
                activo = vigentes.Count(e => e == PosteEstado.Activo),
                activoSinSms = vigentes.Count(e => e == PosteEstado.ActivoSinSms),
                sinComunicacion = vigentes.Count(e => e == PosteEstado.SinComunicacion),
                noConfirmado = vigentes.Count(e => e == PosteEstado.NoConfirmado),
                verificando = vigentes.Count(e => e == PosteEstado.Verificando),
                vivoSinSms = vigentes.Count(e => e == PosteEstado.VivoSinSms),
                inactivos = postes.Count(p => !p.Activo),
            },
            postes = postes.Select(p => Proyectar(p, ahora, o, VeContactos)),
        });
    }

    // Detalle: texto del último SMS y últimas llamadas (para ver cuántos SMS se pierden)
    [HttpGet("{numero:int}")]
    public async Task<IActionResult> Detalle(int numero)
    {
        var p = await db.PostesSos.AsNoTracking().FirstOrDefaultAsync(x => x.Numero == numero);
        if (p is null) return NotFound();
        var o = Opciones;
        await CargarPerfiles(db, [p], o);
        var llamadas = (await db.PostesSosLlamadas.AsNoTracking().Where(x => x.PosteNumero == numero)
            .OrderByDescending(x => x.Fecha).Take(20).ToListAsync())
            .Select(x => new { x.Fecha, x.DuracionSeg, x.Ok, posibleBuzon = x.Ok && R.EsPosibleBuzon(x.DuracionSeg, o) });
        return Ok(new { poste = Proyectar(p, DateTime.Now, o, VeContactos), ultimoSmsTexto = VeContactos ? p.UltimoSmsTexto : null, llamadas });
    }

    // Historial de caídas (más de UmbralCaidaMin sin SMS). Hora de Lima; la caída abierta (fin null) sigue en curso.
    [HttpGet("caidas")]
    public async Task<IActionResult> Caidas([FromQuery] int dias = 30, [FromQuery] int? poste = null, [FromQuery] string? tipo = null)
    {
        var ahora = DateTime.Now;
        var desde = ahora.AddDays(-Math.Clamp(dias, 1, 366));
        var q = db.PostesSosCaidas.AsNoTracking().Where(c => c.Fin == null || c.Fin >= desde);
        if (poste is { } n) q = q.Where(c => c.PosteNumero == n);
        if (!string.IsNullOrWhiteSpace(tipo)) q = q.Where(c => c.Tipo == tipo);
        var filas = await q.OrderByDescending(c => c.Inicio).Take(5000).ToListAsync();
        return Ok(filas.Select(c => new
        {
            c.Id, poste = c.PosteNumero, c.Inicio, c.Fin, enCurso = c.Fin is null,
            duracionMin = (int)((c.Fin ?? ahora) - c.Inicio).TotalMinutes,
            c.Tipo, c.Motivo,
            c.SenalInicio, c.BateriaInicio, c.SenalFin, c.BateriaFin, c.BatMinFin,
            c.LlamadasContestadas, c.LlamadasSinRespuesta,
        }));
    }

    // Corrige a mano el tipo de una caída y anota la causa (Mantenimiento ya no lo cambia el cálculo automático)
    [HttpPut("caidas/{id:int}")]
    [Authorize(Roles = "admin,ti")]
    public async Task<IActionResult> MarcarCaida(int id, [FromBody] CaidaMarcaRequest r)
    {
        if (r.Tipo is not null && !CaidasReglas.Tipos.Contains(r.Tipo)) return Mal("Tipo: Real, FallaLectura, SoloSms o Mantenimiento");
        var c = await db.PostesSosCaidas.FindAsync(id);
        if (c is null) return NotFound();
        c.Tipo = r.Tipo ?? c.Tipo;
        c.Motivo = CaidasReglas.Motivo(r.Motivo);
        await db.SaveChangesAsync();
        await audit.RegistrarAsync("POSTE_SOS_CAIDA_MARCADA", $"poste_sos_caida:{id}", $"poste {c.PosteNumero}: {c.Tipo}");
        return Ok(new { c.Id, c.Tipo, c.Motivo });
    }

    [HttpPost]
    [Authorize(Roles = "admin,ti")]
    public Task<IActionResult> Crear([FromBody] PosteSosRequest r) => Guardar(null, r);

    [HttpPut("{numero:int}")]
    [Authorize(Roles = "admin,ti")]
    public Task<IActionResult> Editar(int numero, [FromBody] PosteSosRequest r) => Guardar(numero, r);

    async Task<IActionResult> Guardar(int? numeroExistente, PosteSosRequest r)
    {
        var telefono = Limpio(r.TelefonoSms); var llamada = Limpio(r.NumeroLlamada);
        if ((telefono is not null && !RxTelefono().IsMatch(telefono)) || (llamada is not null && !RxTelefono().IsMatch(llamada)))
            return Mal("Los teléfonos admiten solo dígitos, +, espacios y guiones (máx. 20)");

        PosteSos? p;
        if (numeroExistente is null)
        {
            if (r.Numero is not (>= 1 and <= 9999)) return Mal("El número de poste debe estar entre 1 y 9999");
            if (await db.PostesSos.AnyAsync(x => x.Numero == r.Numero)) return Mal($"El poste {r.Numero} ya existe");
            p = new PosteSos { Numero = r.Numero.Value };
            db.PostesSos.Add(p);
        }
        else
        {
            p = await db.PostesSos.FindAsync(numeroExistente);
            if (p is null) return NotFound();
        }
        p.TelefonoSms = telefono ?? p.TelefonoSms;          // el SMS lo actualiza solo; aquí sirve para dar de alta o corregir
        p.NumeroLlamada = llamada; p.Activo = r.Activo ?? p.Activo;
        await db.SaveChangesAsync();
        await audit.RegistrarAsync(numeroExistente is null ? "POSTE_SOS_CREADO" : "POSTE_SOS_MODIFICADO", $"poste_sos:{p.Numero}", $"poste {p.Numero}");
        return Ok(new { p.Numero });
    }
}
