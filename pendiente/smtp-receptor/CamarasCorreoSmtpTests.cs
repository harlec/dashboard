using AunorApi.Controllers;
using AunorApi.Data;
using AunorApi.Hubs;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace AunorApi.Tests;

// Entrada del receptor SMTP propio (contenedor smtp-receptor → POST /api/interno/camaras/correo)
public class CamarasCorreoSmtpTests
{
    const string Clave = "clave-de-prueba";

    static (AppDbContext db, CamarasCorreoController c) Nuevo(string nombre, string? claveDada = Clave, string? claveConfig = Clave)
    {
        var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(nombre).Options);
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["SMTP_RECEPTOR_KEY"] = claveConfig }).Build();
        var c = new CamarasCorreoController(db, new HubFalso(), config, NullLogger<CamarasCorreoController>.Instance)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() },
        };
        if (claveDada is not null) c.Request.Headers["X-Api-Key"] = claveDada;
        return (db, c);
    }

    static readonly DateTime Ahora = DateTime.UtcNow;

    [Fact]
    public async Task Registra_camara_de_puente_con_la_hora_del_cuerpo()
    {
        var (db, c) = Nuevo(nameof(Registra_camara_de_puente_con_la_hora_del_cuerpo));
        var hora = TimeZoneInfo.ConvertTimeFromUtc(Ahora.AddMinutes(-3), AunorApi.Services.CamaraWorkerService.ZonaLima());
        var texto = $"Evento {hora:dd/MM/yyyy HH:mm:ss} camara PTE_HUARMEY_01";

        Assert.IsType<OkObjectResult>(await c.Correo(new(texto, "Prueba_de_mantenimiento", "cam@x", Ahora), default));

        var hb = Assert.Single(db.CamarasPuentesHeartbeat);
        Assert.Equal("HUARMEY_01", hb.Codigo);
        Assert.Equal(Ahora.AddMinutes(-3), hb.UltimoEmail!.Value, TimeSpan.FromSeconds(1));
        var correo = Assert.Single(db.CamarasCorreos);
        Assert.Equal(("puentes", "HUARMEY_01"), (correo.Grupo, correo.Camara));
    }

    [Fact]
    public async Task Registra_camara_de_monitoreo_y_no_duplica_el_mismo_correo()
    {
        var (db, c) = Nuevo(nameof(Registra_camara_de_monitoreo_y_no_duplica_el_mismo_correo));
        var req = new CorreoCamaraRequest("CAM_MON_07 ok", "Prueba", "cam@x", Ahora);
        await c.Correo(req, default);
        await c.Correo(req, default);

        Assert.Equal(7, Assert.Single(db.CamarasHeartbeat).Camara);
        Assert.Single(db.CamarasCorreos);
    }

    [Fact]
    public async Task Correo_sin_codigo_no_registra_nada()
    {
        var (db, c) = Nuevo(nameof(Correo_sin_codigo_no_registra_nada));
        await c.Correo(new("hola, oferta especial", "spam", "x@y", Ahora), default);
        Assert.Empty(db.CamarasHeartbeat);
        Assert.Empty(db.CamarasPuentesHeartbeat);
        Assert.Empty(db.CamarasCorreos);
    }

    [Fact]
    public async Task Hora_no_creible_usa_la_de_llegada()
    {
        var (db, c) = Nuevo(nameof(Hora_no_creible_usa_la_de_llegada));
        await c.Correo(new("PTE_CHAO_01", null, null, new DateTime(2001, 1, 1, 0, 0, 0, DateTimeKind.Utc)), default);
        Assert.Equal(DateTime.UtcNow, Assert.Single(db.CamarasPuentesHeartbeat).UltimoEmail!.Value, TimeSpan.FromMinutes(1));
    }

    [Theory]
    [InlineData("otra-clave", Clave)]
    [InlineData(null, Clave)]
    [InlineData(Clave, null)]        // sin clave configurada en el servidor todo se rechaza
    [InlineData("", "")]
    public async Task Sin_clave_valida_se_rechaza(string? dada, string? configurada)
    {
        var (db, c) = Nuevo($"{nameof(Sin_clave_valida_se_rechaza)}-{dada}-{configurada}", dada, configurada);
        var r = Assert.IsType<ObjectResult>(await c.Correo(new("PTE_CHAO_01", null, null, Ahora), default));
        Assert.Equal(403, r.StatusCode);
        Assert.Empty(db.CamarasPuentesHeartbeat);
    }

    sealed class HubFalso : IHubContext<MonitorHub>
    {
        public IHubClients Clients { get; } = new Clientes();
        public IGroupManager Groups => throw new NotSupportedException();

        sealed class Clientes : IHubClients
        {
            static readonly IClientProxy Nadie = new Proxy();
            public IClientProxy All => Nadie;
            public IClientProxy AllExcept(IReadOnlyList<string> excludedConnectionIds) => Nadie;
            public IClientProxy Client(string connectionId) => Nadie;
            public IClientProxy Clients(IReadOnlyList<string> connectionIds) => Nadie;
            public IClientProxy Group(string groupName) => Nadie;
            public IClientProxy GroupExcept(string groupName, IReadOnlyList<string> excludedConnectionIds) => Nadie;
            public IClientProxy Groups(IReadOnlyList<string> groupNames) => Nadie;
            public IClientProxy User(string userId) => Nadie;
            public IClientProxy Users(IReadOnlyList<string> userIds) => Nadie;
        }

        sealed class Proxy : IClientProxy
        {
            public Task SendCoreAsync(string method, object?[] args, CancellationToken cancellationToken = default) => Task.CompletedTask;
        }
    }
}
