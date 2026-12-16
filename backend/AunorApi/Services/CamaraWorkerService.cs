using AunorApi.Data;
using AunorApi.Hubs;
using AunorApi.Models;
using MailKit;
using MailKit.Net.Imap;
using MailKit.Search;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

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
    public record Cuenta(string Email, string Password, HashSet<int> Ids);
    public record Ajustes(List<Cuenta> Cuentas, string Asunto, int IntervaloMin, string Host, int Puerto);

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        log.LogInformation("CamaraWorker iniciado");
        while (!ct.IsCancellationRequested)
        {
            var intervalo = 15;
            try
            {
                using var db = NuevaDb();
                var a = await LeerAjustesAsync(db, config);
                intervalo = a.IntervaloMin;
                foreach (var c in a.Cuentas) await ProcessAccount(c, a, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException) { log.LogError(ex, "Error en CamaraWorker"); }
            await Task.Delay(TimeSpan.FromMinutes(Math.Clamp(intervalo, 1, 240)), ct);
        }
    }

    AppDbContext NuevaDb() => new(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(cs.ConnectionString).Options);

    // Configuración desde Admin (tabla de configuración), con el .env y appsettings como respaldo
    public static async Task<Ajustes> LeerAjustesAsync(AppDbContext db, IConfiguration config)
    {
        var cfg = await db.Configuraciones.AsNoTracking().Where(c => c.Clave.StartsWith("camaras_gmail_"))
            .ToDictionaryAsync(c => c.Clave, c => c.Valor);
        string Val(string clave, string? respaldo) => cfg.TryGetValue(clave, out var v) && !string.IsNullOrWhiteSpace(v) ? v.Trim() : (respaldo ?? "").Trim();

        var cuentas = new List<Cuenta>();
        void Agregar(string email, string pass, string ids)
        {
            if (email != "" && pass != "") cuentas.Add(new Cuenta(email, pass, ParseIds(ids)));
        }
        Agregar(Val("camaras_gmail_cuenta", Environment.GetEnvironmentVariable("CAM_EMAIL")),
                Val("camaras_gmail_password", Environment.GetEnvironmentVariable("CAM_PASSWORD")),
                Val("camaras_gmail_ids", cfg.ContainsKey("camaras_gmail_cuenta") ? "" : config["Camera:Account1Ids"]));
        Agregar(Val("camaras_gmail_cuenta2", Environment.GetEnvironmentVariable("CAM_EMAIL2")),
                Val("camaras_gmail_password2", Environment.GetEnvironmentVariable("CAM_PASSWORD2")),
                Val("camaras_gmail_ids2", cfg.ContainsKey("camaras_gmail_cuenta2") ? "" : config["Camera:Account2Ids"]));
        return new Ajustes(cuentas,
            Val("camaras_gmail_asunto", config["Camera:Subject"] ?? "Prueba_de_mantenimiento"),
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
            var uids = await client.Inbox.SearchAsync(SearchQuery.And(SearchQuery.DeliveredAfter(DateTime.UtcNow.AddHours(-25)), SearchQuery.SubjectContains(a.Asunto)), ct);
            var camaras = new SortedSet<int>();
            foreach (var uid in uids.TakeLast(300))
            {
                var msg = await client.Inbox.GetMessageAsync(uid, ct);
                var id = ParseCameraId(msg.TextBody ?? "");
                if (id > 0) camaras.Add(id);
            }
            await client.DisconnectAsync(true, ct);
            return (true, uids.Count == 0
                ? $"{c.Email}: conexión correcta, pero no hay correos con asunto “{a.Asunto}” en las últimas 25 h."
                : $"{c.Email}: conexión correcta. {uids.Count} correo(s) en 25 h de {camaras.Count} cámara(s): {string.Join(", ", camaras)}.");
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

    private async Task ProcessAccount(Cuenta c, Ajustes a, CancellationToken ct)
    {
        try
        {
            using var client = new ImapClient();
            await client.ConnectAsync(a.Host, a.Puerto, MailKit.Security.SecureSocketOptions.SslOnConnect, ct);
            await client.AuthenticateAsync(c.Email, c.Password, ct);

            var inbox = client.Inbox;
            await inbox.OpenAsync(FolderAccess.ReadOnly, ct);
            var since = DateTime.UtcNow.AddHours(-25);
            var results = await inbox.SearchAsync(SearchQuery.And(SearchQuery.DeliveredAfter(since), SearchQuery.SubjectContains(a.Asunto)), ct);

            using var db = NuevaDb();
            foreach (var uid in results)
            {
                if (ct.IsCancellationRequested) break;
                var msg = await inbox.GetMessageAsync(uid, ct);
                var camId = ParseCameraId(msg.TextBody ?? "");
                // Sin lista de cámaras configurada se aceptan todas
                if (camId is <= 0 or > 255 || (c.Ids.Count > 0 && !c.Ids.Contains(camId))) continue;

                var fecha = msg.Date.UtcDateTime;
                var row = await db.CamarasHeartbeat.FirstOrDefaultAsync(x => x.Camara == camId, ct);
                if (row is null)
                {
                    row = new CamaraHeartbeat { Camara = (byte)camId, Creado = DateTime.UtcNow };
                    db.CamarasHeartbeat.Add(row);
                }
                if (row.UltimoEmail is null || fecha > row.UltimoEmail)
                {
                    row.UltimoEmail = fecha;
                    row.Asunto = msg.Subject;
                    row.Remitente = msg.From.ToString();
                }
                row.Actualizado = DateTime.UtcNow;
                await db.SaveChangesAsync(ct);

                int minDesde = (int)(DateTime.UtcNow - fecha).TotalMinutes;
                await hub.Clients.All.SendAsync("CamaraUpdated", camId, fecha, minDesde, minDesde <= 70, ct);
            }
            await client.DisconnectAsync(true, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogError(ex, "Error en CamaraWorker cuenta {email}", c.Email);
        }
    }

    // Extrae ID de cámara del patrón "CAM_MON_[ID]" en el cuerpo del email
    public static int ParseCameraId(string body)
    {
        var m = System.Text.RegularExpressions.Regex.Match(body, @"CAM_MON_(\d+)");
        return m.Success && int.TryParse(m.Groups[1].Value, out var n) ? n : 0;
    }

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
