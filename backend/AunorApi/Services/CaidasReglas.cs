namespace AunorApi.Services;

// Historial de caídas de los equipos ITS que reportan solos (postes SOS por SMS, cámaras por correo), para analizar
// patrones después. Se calcula a partir del registro de cada reporte (PosteSosSms, camaras_correos), así que se puede
// recalcular hacia atrás. Caída = más de un umbral (90 min) entre dos reportes seguidos del equipo:
//   Inicio = último reporte antes del silencio · Fin = primer reporte después (null mientras siga).
//
// Tipo: separa las caídas del equipo de los silencios de nuestro lado, para que no ensucien los patrones.
//   Real          el equipo dejó de reportar mientras los demás de su grupo sí reportaban
//   FallaLectura  todo el grupo calló a la vez: falló la recepción (el celular que reenvía los SMS, el límite diario de
//                 Gmail, Sigma apagado...), no el equipo
//   SoloSms       (postes SOS) contestó la llamada de verificación durante el silencio: el poste estaba disponible y lo
//                 que falló fue el SMS (p. ej. postes que no mandan SMS de noche)
//   Mantenimiento lo marca una persona; el cálculo automático no lo pisa
public static class CaidasReglas
{
    public const string Real = "Real", FallaLectura = "FallaLectura", SoloSms = "SoloSms", Mantenimiento = "Mantenimiento";
    public static readonly string[] Tipos = [Real, FallaLectura, SoloSms, Mantenimiento];

    // Los equipos reportan cada 60 min. Se mira la hora que sigue al momento en que este equipo debía volver a reportar
    // (55 min después de su último reporte): si en esa hora ningún otro equipo del grupo reportó, la recepción estaba
    // caída. Se mira esa hora y no todo el silencio porque, al volver la recepción, los demás pueden reportar antes que
    // este equipo, y eso no prueba que el equipo estuviera caído.
    public const int MargenInicioMin = 55, VentanaMin = 60, MargenFinMin = 5;

    public static bool EsAutomatico(string? tipo) => tipo is null or Real or FallaLectura or SoloSms;

    // Nota manual de la causa: sin espacios sobrantes y a lo más 500 caracteres
    public static string? Motivo(string? m)
    {
        var t = m?.Trim();
        return string.IsNullOrEmpty(t) ? null : t.Length > 500 ? t[..500] : t;
    }

    // También es real si la recepción volvió (los demás reportan de nuevo) y el equipo siguió callado más de un periodo:
    // p. ej. una cámara que dejó de mandar justo cuando Gmail cortó por el límite diario y ya no volvió.
    // reportesDelGrupo: ordenados; pueden incluir los del propio equipo (dentro de su silencio no tiene ninguno)
    public static string Tipo(DateTime inicio, DateTime finOAhora, DateTime[] reportesDelGrupo)
    {
        var desde = inicio.AddMinutes(MargenInicioMin);
        var hasta = Min(desde.AddMinutes(VentanaMin), finOAhora.AddMinutes(-MargenFinMin));
        var volvioHace = finOAhora.AddMinutes(-(VentanaMin + MargenFinMin));
        var i = Array.BinarySearch(reportesDelGrupo, desde);
        i = i >= 0 ? i + 1 : ~i;                                       // primer reporte posterior a "desde"
        while (i < reportesDelGrupo.Length && reportesDelGrupo[i] == desde) i++;
        return i < reportesDelGrupo.Length && reportesDelGrupo[i] < Max(hasta, volvioHace) ? Real : FallaLectura;
    }

    static DateTime Min(DateTime a, DateTime b) => a < b ? a : b;
    static DateTime Max(DateTime a, DateTime b) => a > b ? a : b;

    public readonly record struct Hueco(DateTime Inicio, DateTime? Fin);

    // Silencios de más de umbralMin en los reportes de un equipo. El último queda abierto (Fin null) si ya pasó el umbral.
    public static List<Hueco> Huecos(IEnumerable<DateTime> reportes, int umbralMin, DateTime ahora, bool abrirUltimo = true)
    {
        var r = reportes.Distinct().Order().ToList();
        var res = new List<Hueco>();
        for (var i = 1; i < r.Count; i++)
            if ((r[i] - r[i - 1]).TotalMinutes > umbralMin) res.Add(new(r[i - 1], r[i]));
        if (abrirUltimo && r.Count > 0 && (ahora - r[^1]).TotalMinutes > umbralMin) res.Add(new(r[^1], null));
        return res;
    }

    public readonly record struct Reporte(string Grupo, string Equipo, DateTime Fecha);
    public readonly record struct Caida(string Grupo, string Equipo, DateTime Inicio, DateTime? Fin, string Tipo);

    // Caídas de cada equipo según sus reportes; el tipo se decide con los reportes de su mismo grupo.
    // puedeAbrir(grupo, equipo) = false: no se abre caída en curso (equipo dado de baja, o no se pudo leer la fuente).
    public static List<Caida> Calcular(IEnumerable<Reporte> reportes, int umbralMin, DateTime ahora, Func<string, string, bool> puedeAbrir)
    {
        var res = new List<Caida>();
        foreach (var grupo in reportes.GroupBy(r => r.Grupo))
        {
            var delGrupo = grupo.Select(r => r.Fecha).Order().ToArray();
            foreach (var equipo in grupo.GroupBy(r => r.Equipo))
                foreach (var h in Huecos(equipo.Select(r => r.Fecha), umbralMin, ahora, puedeAbrir(grupo.Key, equipo.Key)))
                    res.Add(new(grupo.Key, equipo.Key, h.Inicio, h.Fin, Tipo(h.Inicio, h.Fin ?? ahora, delGrupo)));
        }
        return res;
    }
}
