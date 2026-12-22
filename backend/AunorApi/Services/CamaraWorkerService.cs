using AunorApi.Data;
using AunorApi.Hubs;
using AunorApi.Models;
using MailKit;
using MailKit.Net.Imap;
using MailKit.Search;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using MimeKit;

namespace AunorApi.Services;

// Cámaras por correo: cada cámara manda un correo periódico (asunto "Prueba_de_mantenimiento", cuerpo con "CAM_MON_NN")
// a una cuenta de Gmail; este worker la lee por IMAP y guarda la hora del último correo de cada cámara (camaras_heartbeat).
// La cuenta se configura en Admin → Configuración → Cámaras (Gmail) (claves camaras_gmail_*). Si está vacía se usan las
// variables CAM_EMAIL/CAM_PASSWORD (y CAM_EMAIL2/CAM_PASSWORD2) del .env, como antes.
public class CamaraWorkerService(
    IConnectionStringProvider cs,
    IHubContext<MonitorHub> hub,
    IConfiguration config,
    ILogger<CamaraWorkerService> log) : BackgroundService
{
    // Grupo: "monitoreo" (correos con CAM_MON_NN) o "puentes" (correos con PTE_NOMBRE_NN, ej. PTE_CARRIZAL_01)
    public record Cuenta(string Email, string Password, HashSet<int> Ids, string Grupo, string Asunto);

    // Último correo ya procesado por cuenta: cada ciclo solo lee los nuevos (al reiniciar se relee el día completo)
    readonly Dictionary<string, uint> ultimoUid = new(StringComparer.OrdinalIgnoreCase);
    public record Ajustes(List<Cuenta> Cuentas, int IntervaloMin, string Host, int Puerto);

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        log.LogInformation("CamaraWorker iniciado");
        var completo = true;    // al arrancar se recalculan las caídas de toda la historia
        while (!ct.IsCancellationRequested)
        {
            var intervalo = 15;
            try
            {
                using var db = NuevaDb();
                var a = await LeerAjustesAsync(db, config);
                intervalo = a.IntervaloMin;
                // Si una cuenta no se pudo leer, sus cámaras parecen calladas sin estarlo: ese grupo no abre caídas
                var gruposConError = new HashSet<string>();
                foreach (var c in a.Cuentas)
                    if (!await ProcessAccount(c, a, ct)) gruposConError.Add(c.Grupo);
                try
                {
                    using var dbc = NuevaDb();
                    var r = await SincronizarCaidasAsync(dbc, DateTime.UtcNow, completo, gruposConError, ct);
                    if (r.Nuevas + r.Cerradas > 0) log.LogInformation("Cámaras: {Nuevas} caída(s) nueva(s), {Cerradas} cerrada(s)", r.Nuevas, r.Cerradas);
                    completo = false;
                }
                catch (Exception ex) when (ex is not OperationCanceledException) { log.LogError(ex, "Error calculando caídas de cámaras"); }
            }
            catch (Exception ex) when (ex is not OperationCanceledException) { log.LogError(ex, "Error en CamaraWorker"); }
            await Task.Delay(TimeSpan.FromMinutes(Math.Clamp(intervalo, 1, 240)), ct);
        }
    }

    AppDbContext NuevaDb() => new(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(cs.ConnectionString).Options);

    // Configuración desde Admin (tabla de configuración), con el .env y appsettings como respaldo
    public static async Task<Ajustes> LeerAjustesAsync(AppDbContext db, IConfiguration config)
    {
        var cfg = await db.Configuraciones.AsNoTracking().Where(c => c.Clave.StartsWith("camaras_gmail_") || c.Clave.StartsWith("camaras_puentes_"))
            .ToDictionaryAsync(c => c.Clave, c => c.Valor);
        string Val(string clave, string? respaldo) => cfg.TryGetValue(clave, out var v) && !string.IsNullOrWhiteSpace(v) ? v.Trim() : (respaldo ?? "").Trim();

        var asunto = Val("camaras_gmail_asunto", config["Camera:Subject"] ?? "Prueba_de_mantenimiento");
        // Puentes: sin asunto configurado vale cualquier correo que traiga el código PTE_… (alarma, correo de
        // mantenimiento o prueba: cualquier correo de la cámara es señal de que está viva)
        var asuntoPuentes = Val("camaras_puentes_asunto", "");
        var cuentas = new List<Cuenta>();
        void Agregar(string email, string pass, string ids, string grupo, string asu)
        {
            // La misma cuenta no se lee dos veces (cada correo ya se revisa para monitoreo y para puentes)
            if (email != "" && pass != "" && !cuentas.Any(c => c.Email.Equals(email, StringComparison.OrdinalIgnoreCase)))
                cuentas.Add(new Cuenta(email, pass, ParseIds(ids), grupo, asu));
        }
        Agregar(Val("camaras_gmail_cuenta", Environment.GetEnvironmentVariable("CAM_EMAIL")),
                Val("camaras_gmail_password", Environment.GetEnvironmentVariable("CAM_PASSWORD")),
                Val("camaras_gmail_ids", cfg.ContainsKey("camaras_gmail_cuenta") ? "" : config["Camera:Account1Ids"]), "monitoreo", asunto);
        Agregar(Val("camaras_gmail_cuenta2", Environment.GetEnvironmentVariable("CAM_EMAIL2")),
                Val("camaras_gmail_password2", Environment.GetEnvironmentVariable("CAM_PASSWORD2")),
                Val("camaras_gmail_ids2", cfg.ContainsKey("camaras_gmail_cuenta2") ? "" : config["Camera:Account2Ids"]), "monitoreo", asunto);
        Agregar(Val("camaras_puentes_cuenta", null), Val("camaras_puentes_password", null), "", "puentes", asuntoPuentes);
        Agregar(Val("camaras_puentes_cuenta2", null), Val("camaras_puentes_password2", null), "", "puentes", asuntoPuentes);
        return new Ajustes(cuentas,
            int.TryParse(Val("camaras_gmail_intervalo_min", null), out var m) ? m : config.GetValue("Camera:IntervalMinutes", 15),
            config["Camera:ImapHost"] ?? "imap.gmail.com", config.GetValue("Camera:ImapPort", 993));
    }

    // Prueba de conexión para Admin: entra a la cuenta y cuenta los correos de las últimas 25 h y sus cámaras
    public static async Task<(bool Ok, string Mensaje)> ProbarAsync(Cuenta c, Ajustes a, CancellationToken ct)
    {
        try
        {
            using var client = new ImapClient { Timeout = 20_000 };
            await client.ConnectAsync(a.Host, a.Puerto, MailKit.Security.SecureSocketOptions.SslOnConnect, ct);
            await client.AuthenticateAsync(c.Email, c.Password, ct);
            await client.Inbox.OpenAsync(FolderAccess.ReadOnly, ct);
            var uids = await client.Inbox.SearchAsync(Busqueda(c, DateTime.UtcNow.AddHours(-25)), ct);
            var camaras = new SortedSet<string>();
            var muestra = 0;
            foreach (var uid in uids.TakeLast(60))   // los últimos 60 bastan para ver qué cámaras reportan, y responde rápido
            {
                var msg = await client.Inbox.GetMessageAsync(uid, ct);
                var texto = TextoCompleto(msg);
                muestra++;
                if (c.Grupo == "puentes") { if (ParsePuente(texto) is { } p) camaras.Add($"PTE_{p}"); }
                else if (ParseCameraId(texto) is > 0 and var id) camaras.Add(id.ToString("00"));
            }
            await client.DisconnectAsync(true, ct);
            var formato = c.Grupo == "puentes" ? "PTE_NOMBRE_NN (ej. PTE_CARRIZAL_01)" : "CAM_MON_NN";
            return (true, uids.Count == 0
                ? $"{c.Email}: conexión correcta, pero no hay correos{(c.Asunto == "" ? "" : $" con asunto “{c.Asunto}”")} en las últimas 25 h."
                : camaras.Count == 0
                ? $"{c.Email}: conexión correcta. {uids.Count} correo(s) desde ayer, pero ninguno trae el código {formato}."
                : $"{c.Email}: conexión correcta. {uids.Count} correo(s) desde ayer; en los últimos {muestra} reportan {camaras.Count} cámara(s): {string.Join(", ", camaras)}.");
        }
        catch (MailKit.Security.AuthenticationException)
        {
            return (false, $"{c.Email}: usuario o contraseña rechazados. Gmail exige una contraseña de aplicación (con verificación en dos pasos) y el acceso IMAP activado.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return (false, $"{c.Email}: no se pudo conectar ({ex.Message}).");
        }
    }

    // Devuelve false si no se pudo leer la cuenta
    private async Task<bool> ProcessAccount(Cuenta c, Ajustes a, CancellationToken ct)
    {
        try
        {
            using var client = new ImapClient();
            await client.ConnectAsync(a.Host, a.Puerto, MailKit.Security.SecureSocketOptions.SslOnConnect, ct);
            await client.AuthenticateAsync(c.Email, c.Password, ct);

            var inbox = client.Inbox;
            await inbox.OpenAsync(FolderAccess.ReadOnly, ct);
            var since = DateTime.UtcNow.AddHours(-25);
            var results = await inbox.SearchAsync(Busqueda(c, since), ct);
            var desde = ultimoUid.GetValueOrDefault(c.Email);
            var nuevos = results.Where(u => u.Id > desde).ToList();
            if (nuevos.Count > 0) ultimoUid[c.Email] = nuevos.Max(u => u.Id);

            using var db = NuevaDb();
            // Cada correo va también a camaras_correos, que se guarda aparte al final (GuardarCorreosAsync)
            var correos = new List<CaidasReglas.Reporte>();

            foreach (var uid in nuevos)
            {
                if (ct.IsCancellationRequested) break;
                var msg = await inbox.GetMessageAsync(uid, ct);
                if (await RegistrarCorreoAsync(db, TextoCompleto(msg), msg.Subject, msg.From.ToString(), msg.Date.UtcDateTime, c.Ids, ct) is { } r)
                {
                    correos.Add(r);
                    await AvisarAsync(hub, r, ct);
                }
            }
            await client.DisconnectAsync(true, ct);
            await GuardarCorreosAsync(correos, ct);
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogError(ex, "Error en CamaraWorker cuenta {email}", c.Email);
            return false;
        }
    }

    // Un correo de cámara, venga de Gmail (este worker) o del receptor SMTP propio (CamarasCorreoController): si trae
    // PTE_NOMBRE_NN o CAM_MON_NN actualiza el último correo de esa cámara y devuelve el reporte para camaras_correos;
    // si no trae código (o la cámara no está en la lista de la cuenta) devuelve null. ids vacío = se aceptan todas.
    public static async Task<CaidasReglas.Reporte?> RegistrarCorreoAsync(AppDbContext db, string texto, string? asunto,
        string? remitente, DateTime fechaCorreoUtc, IReadOnlySet<int>? ids, CancellationToken ct)
    {
        var fecha = FechaEvento(texto, fechaCorreoUtc);

        // Cámara de puente (PTE_CARRIZAL_01): se guarda por su código
        if (ParsePuente(texto) is { } pte)
        {
            var hp = await db.CamarasPuentesHeartbeat.FirstOrDefaultAsync(x => x.Codigo == pte, ct);
            if (hp is null) { hp = new CamaraPuenteHeartbeat { Codigo = pte }; db.CamarasPuentesHeartbeat.Add(hp); }
            if (hp.UltimoEmail is null || fecha > hp.UltimoEmail)
            {
                hp.UltimoEmail = fecha;
                hp.Asunto = Recortar(asunto, 255);
                hp.Remitente = Recortar(remitente, 150);
            }
            hp.Actualizado = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
            return new("puentes", pte, fecha);
        }

        var camId = ParseCameraId(texto);
        if (camId is <= 0 or > 255 || (ids is { Count: > 0 } && !ids.Contains(camId))) return null;

        var row = await db.CamarasHeartbeat.FirstOrDefaultAsync(x => x.Camara == camId, ct);
        if (row is null)
        {
            row = new CamaraHeartbeat { Camara = (byte)camId, Creado = DateTime.UtcNow };
            db.CamarasHeartbeat.Add(row);
        }
        if (row.UltimoEmail is null || fecha > row.UltimoEmail)
        {
            row.UltimoEmail = fecha;
            row.Asunto = asunto;
            row.Remitente = remitente;
        }
        row.Actualizado = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return new("monitoreo", camId.ToString("00"), fecha);
    }

    // Aviso en vivo al tablero (solo las de monitoreo tienen el evento CamaraUpdated)
    public static Task AvisarAsync(IHubContext<MonitorHub> hub, CaidasReglas.Reporte r, CancellationToken ct)
    {
        if (r.Grupo != "monitoreo") return Task.CompletedTask;
        int minDesde = (int)(DateTime.UtcNow - r.Fecha).TotalMinutes;
        return hub.Clients.All.SendAsync("CamaraUpdated", int.Parse(r.Equipo), r.Fecha, minDesde, minDesde <= OnlineMin, ct);
    }

    // Registro de correos (camaras_correos), con su propio contexto: si falla, se anota en el log y el estado de las
    // cámaras sigue al día. Al reiniciar se releen correos ya guardados (la búsqueda de Gmail es por día, no por hora):
    // se descartan los que ya están.
    async Task GuardarCorreosAsync(List<CaidasReglas.Reporte> correos, CancellationToken ct)
    {
        try
        {
            using var db = NuevaDb();
            await GuardarCorreosAsync(db, correos, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException) { log.LogError(ex, "Error guardando el registro de correos de cámaras"); }
    }

    public static async Task GuardarCorreosAsync(AppDbContext db, IReadOnlyCollection<CaidasReglas.Reporte> correos, CancellationToken ct)
    {
        if (correos.Count == 0) return;
        DateTime min = correos.Min(x => x.Fecha), max = correos.Max(x => x.Fecha);
        var ya = (await db.CamarasCorreos.AsNoTracking().Where(x => x.Fecha >= min && x.Fecha <= max)
                .Select(x => new { x.Grupo, x.Camara, x.Fecha }).ToListAsync(ct))
            .Select(x => new CaidasReglas.Reporte(x.Grupo, x.Camara, x.Fecha)).ToHashSet();
        foreach (var r in correos.Distinct().Where(ya.Add))
            db.CamarasCorreos.Add(new CamaraCorreo { Grupo = r.Grupo, Camara = r.Equipo, Fecha = r.Fecha });
        await db.SaveChangesAsync(ct);
    }

    // Igual que el sistema anterior (PHP): una cámara está en línea si su último correo tiene 90 min o menos
    public const int OnlineMin = 90;

    // ── Historial de caídas (camaras_caidas) ──
    // Caída = más de 90 min entre dos correos seguidos de la cámara: va del último correo antes del silencio (Inicio) al
    // primero después (Fin). Se calcula a partir de camaras_correos (ver CaidasReglas, que también decide el tipo) en cada
    // lectura: los últimos 2 días y desde la caída abierta más antigua; al arrancar, toda la historia.
    // El último correo de cada cámara (heartbeat) cuenta como un correo más: así una cámara que dejó de mandar antes de
    // existir el registro también queda con su caída abierta.
    public static async Task<(int Nuevas, int Cerradas)> SincronizarCaidasAsync(AppDbContext db, DateTime ahora, bool completo,
        IReadOnlySet<string> gruposConError, CancellationToken ct = default)
    {
        var abiertas = await db.CamarasCaidas.Where(c => c.Fin == null).Select(c => c.Inicio).ToListAsync(ct);
        var desde = completo ? DateTime.MinValue : abiertas.Append(ahora.AddDays(-2)).Min();

        var reportes = (await db.CamarasCorreos.AsNoTracking().Where(x => x.Fecha >= desde)
                .Select(x => new { x.Grupo, x.Camara, x.Fecha }).ToListAsync(ct))
            .Select(x => new CaidasReglas.Reporte(x.Grupo, x.Camara, x.Fecha)).ToList();
        reportes.AddRange((await db.CamarasHeartbeat.AsNoTracking().Where(h => h.UltimoEmail >= desde).ToListAsync(ct))
            .Select(h => new CaidasReglas.Reporte("monitoreo", h.Camara.ToString("00"), h.UltimoEmail!.Value)));
        reportes.AddRange((await db.CamarasPuentesHeartbeat.AsNoTracking().Where(h => h.UltimoEmail >= desde).ToListAsync(ct))
            .Select(h => new CaidasReglas.Reporte("puentes", h.Codigo, h.UltimoEmail!.Value)));

        // Si una cuenta no se pudo leer, sus cámaras parecen calladas sin estarlo: ese grupo no abre caídas
        var calculadas = CaidasReglas.Calcular(reportes.Distinct(), OnlineMin, ahora, (grupo, _) => !gruposConError.Contains(grupo));

        var existentes = (await db.CamarasCaidas.Where(c => c.Fin == null || c.Inicio >= desde).ToListAsync(ct))
            .ToDictionary(c => (c.Grupo, c.Camara, c.Inicio));
        int nuevas = 0, cerradas = 0;
        foreach (var c in calculadas)
        {
            if (existentes.Remove((c.Grupo, c.Equipo, c.Inicio), out var e))
            {
                if (e.Fin is null && c.Fin is not null) cerradas++;
                e.Fin = c.Fin;
                if (CaidasReglas.EsAutomatico(e.Tipo)) e.Tipo = c.Tipo;
            }
            else
            {
                db.CamarasCaidas.Add(new CamaraCaida { Grupo = c.Grupo, Camara = c.Equipo, Inicio = c.Inicio, Fin = c.Fin, Tipo = c.Tipo, Creado = ahora });
                nuevas++;
            }
        }
        // Abierta que ya no sale en el cálculo (la cámara ya no se acepta en la cuenta): se descarta. Las de un grupo que no
        // se pudo leer se dejan como están.
        db.CamarasCaidas.RemoveRange(existentes.Values.Where(e => e.Fin is null && !gruposConError.Contains(e.Grupo)));
        await db.SaveChangesAsync(ct);
        return (nuevas, cerradas);
    }

    // Todo el texto del correo: cuerpo de texto, HTML y cualquier parte de texto o adjunto (MimeKit ya decodifica
    // base64 y quoted-printable). El sistema anterior buscaba "CAM_MON_" también en las partes base64.
    public static string TextoCompleto(MimeMessage msg)
    {
        var partes = new List<string?> { msg.TextBody, msg.HtmlBody };
        foreach (var p in msg.BodyParts.Concat(msg.Attachments).OfType<MimePart>())
        {
            if (p is TextPart t) { partes.Add(t.Text); continue; }
            if (p.Content is null || p.Content.Stream.Length > 1_000_000) continue;    // imágenes grandes: no traen el código
            using var ms = new MemoryStream();
            p.Content.DecodeTo(ms);
            partes.Add(System.Text.Encoding.UTF8.GetString(ms.ToArray()));
        }
        return string.Join("\n", partes.Where(t => !string.IsNullOrEmpty(t)).Distinct());
    }

    // Hora del evento que la cámara escribe en el cuerpo ("dd/mm/aaaa hh:mm:ss", hora de Lima), como el sistema anterior.
    // Se guarda en UTC. Si no viene o no es creíble, se usa la hora del correo.
    public static DateTime FechaEvento(string texto, DateTime fechaCorreoUtc)
    {
        var m = System.Text.RegularExpressions.Regex.Match(texto, @"(\d{2})/(\d{2})/(\d{4})\s+(\d{2}):(\d{2}):(\d{2})");
        if (!m.Success) return fechaCorreoUtc;
        try
        {
            var local = new DateTime(int.Parse(m.Groups[3].Value), int.Parse(m.Groups[2].Value), int.Parse(m.Groups[1].Value),
                int.Parse(m.Groups[4].Value), int.Parse(m.Groups[5].Value), int.Parse(m.Groups[6].Value), DateTimeKind.Unspecified);
            var utc = TimeZoneInfo.ConvertTimeToUtc(local, ZonaLima());
            // Reloj de la cámara desfasado: si difiere más de 6 h del correo, manda la hora del correo
            return Math.Abs((utc - fechaCorreoUtc).TotalHours) <= 6 ? utc : fechaCorreoUtc;
        }
        catch (ArgumentException) { return fechaCorreoUtc; }
    }

    public static TimeZoneInfo ZonaLima()
    {
        foreach (var id in new[] { "America/Lima", "SA Pacific Standard Time" })
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); } catch (TimeZoneNotFoundException) { }
        return TimeZoneInfo.CreateCustomTimeZone("Lima", TimeSpan.FromHours(-5), "Lima", "Lima");
    }

    // Extrae ID de cámara del patrón "CAM_MON_[ID]" en el cuerpo del email
    public static int ParseCameraId(string body)
    {
        var m = System.Text.RegularExpressions.Regex.Match(body, @"CAM_MON_(\d+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        return m.Success && int.TryParse(m.Groups[1].Value, out var n) ? n : 0;
    }

    // Código de cámara de puente: "PTE_CARRIZAL_01" (también PTE-RIO-SECO-02 o "PTE Chao 01") → "CARRIZAL_01".
    // El nombre queda en mayúsculas, sin tildes ni separadores (RIO_SECO → RIOSECO), y el número con dos cifras.
    static readonly System.Text.RegularExpressions.Regex RxPuente = new(
        @"(?<![A-Za-z0-9])PTE[_\- ]+([A-Za-zÀ-ÿ]+(?:[_\- ][A-Za-zÀ-ÿ]+)*)[_\- ]*(\d{1,2})(?!\d)",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    public static string? ParsePuente(string texto)
    {
        var m = RxPuente.Match(texto);
        if (!m.Success) return null;
        var nombre = SoloLetras(m.Groups[1].Value);
        var n = int.Parse(m.Groups[2].Value);
        return nombre.Length >= 2 && n is >= 1 and <= 99 ? $"{nombre}_{n:00}" : null;
    }

    // Mayúsculas, sin tildes y solo letras: "Huamanzaña" → "HUAMANZANA", "Rio Seco" → "RIOSECO"
    public static string SoloLetras(string s)
    {
        var sb = new System.Text.StringBuilder();
        foreach (var ch in s.Normalize(System.Text.NormalizationForm.FormD))
            if (ch is >= 'a' and <= 'z' or >= 'A' and <= 'Z') sb.Append(char.ToUpperInvariant(ch));
        return sb.ToString();
    }

    // Correos desde "desde"; si la cuenta tiene asunto, solo los que lo contienen
    static SearchQuery Busqueda(Cuenta c, DateTime desde) => c.Asunto == ""
        ? SearchQuery.DeliveredAfter(desde)
        : SearchQuery.And(SearchQuery.DeliveredAfter(desde), SearchQuery.SubjectContains(c.Asunto));

    static string? Recortar(string? s, int max) => s is null || s.Length <= max ? s : s[..max];

    public static HashSet<int> ParseIds(string? spec)
    {
        var ids = new HashSet<int>();
        foreach (var part in (spec ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var p = part.Trim();
            if (p.Contains('-'))
            {
                var r = p.Split('-');
                if (int.TryParse(r[0], out var from) && int.TryParse(r[1], out var to))
                    for (int i = from; i <= to; i++) ids.Add(i);
            }
            else if (int.TryParse(p, out var single))
                ids.Add(single);
        }
        return ids;
    }
}
