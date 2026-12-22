using System.Globalization;
using System.Net;
using System.Text.Json;
using AunorApi.Data;
using Microsoft.EntityFrameworkCore;

namespace AunorApi.Services;

// Lo que HPE GreenLake sabe de un equipo y Aruba Central no: fecha de fabricación, garantía (soporte vigente),
// número de pieza y suscripción de Central con su vencimiento.
public record GreenLakeDispositivo(string Serie, string? NumeroParte, DateTime? Fabricacion, DateTime? GarantiaFin, string? Garantia,
    string? Suscripcion, DateTime? SuscripcionVence);

// API de dispositivos de HPE GreenLake (GET https://global.api.greenlake.hpe.com/devices/v1/devices). Necesita una credencial
// de la plataforma GreenLake (servicio "La plataforma GreenLake y la mayoría de los servicios"), distinta de la de Central.
// Se consulta al pedir la vista previa de "Traer de Aruba Central"; el resultado se guarda 10 minutos.
public class GreenLakeService(IServiceScopeFactory scopes, IHttpClientFactory http)
{
    public const string ClaveClientId = "greenlake_client_id", ClaveSecret = "greenlake_client_secret", ClaveEmisor = "greenlake_emisor";
    const string Api = "https://global.api.greenlake.hpe.com";
    const int PorPagina = 2000, MaxPaginas = 20;

    readonly SemaphoreSlim candado = new(1, 1);
    IReadOnlyDictionary<string, GreenLakeDispositivo>? cache;
    DateTime cacheHasta;
    string? token, tokenDe;
    DateTime tokenVence;

    record Credenciales(string TokenUrl, string ClientId, string Secret);

    // Desde la "URL del emisor" del cliente de API: se le agrega /token. Acepta también la URL del token completa.
    public static string? UrlToken(string? emisor)
    {
        var v = (emisor ?? "").Trim().TrimEnd('/');
        if (v == "" || !Uri.TryCreate(v, UriKind.Absolute, out var u) || u.Scheme != Uri.UriSchemeHttps) return null;
        if (u.Host.Equals("sso.common.cloud.hpe.com", StringComparison.OrdinalIgnoreCase)) return "https://sso.common.cloud.hpe.com/as/token.oauth2";
        return v.EndsWith("/token", StringComparison.OrdinalIgnoreCase) || v.EndsWith("token.oauth2", StringComparison.OrdinalIgnoreCase) ? v : v + "/token";
    }

    // null = sin configurar. Lanza InvalidOperationException con un mensaje en español si GreenLake falla.
    public async Task<IReadOnlyDictionary<string, GreenLakeDispositivo>?> DispositivosAsync(CancellationToken ct, bool forzar = false)
    {
        var c = await LeerCredenciales(ct);
        if (c is null) return null;
        await candado.WaitAsync(ct);
        try
        {
            if (!forzar && cache is not null && DateTime.UtcNow < cacheHasta) return cache;
            var cliente = http.CreateClient();
            cliente.Timeout = TimeSpan.FromSeconds(60);
            var tk = await Token(cliente, c, forzar, ct);
            var lista = new Dictionary<string, GreenLakeDispositivo>(StringComparer.OrdinalIgnoreCase);
            for (var pagina = 0; pagina < MaxPaginas; pagina++)
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, $"{Api}/devices/v1/devices?limit={PorPagina}&offset={pagina * PorPagina}");
                req.Headers.Authorization = new("Bearer", tk);
                using var res = await cliente.SendAsync(req, ct);
                if (res.StatusCode == HttpStatusCode.Unauthorized) { token = null; throw new InvalidOperationException("GreenLake rechazó el token (401): revisa el Client ID y el Client Secret de GreenLake"); }
                if (res.StatusCode == HttpStatusCode.Forbidden) throw new InvalidOperationException("GreenLake negó el acceso (403): la credencial debe ser de \"La plataforma GreenLake y la mayoría de los servicios\" y tu usuario necesita ver Dispositivos");
                if (res.StatusCode == HttpStatusCode.TooManyRequests) throw new InvalidOperationException("GreenLake: demasiadas consultas por minuto (429). Vuelve a intentarlo en un momento");
                if (!res.IsSuccessStatusCode) throw new InvalidOperationException($"GreenLake respondió {(int)res.StatusCode}: {Recortar(await res.Content.ReadAsStringAsync(ct))}");
                using var doc = await JsonDocument.ParseAsync(await res.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
                var items = doc.RootElement.TryGetProperty("items", out var i) && i.ValueKind == JsonValueKind.Array ? i : default;
                var n = 0;
                if (items.ValueKind == JsonValueKind.Array)
                    foreach (var it in items.EnumerateArray()) { n++; if (Leer(it) is { } d) lista[d.Serie] = d; }
                var total = doc.RootElement.TryGetProperty("total", out var t) && t.TryGetInt32(out var tt) ? tt : 0;
                if (n < PorPagina || (pagina + 1) * PorPagina >= total) break;
            }
            (cache, cacheHasta) = (lista, DateTime.UtcNow.AddMinutes(10));
            return lista;
        }
        finally { candado.Release(); }
    }

    // Solo para pruebas: deja una lista en la caché sin llamar a GreenLake
    internal void CargarDispositivos(IEnumerable<GreenLakeDispositivo> lista) =>
        (cache, cacheHasta) = (lista.ToDictionary(d => d.Serie, StringComparer.OrdinalIgnoreCase), DateTime.MaxValue);

    async Task<Credenciales?> LeerCredenciales(CancellationToken ct)
    {
        if (cacheHasta == DateTime.MaxValue) return new("", "", "");   // pruebas
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var cfg = await db.Configuraciones.AsNoTracking().Where(c => c.Clave.StartsWith("greenlake_")).ToDictionaryAsync(c => c.Clave, c => c.Valor, ct);
        string V(string k) => cfg.GetValueOrDefault(k)?.Trim() ?? "";
        var url = UrlToken(V(ClaveEmisor));
        if (url is null || V(ClaveClientId) == "" || V(ClaveSecret) == "") return null;
        return new(url, V(ClaveClientId), V(ClaveSecret));
    }

    // Token de 15 minutos; se pide otro 2 minutos antes de que venza
    async Task<string> Token(HttpClient cliente, Credenciales c, bool forzar, CancellationToken ct)
    {
        var de = $"{c.TokenUrl}|{c.ClientId}|{c.Secret.GetHashCode()}";
        if (!forzar && token is not null && tokenDe == de && DateTime.UtcNow < tokenVence) return token;
        using var res = await cliente.PostAsync(c.TokenUrl, new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "client_credentials", ["client_id"] = c.ClientId, ["client_secret"] = c.Secret,
        }), ct);
        var cuerpo = await res.Content.ReadAsStringAsync(ct);
        if (!res.IsSuccessStatusCode)
            throw new InvalidOperationException(res.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.BadRequest
                ? "GreenLake no aceptó el Client ID o el Client Secret (revisa también la URL del emisor)"
                : $"GreenLake respondió {(int)res.StatusCode} al pedir el token: {Recortar(cuerpo)}");
        using var doc = JsonDocument.Parse(cuerpo);
        var nuevo = doc.RootElement.GetProperty("access_token").GetString() ?? throw new InvalidOperationException("GreenLake no devolvió un token");
        var dura = doc.RootElement.TryGetProperty("expires_in", out var e) && e.TryGetInt32(out var s) ? s : 899;
        (token, tokenDe, tokenVence) = (nuevo, de, DateTime.UtcNow.AddSeconds(Math.Max(60, dura - 120)));
        return nuevo;
    }

    static GreenLakeDispositivo? Leer(JsonElement it)
    {
        static string? T(JsonElement e, string p) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(p, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        static DateTime? F(string? s) => DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var f) ? f.Date : null;
        var serie = T(it, "serialNumber");
        if (string.IsNullOrWhiteSpace(serie)) return null;

        DateTime? garantiaFin = null; string? garantia = null;
        if (it.TryGetProperty("warranty", out var w) && w.ValueKind == JsonValueKind.Object
            && w.TryGetProperty("currentSupportLevel", out var sl) && sl.ValueKind == JsonValueKind.Object)
            (garantiaFin, garantia) = (F(T(sl, "endDate")), T(sl, "serviceLevel") ?? T(sl, "contractLevel"));

        // "subscription" viene como objeto o como lista: se toma la que vence más tarde
        string? tier = null; DateTime? vence = null;
        if (it.TryGetProperty("subscription", out var sub))
        {
            List<JsonElement> subs = sub.ValueKind == JsonValueKind.Array ? sub.EnumerateArray().ToList() : sub.ValueKind == JsonValueKind.Object ? [sub] : [];
            foreach (var x in subs)
            {
                var fin = F(T(x, "endTime"));
                if (vence is null || fin > vence) (tier, vence) = (T(x, "tier") ?? T(x, "key"), fin);
            }
        }
        return new(serie.Trim(), T(it, "partNumber"), F(T(it, "manufacturedDate")), garantiaFin, garantia, tier, vence);
    }

    static string Recortar(string s) => s.Length > 200 ? s[..200] + "…" : s;
}
