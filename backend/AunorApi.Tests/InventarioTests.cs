using System.Security.Claims;
using AunorApi.Controllers;
using AunorApi.Data;
using AunorApi.Models;
using AunorApi.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using R = AunorApi.Services.InventarioReglas;

namespace AunorApi.Tests;

public class InventarioReglasTests
{
    [Fact]
    public void El_codigo_sigue_la_nomenclatura_del_CMDB()
    {
        Assert.Equal("HW-LIM-SRV-NNN-001", R.Armar(R.Prefijo("Hardware", "LIM", "SRV", null), 1));
        Assert.Equal("NET-VIR-SW-V01-012", R.Armar(R.Prefijo("Network", "VIR", "SW", "V01"), 12));
    }

    [Fact]
    public void El_siguiente_es_el_mayor_mas_uno_solo_del_mismo_prefijo()
    {
        string[] usados = ["HW-LIM-PC-NNN-001", "HW-LIM-PC-NNN-007", "HW-LIM-PC-V01-050", "HW-LIM-PC-NNN-abc"];
        Assert.Equal(8, R.Siguiente("HW-LIM-PC-NNN", usados));
        Assert.Equal(1, R.Siguiente("HW-SAN-PC-NNN", usados));
        Assert.Equal("HW-LIM-PC-NNN-1000", R.Armar("HW-LIM-PC-NNN", 1000));
    }

    [Theory]
    [InlineData("LIM", true)] [InlineData("402", true)] [InlineData("CAMR", true)]
    [InlineData("", false)] [InlineData("A-B", false)] [InlineData("LARGO", false)] [InlineData("V 1", false)]
    public void Un_componente_no_admite_guiones_ni_espacios(string codigo, bool valido) =>
        Assert.Equal(valido, R.CodigoValido(codigo));
}

public class InventarioControllerTests
{
    static async Task<(AppDbContext db, InventarioController c)> Nuevo(string nombre)
    {
        var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(nombre).Options);
        await InventarioSeed.AplicarAsync(db);
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, "7"), new Claim(ClaimTypes.Name, "u7"), new Claim(ClaimTypes.Role, "ti")], "test"));
        var ctx = new DefaultHttpContext { User = user };
        var audit = new AuditService(db, new HttpContextAccessor { HttpContext = ctx }, NullLogger<AuditService>.Instance);
        return (db, new InventarioController(db, audit) { ControllerContext = new ControllerContext { HttpContext = ctx } });
    }

    static InvActivoRequest Req(AppDbContext db, string sede = "LIM", int? zona = null, string? serie = null, int? correlativo = null) =>
        new("Equipo", db.InvCategorias.Single(x => x.Tipo == "Hardware" && x.Codigo == "PC").Id, db.InvSedes.Single(x => x.Codigo == sede).Id,
            zona, null, null, null, "Marca", null, serie, null, null, null, null, null, null, null, correlativo);

    static string[] Codigos(AppDbContext db) => db.InvActivos.OrderBy(x => x.Id).Select(x => x.Codigo).ToArray();

    [Fact]
    public async Task Cada_sede_y_zona_lleva_su_propia_numeracion()
    {
        var (db, c) = await Nuevo(nameof(Cada_sede_y_zona_lleva_su_propia_numeracion));
        var zona = new InvZona { SedeId = db.InvSedes.Single(x => x.Codigo == "SAN").Id, Codigo = "V01", Nombre = "Vía 801" };
        db.InvZonas.Add(zona); await db.SaveChangesAsync();

        await c.Crear(Req(db)); await c.Crear(Req(db)); await c.Crear(Req(db, "SAN")); await c.Crear(Req(db, "SAN", zona.Id));

        Assert.Equal(new[] { "HW-LIM-PC-NNN-001", "HW-LIM-PC-NNN-002", "HW-SAN-PC-NNN-001", "HW-SAN-PC-V01-001" }, Codigos(db));
    }

    [Fact]
    public async Task Un_codigo_eliminado_no_se_vuelve_a_entregar()
    {
        var (db, c) = await Nuevo(nameof(Un_codigo_eliminado_no_se_vuelve_a_entregar));
        await c.Crear(Req(db));
        await c.Eliminar(db.InvActivos.Single().Id);
        await c.Crear(Req(db));
        Assert.Equal("HW-LIM-PC-NNN-002", db.InvActivos.Single(x => !x.Eliminado).Codigo);
    }

    [Fact]
    public async Task Se_puede_fijar_el_correlativo_de_un_equipo_ya_etiquetado_sin_duplicarlo()
    {
        var (db, c) = await Nuevo(nameof(Se_puede_fijar_el_correlativo_de_un_equipo_ya_etiquetado_sin_duplicarlo));
        Assert.IsType<CreatedResult>(await c.Crear(Req(db, correlativo: 40)));
        Assert.IsType<BadRequestObjectResult>(await c.Crear(Req(db, correlativo: 40)));
        await c.Crear(Req(db));
        Assert.Equal(new[] { "HW-LIM-PC-NNN-040", "HW-LIM-PC-NNN-041" }, Codigos(db));
    }

    [Fact]
    public async Task No_admite_serie_repetida_ni_zona_de_otra_sede()
    {
        var (db, c) = await Nuevo(nameof(No_admite_serie_repetida_ni_zona_de_otra_sede));
        var zona = new InvZona { SedeId = db.InvSedes.Single(x => x.Codigo == "SAN").Id, Codigo = "V01", Nombre = "Vía 801" };
        db.InvZonas.Add(zona); await db.SaveChangesAsync();
        await c.Crear(Req(db, serie: "ABC1"));
        Assert.IsType<BadRequestObjectResult>(await c.Crear(Req(db, serie: "ABC1")));
        Assert.IsType<BadRequestObjectResult>(await c.Crear(Req(db, "LIM", zona.Id)));
        Assert.Single(db.InvActivos);
    }

    [Fact]
    public async Task Editar_la_sede_no_cambia_el_codigo()
    {
        var (db, c) = await Nuevo(nameof(Editar_la_sede_no_cambia_el_codigo));
        await c.Crear(Req(db));
        var id = db.InvActivos.Single().Id;
        Assert.IsType<OkObjectResult>(await c.Editar(id, Req(db, "VIR")));
        Assert.Equal("HW-LIM-PC-NNN-001", db.InvActivos.Single().Codigo);
    }

    [Fact]
    public async Task Un_puesto_compartido_no_exige_nombres_y_guarda_sus_integrantes()
    {
        var (db, c) = await Nuevo(nameof(Un_puesto_compartido_no_exige_nombres_y_guarda_sus_integrantes));
        Assert.IsType<BadRequestObjectResult>(await c.CrearPersona(new("Solo apellido", null, null, null, null, null, null, true)));
        Assert.IsType<OkObjectResult>(await c.CrearPersona(new("Patrulla Huarmey", "se ignora", null, null, null, null, null, true, true, "Uno\nDos")));
        var p = db.InvPersonas.Single();
        Assert.Equal((true, "", "Uno\nDos"), (p.EsGrupo, p.Nombres, p.Integrantes));

        await c.Crear(Req(db) with { PersonaId = p.Id });
        Assert.Equal(p.Id, db.InvActivos.Single().PersonaId);
    }

    [Fact]
    public async Task La_siembra_no_repone_lo_editado()
    {
        var (db, _) = await Nuevo(nameof(La_siembra_no_repone_lo_editado));
        db.InvSedes.Single(x => x.Codigo == "LIM").Codigo = "OFC"; await db.SaveChangesAsync();
        await InventarioSeed.AplicarAsync(db);
        Assert.Equal(7, db.InvSedes.Count());
    }
}
