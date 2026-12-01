using AunorApi.DTOs;

namespace AunorApi.Services;

// Agrupa para el historial las caídas de una misma vía que empezaron juntas, de modo que se
// puedan etiquetar de una vez. Lógica pura (sin base de datos) para poder probarla.
// No tiene relación con IncidenteGrupo, que solo sirve para los mensajes de Telegram.
public static class IncidenteAgrupador
{
    // Los equipos de una vía no se detectan en el mismo segundo: el barrido de ping los reparte.
    public static readonly TimeSpan Ventana = TimeSpan.FromMinutes(2);

    public record Fila(int Id, int EquipoId, int ViaId, DateTime Inicio);
    public record Grupo(int ViaId, IReadOnlyList<Fila> Filas, int Equipos, int EquiposTotal)
    {
        public bool ViaCompleta => EquiposTotal >= 2 && Equipos >= EquiposTotal;
        public DateTime Inicio => Filas.Min(f => f.Inicio);
    }

    /// <param name="equiposPorVia">Equipos monitoreados de cada vía.</param>
    public static List<Grupo> Agrupar(IEnumerable<Fila> filas, IReadOnlyDictionary<int, int> equiposPorVia)
    {
        var grupos = new List<Grupo>();
        foreach (var via in filas.GroupBy(f => f.ViaId))
        {
            var actual = new List<Fila>();
            var equipos = new HashSet<int>();

            void Cerrar()
            {
                if (actual.Count == 0) return;
                var total = Math.Max(equiposPorVia.GetValueOrDefault(via.Key), equipos.Count);
                grupos.Add(new Grupo(via.Key, actual.ToList(), equipos.Count, total));
                actual.Clear(); equipos.Clear();
            }

            foreach (var f in via.OrderBy(f => f.Inicio).ThenBy(f => f.Id))
            {
                // La ventana se mide desde la primera caída del grupo (no se encadena), y un
                // equipo que vuelve a caer abre otro grupo: son dos eventos distintos.
                if (actual.Count > 0 && (f.Inicio - actual[0].Inicio > Ventana || equipos.Contains(f.EquipoId)))
                    Cerrar();
                actual.Add(f); equipos.Add(f.EquipoId);
            }
            Cerrar();
        }
        return grupos.OrderByDescending(g => g.Inicio).ThenByDescending(g => g.Filas[0].Id).ToList();
    }
}
