using System.Globalization;
using System.Text.RegularExpressions;
using AunorApi.Models;

namespace AunorApi.Services;

public enum PosteEstado { Activo, ActivoSinSms, SinComunicacion, NoConfirmado, Verificando }

// Parámetros (sección "PostesSos" de appsettings). UmbralSinSmsMin debe ser mayor que el periodo real del heartbeat.
public class PostesSosOpciones
{
    public int UmbralSinSmsMin { get; set; } = 90;         // los postes reportan cada 60 min
    public int MaxIntentos { get; set; } = 2;
    public int ReintentoFalloMin { get; set; } = 5;
    public int RecheckFalloMin { get; set; } = 30;
    public int RecheckOkMin { get; set; } = 60;
    public int DuracionMinOkSeg { get; set; } = 5;
    public int DuracionMaxPosteSeg { get; set; } = 7;        // una llamada "contestada" más larga puede ser el buzón de voz
    public int HorasNoConfirmadoARojo { get; set; } = 6;
    public int MaxPorCiclo { get; set; } = 8;
}

public readonly record struct LecturaSms(int? Poste, int? Senal, decimal? Bateria, decimal? BatMax = null, decimal? BatMin = null);

// Lógica pura (sin base de datos ni reloj) para poder probarla con tiempos arbitrarios
public static partial class PostesSosReglas
{
    [GeneratedRegex(@"Poste:\s*(\d{1,4})", RegexOptions.IgnoreCase)] private static partial Regex RxPoste();
    [GeneratedRegex(@"Sgn:\s*(\d{1,3})", RegexOptions.IgnoreCase)] private static partial Regex RxSenal();
    [GeneratedRegex(@"\bBat:\s*(\d+(?:[.,]\d+)?)", RegexOptions.IgnoreCase)] private static partial Regex RxBateria();

    // De "BatMax:14.5v - 03/11/26 - 12:03:15" solo se toma el voltaje; la fecha y hora se ignoran
    [GeneratedRegex(@"\bBatMax:\s*(\d{1,3}(?:[.,]\d+)?)", RegexOptions.IgnoreCase)] private static partial Regex RxBatMax();
    [GeneratedRegex(@"\bBatMin:\s*(\d{1,3}(?:[.,]\d+)?)", RegexOptions.IgnoreCase)] private static partial Regex RxBatMin();

    static decimal? Voltaje(Regex rx, string texto) => rx.Match(texto) is { Success: true } m
        && decimal.TryParse(m.Groups[1].Value.Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var v)
        ? Math.Round(v, 1) : null;

    // El SMS puede llegar con saltos de línea reales o con el texto literal "\n"
    public static string NormalizarSaltos(string mensaje) =>
        mensaje.Replace("\\r\\n", "\n").Replace("\\n", "\n").Replace("\\r", "\n").Replace("\r\n", "\n").Replace('\r', '\n');

    // Regex tolerantes: no dependen del número de línea. BatMax/BatMin no coinciden con "Bat:".
    public static LecturaSms Parsear(string mensaje)
    {
        var texto = NormalizarSaltos(mensaje);
        int? poste = RxPoste().Match(texto) is { Success: true } p ? int.Parse(p.Groups[1].Value) : null;
        int? senal = RxSenal().Match(texto) is { Success: true } s ? int.Parse(s.Groups[1].Value) : null;
        return new(poste, senal, Voltaje(RxBateria(), texto), Voltaje(RxBatMax(), texto), Voltaje(RxBatMin(), texto));
    }

    // Últimos 9 dígitos del teléfono; null si no hay al menos 9
    public static string? Ultimos9(string? telefono)
    {
        var d = new string((telefono ?? "").Where(char.IsDigit).ToArray());
        return d.Length >= 9 ? d[^9..] : null;
    }

    public static string? NumeroParaLlamar(PosteSos p) => Ultimos9(p.NumeroLlamada) ?? Ultimos9(p.TelefonoSms);

    static double? Min(DateTime? desde, DateTime ahora) => desde is { } d ? (ahora - d).TotalMinutes : null;

    public static bool RequiereLlamada(PosteSos p, DateTime ahora, PostesSosOpciones o)
    {
        if (NumeroParaLlamar(p) is null) return false;
        var sinSms = Min(p.UltimoSms, ahora);
        var desde = Min(p.LlamadaFecha, ahora);
        if (sinSms <= o.UmbralSinSmsMin) return false;                 // el SMS está al día
        if (desde is null) return true;                                // nunca se le ha llamado
        if (sinSms is not null && desde > sinSms) return true;         // la llamada es anterior al último SMS
        if (p.LlamadaOk == true) return desde >= o.RecheckOkMin;
        if (p.LlamadaIntentos < o.MaxIntentos) return desde >= o.ReintentoFalloMin;
        return desde >= o.RecheckFalloMin;
    }

    public static PosteEstado Estado(PosteSos p, DateTime ahora, PostesSosOpciones o)
    {
        var sinSms = Min(p.UltimoSms, ahora);
        var desde = Min(p.LlamadaFecha, ahora);
        if (sinSms <= o.UmbralSinSmsMin) return PosteEstado.Activo;
        if (desde is null || (sinSms is not null && desde > sinSms)) return PosteEstado.Verificando;
        if (FalloConfirmado(p, ahora, o) || NoConfirmadoVencido(p, ahora, o)) return PosteEstado.SinComunicacion;
        if (p.LlamadaOk == true && desde <= o.RecheckOkMin + 15)
            return EsPosibleBuzon(p.LlamadaDuracionSeg, o) ? PosteEstado.NoConfirmado : PosteEstado.ActivoSinSms;
        return PosteEstado.Verificando;
    }

    public static bool EsPosibleBuzon(int? duracionSeg, PostesSosOpciones o) => duracionSeg > o.DuracionMaxPosteSeg;

    // Rojo "probable": no hubo fallos de llamada que lo confirmen, solo demasiado tiempo sin salir de la duda del buzón
    public static bool SinComunicacionProbable(PosteSos p, DateTime ahora, PostesSosOpciones o) =>
        Estado(p, ahora, o) == PosteEstado.SinComunicacion && !FalloConfirmado(p, ahora, o);

    static bool FalloConfirmado(PosteSos p, DateTime ahora, PostesSosOpciones o) =>
        p.LlamadaOk != true && p.LlamadaIntentos >= o.MaxIntentos && Min(p.LlamadaFecha, ahora) <= o.RecheckFalloMin + 15;

    // Inicio de la racha "posible buzón" vigente: un SMS posterior la anula
    static DateTime? NoConfirmadoVigente(PosteSos p) =>
        p.NoConfirmadoDesde is { } d && (p.UltimoSms is null || d > p.UltimoSms) ? d : null;

    static bool NoConfirmadoVencido(PosteSos p, DateTime ahora, PostesSosOpciones o) =>
        Min(NoConfirmadoVigente(p), ahora) > o.HorasNoConfirmadoARojo * 60;

    // Aplica el resultado de una llamada. La racha empieza con la primera llamada larga, la borra una llamada en el rango
    // del poste (o un SMS) y los fallos no la tocan: no prueban que el poste esté vivo.
    public static void RegistrarLlamada(PosteSos p, int segundos, DateTime ahora, PostesSosOpciones o)
    {
        var ok = segundos >= o.DuracionMinOkSeg;
        if (ok) p.NoConfirmadoDesde = EsPosibleBuzon(segundos, o) ? NoConfirmadoVigente(p) ?? ahora : null;
        p.LlamadaFecha = ahora; p.LlamadaOk = ok; p.LlamadaDuracionSeg = segundos;
        p.LlamadaIntentos = ok ? (byte)0 : (byte)Math.Min(p.LlamadaIntentos + 1, byte.MaxValue);
    }

    public static string Codigo(PosteEstado e) => e switch
    {
        PosteEstado.Activo => "ACTIVO",
        PosteEstado.ActivoSinSms => "ACTIVO_SIN_SMS",
        PosteEstado.SinComunicacion => "SIN_COMUNICACION",
        PosteEstado.NoConfirmado => "NO_CONFIRMADO",
        _ => "VERIFICANDO",
    };
}
