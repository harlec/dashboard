using Microsoft.Extensions.Configuration;
using ClosedXML.Excel;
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
    public void El_codigo_es_tipo_categoria_y_correlativo()
    {
        Assert.Equal("HW-NB-001", R.Armar(R.Prefijo("Hardware", "NB"), 1));
        Assert.Equal("NET-SW-012", R.Armar(R.Prefijo("Network", "SW"), 12));
    }

    [Fact]
    public void El_siguiente_es_el_mayor_mas_uno_solo_del_mismo_prefijo()
    {
        // los códigos del formato anterior (con sede y zona) no cuentan
        string[] usados = ["HW-PC-001", "HW-PC-007", "HW-NB-050", "HW-PC-abc", "HW-LIM-PC-NNN-090"];
        Assert.Equal(8, R.Siguiente("HW-PC", usados));
        Assert.Equal(1, R.Siguiente("HW-SRV", usados));
        Assert.Equal("HW-PC-1000", R.Armar("HW-PC", 1000));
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
        return (db, new InventarioController(db, audit, new ConfigurationBuilder().Build()) { ControllerContext = new ControllerContext { HttpContext = ctx } });
    }

    static InvActivoRequest Req(AppDbContext db, string sede = "LIM", int? zona = null, string? serie = null, int? correlativo = null) =>
        new("Equipo", db.InvCategorias.Single(x => x.Tipo == "Hardware" && x.Codigo == "PC").Id, db.InvSedes.Single(x => x.Codigo == sede).Id,
            zona, null, null, null, "Marca", null, serie, null, null, null, null, new DateTime(2024, 1, 10), new DateTime(2027, 1, 10), null, correlativo, 1500m);

    static string[] Codigos(AppDbContext db) => db.InvActivos.OrderBy(x => x.Id).Select(x => x.Codigo).ToArray();

    [Fact]
    public async Task La_numeracion_es_una_sola_sin_importar_sede_ni_zona()
    {
        var (db, c) = await Nuevo(nameof(La_numeracion_es_una_sola_sin_importar_sede_ni_zona));
        var zona = new InvZona { SedeId = db.InvSedes.Single(x => x.Codigo == "SAN").Id, Codigo = "V01", Nombre = "Vía 801" };
        db.InvZonas.Add(zona); await db.SaveChangesAsync();

        await c.Crear(Req(db)); await c.Crear(Req(db)); await c.Crear(Req(db, "SAN")); await c.Crear(Req(db, "SAN", zona.Id));

        Assert.Equal(new[] { "HW-PC-001", "HW-PC-002", "HW-PC-003", "HW-PC-004" }, Codigos(db));
    }

    [Fact]
    public async Task Un_codigo_eliminado_no_se_vuelve_a_entregar()
    {
        var (db, c) = await Nuevo(nameof(Un_codigo_eliminado_no_se_vuelve_a_entregar));
        await c.Crear(Req(db));
        await c.Eliminar(db.InvActivos.Single().Id);
        await c.Crear(Req(db));
        Assert.Equal("HW-PC-002", db.InvActivos.Single(x => !x.Eliminado).Codigo);
    }

    [Fact]
    public async Task Se_puede_fijar_el_correlativo_de_un_equipo_ya_etiquetado_sin_duplicarlo()
    {
        var (db, c) = await Nuevo(nameof(Se_puede_fijar_el_correlativo_de_un_equipo_ya_etiquetado_sin_duplicarlo));
        Assert.IsType<CreatedResult>(await c.Crear(Req(db, correlativo: 40)));
        Assert.IsType<BadRequestObjectResult>(await c.Crear(Req(db, correlativo: 40)));
        await c.Crear(Req(db));
        Assert.Equal(new[] { "HW-PC-040", "HW-PC-041" }, Codigos(db));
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
        Assert.Equal("HW-PC-001", db.InvActivos.Single().Codigo);
    }

    [Fact]
    public async Task Una_linea_movil_no_repite_numero_y_guarda_sus_datos()
    {
        var (db, c) = await Nuevo(nameof(Una_linea_movil_no_repite_numero_y_guarda_sus_datos));
        var lm = db.InvCategorias.Single(x => x.Codigo == "LM").Id;
        var req = Req(db) with { CategoriaId = lm, Costo = 42.90m, Moneda = "PEN", CentroCosto = "CC1", NumeroLinea = "900000001", PlanTarifario = "Plan" };
        Assert.IsType<CreatedResult>(await c.Crear(req));
        Assert.IsType<BadRequestObjectResult>(await c.Crear(req));
        var a = db.InvActivos.Single();
        Assert.Equal(("CC1", "900000001", "Plan"), (a.CentroCosto, a.NumeroLinea, a.PlanTarifario));
    }

    [Fact]
    public async Task Un_campo_oculto_en_la_categoria_no_se_pide_ni_da_alerta()
    {
        var (db, c) = await Nuevo(nameof(Un_campo_oculto_en_la_categoria_no_se_pide_ni_da_alerta));
        var pc = db.InvCategorias.Single(x => x.Tipo == "Hardware" && x.Codigo == "PC");
        var sinDatos = Req(db) with { FechaCompra = null, GarantiaFin = null, Costo = null };
        await c.Crear(sinDatos);
        Assert.NotNull(db.InvActivos.Single().Pendientes);
        Assert.IsType<BadRequestObjectResult>(await c.EditarCatalogo("categorias", pc.Id, new("PC", "PC", null, null, null, ["inventado"])));
        Assert.IsType<OkObjectResult>(await c.EditarCatalogo("categorias", pc.Id, new("PC", "PC", null, null, null, ["responsable"])));
        Assert.IsType<CreatedResult>(await c.Crear(sinDatos));
        Assert.All(db.InvActivos, x => Assert.Null(x.Pendientes));      // también los que ya existían
    }

    [Fact]
    public async Task Sin_nombre_se_usa_el_de_la_categoria()
    {
        var (db, c) = await Nuevo(nameof(Sin_nombre_se_usa_el_de_la_categoria));
        Assert.IsType<CreatedResult>(await c.Crear(Req(db) with { Nombre = "  " }));
        var a = db.InvActivos.Single();
        Assert.Equal("PC", a.Nombre);
        await c.Editar(a.Id, Req(db) with { Nombre = "Caja 1" });
        Assert.Equal("Caja 1", db.InvActivos.Single().Nombre);
        await c.Editar(a.Id, Req(db) with { Nombre = null });
        Assert.Equal("PC", db.InvActivos.Single().Nombre);
    }

    // Baja la plantilla real, la llena por título de columna y la sube
    static async Task<IActionResult> Cargar(InventarioController c, params Dictionary<string, object>[] filas)
    {
        var plantilla = Assert.IsType<FileContentResult>(await c.Plantilla(null, null));
        using var wb = new XLWorkbook(new MemoryStream(plantilla.FileContents));
        var ws = wb.Worksheet("Carga");
        var columnas = ws.Row(1).CellsUsed().ToDictionary(x => x.GetString(), x => x.Address.ColumnNumber);
        for (var i = 0; i < filas.Length; i++)
            foreach (var (titulo, valor) in filas[i])
                ws.Cell(i + 2, columnas[titulo]).Value = XLCellValue.FromObject(valor);
        var ms = new MemoryStream();
        wb.SaveAs(ms); ms.Position = 0;
        return await c.Importar(new FormFile(ms, 0, ms.Length, "archivo", "carga.xlsx"));
    }

    static Dictionary<string, object> Linea(object numero) => new()
    {
        ["Categoría"] = "SRV-LM · Línea móvil", ["Sede"] = "lima", ["N.º de línea"] = numero, ["Costo"] = 42.90,
    };

    [Fact]
    public async Task La_carga_masiva_registra_todas_las_filas_con_codigos_seguidos()
    {
        var (db, c) = await Nuevo(nameof(La_carga_masiva_registra_todas_las_filas_con_codigos_seguidos));
        var pc = new Dictionary<string, object>
        {
            ["Categoría"] = "HW-PC", ["Sede"] = "VIR", ["Nombre"] = "Caja", ["Fecha de compra"] = "10/01/2024",
            ["Fin de garantía"] = new DateTime(2027, 1, 10), ["Costo"] = "1,500.50",
        };
        Assert.IsType<OkObjectResult>(await Cargar(c, Linea(900000001), Linea("900000002"), pc));
        Assert.Equal(new[] { "SRV-LM-001", "SRV-LM-002", "HW-PC-001" }, Codigos(db));
        var a = db.InvActivos.OrderBy(x => x.Id).First();
        Assert.Equal(("900000001", "Línea móvil", "PEN", 42.90m), (a.NumeroLinea, a.Nombre, a.Moneda, a.Costo));
        Assert.Equal(1500.50m, db.InvActivos.Single(x => x.Nombre == "Caja").Costo);
    }

    [Fact]
    public async Task La_carga_masiva_no_registra_nada_si_una_fila_falla()
    {
        var (db, c) = await Nuevo(nameof(La_carga_masiva_no_registra_nada_si_una_fila_falla));
        var sinSede = new Dictionary<string, object> { ["Categoría"] = "SRV-LM", ["Sede"] = "Marte" };
        Assert.IsType<BadRequestObjectResult>(await Cargar(c, Linea("900000001"), sinSede));
        Assert.IsType<BadRequestObjectResult>(await Cargar(c, Linea("900000001"), Linea("900000001")));
        Assert.Empty(db.InvActivos);
    }

    [Fact]
    public async Task Los_modelos_iniciales_no_se_repiten_y_renombrar_actualiza_los_activos()
    {
        var (db, c) = await Nuevo(nameof(Los_modelos_iniciales_no_se_repiten_y_renombrar_actualiza_los_activos));
        Assert.Equal(db.InvModelos.Count(), db.InvModelos.AsEnumerable().Select(x => (x.Marca.ToLower(), x.Nombre.ToLower())).Distinct().Count());
        var m = db.InvModelos.Single(x => x.Marca == "Axis" && x.Nombre == "M3037");
        await c.Crear(Req(db) with { Marca = "Axis", Modelo = "M3037" });
        Assert.IsType<BadRequestObjectResult>(await c.CrearCatalogo("modelos", new(null, "m3037", null, null, null, null, "axis")));
        Assert.IsType<OkObjectResult>(await c.EditarCatalogo("modelos", m.Id, new(null, "M3037-PVE", null, null, null, null, "Axis")));
        Assert.Equal("M3037-PVE", db.InvActivos.Single().Modelo);
    }

    [Fact]
    public async Task Una_maquina_virtual_no_exige_compra_y_se_enlaza_a_un_host_fisico()
    {
        var (db, c) = await Nuevo(nameof(Una_maquina_virtual_no_exige_compra_y_se_enlaza_a_un_host_fisico));
        var srv = db.InvCategorias.Single(x => x.Tipo == "Hardware" && x.Codigo == "SRV").Id;
        await c.Crear(Req(db) with { CategoriaId = srv, Dominio = "dominio.local" });
        var host = db.InvActivos.Single();
        Assert.Equal(("Fisico", "dominio.local"), (host.Virtualizacion, host.Dominio));

        var vm = Req(db) with { CategoriaId = srv, Virtualizacion = "VMware", HostId = host.Id, FechaCompra = null, GarantiaFin = null, Costo = null };
        Assert.IsType<CreatedResult>(await c.Crear(vm));
        var virtualizada = db.InvActivos.Single(x => x.HostId == host.Id);
        Assert.Null(virtualizada.Marca);
        Assert.IsType<BadRequestObjectResult>(await c.Crear(vm with { HostId = virtualizada.Id }));   // un virtual no aloja
        Assert.IsType<BadRequestObjectResult>(await c.Eliminar(host.Id));                              // tiene máquinas encima
    }

    [Fact]
    public async Task Aruba_completa_los_switches_del_inventario_y_solo_avisa_los_que_faltan()
    {
        var (db, c) = await Nuevo(nameof(Aruba_completa_los_switches_del_inventario_y_solo_avisa_los_que_faltan));
        var sw = db.InvCategorias.Single(x => x.Tipo == "Network" && x.Codigo == "SW").Id;
        await c.Crear(Req(db) with { CategoriaId = sw, Nombre = "401-FORTALEZA-6000-12G", Ip = "10.20.104.11", Serie = "VIEJA" });
        await c.Crear(Req(db) with { CategoriaId = sw, Nombre = "Switch Santa", Serie = "S2", Marca = null });
        var porNombre = db.InvActivos.Single(x => x.Nombre == "401-FORTALEZA-6000-12G");
        var porSerie = db.InvActivos.Single(x => x.Serie == "S2");

        var aruba = new ArubaCentralService(null!, null!, NullLogger<ArubaCentralService>.Instance);
        aruba.CargarSwitches([
            new("NUEVA", "401-FORTALEZA-6000-12G", "10.20.104.11", "Online", "CX-6000", "PL.10.13", null, null, null, null, "a8:52:d4:71:19:40"),
            new("S2", "802-SANTA-6000-12G", "10.20.108.12", "Online", "CX-6000", "PL.10.13", null, null, null, null, "a8:52:d4:72:f6:c0"),
            new("S3", "SW2-NUEVOCHIMBOTE-6000-48G", "10.15.60.12", "Online", "CX-6000", null, null, null, null, null),
        ]);

        // GreenLake: garantía del 401; el de Santa no tiene fecha de compra y toma la de fabricación
        var gl = new GreenLakeService(null!, null!);
        gl.CargarDispositivos([
            new("NUEVA", "R8N89A", new DateTime(2023, 7, 1), new DateTime(2030, 7, 1), "Lifetime", "FOUNDATION_SWITCH_6000", new DateTime(2029, 10, 2)),
            new("S2", null, new DateTime(2022, 3, 15), null, null, null, null),
        ]);
        porSerie.FechaCompra = null; await db.SaveChangesAsync();

        Assert.IsType<OkObjectResult>(await c.VistaPreviaAruba(aruba, gl));
        Assert.IsType<OkObjectResult>(await c.SincronizarAruba(aruba, gl));

        Assert.Equal(("NUEVA", "a8:52:d4:71:19:40"), (porNombre.Serie, porNombre.Mac));           // serie y MAC siguen a Aruba
        Assert.Equal("Marca", porNombre.Marca);                                                    // la marca ya estaba: no se toca
        Assert.Equal(("HPE Aruba", "CX-6000", "10.20.108.12"), (porSerie.Marca, porSerie.Modelo, porSerie.Ip));
        Assert.Equal(new DateTime(2030, 7, 1), porNombre.GarantiaFin);                              // garantía sigue a GreenLake
        Assert.Equal(new DateTime(2024, 1, 10), porNombre.FechaCompra);                             // ya tenía fecha de compra: no se toca
        Assert.Equal(new DateTime(2022, 3, 15), porSerie.FechaCompra);                              // vacía: toma la de fabricación
        Assert.Equal(2, db.InvActivos.Count());                                                    // el que falta solo se avisa
        Assert.Equal(2, db.InvHistorial.Count(h => h.Accion == "edicion"));
    }

    [Fact]
    public async Task Meraki_completa_los_AP_por_serie_y_avisa_los_que_no_estan()
    {
        var (db, c) = await Nuevo(nameof(Meraki_completa_los_AP_por_serie_y_avisa_los_que_no_estan));
        var ap = db.InvCategorias.Single(x => x.Tipo == "Network" && x.Codigo == "AP").Id;
        await c.Crear(Req(db) with { CategoriaId = ap, Nombre = "Chimbote01", Serie = "Q3AD-WHFS-6B9P", Marca = "Cisco", Ip = "10.15.65.31" });
        var chimbote = db.InvActivos.Single();

        var meraki = new MerakiService(null!, null!, NullLogger<MerakiService>.Instance);
        meraki.CargarDispositivos([
            new("Q3AD-WHFS-6B9P", "Chimbote01", "MR46E", "e4:55:a8:0c:fe:39", "10.15.65.31", "MR 31.1.5", "wireless", "online", "AUNOR - Nuevo Chimbote", null, new DateTime(2027, 2, 8)),
            new("Q2KD-NUEVO-0001", "Lima-Nuevo", "MR42", null, "10.15.52.150", null, "wireless", "offline", "AUNOR - Lima", null, null),
        ]);

        Assert.IsType<OkObjectResult>(await c.VistaPreviaMeraki(meraki));
        Assert.IsType<OkObjectResult>(await c.SincronizarMeraki(meraki));

        Assert.Equal("e4:55:a8:0c:fe:39", chimbote.Mac);
        Assert.Equal("Cisco", chimbote.Marca);            // ya tenía marca: no se toca
        Assert.Equal(1, db.InvActivos.Count());           // el que falta solo se avisa
        var estado = Assert.IsType<OkObjectResult>(c.EstadoNube(meraki, new ArubaCentralService(null!, null!, NullLogger<ArubaCentralService>.Instance)));
        Assert.NotNull(estado.Value);
    }

    [Fact]
    public async Task Eliminar_varios_quita_lo_que_puede_y_un_host_sale_junto_con_sus_maquinas()
    {
        var (db, c) = await Nuevo(nameof(Eliminar_varios_quita_lo_que_puede_y_un_host_sale_junto_con_sus_maquinas));
        var srv = db.InvCategorias.Single(x => x.Tipo == "Hardware" && x.Codigo == "SRV").Id;
        await c.Crear(Req(db) with { CategoriaId = srv });
        var host = db.InvActivos.Single();
        await c.Crear(Req(db) with { CategoriaId = srv, Virtualizacion = "VMware", HostId = host.Id, FechaCompra = null, GarantiaFin = null, Costo = null });
        var vm = db.InvActivos.Single(x => x.HostId == host.Id);
        await c.Crear(Req(db));
        var pc = db.InvActivos.Single(x => x.Id != host.Id && x.Id != vm.Id);

        Assert.IsType<OkObjectResult>(await c.EliminarVarios(new([host.Id, pc.Id])));   // el host queda: su máquina no va
        Assert.Equal(new[] { host.Id, vm.Id }, db.InvActivos.Where(x => !x.Eliminado).OrderBy(x => x.Id).Select(x => x.Id).ToArray());

        Assert.IsType<OkObjectResult>(await c.EliminarVarios(new([host.Id, vm.Id])));   // juntos sí
        Assert.Empty(db.InvActivos.Where(x => !x.Eliminado));
        Assert.IsType<BadRequestObjectResult>(await c.EliminarVarios(new([])));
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
    public async Task La_persona_solo_admite_areas_del_catalogo_y_renombrar_el_area_actualiza_a_sus_personas()
    {
        var (db, c) = await Nuevo(nameof(La_persona_solo_admite_areas_del_catalogo_y_renombrar_el_area_actualiza_a_sus_personas));
        Assert.IsType<BadRequestObjectResult>(await c.CrearPersona(new("Perez", "Ana", null, "Area inventada", null, null, null, true)));
        Assert.IsType<OkObjectResult>(await c.CrearPersona(new("Perez", "Ana", null, "Tecnología de Información", null, null, null, true)));

        var area = db.InvAreas.Single(x => x.Nombre == "Tecnología de Información");
        Assert.IsType<BadRequestObjectResult>(await c.EditarCatalogo("areas", area.Id, new(null, "finanzas", null, null, null)));   // ya existe
        Assert.IsType<OkObjectResult>(await c.EditarCatalogo("areas", area.Id, new(null, "Tecnologías de Información", null, null, null)));
        Assert.Equal("Tecnologías de Información", db.InvPersonas.Single().Area);

        Assert.IsType<OkObjectResult>(await c.EditarCatalogo("areas", area.Id, new(null, null, null, null, false)));
        var p = db.InvPersonas.Single();
        // desactivada: quien ya la tiene la conserva, pero no se asigna a nadie más
        Assert.IsType<OkObjectResult>(await c.EditarPersona(p.Id, new("Perez", "Ana", null, p.Area, null, null, null, true)));
        Assert.IsType<BadRequestObjectResult>(await c.CrearPersona(new("Lopez", "Luis", null, p.Area, null, null, null, true)));
    }

    [Fact]
    public async Task Importar_vias_crea_las_zonas_de_cada_sede_sin_duplicar()
    {
        var (db, c) = await Nuevo(nameof(Importar_vias_crea_las_zonas_de_cada_sede_sin_duplicar));
        var viru = new Estacion { Nombre = "Viru", Codigo = "VIRU" };
        var km = new Estacion { Nombre = "KM 402", Codigo = "KM402" };
        var otra = new Estacion { Nombre = "Peaje nuevo", Codigo = "PN" };
        db.Vias.AddRange(new Via { Estacion = viru, Numero = "701" }, new Via { Estacion = viru, Numero = "NOR", Nombre = "PMV Norte" },
            new Via { Estacion = viru, Numero = "702", Activo = false }, new Via { Estacion = km, Numero = "600" },
            new Via { Estacion = otra, Numero = "900" }, new Via { Estacion = km, Numero = "NNN" });
        db.InvZonas.Add(new InvZona { SedeId = db.InvSedes.Single(x => x.Codigo == "402").Id, Codigo = "600", Nombre = "Mi nombre" });
        await db.SaveChangesAsync();

        Assert.IsType<OkObjectResult>(await c.ImportarVias());
        Assert.Equal(new[] { "402:600", "VIR:701", "VIR:NOR" },
            db.InvZonas.Include(z => z.Sede).AsEnumerable().Select(z => $"{z.Sede.Codigo}:{z.Codigo}").Order().ToArray());
        Assert.Equal("Mi nombre", db.InvZonas.Single(z => z.Codigo == "600").Nombre);       // lo editado no se pisa
        Assert.Equal("Vía 701", db.InvZonas.Single(z => z.Codigo == "701").Nombre);

        await c.ImportarVias();                                                              // repetir no duplica
        Assert.Equal(3, db.InvZonas.Count());
    }

    [Fact]
    public async Task El_hardware_sin_compra_garantia_o_costo_se_guarda_con_alerta_que_se_quita_al_completarlo()
    {
        var (db, c) = await Nuevo(nameof(El_hardware_sin_compra_garantia_o_costo_se_guarda_con_alerta_que_se_quita_al_completarlo));
        var hw = Req(db) with { Modelo = "M", Serie = "S1" };
        Assert.IsType<CreatedResult>(await c.Crear(hw with { Serie = null, FechaCompra = null, GarantiaFin = null, Costo = null }));
        var a = db.InvActivos.Single();
        Assert.Equal("serie,fechaCompra,garantiaFin,costo", a.Pendientes);
        await c.Editar(a.Id, hw with { Costo = null });
        Assert.Equal("costo", a.Pendientes);
        await c.Editar(a.Id, hw);
        Assert.Null(a.Pendientes);
        await c.Editar(a.Id, hw with { Costo = null });
        await c.Retirar(a.Id);
        Assert.Null(a.Pendientes);                                   // a lo retirado no se le pide nada
        await c.Eliminar(a.Id);

        Assert.IsType<BadRequestObjectResult>(await c.Crear(hw with { GarantiaFin = new DateTime(2023, 1, 1) }));   // antes de la compra
        Assert.IsType<BadRequestObjectResult>(await c.Crear(hw with { FechaCompra = DateTime.Today.AddDays(5), GarantiaFin = DateTime.Today.AddYears(2) }));
        Assert.IsType<BadRequestObjectResult>(await c.Crear(hw with { Moneda = "EUR" }));
        Assert.IsType<CreatedResult>(await c.Crear(hw with { Moneda = "PEN" }));
        var enSoles = db.InvActivos.Single(x => !x.Eliminado);
        Assert.Equal((1500m, "PEN"), (enSoles.Costo, enSoles.Moneda));

        var licencia = db.InvCategorias.First(x => x.Tipo == "License").Id;
        Assert.IsType<CreatedResult>(await c.Crear(hw with { CategoriaId = licencia, Serie = null, FechaCompra = null, GarantiaFin = null, Costo = null }));
    }

    [Fact]
    public async Task Un_aviso_de_revision_se_quita_al_corregir_su_campo_o_al_marcarlo_revisado()
    {
        var (db, c) = await Nuevo(nameof(Un_aviso_de_revision_se_quita_al_corregir_su_campo_o_al_marcarlo_revisado));
        var r = Req(db) with { Estado = R.Retirado, Ip = "10.0.0.1" };
        await c.Crear(r);
        var a = db.InvActivos.Single();
        const string aviso = "[{\"campos\":[\"estado\",\"ip\"],\"nota\":\"de baja pero responde\"},{\"campos\":[\"sede\"],\"nota\":\"sede supuesta\"}]";
        a.Revision = aviso; await db.SaveChangesAsync();

        await c.Editar(a.Id, r with { Notas = "otra cosa" });         // no toca lo avisado
        Assert.Equal(2, R.LeerRevision(a.Revision).Count);
        await c.Editar(a.Id, r with { Ip = "10.0.0.2" });
        Assert.Equal("sede supuesta", Assert.Single(R.LeerRevision(a.Revision)).Nota);
        await c.MarcarRevisado(a.Id);
        Assert.Null(a.Revision);

        a.Revision = aviso; await db.SaveChangesAsync();
        await c.CambiarEstado(a.Id, new InvEstadoRequest("En uso"));
        Assert.Equal("sede supuesta", Assert.Single(R.LeerRevision(a.Revision)).Nota);
        Assert.Equal("modelo,serie", a.Pendientes);                   // al volver a estar vigente se le piden sus datos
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
