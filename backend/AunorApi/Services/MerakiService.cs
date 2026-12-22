using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using AunorApi.Data;
using Microsoft.EntityFrameworkCore;

namespace AunorApi.Services;

public record MerakiDispositivo(string Serial, string? Nombre, string? Modelo, string? Mac, string? Ip, string? Firmware, string? Producto,
    string? Estado, string? Red, DateTime? UltimoReporte, DateTime? LicenciaVence)
{
    // Meraki: online | alerting | offline | dormant. "alerting" responde pero tiene un problema
    public bool EnLinea => Estado is "online" or "alerting";
}

// Cisco Meraki Dashboard API v1 (https://api.meraki.com/api/v1). Cada N minutos lee, de cada organización a la que la
// API key tiene acceso (o solo la configurada): equipos (serie, nombre, modelo, MAC, IP, firmware), su estado y el
// vencimiento de las licencias. El resultado queda en memoria para el inventario ("Traer de Meraki" y estado en vivo).
// API key en Admin → Configuración → Meraki. No cambia nada en Meraki: solo lee.
public partial class MerakiService(IServiceScopeFactory scopes, IHttpClientFactory http, ILogger<MerakiService> log) : BackgroundService
{
    public const string ClaveApiKey = "meraki_api_key", ClaveOrg = "meraki_org_id", ClaveIntervalo = "meraki_intervalo_min";
    const string Api = "https://api.meraki.com/api/v1";
    const int MaxPaginas = 50;

    public IReadOnlyList<MerakiDispositivo> Dispositivos { get; private set; } = [];
    public DateTime? SincronizadoEn { get; private set; }
    public string? Error { get; private set; }
    public string? AvisoLicencias { get; private set; }   // las licencias fallaron pero los equipos no
    public bool Configurado { get; private set; }
    public IReadOnlyList<string> Organizaciones { get; private set; } = [];

    readonly SemaphoreSlim candado = new(1, 1);

    record Credenciales(string ApiKey, string? OrgId, int IntervaloMin);

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        try { await Task.Delay(TimeSpan.FromSeconds(30), ct); } catch (OperationCanceledException) { return; }
        while (!ct.IsCancellationRequested)
        {
            var espera = TimeSpan.FromMinutes(5);
            try
            {
                var c = await LeerCredenciales(ct);
                Configurado = c is not null;
                if (c is null) { Dispositivos = []; Error = null; }
                else { espera = TimeSpan.FromMinutes(c.IntervaloMin); await Sincronizar(c, ct); }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception ex) { Error = ex.Message; log.LogWarning("Meraki: {msg}", ex.Message); }
            try { await Task.Delay(espera, ct); } catch (OperationCanceledException) { break; }
        }
    }

    public async Task<(bool Ok, string Mensaje)> ProbarAsync(CancellationToken ct)
    {
        var c = await LeerCredenciales(ct);
        Configurado = c is not null;
        if (c is null) return (false, "Falta la API key de Meraki");
        try
        {
            await Sincronizar(c, ct);
            var enLinea = Dispositivos.Count(d => d.EnLinea);
            var conLicencia = Dispositivos.Count(d => d.LicenciaVence != null);
            var aviso = AvisoLicencias is null ? "" : $" Licencias: {AvisoLicencias}";
            return (true, $"Conectado a Meraki ({string.Join(", ", Organizaciones)}): {Dispositivos.Count} equipos, {enLinea} en línea, {conLicencia} con vencimiento de licencia.{aviso}");
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            Error = ex.Message;
            return (false, ex.Message);
        }
    }

    // Solo para pruebas: carga una lista sin llamar a Meraki
    internal void CargarDispositivos(IReadOnlyList<MerakiDispositivo> lista) { Dispositivos = lista; SincronizadoEn = DateTime.UtcNow; Configurado = true; }

    async Task<Credenciales?> LeerCredenciales(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var cfg = await db.Configuraciones.AsNoTracking().Where(c => c.Clave.StartsWith("meraki_")).ToDictionaryAsync(c => c.Clave, c => c.Valor, ct);
        string V(string k) => cfg.GetValueOrDefault(k)?.Trim() ?? "";
        if (V(ClaveApiKey) == "") return null;
        var min = int.TryParse(V(ClaveIntervalo), out var m) ? Math.Clamp(m, 1, 60) : 5;
        return new(V(ClaveApiKey), V(ClaveOrg) is { Length: > 0 } o ? o : null, min);
    }

    async Task Sincronizar(Credenciales c, CancellationToken ct)
    {
        await candado.WaitAsync(ct);
        try
        {
            var cliente = http.CreateClient();
            cliente.Timeout = TimeSpan.FromSeconds(45);
            async Task<List<JsonElement>> Lista(string ruta) => await Paginado(cliente, c.ApiKey, ruta, ct);

            // Organizaciones: la configurada o todas a las que la API key tiene acceso
            var orgs = (await Lista("/organizations"))
                .Select(o => (Id: Texto(o, "id") ?? "", Nombre: Texto(o, "name") ?? ""))
                .Where(o => o.Id != "" && (c.OrgId is null || o.Id == c.OrgId)).ToList();
            if (orgs.Count == 0)
                throw new InvalidOperationException(c.OrgId is null ? "La API key no tiene acceso a ninguna organización de Meraki" : $"La API key no tiene acceso a la organización {c.OrgId}");

            var resultado = new List<MerakiDispositivo>();
            var avisos = new List<string>();
            foreach (var (orgId, orgNombre) in orgs)
            {
                var redes = (await Lista($"/organizations/{orgId}/networks?perPage=1000"))
                    .Select(n => (Id: Texto(n, "id"), Nombre: Texto(n, "name"))).Where(n => n.Id != null)
                    .ToDictionary(n => n.Id!, n => n.Nombre);
                var estados = (await Lista($"/organizations/{orgId}/devices/statuses?perPage=1000"))
                    .Where(s => Texto(s, "serial") != null).ToDictionary(s => Texto(s, "serial")!, s => s);
                var (licencias, aviso) = await Licencias(cliente, c.ApiKey, orgId, ct);
                if (aviso is not null) avisos.Add($"{orgNombre}: {aviso}");

                foreach (var d in await Lista($"/organizations/{orgId}/devices?perPage=1000"))
                {
                    var serie = Texto(d, "serial");
                    if (string.IsNullOrWhiteSpace(serie)) continue;
                    estados.TryGetValue(serie, out var st);
                    var red = Texto(d, "networkId") is { } nid ? redes.GetValueOrDefault(nid) : null;
                    resultado.Add(new(serie, Texto(d, "name"), Texto(d, "model"), Texto(d, "mac"),
                        Texto(d, "lanIp") ?? (st.ValueKind == JsonValueKind.Object ? Texto(st, "lanIp") : null),
                        Texto(d, "firmware"), Texto(d, "productType"),
                        st.ValueKind == JsonValueKind.Object ? Texto(st, "status") : null, red,
                        st.ValueKind == JsonValueKind.Object && DateTime.TryParse(Texto(st, "lastReportedAt"), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out var f) ? f : (DateTime?)null,
                        licencias.Org ?? (licencias.PorSerie.TryGetValue(serie, out var lv) ? lv : (DateTime?)null)));
                }
            }
            Dispositivos = resultado;
            Organizaciones = orgs.Select(o => o.Nombre).ToList();
            AvisoLicencias = avisos.Count == 0 ? null : string.Join("; ", avisos);
            SincronizadoEn = DateTime.UtcNow;
            Error = null;
        }
        finally { candado.Release(); }
    }

    // Licencias: co-termination (una fecha para toda la organización) o por equipo. El modelo nuevo de suscripciones de
    // Cisco no se lee aquí: se avisa y los equipos se cargan igual.
    async Task<((DateTime? Org, Dictionary<string, DateTime> PorSerie) Licencias, string? Aviso)> Licencias(HttpClient cliente, string apiKey, string orgId, CancellationToken ct)
    {
        var porSerie = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var overview = await Uno(cliente, apiKey, $"/organizations/{orgId}/licenses/overview", ct);
            if (FechaLicencia(Texto(overview, "expirationDate")) is { } org) return ((org, porSerie), null);
        }
        catch (InvalidOperationException) { /* no es co-termination: se prueba por equipo */ }
        try
        {
            foreach (var l in await Paginado(cliente, apiKey, $"/organizations/{orgId}/licenses?perPage=1000", ct))
                if (Texto(l, "deviceSerial") is { } s && FechaLicencia(Texto(l, "expirationDate")) is { } f && (!porSerie.TryGetValue(s, out var actual) || f > actual))
                    porSerie[s] = f;
            return ((null, porSerie), porSerie.Count == 0 ? "sin licencias por equipo" : null);
        }
        catch (InvalidOperationException ex) { return ((null, porSerie), $"no se pudieron leer ({ex.Message})"); }
    }

    // "Feb 8, 2027 UTC" (co-termination) o ISO "2027-02-08T00:00:00Z" (por equipo)
    internal static DateTime? FechaLicencia(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        var t = s.Replace(" UTC", "").Trim();
        if (DateTime.TryParseExact(t, ["MMM d, yyyy", "MMM dd, yyyy", "MMMM d, yyyy"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var f)) return f.Date;
        return DateTime.TryParse(t, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out f) ? f.Date : null;
    }

    // Meraki pagina con la cabecera Link: <https://api.meraki.com/api/v1/...&startingAfter=X>; rel=next
    [GeneratedRegex("<([^>]+)>;\\s*rel=\"?next\"?", RegexOptions.IgnoreCase)]
    private static partial Regex LinkNext();
    internal static string? SiguientePagina(string? link) => link is null ? null : LinkNext().Match(link) is { Success: true } m ? m.Groups[1].Value : null;

    async Task<List<JsonElement>> Paginado(HttpClient cliente, string apiKey, string ruta, CancellationToken ct)
    {
        var todos = new List<JsonElement>();
        string? url = Api + ruta;
        for (var p = 0; p < MaxPaginas && url is not null; p++)
        {
            using var res = await Pedir(cliente, apiKey, url, ct);
            using var doc = await JsonDocument.ParseAsync(await res.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            if (doc.RootElement.ValueKind == JsonValueKind.Array) todos.AddRange(doc.RootElement.EnumerateArray().Select(e => e.Clone()));
            url = SiguientePagina(res.Headers.TryGetValues("Link", out var l) ? string.Join(",", l) : null);
        }
        return todos;
    }

    async Task<JsonElement> Uno(HttpClient cliente, string apiKey, string ruta, CancellationToken ct)
    {
        using var res = await Pedir(cliente, apiKey, Api + ruta, ct);
        using var doc = await JsonDocument.ParseAsync(await res.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        return doc.RootElement.Clone();
    }

    // 10 consultas por segundo por organización: ante un 429 espera lo que diga Retry-After (hasta 3 veces)
    static async Task<HttpResponseMessage> Pedir(HttpClient cliente, string apiKey, string url, CancellationToken ct)
    {
        for (var intento = 1; ; intento++)
        {
            var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.Authorization = new("Bearer", apiKey);
            var res = await cliente.SendAsync(req, ct);
            if (res.IsSuccessStatusCode) return res;
            var codigo = res.StatusCode;
            var espera = res.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(2);
            var cuerpo = await res.Content.ReadAsStringAsync(ct);
            res.Dispose();
            if (codigo == HttpStatusCode.TooManyRequests && intento < 3) { await Task.Delay(espera, ct); continue; }
            throw new InvalidOperationException(codigo switch
            {
                HttpStatusCode.Unauthorized => "Meraki rechazó la API key (401): revísala o genera una nueva",
                HttpStatusCode.Forbidden => "Meraki negó el acceso (403): la API key no tiene permiso en esta organización",
                HttpStatusCode.NotFound => "Meraki respondió 404: revisa que la organización tenga activado el acceso a la API (Organization → Settings)",
                HttpStatusCode.TooManyRequests => "Meraki: demasiadas consultas (429). Sube el intervalo",
                _ => $"Meraki respondió {(int)codigo}: {(cuerpo.Length > 200 ? cuerpo[..200] + "…" : cuerpo)}",
            });
        }
    }

    static string? Texto(JsonElement e, string p) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(p, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
