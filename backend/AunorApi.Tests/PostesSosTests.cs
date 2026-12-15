using System.Security.Claims;
using System.Text.Json;
using AunorApi.Controllers;
using AunorApi.Data;
using AunorApi.Models;
using AunorApi.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using R = AunorApi.Services.PostesSosReglas;

namespace AunorApi.Tests;

public class PostesSosReglasTests
{
    const string Ejemplo = "Reporte Periodico:\nPoste: 22 - AUNOR\nSgn:25\nHab:Si\nBat:13.7v\nBatMax:14.3v - 28/10/25 - 16:06:25\nBatMin:12.5v - 29/10/25 - 02:32:55";

    [Fact]
    public void El_parser_lee_el_sms_de_ejemplo() =>
        Assert.Equal(new LecturaSms(22, 25, 13.7m, 14.3m, 12.5m), R.Parsear(Ejemplo));

    [Fact]
    public void El_parser_acepta_el_salto_de_linea_como_texto_literal() =>
        Assert.Equal(new LecturaSms(22, 25, 13.7m, 14.3m, 12.5m), R.Parsear(Ejemplo.Replace("\n", "\\n")));

    [Fact]
    public void El_parser_tolera_lineas_faltantes_y_desorden()
    {
        Assert.Equal(new LecturaSms(7, null, null), R.Parsear("Poste: 7 - AUNOR"));
        Assert.Equal(new LecturaSms(9, 18, 12.5m), R.Parsear("Bat:12.5v\nSgn:18\nPoste:9"));
        Assert.Equal(new LecturaSms(null, 25, 13.7m), R.Parsear("Sgn:25\nBat:13.7v"));            // sin poste: el endpoint responde 422
        Assert.Equal(new LecturaSms(3, null, null, 14.3m), R.Parsear("Poste: 3\nBatMax:14.3v"));        // BatMax no es la batería actual
    }

    // Mensaje que arma la APK tras consultar al poste por SMS
    const string Consulta = "Reporte Periodico:\nPoste: 3 - AUNOR\nSgn:18\nHab:Si\nBat:14.3v";
    const string Extremos = "\nBatMax:14.5v - 03/11/26 - 12:03:15\nBatMin:12.4v - 03/11/26 - 05:58:16";

    [Fact]
    public void El_parser_lee_el_mensaje_completo() =>
        Assert.Equal(new LecturaSms(3, 18, 14.3m, 14.5m, 12.4m), R.Parsear(Consulta + Extremos));

    [Fact]
    public void El_parser_acepta_el_mensaje_sin_BatMax_ni_BatMin() =>
        Assert.Equal(new LecturaSms(3, 18, 14.3m, null, null), R.Parsear(Consulta));

    [Fact]
    public void El_parser_acepta_decimales_con_coma() =>
        Assert.Equal(new LecturaSms(3, 18, 13.6m, 14.5m, 12.4m),
            R.Parsear((Consulta + Extremos).Replace("14.3v", "13,6v").Replace("14.5v", "14,5v").Replace("12.4v", "12,4v")));

    [Theory]
    [InlineData("+51 987 654 321", "987654321")] [InlineData("987654321", "987654321")] [InlineData("12345", null)] [InlineData(null, null)]
    public void Ultimos_9_digitos(string? tel, string? esperado) => Assert.Equal(esperado, R.Ultimos9(tel));

    // Tiempos en minutos hacia atrás desde "ahora"; UmbralSinSmsMin = 90 (los valores por defecto)
    [Theory]
    [InlineData(10,  null, null,  0, PosteEstado.Activo,           false)]
    [InlineData(75,  null, null,  0, PosteEstado.Activo,           false)]      // SMS horario atrasado: todavía no se llama
    [InlineData(120, null, null,  0, PosteEstado.Verificando,      true)]
    [InlineData(120, 10,   true,  0, PosteEstado.ActivoSinSms,     false)]
    [InlineData(120, 6,    false, 1, PosteEstado.Verificando,      true)]
    [InlineData(120, 6,    false, 2, PosteEstado.SinComunicacion,  false)]
    [InlineData(120, 31,   false, 2, PosteEstado.SinComunicacion,  true)]
    [InlineData(100, 200,  false, 2, PosteEstado.Verificando,      true)]
    public void Estado_y_necesidad_de_llamada(int? sinSms, int? llamada, bool? ok, byte intentos, PosteEstado estado, bool requiere)
    {
        var ahora = new DateTime(2026, 5, 1, 12, 0, 0);
        var p = new PosteSos
        {
            Numero = 22, TelefonoSms = "+51987654321",
            UltimoSms = sinSms is { } s ? ahora.AddMinutes(-s) : null,
            LlamadaFecha = llamada is { } l ? ahora.AddMinutes(-l) : null,
            LlamadaOk = ok, LlamadaIntentos = intentos,
        };
        var o = new PostesSosOpciones();
        Assert.Equal(estado, R.Estado(p, ahora, o));
        Assert.Equal(requiere, R.RequiereLlamada(p, ahora, o));
    }

    static readonly DateTime Ahora = new(2026, 5, 1, 12, 0, 0);
    static PosteSos SinSms() => new() { Numero = 22, TelefonoSms = "+51987654321", UltimoSms = Ahora.AddHours(-10) };

    [Theory]
    [InlineData(5, PosteEstado.ActivoSinSms)]
    [InlineData(7, PosteEstado.ActivoSinSms)]
    [InlineData(8, PosteEstado.NoConfirmado)]
    [InlineData(9, PosteEstado.NoConfirmado)]
    [InlineData(0, PosteEstado.Verificando)]
    public void Clasifica_la_llamada_por_su_duracion(int dur, PosteEstado esperado)
    {
        var p = SinSms();
        R.RegistrarLlamada(p, dur, Ahora, new());
        Assert.Equal(esperado, R.Estado(p, Ahora, new()));
        Assert.False(R.SinComunicacionProbable(p, Ahora, new()));
    }

    [Fact]
    public void Sin_contestar_tras_los_intentos_queda_sin_comunicacion()
    {
        var p = SinSms(); var o = new PostesSosOpciones();
        R.RegistrarLlamada(p, 0, Ahora.AddMinutes(-5), o);
        R.RegistrarLlamada(p, 0, Ahora, o);
        Assert.Equal(PosteEstado.SinComunicacion, R.Estado(p, Ahora, o));
        Assert.False(R.SinComunicacionProbable(p, Ahora, o));                       // confirmado por fallos, no "probable"
    }

    [Fact]
    public void No_confirmado_pasa_a_rojo_probable_despues_de_6_horas()
    {
        var p = SinSms(); var o = new PostesSosOpciones();
        var inicio = Ahora.AddHours(-6);
        for (var h = 0; h <= 6; h++) R.RegistrarLlamada(p, 9, inicio.AddHours(h), o);   // rellamar no reinicia el reloj
        Assert.Equal(inicio, p.NoConfirmadoDesde);
        Assert.Equal(PosteEstado.NoConfirmado, R.Estado(p, Ahora, o));                  // exactamente 6 h: todavía no
        var despues = Ahora.AddMinutes(1);
        Assert.Equal(PosteEstado.SinComunicacion, R.Estado(p, despues, o));
        Assert.True(R.SinComunicacionProbable(p, despues, o));

        R.RegistrarLlamada(p, 0, despues, o);                                           // un fallo suelto no lo saca del rojo
        Assert.Equal(PosteEstado.SinComunicacion, R.Estado(p, despues, o));
        R.RegistrarLlamada(p, 6, despues, o);                                           // una llamada en el rango del poste sí
        Assert.Equal(PosteEstado.ActivoSinSms, R.Estado(p, despues, o));
        Assert.Null(p.NoConfirmadoDesde);
    }

    // Perfil por poste: rápidos (contestan en ≤ 7 s) y lentos (8–9 s, como el buzón)
    static PosteSos Poste(double? fraccionCortas, int? horasSinSms, int durUltima, int minDesdeLlamada = 10) => new()
    {
        Numero = 22, TelefonoSms = "+51987654321", FraccionCortas = fraccionCortas,
        UltimoSms = horasSinSms is { } h ? Ahora.AddHours(-h) : null,
        LlamadaFecha = Ahora.AddMinutes(-minDesdeLlamada), LlamadaOk = true, LlamadaDuracionSeg = durUltima,
    };

    [Theory]
    [InlineData(0.0,  3,    9, PosteEstado.ActivoSinSms)]   // lento, SMS hace 3 h, contesta en 9 s: responde (antes: naranja)
    [InlineData(1.0,  3,    9, PosteEstado.NoConfirmado)]   // rápido que de pronto tarda 9 s: posible buzón
    [InlineData(1.0,  30,   6, PosteEstado.VivoSinSms)]     // rápido que contesta pero lleva 30 h sin SMS
    [InlineData(null, null, 6, PosteEstado.VivoSinSms)]     // nunca mandó SMS pero contesta como poste
    [InlineData(0.0,  null, 9, PosteEstado.NoConfirmado)]   // nunca mandó SMS y contesta como buzón (postes 2 y 6)
    [InlineData(null, 3,    9, PosteEstado.NoConfirmado)]   // sin perfil: regla general
    public void El_perfil_del_poste_decide_las_llamadas_largas(double? fraccion, int? horasSinSms, int dur, PosteEstado esperado) =>
        Assert.Equal(esperado, R.Estado(Poste(fraccion, horasSinSms, dur), Ahora, new()));

    [Fact]
    public void Un_poste_lento_sin_sms_mas_de_24_horas_ya_no_cuenta_como_respuesta()
    {
        var p = Poste(0.0, 30, 9);
        p.NoConfirmadoDesde = Ahora.AddHours(-20);
        Assert.Equal(PosteEstado.SinComunicacion, R.Estado(p, Ahora, new()));
        Assert.True(R.SinComunicacionProbable(p, Ahora, new()));
    }

    [Fact]
    public void Calcula_el_perfil_con_las_ultimas_llamadas()
    {
        var o = new PostesSosOpciones();
        Assert.Null(R.Perfil([6, 6, 6, 6], o));                                  // pocas llamadas
        Assert.Equal(0.8, R.Perfil([6, 6, 7, 5, 9], o));
        Assert.Equal(0.0, R.Perfil(Enumerable.Repeat(9, 20).Concat(Enumerable.Repeat(6, 10)), o));   // solo cuentan las 20 últimas
    }

    [Fact]
    public void A_los_estados_conocidos_se_les_llama_menos()
    {
        var o = new PostesSosOpciones();
        // Vivo sin SMS: se confirma cada 3 h y mantiene su estado entre llamadas
        var vivo = Poste(1.0, 30, 6, minDesdeLlamada: 100);
        Assert.Equal(PosteEstado.VivoSinSms, R.Estado(vivo, Ahora, o));
        Assert.False(R.RequiereLlamada(vivo, Ahora, o));
        Assert.True(R.RequiereLlamada(Poste(1.0, 30, 6, minDesdeLlamada: 185), Ahora, o));
        // Caído hace más de 24 h (no contesta): se reintenta cada 6 h
        var caido = new PosteSos { Numero = 2, TelefonoSms = "+51987654321", UltimoSms = Ahora.AddHours(-30),
            LlamadaFecha = Ahora.AddMinutes(-100), LlamadaOk = false, LlamadaIntentos = 2 };
        Assert.Equal(PosteEstado.SinComunicacion, R.Estado(caido, Ahora, o));
        Assert.False(R.RequiereLlamada(caido, Ahora, o));
        caido.LlamadaFecha = Ahora.AddMinutes(-365);
        Assert.True(R.RequiereLlamada(caido, Ahora, o));
    }

    [Fact]
    public void Sin_numero_valido_nunca_se_llama()
    {
        var ahora = DateTime.Now;
        var p = new PosteSos { Numero = 1, TelefonoSms = "123", UltimoSms = ahora.AddHours(-5) };
        Assert.False(R.RequiereLlamada(p, ahora, new()));
        p.NumeroLlamada = "999888777";                                   // el número de llamada manda sobre el remitente
        Assert.True(R.RequiereLlamada(p, ahora, new()));
        Assert.Equal("999888777", R.NumeroParaLlamar(p));
    }
}

public class PostesSosControllerTests
{
    const string Token = "token-de-prueba";
    const string Ejemplo = "Reporte Periodico:\nPoste: 22 - AUNOR\nSgn:25\nHab:Si\nBat:13.7v\nBatMax:14.3v - 28/10/25 - 16:06:25";

    static AppDbContext NuevaDb(string nombre)
    {
        var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(nombre).Options);
        db.PostesSos.Add(new PosteSos { Numero = 22, TelefonoSms = "+51987654321" });
        db.SaveChanges();
        return db;
    }

    // Un controlador por llamada, porque el token y el rol viajan en la petición
    static PostesSosController Ctl(AppDbContext db, string? k = Token, string? header = null, string rol = "ti", string? tokenConfigurado = Token)
    {
        var cfg = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["PostesSos:ApiToken"] = tokenConfigurado }).Build();
        var ctx = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "7"), new Claim(ClaimTypes.Name, "u7"), new Claim(ClaimTypes.Role, rol)], "test")),
        };
        if (k is not null) ctx.Request.QueryString = new QueryString($"?k={Uri.EscapeDataString(k)}");
        if (header is not null) ctx.Request.Headers["X-Api-Key"] = header;
        var audit = new AuditService(db, new HttpContextAccessor { HttpContext = ctx }, NullLogger<AuditService>.Instance);
        return new PostesSosController(db, cfg, audit, NullLogger<PostesSosController>.Instance) { ControllerContext = new ControllerContext { HttpContext = ctx } };
    }

    static int Codigo(IActionResult r) => r is Microsoft.AspNetCore.Mvc.Infrastructure.IStatusCodeActionResult c ? c.StatusCode ?? 200 : -1;
    static JsonElement Json(IActionResult r) => JsonSerializer.SerializeToElement(((ObjectResult)r).Value);
    static PosteEstado EstadoDe(AppDbContext db, int numero) => PostesSosReglas.Estado(db.PostesSos.Single(x => x.Numero == numero), DateTime.Now, new());

    [Fact]
    public async Task Sin_token_o_con_token_incorrecto_los_tres_endpoints_responden_403()
    {
        var db = NuevaDb(nameof(Sin_token_o_con_token_incorrecto_los_tres_endpoints_responden_403));
        foreach (var c in new[] { Ctl(db, k: null), Ctl(db, k: "otro"), Ctl(db, k: Token, tokenConfigurado: null), Ctl(db, k: "", tokenConfigurado: "") })
        {
            Assert.Equal(403, Codigo(await c.Heartbeat(Ejemplo, "+51987654321")));
            Assert.Equal(403, Codigo(await c.LlamadasPendientes()));
            Assert.Equal(403, Codigo(await c.LlamadaResultado("22", "12")));
        }
        Assert.Null(db.PostesSos.Single().UltimoSms);
    }

    [Fact]
    public async Task El_token_tambien_se_acepta_en_el_header()
    {
        var db = NuevaDb(nameof(El_token_tambien_se_acepta_en_el_header));
        Assert.Equal(200, Codigo(await Ctl(db, k: null, header: Token).Heartbeat(Ejemplo, "+51987654321")));
        Assert.Equal(403, Codigo(await Ctl(db, k: null, header: "mal").LlamadasPendientes()));
    }

    [Fact]
    public async Task Un_sms_actualiza_el_poste_y_lo_deja_activo()
    {
        var db = NuevaDb(nameof(Un_sms_actualiza_el_poste_y_lo_deja_activo));
        var p0 = db.PostesSos.Single(); p0.LlamadaIntentos = 2; p0.LlamadaOk = false; db.SaveChanges();

        var r = await Ctl(db).Heartbeat(Ejemplo, "+51912345678");
        Assert.Equal(200, Codigo(r));
        var j = Json(r);
        Assert.True(j.GetProperty("success").GetBoolean());
        Assert.Equal(("22", "25", "13.7"), (j.GetProperty("poste").GetString(), j.GetProperty("senal").GetString(), j.GetProperty("bateria").GetString()));

        var p = db.PostesSos.Single();
        Assert.Equal((25, 13.7m, "+51912345678", (byte)0), (p.Senal, p.Bateria, p.TelefonoSms, p.LlamadaIntentos));
        Assert.Contains("Poste: 22", p.UltimoSmsTexto);
        Assert.Equal(PosteEstado.Activo, EstadoDe(db, 22));
    }

    [Fact]
    public async Task El_heartbeat_guarda_BatMax_y_BatMin_y_los_deja_nulos_si_no_vienen()
    {
        var db = NuevaDb(nameof(El_heartbeat_guarda_BatMax_y_BatMin_y_los_deja_nulos_si_no_vienen));
        var p0 = db.PostesSos.Single(); p0.LlamadaIntentos = 2; p0.LlamadaOk = false; db.SaveChanges();
        const string corto = "Reporte Periodico:\nPoste: 22 - AUNOR\nSgn:18\nHab:Si\nBat:13,6v";

        Assert.Equal(200, Codigo(await Ctl(db).Heartbeat(corto + "\nBatMax:14.5v - 03/11/26 - 12:03:15\nBatMin:12.4v - 03/11/26 - 05:58:16", "+51987654321")));
        var p = db.PostesSos.Single();
        Assert.Equal((13.6m, 14.5m, 12.4m, (byte)0), (p.Bateria, p.BatMax, p.BatMin, p.LlamadaIntentos));
        Assert.Equal(PosteEstado.Activo, EstadoDe(db, 22));

        Assert.Equal(200, Codigo(await Ctl(db).Heartbeat(corto, "+51987654321")));
        p = db.PostesSos.Single();
        Assert.Equal((13.6m, (decimal?)null, (decimal?)null), (p.Bateria, p.BatMax, p.BatMin));
    }

    [Fact]
    public async Task Un_sms_nuevo_saca_al_poste_de_no_confirmado_y_del_rojo_probable()
    {
        var db = NuevaDb(nameof(Un_sms_nuevo_saca_al_poste_de_no_confirmado_y_del_rojo_probable));
        db.PostesSos.Single().UltimoSms = DateTime.Now.AddHours(-10); db.SaveChanges();

        await Ctl(db).LlamadaResultado("22", "9");
        Assert.Equal(PosteEstado.NoConfirmado, EstadoDe(db, 22));
        Assert.Equal(1, Json(await Ctl(db).Listar()).GetProperty("resumen").GetProperty("noConfirmado").GetInt32());

        db.PostesSos.Single().NoConfirmadoDesde = DateTime.Now.AddMinutes(-361); db.SaveChanges();
        var poste = Json(await Ctl(db).Listar()).GetProperty("postes")[0];
        Assert.Equal(("SIN_COMUNICACION", true), (poste.GetProperty("estado").GetString(), poste.GetProperty("probable").GetBoolean()));

        await Ctl(db).Heartbeat(Ejemplo, "+51987654321");
        Assert.Equal(PosteEstado.Activo, EstadoDe(db, 22));
        Assert.Null(db.PostesSos.Single().NoConfirmadoDesde);

        var llamada = Json(await Ctl(db).Detalle(22)).GetProperty("llamadas")[0];
        Assert.Equal((9, true), (llamada.GetProperty("DuracionSeg").GetInt32(), llamada.GetProperty("posibleBuzon").GetBoolean()));
    }

    [Fact]
    public async Task Heartbeat_valida_los_parametros()
    {
        var db = NuevaDb(nameof(Heartbeat_valida_los_parametros));
        Assert.Equal(400, Codigo(await Ctl(db).Heartbeat(null, "+51987654321")));
        Assert.Equal(400, Codigo(await Ctl(db).Heartbeat(Ejemplo, null)));
        Assert.Equal(400, Codigo(await Ctl(db).Heartbeat(new string('x', 2001), "+51987654321")));
        Assert.Equal(422, Codigo(await Ctl(db).Heartbeat("Sgn:25\nBat:13.7v", "+51987654321")));
        Assert.Equal(404, Codigo(await Ctl(db).Heartbeat("Poste: 99 - AUNOR", "+51987654321")));
    }

    [Fact]
    public async Task Flujo_completo_sms_perdido_y_luego_sin_comunicacion()
    {
        var db = NuevaDb(nameof(Flujo_completo_sms_perdido_y_luego_sin_comunicacion));
        var p = db.PostesSos.Single(); p.UltimoSms = DateTime.Now.AddHours(-3); db.SaveChanges();

        var pend = Json(await Ctl(db).LlamadasPendientes()).GetProperty("postes");
        Assert.Equal(("22", "987654321"), (pend[0].GetProperty("poste").GetString(), pend[0].GetProperty("numero").GetString()));

        // Contestó 6 s: el poste está vivo aunque el SMS se haya perdido
        Assert.Equal(1, Json(await Ctl(db).LlamadaResultado("22", "6")).GetProperty("ok").GetInt32());
        Assert.Equal(PosteEstado.ActivoSinSms, EstadoDe(db, 22));
        Assert.Equal(0, Json(await Ctl(db).LlamadasPendientes()).GetProperty("postes").GetArrayLength());

        // Pasa la hora de revisión y ya no contesta (primer fallo)
        db.PostesSos.Single().LlamadaFecha = DateTime.Now.AddMinutes(-61); db.SaveChanges();
        Assert.Equal(1, Json(await Ctl(db).LlamadasPendientes()).GetProperty("postes").GetArrayLength());
        Assert.Equal(0, Json(await Ctl(db).LlamadaResultado("22", "0")).GetProperty("ok").GetInt32());
        Assert.Equal(PosteEstado.Verificando, EstadoDe(db, 22));

        // A los 5 min se reintenta; segundo fallo
        Assert.Equal(0, Json(await Ctl(db).LlamadasPendientes()).GetProperty("postes").GetArrayLength());
        db.PostesSos.Single().LlamadaFecha = DateTime.Now.AddMinutes(-6); db.SaveChanges();
        Assert.Equal(1, Json(await Ctl(db).LlamadasPendientes()).GetProperty("postes").GetArrayLength());
        await Ctl(db).LlamadaResultado("22", "0");
        Assert.Equal(PosteEstado.SinComunicacion, EstadoDe(db, 22));
        Assert.Equal(0, Json(await Ctl(db).LlamadasPendientes()).GetProperty("postes").GetArrayLength());
        Assert.Equal(3, db.PostesSosLlamadas.Count());
    }

    [Fact]
    public async Task Llamada_resultado_valida_los_parametros_y_el_poste()
    {
        var db = NuevaDb(nameof(Llamada_resultado_valida_los_parametros_y_el_poste));
        Assert.Equal(400, Codigo(await Ctl(db).LlamadaResultado(null, "12")));
        Assert.Equal(400, Codigo(await Ctl(db).LlamadaResultado("22", null)));
        Assert.Equal(400, Codigo(await Ctl(db).LlamadaResultado("22", "abc")));
        Assert.Equal(404, Codigo(await Ctl(db).LlamadaResultado("99", "12")));
        Assert.Empty(db.PostesSosLlamadas);                              // los rechazos no dejan historial
        await Ctl(db).LlamadaResultado("22", "4");                      // 4 s: no alcanza los 5 s mínimos
        Assert.False(db.PostesSos.Single().LlamadaOk);
    }

    [Fact]
    public async Task Pendientes_se_limita_a_ocho_y_omite_inactivos_y_sin_numero()
    {
        var db = NuevaDb(nameof(Pendientes_se_limita_a_ocho_y_omite_inactivos_y_sin_numero));
        db.PostesSos.RemoveRange(db.PostesSos);
        for (var i = 1; i <= 12; i++) db.PostesSos.Add(new PosteSos { Numero = i, TelefonoSms = $"9876543{i:00}", UltimoSms = DateTime.Now.AddHours(-3) });
        db.PostesSos.Add(new PosteSos { Numero = 50, TelefonoSms = "9876543", UltimoSms = DateTime.Now.AddHours(-3) });                 // número inválido
        db.PostesSos.Add(new PosteSos { Numero = 51, TelefonoSms = "987654399", UltimoSms = DateTime.Now.AddHours(-3), Activo = false });  // dado de baja
        db.SaveChanges();
        var postes = Json(await Ctl(db).LlamadasPendientes()).GetProperty("postes");
        Assert.Equal(8, postes.GetArrayLength());
        Assert.DoesNotContain(postes.EnumerateArray(), x => x.GetProperty("poste").GetString() is "50" or "51");
    }

    [Fact]
    public async Task Alta_y_edicion_de_postes_desde_la_pantalla()
    {
        var db = NuevaDb(nameof(Alta_y_edicion_de_postes_desde_la_pantalla));
        Assert.Equal(400, Codigo(await Ctl(db).Crear(new(22, null, null, null))));          // ya existe
        Assert.Equal(400, Codigo(await Ctl(db).Crear(new(0, null, null, null))));
        Assert.Equal(400, Codigo(await Ctl(db).Crear(new(30, "abc", null, null))));
        Assert.Equal(200, Codigo(await Ctl(db).Crear(new(30, "+51 999 888 777", null, true))));
        Assert.Equal(200, Codigo(await Ctl(db).Editar(30, new(null, null, "955444333", false))));
        var p = db.PostesSos.Single(x => x.Numero == 30);
        Assert.Equal(("+51 999 888 777", "955444333", false), (p.TelefonoSms, p.NumeroLlamada, p.Activo));
        Assert.Equal(404, Codigo(await Ctl(db).Editar(77, new(null, null, null, null))));
    }

    [Fact]
    public async Task El_listado_cuenta_por_estado_y_oculta_los_telefonos_a_quien_no_es_ti()
    {
        var db = NuevaDb(nameof(El_listado_cuenta_por_estado_y_oculta_los_telefonos_a_quien_no_es_ti));
        db.PostesSos.Single().UltimoSms = DateTime.Now.AddMinutes(-5);
        db.PostesSos.Add(new PosteSos { Numero = 23, Activo = false });
        db.SaveChanges();

        var ti = Json(await Ctl(db, rol: "ti").Listar());
        Assert.Equal(1, ti.GetProperty("resumen").GetProperty("activo").GetInt32());
        Assert.Equal(1, ti.GetProperty("resumen").GetProperty("inactivos").GetInt32());
        Assert.Equal("+51987654321", ti.GetProperty("postes")[0].GetProperty("telefonoSms").GetString());

        var visor = Json(await Ctl(db, rol: "viewer").Listar());
        Assert.Equal(JsonValueKind.Null, visor.GetProperty("postes")[0].GetProperty("telefonoSms").ValueKind);
    }
}
