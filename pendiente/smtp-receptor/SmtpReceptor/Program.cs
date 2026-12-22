// Receptor SMTP de las cámaras (Pulso Vial).
// Las cámaras mandan su correo periódico (CAM_MON_NN / PTE_NOMBRE_NN) a este servidor en vez de a Gmail. Este programa:
//  - solo RECIBE: nunca reenvía correo a nadie, así que no puede usarse para mandar spam (no es "open relay");
//  - exige usuario y contraseña (SMTP AUTH) y solo sobre conexión cifrada (puerto SSL o STARTTLS);
//  - bloquea por un tiempo la IP que falla la contraseña varias veces;
//  - descarta en silencio todo correo que no traiga un código de cámara;
//  - no tiene acceso a la base de datos: entrega el texto del correo al backend (POST interno con clave compartida).
//
// Variables de entorno:
//   SMTP_USUARIO, SMTP_CLAVE         credenciales que se configuran en las cámaras (obligatorias, clave de 12+ caracteres)
//   SMTP_RECEPTOR_KEY                clave compartida con el backend (obligatoria)
//   RECEPTOR_BACKEND_URL             por defecto http://backend:5000/api/interno/camaras/correo
//   SMTP_PUERTO_SSL                  puerto con TLS desde el inicio (SMTPS), por defecto 465; 0 = apagado
//   SMTP_PUERTO_STARTTLS             puerto con STARTTLS, por defecto 587; 0 = apagado
//   SMTP_NOMBRE                      nombre del servidor en el saludo, ej. fen.aunor.pe
//   SMTP_CERT_PEM, SMTP_KEY_PEM      certificado y clave PEM (ej. Let's Encrypt); si faltan se usa uno autofirmado
//   SMTP_DATOS                       carpeta para el certificado autofirmado, por defecto /data
//   SMTP_MAX_MB                      tamaño máximo de un correo, por defecto 10
//   SMTP_INTENTOS_BLOQUEO            fallos de contraseña antes de bloquear la IP, por defecto 5
//   SMTP_MINUTOS_BLOQUEO             minutos que dura el bloqueo, por defecto 60

using System.Buffers;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using MimeKit;
using SmtpServer;
using SmtpServer.Authentication;
using SmtpServer.Net;
using SmtpServer.Protocol;
using SmtpServer.Storage;
using SmtpSrv = SmtpServer.SmtpServer;
using SrvProvider = SmtpServer.ComponentModel.ServiceProvider;

static string Env(string k, string d = "") => Environment.GetEnvironmentVariable(k) is { Length: > 0 } v ? v.Trim() : d;
static int EnvInt(string k, int d) => int.TryParse(Env(k), out var v) ? v : d;

var usuario = Env("SMTP_USUARIO");
var clave = Env("SMTP_CLAVE");
var claveBackend = Env("SMTP_RECEPTOR_KEY");
if (usuario == "" || clave.Length < 12 || claveBackend == "")
{
    Log.Error("Faltan SMTP_USUARIO, SMTP_CLAVE (12+ caracteres) o SMTP_RECEPTOR_KEY: el receptor no arranca.");
    return 1;
}

var puertoSsl = EnvInt("SMTP_PUERTO_SSL", 465);
var puertoStartTls = EnvInt("SMTP_PUERTO_STARTTLS", 587);
var nombre = Env("SMTP_NOMBRE", "pulsovial");
var certificados = new Certificados(Env("SMTP_CERT_PEM"), Env("SMTP_KEY_PEM"), Env("SMTP_DATOS", "/data"), nombre);
var bloqueos = new Bloqueos(EnvInt("SMTP_INTENTOS_BLOQUEO", 5), TimeSpan.FromMinutes(EnvInt("SMTP_MINUTOS_BLOQUEO", 60)));

var protocolos = System.Security.Authentication.SslProtocols.Tls12 | System.Security.Authentication.SslProtocols.Tls13;
var opciones = new SmtpServerOptionsBuilder()
    .ServerName(nombre)
    .MaxMessageSize(EnvInt("SMTP_MAX_MB", 10) * 1024 * 1024, MaxMessageSizeHandling.Strict)
    .MaxAuthenticationAttempts(2)
    .MaxRetryCount(3)
    .CommandWaitTimeout(TimeSpan.FromSeconds(30));
if (puertoSsl > 0)
    opciones.Endpoint(e => e.Port(puertoSsl).IsSecure(true).Certificate(certificados).SupportedSslProtocols(protocolos)
        .AuthenticationRequired().AllowUnsecureAuthentication(false).SessionTimeout(TimeSpan.FromMinutes(2)));
if (puertoStartTls > 0)
    opciones.Endpoint(e => e.Port(puertoStartTls).Certificate(certificados).SupportedSslProtocols(protocolos)
        .AuthenticationRequired().AllowUnsecureAuthentication(false).SessionTimeout(TimeSpan.FromMinutes(2)));

var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
http.DefaultRequestHeaders.Add("X-Api-Key", claveBackend);

var servicios = new SrvProvider();
servicios.Add(new Autenticador(usuario, clave, bloqueos));
servicios.Add(new Entrega(http, Env("RECEPTOR_BACKEND_URL", "http://backend:5000/api/interno/camaras/correo")));

var servidor = new SmtpSrv(opciones.Build(), servicios);
servidor.SessionFaulted += (_, e) => Log.Info($"Sesión con error ({Ip(e.Context)}): {e.Exception.GetBaseException().Message}");

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };
AppDomain.CurrentDomain.ProcessExit += (_, _) => cts.Cancel();

Log.Info($"Receptor SMTP '{nombre}' escuchando en {(puertoSsl > 0 ? $"{puertoSsl} (SSL) " : "")}{(puertoStartTls > 0 ? $"{puertoStartTls} (STARTTLS)" : "")}; certificado: {certificados.Origen}");
try { await servidor.StartAsync(cts.Token); }
catch (OperationCanceledException) { }
Log.Info("Receptor detenido");
return 0;

static string Ip(ISessionContext c) =>
    c.Properties.TryGetValue(EndpointListener.RemoteEndPointKey, out var ep) && ep is IPEndPoint ip ? ip.Address.ToString() : "?";

static class Log
{
    static string Ahora => DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
    public static void Info(string m) => Console.WriteLine($"{Ahora} {m}");
    public static void Error(string m) => Console.Error.WriteLine($"{Ahora} ERROR {m}");
}

// Fallos de contraseña por IP: al llegar al límite la IP queda bloqueada un tiempo (ni con la contraseña correcta entra)
sealed class Bloqueos(int intentos, TimeSpan duracion)
{
    readonly ConcurrentDictionary<string, (int Fallos, DateTime Hasta)> porIp = new();

    public bool Bloqueada(string ip) => porIp.TryGetValue(ip, out var e) && e.Hasta > DateTime.UtcNow;

    public void Fallo(string ip)
    {
        var e = porIp.AddOrUpdate(ip, _ => (1, DateTime.MinValue),
            (_, v) => v.Hasta > DateTime.UtcNow ? v : (v.Fallos + 1, DateTime.MinValue));
        if (e.Fallos >= intentos && e.Hasta <= DateTime.UtcNow)
        {
            porIp[ip] = (0, DateTime.UtcNow + duracion);
            Log.Info($"IP {ip} bloqueada {duracion.TotalMinutes:0} min por {intentos} contraseñas fallidas");
        }
        // Limpieza: que el diccionario no crezca sin fin con IPs viejas
        if (porIp.Count > 10_000)
            foreach (var k in porIp.Where(x => x.Value.Hasta < DateTime.UtcNow && x.Value.Fallos < intentos).Select(x => x.Key).ToList())
                porIp.TryRemove(k, out _);
    }

    public void Exito(string ip) => porIp.TryRemove(ip, out _);
}

sealed class Autenticador(string usuario, string clave, Bloqueos bloqueos) : IUserAuthenticator
{
    static bool Igual(string a, string b) => CryptographicOperations.FixedTimeEquals(
        SHA256.HashData(Encoding.UTF8.GetBytes(a)), SHA256.HashData(Encoding.UTF8.GetBytes(b)));

    public async Task<bool> AuthenticateAsync(ISessionContext context, string user, string password, CancellationToken ct)
    {
        var ip = Ip(context);
        if (bloqueos.Bloqueada(ip)) { await Task.Delay(1000, ct); return false; }
        // Se comparan siempre los dos (sin cortocircuito) para no revelar cuál falló
        var ok = Igual(user ?? "", usuario) & Igual(password ?? "", clave);
        if (ok) { bloqueos.Exito(ip); return true; }
        bloqueos.Fallo(ip);
        Log.Info($"Contraseña fallida desde {ip} (usuario '{Recortar(user, 40)}')");
        await Task.Delay(1000, ct);     // frena los intentos por fuerza bruta
        return false;
    }

    static string Recortar(string? s, int n) => s is null ? "" : s.Length <= n ? s : s[..n];
    static string Ip(ISessionContext c) =>
        c.Properties.TryGetValue(EndpointListener.RemoteEndPointKey, out var ep) && ep is IPEndPoint ip ? ip.Address.ToString() : "?";
}

// Cada correo aceptado: se extrae el texto y, si trae un código de cámara, se entrega al backend
sealed partial class Entrega(HttpClient http, string url) : MessageStore
{
    [GeneratedRegex(@"CAM_MON_\d|(?<![A-Za-z0-9])PTE[_\- ]+[A-Za-z]", RegexOptions.IgnoreCase)]
    private static partial Regex RxCodigo();

    // 451: error temporal, la cámara puede reintentar (el backend no respondió)
    static readonly SmtpResponse ReintentarLuego = new((SmtpReplyCode)451, "Error temporal, intente mas tarde");

    public override async Task<SmtpResponse> SaveAsync(ISessionContext context, IMessageTransaction transaction,
        ReadOnlySequence<byte> buffer, CancellationToken ct)
    {
        MimeMessage msg;
        try
        {
            using var ms = new MemoryStream(buffer.ToArray());
            msg = await MimeMessage.LoadAsync(ms, ct);
        }
        catch (Exception ex) when (ex is FormatException or ParseException)
        {
            Log.Info($"Correo ilegible descartado: {ex.Message}");
            return SmtpResponse.Ok;
        }

        var texto = TextoCompleto(msg);
        if (!RxCodigo().IsMatch(texto))
        {
            Log.Info($"Correo sin código de cámara descartado (asunto '{msg.Subject}')");
            return SmtpResponse.Ok;
        }
        if (texto.Length > 64_000) texto = texto[..64_000];

        try
        {
            using var contenido = JsonContent.Create(new
            {
                texto,
                asunto = msg.Subject,
                remitente = msg.From.ToString(),
                fechaCorreoUtc = msg.Date == DateTimeOffset.MinValue ? (DateTime?)null : msg.Date.UtcDateTime,
            });
            await contenido.LoadIntoBufferAsync();     // con Content-Length (sin envío por partes)
            using var r = await http.PostAsync(url, contenido, ct);
            if (!r.IsSuccessStatusCode)
            {
                Log.Error($"El backend respondió {(int)r.StatusCode} al entregar un correo (asunto '{msg.Subject}')");
                return ReintentarLuego;
            }
            Log.Info($"Entregado: {await r.Content.ReadAsStringAsync(ct)}");
            return SmtpResponse.Ok;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            Log.Error($"No se pudo entregar al backend: {ex.Message}");
            return ReintentarLuego;
        }
    }

    // Igual que CamaraWorkerService.TextoCompleto del backend: cuerpo de texto, HTML y partes de texto o adjuntos chicos
    static string TextoCompleto(MimeMessage msg)
    {
        var partes = new List<string?> { msg.Subject, msg.TextBody, msg.HtmlBody };
        foreach (var p in msg.BodyParts.Concat(msg.Attachments).OfType<MimePart>())
        {
            if (p is TextPart t) { partes.Add(t.Text); continue; }
            if (p.Content?.Stream is not { } s || s.Length > 1_000_000) continue;    // imágenes grandes: no traen el código
            using var ms = new MemoryStream();
            p.Content.DecodeTo(ms);
            partes.Add(Encoding.UTF8.GetString(ms.ToArray()));
        }
        return string.Join("\n", partes.Where(t => !string.IsNullOrEmpty(t)).Distinct());
    }
}

// Certificado TLS: los PEM indicados (se recargan solos cuando cambian, ej. al renovar Let's Encrypt) o, si no hay,
// uno autofirmado que se guarda en SMTP_DATOS para que no cambie en cada reinicio.
sealed class Certificados : ICertificateFactory
{
    readonly string certPem, keyPem;
    X509Certificate2 actual;
    DateTime cargado;
    public string Origen { get; }

    public Certificados(string certPem, string keyPem, string carpeta, string nombre)
    {
        this.certPem = certPem; this.keyPem = keyPem;
        if (certPem != "" && keyPem != "" && File.Exists(certPem) && File.Exists(keyPem))
        {
            actual = CargarPem();
            Origen = $"PEM {certPem} ({actual.Subject}, vence {actual.NotAfter:yyyy-MM-dd})";
        }
        else
        {
            if (certPem != "") Log.Error($"No se encontró {certPem} o {keyPem}: se usa certificado autofirmado");
            actual = Autofirmado(carpeta, nombre);
            Origen = $"autofirmado ({actual.Subject}, vence {actual.NotAfter:yyyy-MM-dd})";
        }
    }

    public X509Certificate GetServerCertificate(ISessionContext sessionContext)
    {
        if (certPem != "" && File.Exists(certPem) && File.GetLastWriteTimeUtc(certPem) > cargado)
        {
            try { actual = CargarPem(); Log.Info($"Certificado recargado: vence {actual.NotAfter:yyyy-MM-dd}"); }
            catch (Exception ex) { Log.Error($"No se pudo recargar el certificado: {ex.Message}"); cargado = DateTime.UtcNow; }
        }
        return actual;
    }

    X509Certificate2 CargarPem()
    {
        cargado = DateTime.UtcNow;
        using var c = X509Certificate2.CreateFromPemFile(certPem, keyPem);
        return new X509Certificate2(c.Export(X509ContentType.Pkcs12));
    }

    static X509Certificate2 Autofirmado(string carpeta, string nombre)
    {
        var ruta = Path.Combine(carpeta, "smtp-autofirmado.pfx");
        if (File.Exists(ruta))
        {
            var c = new X509Certificate2(ruta);
            if (c.NotAfter > DateTime.Now.AddDays(30)) return c;
        }
        using var rsa = RSA.Create(2048);
        var req = new CertificateRequest($"CN={nombre}", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var san = new SubjectAlternativeNameBuilder();
        san.AddDnsName(nombre);
        req.CertificateExtensions.Add(san.Build());
        using var nuevo = req.CreateSelfSigned(DateTimeOffset.Now.AddDays(-1), DateTimeOffset.Now.AddYears(5));
        var bytes = nuevo.Export(X509ContentType.Pkcs12);
        try { Directory.CreateDirectory(carpeta); File.WriteAllBytes(ruta, bytes); }
        catch (Exception ex) { Log.Error($"No se pudo guardar el certificado autofirmado en {ruta}: {ex.Message}"); }
        return new X509Certificate2(bytes);
    }
}
