using AunorApi.Data;
using Microsoft.EntityFrameworkCore;

namespace AunorApi.Services;

// Pantalla "Análisis de caídas": junta en un solo formato (hora de Lima) las caídas de los postes SOS, las cámaras por
// correo y los equipos de peaje, y saca patrones: disponibilidad, equipos reincidentes, caídas por hora y día de la
// semana, y caídas simultáneas (varios equipos a la vez apuntan a una causa común: energía, enlace...).
// La disponibilidad de cada sistema se mide desde que hay datos de él (los postes SOS guardan SMS desde el 15/12/2026,
// las cámaras guardan cada correo desde el 21/12/2026): antes de eso no se sabe si estuvo caído.
public static class AnalisisCaidas
{
    public const string PostesSos = "Postes SOS", CamMonitoreo = "Cámaras monitoreo", CamPuentes = "Cámaras puentes", Peaje = "Equipos de peaje";
    public static readonly string[] Sistemas = [PostesSos, CamMonitoreo, CamPuentes, Peaje];

    // Fuente + Id: de qué tabla viene, para corregir el tipo desde la pantalla ("sos" y "camara" tienen endpoint)
    public record Caida(string Sistema, string Equipo, string? Ubicacion, DateTime Inicio, DateTime? Fin, string Tipo, string? Motivo,
        string Fuente, long Id);

    // Cuántos equipos vigila cada sistema y desde cuándo hay datos de él
    public record Sistema(string Nombre, int Equipos, DateTime? DatosDesde);

    // ─────────────────────────── Carga ───────────────────────────
    public static async Task<(List<Caida> Caidas, List<Sistema> Sistemas)> CargarAsync(AppDbContext db, DateTime desde, DateTime hasta,
        CancellationToken ct = default)
    {
        var lima = CamaraWorkerService.ZonaLima();
        DateTime ALima(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), lima);
        DateTime AUtc(DateTime local) => TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), lima);
        DateTime desdeUtc = AUtc(desde), hastaUtc = AUtc(hasta);

        var caidas = new List<Caida>();
        caidas.AddRange((await db.PostesSosCaidas.AsNoTracking().Where(c => c.Inicio < hasta && (c.Fin == null || c.Fin > desde)).ToListAsync(ct))
            .Select(c => new Caida(PostesSos, $"Poste {c.PosteNumero}", null, c.Inicio, c.Fin, c.Tipo, c.Motivo, "sos", c.Id)));
        caidas.AddRange((await db.CamarasCaidas.AsNoTracking().Where(c => c.Inicio < hastaUtc && (c.Fin == null || c.Fin > desdeUtc)).ToListAsync(ct))
            .Select(c => new Caida(c.Grupo == "puentes" ? CamPuentes : CamMonitoreo, c.Grupo == "puentes" ? "PTE_" + c.Camara : "CAM_MON_" + c.Camara,
                null, ALima(c.Inicio), c.Fin is { } f ? ALima(f) : null, c.Tipo, c.Motivo, "camara", c.Id)));
        caidas.AddRange(await db.Incidentes.AsNoTracking().Where(c => c.Inicio < hasta && (c.Fin == null || c.Fin > desde))
            .Select(c => new Caida(Peaje, c.Equipo.Nombre, c.Equipo.Via.Estacion.Nombre + " · Vía " + c.Equipo.Via.Numero,
                c.Inicio, c.Fin, c.Tipo, c.Motivo, "incidente", c.Id)).ToListAsync(ct));

        var smsDesde = await db.PostesSosSms.MinAsync(x => (DateTime?)x.Fecha, ct);
        var correosDesde = await db.CamarasCorreos.GroupBy(x => x.Grupo).Select(g => new { g.Key, Min = g.Min(x => x.Fecha) }).ToListAsync(ct);
        DateTime? CorreosDesde(string grupo) => correosDesde.FirstOrDefault(x => x.Key == grupo) is { } x ? ALima(x.Min) : null;
        var sistemas = new List<Sistema>
        {
            new(PostesSos, await db.PostesSos.CountAsync(p => p.Activo, ct), smsDesde),
            new(CamMonitoreo, await db.CamarasHeartbeat.CountAsync(h => h.UltimoEmail != null, ct), CorreosDesde("monitoreo")),
            new(CamPuentes, await db.CamarasPuentesHeartbeat.CountAsync(h => h.UltimoEmail != null, ct), CorreosDesde("puentes")),
            new(Peaje, await db.Equipos.CountAsync(e => e.Activo && e.Monitorear, ct), null),   // ping continuo: todo el periodo
        };
        return (caidas, sistemas);
    }

    // ─────────────────────────── Análisis (lógica pura) ───────────────────────────
    public record ResumenSistema(string Sistema, int Equipos, DateTime Desde, int Caidas, int EquiposAfectados, int EnCurso,
        double HorasCaidas, double? DisponibilidadPct, double? MttrMin, double? MtbfHoras);
    public record Dia(DateTime Fecha, Dictionary<string, double> Horas);
    public record Reincidente(string Sistema, string Equipo, string? Ubicacion, int Caidas, double HorasCaidas, double? DisponibilidadPct,
        double? MttrMin, DateTime Ultima, bool EnCurso);
    public record Simultanea(DateTime Inicio, int Equipos, List<string> Sistemas, List<string> Nombres);
    public record Resultado(DateTime Desde, DateTime Hasta, List<ResumenSistema> Resumen, int[][] PorHoraDia, List<Dia> PorDia,
        List<Reincidente> Reincidentes, List<Simultanea> Simultaneas, Dictionary<string, int> Tipos);

    public const int VentanaSimultaneaMin = 10, MinEquiposSimultanea = 3;

    public static Resultado Analizar(IReadOnlyList<Caida> todas, IReadOnlyList<Sistema> sistemas, DateTime desde, DateTime hasta,
        DateTime ahora, IReadOnlySet<string> tipos)
    {
        var fin = Min(hasta, ahora);
        var caidas = todas.Where(c => tipos.Contains(c.Tipo)).ToList();
        // Inicio efectivo de cada sistema: desde que hay datos
        var inicioDe = sistemas.ToDictionary(s => s.Nombre, s => s.DatosDesde is { } d && d > desde ? d : desde);
        double PeriodoMin(string sistema) => Math.Max(0, (fin - inicioDe.GetValueOrDefault(sistema, desde)).TotalMinutes);
        double MinutosEn(Caida c, DateTime a, DateTime b) => Math.Max(0, (Min(c.Fin ?? ahora, b) - Max(c.Inicio, a)).TotalMinutes);
        double Minutos(Caida c) => MinutosEn(c, inicioDe.GetValueOrDefault(c.Sistema, desde), fin);
        // Tiempo medio de recuperación: duración completa de las caídas ya cerradas
        static double? Mttr(IEnumerable<Caida> cs)
        {
            var d = cs.Where(c => c.Fin is not null).Select(c => (c.Fin!.Value - c.Inicio).TotalMinutes).ToList();
            return d.Count == 0 ? null : Math.Round(d.Average(), 1);
        }

        var resumen = sistemas.Select(s =>
        {
            var cs = caidas.Where(c => c.Sistema == s.Nombre).ToList();
            var minutos = cs.Sum(Minutos);
            var posible = s.Equipos * PeriodoMin(s.Nombre);
            return new ResumenSistema(s.Nombre, s.Equipos, inicioDe[s.Nombre], cs.Count, cs.Select(c => c.Equipo).Distinct().Count(),
                cs.Count(c => c.Fin is null), Math.Round(minutos / 60, 1),
                posible > 0 ? Math.Round(100 - minutos / posible * 100, 2) : null, Mttr(cs),
                cs.Count > 0 && posible > 0 ? Math.Round((posible - minutos) / cs.Count / 60, 1) : null);
        }).ToList();

        // Inicios de caída por día de la semana (0 = lunes) y hora
        var porHoraDia = Enumerable.Range(0, 7).Select(_ => new int[24]).ToArray();
        var inicios = caidas.Where(c => c.Inicio >= inicioDe.GetValueOrDefault(c.Sistema, desde) && c.Inicio < fin).ToList();
        foreach (var c in inicios) porHoraDia[((int)c.Inicio.DayOfWeek + 6) % 7][c.Inicio.Hour]++;

        // Horas caídas por día y sistema. Un sistema sin datos ese día no sale (no es lo mismo que 0 h)
        var porDia = new List<Dia>();
        for (var d = desde.Date; d < fin; d = d.AddDays(1))
        {
            DateTime a = d, b = d.AddDays(1);
            porDia.Add(new Dia(d, sistemas.Where(s => Min(b, fin) > Max(a, inicioDe[s.Nombre])).ToDictionary(s => s.Nombre,
                s => Math.Round(caidas.Where(c => c.Sistema == s.Nombre).Sum(c => MinutosEn(c, Max(a, inicioDe[s.Nombre]), Min(b, fin))) / 60, 2))));
        }

        var reincidentes = caidas.GroupBy(c => (c.Sistema, c.Equipo)).Select(g =>
        {
            var minutos = g.Sum(Minutos);
            var periodo = PeriodoMin(g.Key.Sistema);
            return new Reincidente(g.Key.Sistema, g.Key.Equipo, g.First().Ubicacion, g.Count(), Math.Round(minutos / 60, 1),
                periodo > 0 ? Math.Round(100 - minutos / periodo * 100, 2) : null, Mttr(g), g.Max(c => c.Inicio), g.Any(c => c.Fin is null));
        }).OrderByDescending(r => r.Caidas).ThenByDescending(r => r.HorasCaidas).Take(20).ToList();

        return new Resultado(desde, fin, resumen, porHoraDia, porDia, reincidentes, Simultaneas(inicios),
            todas.GroupBy(c => c.Tipo).OrderByDescending(g => g.Count()).ToDictionary(g => g.Key, g => g.Count()));
    }

    // Grupos de caídas que empiezan dentro de VentanaSimultaneaMin desde la primera del grupo, con al menos
    // MinEquiposSimultanea equipos distintos
    public static List<Simultanea> Simultaneas(IEnumerable<Caida> caidas)
    {
        var res = new List<Simultanea>();
        var grupo = new List<Caida>();
        void Cerrar()
        {
            var equipos = grupo.Select(c => (c.Sistema, c.Equipo)).Distinct().ToList();
            if (equipos.Count >= MinEquiposSimultanea)
                res.Add(new Simultanea(grupo[0].Inicio, equipos.Count, equipos.Select(e => e.Sistema).Distinct().ToList(),
                    equipos.Select(e => e.Equipo).Take(8).ToList()));
            grupo.Clear();
        }
        foreach (var c in caidas.OrderBy(c => c.Inicio))
        {
            if (grupo.Count > 0 && (c.Inicio - grupo[0].Inicio).TotalMinutes > VentanaSimultaneaMin) Cerrar();
            grupo.Add(c);
        }
        if (grupo.Count > 0) Cerrar();
        return res.OrderByDescending(s => s.Equipos).ThenByDescending(s => s.Inicio).Take(15).ToList();
    }

    static DateTime Min(DateTime a, DateTime b) => a < b ? a : b;
    static DateTime Max(DateTime a, DateTime b) => a > b ? a : b;
}
