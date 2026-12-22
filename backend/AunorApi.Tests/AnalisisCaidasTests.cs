using AunorApi.Services;
using Xunit;
using A = AunorApi.Services.AnalisisCaidas;
using C = AunorApi.Services.CaidasReglas;

namespace AunorApi.Tests;

public class AnalisisCaidasTests
{
    // Lunes 14/12/2026 00:00 a lunes 21/12/2026 00:00: 7 días
    static readonly DateTime Desde = new(2026, 12, 14), Hasta = new(2026, 12, 21);
    static readonly HashSet<string> SoloReales = [C.Real];

    static A.Caida Caida(string sistema, string equipo, DateTime inicio, double horas, string tipo = C.Real) =>
        new(sistema, equipo, null, inicio, inicio.AddHours(horas), tipo, null, "sos", 0);

    [Fact]
    public void La_disponibilidad_se_mide_desde_que_hay_datos_del_sistema()
    {
        // 10 postes con datos desde el miércoles 16 (5 días = 7200 min c/u); un poste cayó 12 h
        var sistemas = new List<A.Sistema> { new(A.PostesSos, 10, new DateTime(2026, 12, 16)) };
        var caidas = new[] { Caida(A.PostesSos, "Poste 3", new DateTime(2026, 12, 17, 23, 0, 0), 12) };
        var r = A.Analizar(caidas, sistemas, Desde, Hasta, Hasta.AddDays(1), SoloReales);

        var s = Assert.Single(r.Resumen);
        Assert.Equal((1, 1, 12.0), (s.Caidas, s.EquiposAfectados, s.HorasCaidas));
        Assert.Equal(Math.Round(100 - 720.0 / (10 * 7200) * 100, 2), s.DisponibilidadPct);
        Assert.Equal(720, s.MttrMin);
        Assert.Equal(new DateTime(2026, 12, 16), s.Desde);
        // Antes del 16 no hay datos: esos días no traen el sistema (no es lo mismo que 0 h)
        Assert.False(r.PorDia[0].Horas.ContainsKey(A.PostesSos));
        Assert.Equal(1.0, r.PorDia[3].Horas[A.PostesSos]);                // jueves 17: de 23:00 a 24:00
        Assert.Equal(11.0, r.PorDia[4].Horas[A.PostesSos]);               // viernes 18: hasta las 11:00
    }

    [Fact]
    public void Solo_cuentan_los_tipos_elegidos()
    {
        var sistemas = new List<A.Sistema> { new(A.CamPuentes, 9, null) };
        var caidas = new[]
        {
            Caida(A.CamPuentes, "PTE_CHAO_01", new DateTime(2026, 12, 15, 19, 0, 0), 21, C.FallaLectura),
            Caida(A.CamPuentes, "PTE_FORTALEZA_01", new DateTime(2026, 12, 17, 17, 0, 0), 2),
        };
        var r = A.Analizar(caidas, sistemas, Desde, Hasta, Hasta, SoloReales);
        Assert.Equal(1, r.Resumen[0].Caidas);
        Assert.Equal(new Dictionary<string, int> { [C.FallaLectura] = 1, [C.Real] = 1 }, r.Tipos);
        Assert.Equal(2, A.Analizar(caidas, sistemas, Desde, Hasta, Hasta, new HashSet<string> { C.Real, C.FallaLectura }).Resumen[0].Caidas);
    }

    [Fact]
    public void Cuenta_los_inicios_por_dia_de_la_semana_y_hora()
    {
        var sistemas = new List<A.Sistema> { new(A.PostesSos, 5, null) };
        var caidas = new[]
        {
            Caida(A.PostesSos, "Poste 1", new DateTime(2026, 12, 15, 23, 10, 0), 7),   // martes 23 h
            Caida(A.PostesSos, "Poste 2", new DateTime(2026, 12, 15, 23, 40, 0), 7),   // martes 23 h
            Caida(A.PostesSos, "Poste 1", new DateTime(2026, 12, 20, 2, 0, 0), 1),     // domingo 2 h
            Caida(A.PostesSos, "Poste 9", new DateTime(2026, 12, 10, 2, 0, 0), 200),   // empezó antes del periodo: no cuenta
        };
        var r = A.Analizar(caidas, sistemas, Desde, Hasta, Hasta, SoloReales);
        Assert.Equal(2, r.PorHoraDia[1][23]);
        Assert.Equal(1, r.PorHoraDia[6][2]);
        Assert.Equal(3, r.PorHoraDia.Sum(d => d.Sum()));
    }

    [Fact]
    public void Los_reincidentes_van_primero()
    {
        var sistemas = new List<A.Sistema> { new(A.PostesSos, 5, null) };
        var caidas = Enumerable.Range(0, 3).Select(i => Caida(A.PostesSos, "Poste 1", Desde.AddDays(i).AddHours(23), 7))
            .Append(Caida(A.PostesSos, "Poste 2", Desde.AddHours(5), 30)).ToList();
        var r = A.Analizar(caidas, sistemas, Desde, Hasta, Hasta, SoloReales);
        Assert.Equal(["Poste 1", "Poste 2"], r.Reincidentes.Select(x => x.Equipo));
        Assert.Equal((3, 21.0), (r.Reincidentes[0].Caidas, r.Reincidentes[0].HorasCaidas));
    }

    [Fact]
    public void Agrupa_las_caidas_simultaneas_de_varios_equipos()
    {
        var t = new DateTime(2026, 12, 18, 3, 0, 0);
        var caidas = new[]
        {
            Caida(A.Peaje, "CAJA-1", t, 1), Caida(A.Peaje, "CAJA-2", t.AddMinutes(2), 1),
            Caida(A.CamMonitoreo, "CAM_MON_05", t.AddMinutes(8), 1),
            Caida(A.Peaje, "CAJA-3", t.AddMinutes(30), 1),                              // ya fuera de la ventana
            Caida(A.PostesSos, "Poste 1", t.AddHours(5), 1), Caida(A.PostesSos, "Poste 1", t.AddHours(5).AddMinutes(1), 1),
        };
        var s = Assert.Single(A.Simultaneas(caidas));                    // el poste 1 dos veces es un solo equipo
        Assert.Equal((t, 3), (s.Inicio, s.Equipos));
        Assert.Equal([A.Peaje, A.CamMonitoreo], s.Sistemas);
    }
}
