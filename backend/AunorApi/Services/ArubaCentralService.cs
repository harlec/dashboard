using System.Net;
using System.Text.Json;
using AunorApi.Data;
using Microsoft.EntityFrameworkCore;

namespace AunorApi.Services;

public record ArubaSwitch(string Serial, string? Nombre, string? Ip, string? Estado, string? Modelo, string? Firmware,
    long? UptimeMs, string? Sitio, string? Salud, DateTime? VistoEn, string? Mac = null)
{
    // Aruba escribe el estado a veces "ONLINE" y a veces "Online"
    public bool EnLinea => string.Equals(Estado, "online", StringComparison.OrdinalIgnoreCase) || string.Equals(Estado, "up", StringComparison.OrdinalIgnoreCase);
}

// HPE Aruba Networking Central (New Central, en HPE GreenLake). Cada N minutos pide un token con las credenciales de
// API (client credentials) y lee la lista de switches (GET /network-monitoring/v1/switches). El resultado queda en
// memoria; ArubaController lo cruza con los Equipos de tipo Switch (por IP o por la serie en la descripción).
// No cambia el estado de los equipos: ese lo sigue dando el ping. Credenciales en Admin → Configuración → Aruba Central.
public class ArubaCentralService(IServiceScopeFactory scopes, IHttpClientFactory http, ILogger<ArubaCentralService> log) : BackgroundService
{
    public const string ClaveUrl = "aruba_central_url", ClaveClientId = "aruba_client_id", ClaveSecret = "aruba_client_secret", ClaveIntervalo = "aruba_intervalo_min";
    const string TokenUrl = "https://sso.common.cloud.hpe.com/as/token.oauth2";
    const int MaxPaginas = 50;

    public IReadOnlyList<ArubaSwitch> Switches { get; private set; } = [];
    public DateTime? SincronizadoEn { get; private set; }   // UTC
    public string? Error { get; private set; }
    public bool Configurado { get; private set; }

    readonly SemaphoreSlim candado = new(1, 1);
    string? token, tokenDe;
    DateTime tokenVence;

    record Credenciales(string Url, string ClientId, string Secret, int IntervaloMin);

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        try { await Task.Delay(TimeSpan.FromSeconds(20), ct); } catch (OperationCanceledException) { return; }
        while (!ct.IsCancellationRequested)
        {
            var espera = TimeSpan.FromMinutes(2);
            try
            {
                var c = await LeerCredenciales(ct);
                Configurado = c is not null;
                if (c is null) { Switches = []; Error = null; }
                else { espera = TimeSpan.FromMinutes(c.IntervaloMin); await Sincronizar(c, ct); }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                Error = ex.Message;
                log.LogWarning("Aruba Central: {msg}", ex.Message);
            }
            try { await Task.Delay(espera, ct); } catch (OperationCanceledException) { break; }
        }
    }

    // Solo para pruebas: carga una lista sin llamar a Aruba
    internal void CargarSwitches(IReadOnlyList<ArubaSwitch> lista) { Switches = lista; SincronizadoEn = DateTime.UtcNow; Configurado = true; }

    // "Probar conexión" de Admin: lee ahora mismo y dice cuántos switches encontró
    public async Task<(bool Ok, string Mensaje)> ProbarAsync(CancellationToken ct)
    {
        var c = await LeerCredenciales(ct);
        Configurado = c is not null;
        if (c is null) return (false, "Faltan datos o la dirección de la API no es de Central: guarda el clúster (ej. us5), el Client ID y el Client Secret");
        try
        {
            token = null;   // fuerza un token nuevo: prueba las credenciales tal como están guardadas
            await Sincronizar(c, ct);
            var enLinea = Switches.Count(s => s.EnLinea);
            return (true, $"Conectado a Aruba Central: {Switches.Count} switches ({enLinea} en línea)");
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            Error = ex.Message;
            return (false, ex.Message);
        }
    }

    async Task<Credenciales?> LeerCredenciales(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var cfg = await db.Configuraciones.AsNoTracking().Where(c => c.Clave.StartsWith("aruba_"))
            .ToDictionaryAsync(c => c.Clave, c => c.Valor, ct);
        string V(string k) => cfg.GetValueOrDefault(k)?.Trim() ?? "";
        var url = NormalizarUrl(V(ClaveUrl));
        if (url is null || V(ClaveClientId) == "" || V(ClaveSecret) == "") return null;
        var min = int.TryParse(V(ClaveIntervalo), out var m) ? Math.Clamp(m, 1, 60) : 2;
        return new(url, V(ClaveClientId), V(ClaveSecret), min);
    }

    // Acepta el clúster ("us5"), el host ("us5.api.central.arubanetworks.com") o la URL completa. null = vacío o inválido,
    // incluida una dirección que no es de la API de Central (p. ej. la del token, sso.common.cloud.hpe.com).
    public static string? NormalizarUrl(string? valor)
    {
        var v = (valor ?? "").Trim().TrimEnd('/');
        if (v == "") return null;
        if (!v.Contains('.')) v = $"{v}.api.central.arubanetworks.com";
        if (!v.StartsWith("http", StringComparison.OrdinalIgnoreCase)) v = "https://" + v;
        if (!Uri.TryCreate(v, UriKind.Absolute, out var u) || u.Scheme != Uri.UriSchemeHttps) return null;
        var host = u.Host.ToLowerInvariant();
        return host.EndsWith(".api.central.arubanetworks.com") || host.EndsWith(".api.central.arubanetworks.com.cn") ? $"{u.Scheme}://{u.Authority}" : null;
    }

    async Task Sincronizar(Credenciales c, CancellationToken ct)
    {
        await candado.WaitAsync(ct);
        try
        {
            var cliente = http.CreateClient();
            cliente.Timeout = TimeSpan.FromSeconds(30);
            var tk = await Token(cliente, c, ct);
            var lista = new List<ArubaSwitch>();
            string? next = null;
            for (var pagina = 0; pagina < MaxPaginas; pagina++)
            {
                var url = $"{c.Url}/network-monitoring/v1/switches?limit=100" + (next is null ? "" : $"&next={Uri.EscapeDataString(next)}");
                using var req = new HttpRequestMessage(HttpMethod.Get, url);
                req.Headers.Authorization = new("Bearer", tk);
                using var res = await cliente.SendAsync(req, ct);
                if (res.StatusCode == HttpStatusCode.Unauthorized) { token = null; throw new InvalidOperationException("Aruba Central rechazó el token (401): revisa el Client ID y el Client Secret"); }
                if (res.StatusCode == HttpStatusCode.Forbidden) throw new InvalidOperationException("Aruba Central negó el acceso (403): las credenciales no tienen permiso de monitoreo en esta cuenta");
                if (res.StatusCode == HttpStatusCode.TooManyRequests) throw new InvalidOperationException("Aruba Central: se superó el límite de consultas por hora (429). Sube el intervalo");
                if (!res.IsSuccessStatusCode) throw new InvalidOperationException($"Aruba Central respondió {(int)res.StatusCode}: {Recortar(await res.Content.ReadAsStringAsync(ct))}");

                using var doc = await JsonDocument.ParseAsync(await res.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
                if (doc.RootElement.TryGetProperty("items", out var items) && items.ValueKind == JsonValueKind.Array)
                    foreach (var it in items.EnumerateArray())
                        if (LeerSwitch(it) is { } s) lista.Add(s);
                next = doc.RootElement.TryGetProperty("next", out var n) ? n.ValueKind switch
                {
                    JsonValueKind.String => n.GetString(),
                    JsonValueKind.Number => n.GetRawText(),
                    _ => null,
                } : null;
                if (string.IsNullOrEmpty(next)) break;
            }
            Switches = lista;
            SincronizadoEn = DateTime.UtcNow;
            Error = null;
        }
        finally { candado.Release(); }
    }

    // Token de 2 horas; se pide otro 5 minutos antes de que venza o si cambiaron las credenciales
    async Task<string> Token(HttpClient cliente, Credenciales c, CancellationToken ct)
    {
        var de = $"{c.ClientId}|{c.Secret.GetHashCode()}";
        if (token is not null && tokenDe == de && DateTime.UtcNow < tokenVence) return token;
        using var res = await cliente.PostAsync(TokenUrl, new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "client_credentials", ["client_id"] = c.ClientId, ["client_secret"] = c.Secret,
        }), ct);
        var cuerpo = await res.Content.ReadAsStringAsync(ct);
        if (!res.IsSuccessStatusCode)
            throw new InvalidOperationException(res.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.BadRequest
                ? "HPE GreenLake no aceptó el Client ID o el Client Secret"
                : $"HPE GreenLake respondió {(int)res.StatusCode} al pedir el token: {Recortar(cuerpo)}");
        using var doc = JsonDocument.Parse(cuerpo);
        var nuevo = doc.RootElement.GetProperty("access_token").GetString() ?? throw new InvalidOperationException("HPE GreenLake no devolvió un token");
        var dura = doc.RootElement.TryGetProperty("expires_in", out var e) && e.TryGetInt32(out var s) ? s : 899;
        (token, tokenDe, tokenVence) = (nuevo, de, DateTime.UtcNow.AddSeconds(Math.Max(60, dura - 300)));
        return nuevo;
    }

    static ArubaSwitch? LeerSwitch(JsonElement it)
    {
        string? T(string p) => it.TryGetProperty(p, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        var serie = T("serialNumber");
        if (string.IsNullOrWhiteSpace(serie)) return null;
        long? uptime = it.TryGetProperty("uptimeInMillis", out var u) && u.TryGetInt64(out var ms) ? ms : null;
        DateTime? visto = DateTime.TryParse(T("lastSeenAt"), null, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var f) ? f : null;
        string? salud = it.TryGetProperty("health", out var h) ? h.ValueKind switch
        {
            JsonValueKind.String => h.GetString(),
            JsonValueKind.Number => h.GetRawText(),
            _ => null,
        } : null;
        return new(serie.Trim(), T("deviceName"), T("ipv4"), T("status"), T("model"), T("firmwareVersion"), uptime, T("siteName"), salud, visto, T("macAddress"));
    }

    static string Recortar(string s) => s.Length > 200 ? s[..200] + "…" : s;
}
