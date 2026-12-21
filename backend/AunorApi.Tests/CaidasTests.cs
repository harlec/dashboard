using AunorApi.Data;
using AunorApi.Models;
using AunorApi.Services;
using Microsoft.EntityFrameworkCore;
using Xunit;
using C = AunorApi.Services.CaidasReglas;

namespace AunorApi.Tests;

public class CaidasReglasTests
{
    static readonly DateTime T0 = new(2026, 12, 20, 10, 0, 0);
    static DateTime M(int minutos) => T0.AddMinutes(minutos);
    static DateTime[] Cada(int desde, int hasta, int paso) =>
        Enumerable.Range(0, (hasta - desde) / paso + 1).Select(i => M(desde + i * paso)).ToArray();

    [Fact]
    public void Huecos_detecta_silencios_largos_y_deja_abierto_el_actual()
    {
        var h = C.Huecos([M(0), M(60), M(200), M(260)], 90, ahora: M(400));
        Assert.Equal([new C.Hueco(M(60), M(200)), new C.Hueco(M(260), null)], h);
        Assert.Single(C.Huecos([M(0), M(60), M(200), M(260)], 90, M(400), abrirUltimo: false));
        Assert.Empty(C.Huecos([M(0), M(60), M(120)], 90, M(180)));         // 60 min de silencio: aún no es caída
    }

    [Fact]
    public void Es_real_si_otros_del_grupo_reportaban_cuando_este_equipo_debia_reportar()
    {
        var otros = Cada(0, 600, 20);                                      // el grupo reporta cada 20 min
        Assert.Equal(C.Real, C.Tipo(M(0), M(300), otros));
    }

    [Fact]
    public void Es_falla_de_lectura_si_todo_el_grupo_callo()
    {
        var otros = Cada(0, 30, 10).Concat(Cada(400, 600, 10)).ToArray(); // nadie reporta entre 30 y 400
        Assert.Equal(C.FallaLectura, C.Tipo(M(10), M(405), otros));
        Assert.Equal(C.FallaLectura, C.Tipo(M(10), M(300), otros));      // aún en curso: el grupo sigue callado
    }

    [Fact]
    public void Si_al_volver_la_recepcion_los_demas_reportan_antes_sigue_siendo_falla_de_lectura()
    {
        // Límite de Gmail: todo calla de 19:12 a 16:50 del día siguiente; esta cámara vuelve 15 min después que las demás
        var otros = new[] { M(0), M(1), M(2) }.Concat(Cada(1300, 1400, 5)).ToArray();
        Assert.Equal(C.FallaLectura, C.Tipo(M(1), M(1315), otros));
    }

    [Fact]
    public void Si_la_recepcion_volvio_y_el_equipo_siguio_callado_es_real()
    {
        // Calló justo con el corte de Gmail, pero los demás volvieron a los 1300 min y este equipo no
        var otros = new[] { M(0), M(1), M(2) }.Concat(Cada(1300, 3000, 5)).ToArray();
        Assert.Equal(C.Real, C.Tipo(M(1), M(3000), otros));               // sigue en curso
        Assert.Equal(C.Real, C.Tipo(M(1), M(1500), otros));               // volvió 200 min después que los demás
    }

    [Fact]
    public void Calcular_decide_el_tipo_con_los_reportes_de_su_mismo_grupo()
    {
        // Puentes callados toda la tarde (límite de Gmail) mientras monitoreo sigue reportando
        var reportes = new List<C.Reporte>();
        reportes.AddRange(Cada(0, 600, 60).Select(t => new C.Reporte("monitoreo", "01", t)));
        reportes.AddRange(Cada(30, 600, 60).Select(t => new C.Reporte("monitoreo", "02", t)));
        reportes.AddRange(new[] { M(0), M(550) }.Select(t => new C.Reporte("puentes", "CHAO_01", t)));
        reportes.AddRange(new[] { M(1), M(555) }.Select(t => new C.Reporte("puentes", "CULEBRAS_01", t)));

        var caidas = C.Calcular(reportes, 90, M(600), (_, _) => true);
        Assert.Equal(2, caidas.Count);
        Assert.All(caidas, c => Assert.Equal(("puentes", C.FallaLectura), (c.Grupo, c.Tipo)));
    }

    [Fact]
    public void Motivo_se_recorta()
    {
        Assert.Null(C.Motivo("   "));
        Assert.Equal("batería", C.Motivo("  batería "));
        Assert.Equal(500, C.Motivo(new string('x', 600))!.Length);
    }
}

public class PostesSosCaidasTests
{
    static readonly DateTime T0 = new(2026, 12, 20, 0, 0, 0);
    static DateTime M(int minutos) => T0.AddMinutes(minutos);

    static AppDbContext NuevaDb(string nombre) =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase("caidas_sos_" + nombre).Options);

    // Poste 1 calla de 02:00 a 05:00 (batería baja) y reporta hasta las 08:00; el poste 2 reporta cada hora hasta las 08:30
    const int Umbral = 150;
    static void Sembrar(AppDbContext db, bool posteUnoActivo = true, bool contesta = true)
    {
        db.PostesSos.AddRange(new PosteSos { Numero = 1, Activo = posteUnoActivo }, new PosteSos { Numero = 2 });
        foreach (var h in new[] { 0, 1, 2, 5, 6, 7, 8 })
            db.PostesSosSms.Add(new PosteSosSms { PosteNumero = 1, Fecha = M(h * 60), Senal = 20, Bateria = h == 2 ? 11.8m : 12.9m, BatMin = 11.2m });
        for (var h = 0; h <= 8; h++) db.PostesSosSms.Add(new PosteSosSms { PosteNumero = 2, Fecha = M(h * 60 + 30), Senal = 25, Bateria = 13.5m });
        db.PostesSosLlamadas.AddRange(
            new PosteSosLlamada { PosteNumero = 1, Fecha = M(220), DuracionSeg = 0, Ok = false },
            new PosteSosLlamada { PosteNumero = 1, Fecha = M(250), DuracionSeg = contesta ? 6 : 0, Ok = contesta },
            new PosteSosLlamada { PosteNumero = 2, Fecha = M(250), DuracionSeg = 6, Ok = true });
        db.SaveChanges();
    }

    [Fact]
    public async Task Guarda_la_caida_con_bateria_senal_y_llamadas()
    {
        using var db = NuevaDb(nameof(Guarda_la_caida_con_bateria_senal_y_llamadas));
        Sembrar(db);
        var r = await PostesSosCaidasService.SincronizarAsync(db, Umbral, M(8 * 60 + 40), completo: true);

        var c = Assert.Single(db.PostesSosCaidas);
        Assert.Equal(new PostesSosCaidasService.Resultado(1, 0), r);
        Assert.Equal((1, M(120), (DateTime?)M(300)), (c.PosteNumero, c.Inicio, c.Fin));
        Assert.Equal((11.8m, 12.9m, 11.2m), (c.BateriaInicio, c.BateriaFin, c.BatMinFin));
        Assert.Equal((1, 1), (c.LlamadasContestadas, c.LlamadasSinRespuesta));
        Assert.Equal(C.SoloSms, c.Tipo);                                   // contestó la llamada: solo falló el SMS
    }

    [Fact]
    public async Task Si_no_contesta_ninguna_llamada_es_caida_real()
    {
        using var db = NuevaDb(nameof(Si_no_contesta_ninguna_llamada_es_caida_real));
        Sembrar(db, contesta: false);
        await PostesSosCaidasService.SincronizarAsync(db, Umbral, M(8 * 60 + 40), completo: true);
        Assert.Equal(C.Real, db.PostesSosCaidas.Single().Tipo);
    }

    [Fact]
    public async Task Un_solo_sms_perdido_no_es_caida()
    {
        using var db = NuevaDb(nameof(Un_solo_sms_perdido_no_es_caida));
        db.PostesSosSms.AddRange(new[] { 0, 60, 180, 240 }.Select(m => new PosteSosSms { PosteNumero = 1, Fecha = M(m) }));
        db.SaveChanges();
        await PostesSosCaidasService.SincronizarAsync(db, Umbral, M(260), completo: true);
        Assert.Empty(db.PostesSosCaidas);
    }

    [Fact]
    public async Task Repetir_no_duplica_y_respeta_lo_marcado_a_mano()
    {
        using var db = NuevaDb(nameof(Repetir_no_duplica_y_respeta_lo_marcado_a_mano));
        Sembrar(db);
        await PostesSosCaidasService.SincronizarAsync(db, Umbral, M(520), completo: true);
        var c = db.PostesSosCaidas.Single();
        c.Tipo = C.Mantenimiento; c.Motivo = "cambio de batería";
        db.SaveChanges();

        var r = await PostesSosCaidasService.SincronizarAsync(db, Umbral, M(520), completo: false);
        Assert.Equal(new PostesSosCaidasService.Resultado(0, 0), r);
        c = db.PostesSosCaidas.Single();
        Assert.Equal((C.Mantenimiento, "cambio de batería"), (c.Tipo, c.Motivo));
    }

    [Fact]
    public async Task Abre_la_caida_en_curso_y_la_cierra_cuando_vuelve_el_sms()
    {
        using var db = NuevaDb(nameof(Abre_la_caida_en_curso_y_la_cierra_cuando_vuelve_el_sms));
        Sembrar(db);
        // A las 10:50 el poste 1 lleva desde las 08:00 sin SMS
        await PostesSosCaidasService.SincronizarAsync(db, Umbral, M(650), completo: true);
        Assert.Equal(M(480), db.PostesSosCaidas.Single(c => c.Fin == null).Inicio);

        db.PostesSosSms.Add(new PosteSosSms { PosteNumero = 1, Fecha = M(700), Bateria = 13m });
        db.SaveChanges();
        var r = await PostesSosCaidasService.SincronizarAsync(db, Umbral, M(705), completo: false);
        Assert.Equal(1, r.Cerradas);
        Assert.Equal(M(700), db.PostesSosCaidas.Single(c => c.PosteNumero == 1 && c.Inicio == M(480)).Fin);
        Assert.DoesNotContain(db.PostesSosCaidas, c => c.PosteNumero == 1 && c.Fin == null);
    }

    [Fact]
    public async Task Un_poste_dado_de_baja_no_queda_con_caida_abierta()
    {
        using var db = NuevaDb(nameof(Un_poste_dado_de_baja_no_queda_con_caida_abierta));
        Sembrar(db, posteUnoActivo: false);
        await PostesSosCaidasService.SincronizarAsync(db, Umbral, M(650), completo: true);
        Assert.DoesNotContain(db.PostesSosCaidas, c => c.Fin == null);
        Assert.Single(db.PostesSosCaidas);                                 // la cerrada de 02:00 a 05:00 sí queda
    }
}

public class CamarasCaidasTests
{
    static readonly DateTime T0 = new(2026, 12, 20, 0, 0, 0);
    static DateTime M(int minutos) => T0.AddMinutes(minutos);

    static AppDbContext NuevaDb(string nombre) =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase("caidas_cam_" + nombre).Options);

    static void Correos(AppDbContext db, string grupo, string camara, params int[] minutos)
    {
        foreach (var m in minutos) db.CamarasCorreos.Add(new CamaraCorreo { Grupo = grupo, Camara = camara, Fecha = M(m) });
        db.SaveChanges();
    }

    [Fact]
    public async Task El_limite_de_Gmail_queda_como_falla_de_lectura()
    {
        using var db = NuevaDb(nameof(El_limite_de_Gmail_queda_como_falla_de_lectura));
        Correos(db, "puentes", "CHAO_01", 0, 1, 2, 1300, 1301);
        Correos(db, "puentes", "CULEBRAS_01", 0, 1, 2, 1310);
        Correos(db, "monitoreo", "05", 100, 160, 220);                    // monitoreo no cuenta para puentes

        await CamaraWorkerService.SincronizarCaidasAsync(db, M(1320), completo: true, new HashSet<string>());
        Assert.Equal(2, db.CamarasCaidas.Count(c => c.Grupo == "puentes"));
        Assert.All(db.CamarasCaidas.Where(c => c.Grupo == "puentes"), c => Assert.Equal(C.FallaLectura, c.Tipo));
    }

    [Fact]
    public async Task Una_camara_que_calla_sola_es_caida_real_y_se_abre_con_su_ultimo_correo()
    {
        using var db = NuevaDb(nameof(Una_camara_que_calla_sola_es_caida_real_y_se_abre_con_su_ultimo_correo));
        Correos(db, "puentes", "CARRIZAL_01", 0, 60, 120, 180, 240, 300);
        // FORTALEZA_01 dejó de mandar antes de existir el registro: solo está su último correo en el heartbeat
        db.CamarasPuentesHeartbeat.Add(new CamaraPuenteHeartbeat { Codigo = "FORTALEZA_01", UltimoEmail = M(10) });
        db.SaveChanges();

        await CamaraWorkerService.SincronizarCaidasAsync(db, M(310), completo: true, new HashSet<string>());
        var c = Assert.Single(db.CamarasCaidas);
        Assert.Equal(("FORTALEZA_01", M(10), (DateTime?)null, C.Real), (c.Camara, c.Inicio, c.Fin, c.Tipo));
    }

    [Fact]
    public async Task Si_no_se_pudo_leer_la_cuenta_no_abre_ni_descarta_caidas_de_ese_grupo()
    {
        using var db = NuevaDb(nameof(Si_no_se_pudo_leer_la_cuenta_no_abre_ni_descarta_caidas_de_ese_grupo));
        Correos(db, "puentes", "CHAO_01", 0);
        Correos(db, "puentes", "CULEBRAS_01", 0);
        var error = new HashSet<string> { "puentes" };

        await CamaraWorkerService.SincronizarCaidasAsync(db, M(300), completo: true, error);
        Assert.Empty(db.CamarasCaidas);

        await CamaraWorkerService.SincronizarCaidasAsync(db, M(300), completo: false, new HashSet<string>());
        Assert.Equal(2, db.CamarasCaidas.Count(c => c.Fin == null));
        await CamaraWorkerService.SincronizarCaidasAsync(db, M(320), completo: false, error);
        Assert.Equal(2, db.CamarasCaidas.Count(c => c.Fin == null));     // siguen abiertas
    }
}
