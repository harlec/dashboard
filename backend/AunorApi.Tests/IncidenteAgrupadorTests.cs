using AunorApi.Services;
using Xunit;
using static AunorApi.Services.IncidenteAgrupador;

namespace AunorApi.Tests;

public class IncidenteAgrupadorTests
{
    static readonly DateTime T = new(2026, 11, 27, 11, 24, 0);
    static readonly Dictionary<int, int> Totales = new() { [1] = 3, [2] = 4 };

    static Fila F(int id, int equipo, int via, int segundos) => new(id, equipo, via, T.AddSeconds(segundos));

    [Fact]
    public void Todos_los_equipos_de_la_via_forman_un_grupo_completo()
    {
        var g = Assert.Single(Agrupar([F(1, 10, 1, 0), F(2, 11, 1, 20), F(3, 12, 1, 70)], Totales));
        Assert.True(g.ViaCompleta);
        Assert.Equal(3, g.Filas.Count);
    }

    [Fact]
    public void Parte_de_la_via_agrupa_pero_no_es_completa()
    {
        var g = Assert.Single(Agrupar([F(1, 20, 2, 0), F(2, 21, 2, 5)], Totales));
        Assert.False(g.ViaCompleta);
        Assert.Equal((2, 4), (g.Equipos, g.EquiposTotal));
    }

    [Fact]
    public void Vias_distintas_no_se_mezclan()
    {
        var grupos = Agrupar([F(1, 10, 1, 0), F(2, 20, 2, 0)], Totales);
        Assert.Equal(2, grupos.Count);
    }

    [Fact]
    public void Fuera_de_la_ventana_es_otro_grupo_y_el_mas_reciente_va_primero()
    {
        var grupos = Agrupar([F(1, 10, 1, 0), F(2, 11, 1, 100), F(3, 12, 1, 200)], Totales);
        Assert.Equal(2, grupos.Count);                 // 200 s queda fuera: la ventana no se encadena
        Assert.Equal(3, grupos[0].Filas.Single().Id);
    }

    [Fact]
    public void El_mismo_equipo_que_vuelve_a_caer_es_otro_evento()
    {
        var grupos = Agrupar([F(1, 10, 1, 0), F(2, 10, 1, 40)], Totales);
        Assert.Equal(2, grupos.Count);
        Assert.All(grupos, g => Assert.False(g.ViaCompleta));
    }

    [Fact]
    public void Una_via_de_un_solo_equipo_no_se_marca_como_completa()
    {
        var g = Assert.Single(Agrupar([F(1, 30, 3, 0)], new Dictionary<int, int> { [3] = 1 }));
        Assert.False(g.ViaCompleta);
    }
}
