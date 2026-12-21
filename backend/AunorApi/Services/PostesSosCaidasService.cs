using AunorApi.Data;
using AunorApi.Models;
using Microsoft.EntityFrameworkCore;
using C = AunorApi.Services.CaidasReglas;

namespace AunorApi.Services;

// Historial de caídas de los postes SOS (PosteSosCaida), calculado a partir de cada SMS guardado en PosteSosSms.
// Al arrancar recalcula toda la historia (así se rellenan los días anteriores al despliegue y se aplica cualquier cambio
// de regla); después, cada 5 min, los últimos 2 días y desde la caída abierta más antigua.
public class PostesSosCaidasService(IServiceScopeFactory scopes, IConfiguration config, ILogger<PostesSosCaidasService> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        try { await Task.Delay(TimeSpan.FromMinutes(1), ct); } catch (OperationCanceledException) { return; }
        var completo = true;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                using var scope = scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var o = config.GetSection("PostesSos").Get<PostesSosOpciones>() ?? new();
                var r = await SincronizarAsync(db, o.UmbralCaidaMin, DateTime.Now, completo, ct);
                if (r.Nuevas + r.Cerradas > 0)
                    log.LogInformation("Postes SOS: {Nuevas} caída(s) nueva(s), {Cerradas} cerrada(s)", r.Nuevas, r.Cerradas);
                completo = false;
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex) { log.LogError(ex, "Postes SOS: error calculando caídas"); }

            try { await Task.Delay(TimeSpan.FromMinutes(5), ct); } catch (OperationCanceledException) { break; }
        }
    }

    public readonly record struct Resultado(int Nuevas, int Cerradas);

    public static async Task<Resultado> SincronizarAsync(AppDbContext db, int umbralMin, DateTime ahora, bool completo, CancellationToken ct = default)
    {
        var abiertas = await db.PostesSosCaidas.Where(c => c.Fin == null).Select(c => c.Inicio).ToListAsync(ct);
        var desde = completo ? DateTime.MinValue : abiertas.Append(ahora.AddDays(-2)).Min();

        var sms = await db.PostesSosSms.AsNoTracking().Where(x => x.Fecha >= desde).ToListAsync(ct);
        var llamadas = await db.PostesSosLlamadas.AsNoTracking().Where(x => x.Fecha >= desde).ToListAsync(ct);
        var activos = (await db.PostesSos.AsNoTracking().Where(p => p.Activo).Select(p => p.Numero).ToListAsync(ct)).ToHashSet();
        var calculadas = Calcular(sms, llamadas, activos, umbralMin, ahora);

        var existentes = (await db.PostesSosCaidas.Where(c => c.Fin == null || c.Inicio >= desde).ToListAsync(ct))
            .ToDictionary(c => (c.PosteNumero, c.Inicio));
        int nuevas = 0, cerradas = 0;
        foreach (var c in calculadas)
        {
            if (existentes.Remove((c.PosteNumero, c.Inicio), out var e))
            {
                if (e.Fin is null && c.Fin is not null) cerradas++;
                if (Actualizar(e, c)) e.Actualizado = ahora;
            }
            else
            {
                c.Actualizado = ahora;
                db.PostesSosCaidas.Add(c);
                nuevas++;
            }
        }
        // Caída abierta que ya no sale en el cálculo: el poste se dio de baja
        db.PostesSosCaidas.RemoveRange(existentes.Values.Where(e => e.Fin is null));
        await db.SaveChangesAsync(ct);
        return new(nuevas, cerradas);
    }

    // Copia lo calculado sobre lo guardado; el tipo solo si no lo puso una persona (Mantenimiento). true si cambió algo.
    static bool Actualizar(PosteSosCaida e, PosteSosCaida c)
    {
        var tipo = C.EsAutomatico(e.Tipo) ? c.Tipo : e.Tipo;
        var cambio = e.Fin != c.Fin || e.Tipo != tipo || e.SenalInicio != c.SenalInicio || e.BateriaInicio != c.BateriaInicio
            || e.SenalFin != c.SenalFin || e.BateriaFin != c.BateriaFin || e.BatMinFin != c.BatMinFin
            || e.LlamadasContestadas != c.LlamadasContestadas || e.LlamadasSinRespuesta != c.LlamadasSinRespuesta;
        if (!cambio) return false;
        e.Fin = c.Fin; e.Tipo = tipo;
        e.SenalInicio = c.SenalInicio; e.BateriaInicio = c.BateriaInicio;
        e.SenalFin = c.SenalFin; e.BateriaFin = c.BateriaFin; e.BatMinFin = c.BatMinFin;
        e.LlamadasContestadas = c.LlamadasContestadas; e.LlamadasSinRespuesta = c.LlamadasSinRespuesta;
        return true;
    }

    // Lógica pura: caídas de cada poste según sus SMS. Solo un poste activo puede quedar con una caída abierta.
    // Todos los postes son un solo grupo: llegan por el mismo celular.
    public static List<PosteSosCaida> Calcular(IReadOnlyCollection<PosteSosSms> sms, IReadOnlyCollection<PosteSosLlamada> llamadas,
        IReadOnlySet<int> activos, int umbralMin, DateTime ahora)
    {
        var smsPorPoste = sms.GroupBy(s => s.PosteNumero)
            .ToDictionary(g => g.Key, g => g.GroupBy(s => s.Fecha).ToDictionary(x => x.Key, x => x.First()));
        var llamadasPorPoste = llamadas.ToLookup(l => l.PosteNumero);
        var reportes = sms.Select(s => new C.Reporte("sos", s.PosteNumero.ToString(), s.Fecha));
        return C.Calcular(reportes, umbralMin, ahora, (_, poste) => activos.Contains(int.Parse(poste)))
            .Select(c =>
            {
                var numero = int.Parse(c.Equipo);
                var antes = smsPorPoste[numero][c.Inicio];
                var despues = c.Fin is { } f ? smsPorPoste[numero][f] : null;
                var hasta = c.Fin ?? ahora;
                var durante = llamadasPorPoste[numero].Where(l => l.Fecha > c.Inicio && l.Fecha < hasta).ToList();
                var contestadas = durante.Count(l => l.Ok);
                return new PosteSosCaida
                {
                    PosteNumero = numero, Inicio = c.Inicio, Fin = c.Fin,
                    Tipo = c.Tipo == C.Real && contestadas > 0 ? C.SoloSms : c.Tipo,
                    SenalInicio = antes.Senal, BateriaInicio = antes.Bateria,
                    SenalFin = despues?.Senal, BateriaFin = despues?.Bateria, BatMinFin = despues?.BatMin,
                    LlamadasContestadas = contestadas, LlamadasSinRespuesta = durante.Count(l => !l.Ok),
                };
            }).ToList();
    }
}
