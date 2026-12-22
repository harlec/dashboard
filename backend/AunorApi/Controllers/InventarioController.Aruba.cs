using System.Globalization;
using System.Text.Json.Nodes;
using AunorApi.Models;
using AunorApi.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using R = AunorApi.Services.InventarioReglas;

namespace AunorApi.Controllers;

// Plataformas de red → inventario. Dos fuentes con la misma lógica:
//   · Aruba Central (switches) + HPE GreenLake si está configurado (garantía, fabricación, n.º de pieza, suscripción).
//   · Cisco Meraki (todos sus equipos: AP, switches, appliances) con el vencimiento de su licencia.
// Completa los CI vigentes; lo que está en la plataforma y no en el inventario solo se avisa (se registra a mano).
// Primero se ve la vista previa (GET) y luego se aplica (POST, solo admin). Un equipo se une a un CI por serie, luego por
// nombre y luego por IP, dentro de las categorías de la fuente.
public partial class InventarioController
{
    const string MarcaAruba = "HPE Aruba", MarcaMeraki = "Cisco Meraki";

    // Sede por el nombre del equipo o de su sitio/red ("401-FORTALEZA-6000-12G", "SW1-NUEVOCHIMBOTE-6000-48G"…)
    static readonly (string Texto, string Sede)[] SedesPorNombre =
        [("NUEVOCHIMBOTE", "NCH"), ("NUEVO CHIMBOTE", "NCH"), ("CHIMBOTE", "NCH"), ("FORTALEZA", "FOR"), ("HUARMEY", "HUA"),
         ("KM402", "402"), ("KM 402", "402"), ("SANTA", "SAN"), ("VIRU", "VIR"), ("VIRÚ", "VIR"), ("-LIM-", "LIM"), ("LIMA", "LIM")];

    // Lo que una plataforma sabe de un equipo, ya en términos del inventario
    record DispositivoNube(string Serial, string? Nombre, string? Ip, string? Modelo, string? Mac, string? Firmware, string? Sitio,
        string? Suscripcion = null, DateTime? SuscripcionVence = null, DateTime? Fabricacion = null, string? NumeroParte = null, DateTime? GarantiaFin = null);
    record CambioNube(InvActivo Activo, string Por, DispositivoNube D, Dictionary<string, string?[]> Cambios);
    record FaltaNube(DispositivoNube D, string? Sede);
    record PlanNube(List<CambioNube> Actualizar, List<FaltaNube> NoEstan, int SinCambios);

    static bool EsSwitch(InvCategoria c) => c.Tipo == "Network" && c.Codigo.StartsWith("SW");   // SWT, SWTC (switch, core)
    static bool EsRed(InvCategoria c) => c.Tipo == "Network";

    async Task<PlanNube> ArmarPlan(IReadOnlyList<DispositivoNube> fuente, Func<InvCategoria, bool> categoria, string marca)
    {
        var catIds = (await db.InvCategorias.ToListAsync()).Where(categoria).Select(c => c.Id).ToList();
        var vigentes = await db.InvActivos.Include(x => x.Categoria)
            .Where(x => !x.Eliminado && x.Estado != R.Retirado && catIds.Contains(x.CategoriaId)).ToListAsync();
        var sedes = await db.InvSedes.Where(x => x.Activo).ToListAsync();
        var usados = new HashSet<int>();
        var actualizar = new List<CambioNube>();
        var noEstan = new List<FaltaNube>();
        var sinCambios = 0;

        // Primero todos los que coinciden por serie, para que un nombre o IP compartidos (stacks) no se los lleven
        var orden = fuente.OrderBy(d => vigentes.Any(a => Igual(a.Serie, d.Serial)) ? 0 : 1).ThenBy(d => d.Nombre).ToList();
        foreach (var d in orden)
        {
            InvActivo? Unico(Func<InvActivo, bool> f) { var c = vigentes.Where(a => !usados.Contains(a.Id) && f(a)).Take(2).ToList(); return c.Count == 1 ? c[0] : null; }
            var (a, por) = Unico(x => Igual(x.Serie, d.Serial)) is { } p1 ? (p1, "serie")
                : !string.IsNullOrWhiteSpace(d.Nombre) && Unico(x => Igual(x.Nombre, d.Nombre)) is { } p2 ? (p2, "nombre")
                : !string.IsNullOrWhiteSpace(d.Ip) && Unico(x => x.Ip == d.Ip) is { } p3 ? (p3, "IP")
                : ((InvActivo?)null, "");
            if (a is not null)
            {
                usados.Add(a.Id);
                var cambios = await CambiosNube(a, d, marca);
                if (cambios.Count == 0) sinCambios++; else actualizar.Add(new(a, por, d, cambios));
                continue;
            }
            var texto = $"{d.Nombre} {d.Sitio}".ToUpperInvariant();
            var codSede = SedesPorNombre.FirstOrDefault(x => texto.Contains(x.Texto)).Sede;
            noEstan.Add(new(d, sedes.FirstOrDefault(x => x.Codigo == codSede)?.Nombre ?? d.Sitio));
        }
        return new(actualizar, noEstan, sinCambios);
    }

    static bool Igual(string? a, string? b) => !string.IsNullOrWhiteSpace(a) && !string.IsNullOrWhiteSpace(b) && string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);

    // Qué cambiaría en el CI. Marca, modelo y hostname solo se llenan si están vacíos; serie, MAC, IP y firmware siguen a la
    // plataforma. Garantía y suscripción siguen a la plataforma; la fecha de compra se llena con la de fabricación solo si está vacía.
    async Task<Dictionary<string, string?[]>> CambiosNube(InvActivo a, DispositivoNube d, string marca)
    {
        var c = new Dictionary<string, string?[]>();
        void Si(string campo, string? antes, string? nuevo, bool soloVacio = false)
        {
            if (string.IsNullOrWhiteSpace(nuevo) || Igual(antes, nuevo)) return;
            if (soloVacio && !string.IsNullOrWhiteSpace(antes)) return;
            c[campo] = [antes, nuevo.Trim()];
        }
        Si("marca", a.Marca, marca, soloVacio: true);
        Si("modelo", a.Modelo, d.Modelo, soloVacio: true);
        Si("hostname", a.Hostname, d.Nombre, soloVacio: true);
        Si("serie", a.Serie, d.Serial);
        Si("mac", a.Mac, d.Mac);
        Si("ip", a.Ip, d.Ip);
        Si("garantiaFin", Fecha(a.GarantiaFin), Fecha(d.GarantiaFin));
        Si("fechaCompra", Fecha(a.FechaCompra), Fecha(d.Fabricacion), soloVacio: true);
        foreach (var (clave, valor) in new[] { ("firmware", d.Firmware), ("fabricacion", Iso(d.Fabricacion)), ("numeroParte", d.NumeroParte),
                                               ("suscripcion", d.Suscripcion), ("suscripcionVence", Iso(d.SuscripcionVence)) })
            if (!string.IsNullOrWhiteSpace(valor) && await TieneAtributo(a.CategoriaId, clave))
                Si($"atributos.{clave}", LeerAtributo(a.Atributos, clave), valor);
        return c;
    }

    static string? Iso(DateTime? f) => f?.ToString("yyyy-MM-dd");
    static DateTime? DeFecha(string s) => DateTime.TryParseExact(s, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var f) ? f : null;

    async Task<bool> TieneAtributo(int categoriaId, string clave) =>
        (await DefinicionDe(categoriaId)).Any(d => (string?)d["clave"] == clave && (string?)d["origen"] == "json");

    static string? LeerAtributo(string? json, string clave) =>
        json is not null && JsonNode.Parse(json) is JsonObject o && o[clave] is { } v ? v.ToString() : null;

    static string ConAtributo(string? json, string clave, string valor)
    {
        var o = (json is null ? null : JsonNode.Parse(json) as JsonObject) ?? new JsonObject();
        o[clave] = valor;
        return o.ToJsonString();
    }

    static object VistaPrevia(PlanNube plan, int total, DateTime? sincronizadoEn, object? greenlake) => new
    {
        greenlake, sincronizadoEn, total, sinCambios = plan.SinCambios,
        actualizar = plan.Actualizar.Select(x => new { x.Activo.Id, x.Activo.Codigo, x.Activo.Nombre, x.Por, x.Cambios }),
        noEstan = plan.NoEstan.Select(x => new { x.D.Nombre, x.D.Ip, x.D.Serial, x.D.Modelo, x.D.Mac, x.Sede }),
    };

    async Task Aplicar(PlanNube plan)
    {
        var ahora = DateTime.Now;
        foreach (var (a, _, _, cambios) in plan.Actualizar)
        {
            var antes = Foto(a);
            var serieAntes = a.Serie;
            foreach (var campo in cambios.Keys)
            {
                var nuevo = cambios[campo][1]!;
                switch (campo)
                {
                    case "marca": a.Marca = nuevo; break;
                    case "modelo": a.Modelo = nuevo; break;
                    case "hostname": a.Hostname = nuevo; break;
                    case "serie": a.Serie = nuevo; break;
                    case "mac": a.Mac = nuevo; break;
                    case "ip": a.Ip = nuevo; break;
                    case "garantiaFin": a.GarantiaFin = DeFecha(nuevo); break;
                    case "fechaCompra": a.FechaCompra = DeFecha(nuevo); break;
                    default:
                        if (campo.StartsWith("atributos.")) a.Atributos = ConAtributo(a.Atributos, campo["atributos.".Length..], nuevo);
                        break;
                }
            }
            a.ModificadoEn = ahora;
            a.Pendientes = R.Pendientes(a, a.Categoria);
            await RegistrarCambios(a, antes);
            await MarcarDuplicados(a.Id, a.NumeroLinea, a.Serie, serieAntes);
        }
        await db.SaveChangesAsync();
    }

    // ─────────────── Aruba Central (+ GreenLake) ───────────────
    // GreenLake es opcional: sin configurar o con error, la sincronización sigue solo con Aruba
    static async Task<(IReadOnlyDictionary<string, GreenLakeDispositivo>? Datos, bool Configurado, string? Error)> LeerGreenLake(GreenLakeService gl, CancellationToken ct)
    {
        try { var d = await gl.DispositivosAsync(ct); return (d, d is not null, null); }
        catch (InvalidOperationException ex) { return (null, true, ex.Message); }
        catch (HttpRequestException ex) { return (null, true, $"No se pudo conectar con GreenLake: {ex.Message}"); }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested) { return (null, true, "GreenLake no respondió a tiempo"); }
    }

    static List<DispositivoNube> DeAruba(IReadOnlyList<ArubaSwitch> switches, IReadOnlyDictionary<string, GreenLakeDispositivo>? gl) =>
        switches.Select(s =>
        {
            var g = gl?.GetValueOrDefault(s.Serial);
            return new DispositivoNube(s.Serial, s.Nombre, s.Ip, s.Modelo, s.Mac, s.Firmware, s.Sitio,
                g?.Suscripcion, g?.SuscripcionVence, g?.Fabricacion, g?.NumeroParte, g?.GarantiaFin);
        }).ToList();

    [HttpGet("aruba/sincronizar")]
    public async Task<IActionResult> VistaPreviaAruba([FromServices] ArubaCentralService aruba, [FromServices] GreenLakeService greenlake, CancellationToken ct = default)
    {
        if (aruba.Switches.Count == 0) return Mal(aruba.Error ?? "Aruba Central todavía no tiene datos: revisa la configuración en Admin → Configuración → Aruba Central");
        var gl = await LeerGreenLake(greenlake, ct);
        var plan = await ArmarPlan(DeAruba(aruba.Switches, gl.Datos), EsSwitch, MarcaAruba);
        return Ok(VistaPrevia(plan, aruba.Switches.Count, aruba.SincronizadoEn,
            new { configurado = gl.Configurado, error = gl.Error, dispositivos = gl.Datos?.Count ?? 0 }));
    }

    [HttpPost("aruba/sincronizar")]
    [Authorize(Roles = "admin")]
    public async Task<IActionResult> SincronizarAruba([FromServices] ArubaCentralService aruba, [FromServices] GreenLakeService greenlake, CancellationToken ct = default)
    {
        if (aruba.Switches.Count == 0) return Mal(aruba.Error ?? "Aruba Central todavía no tiene datos");
        var gl = await LeerGreenLake(greenlake, ct);
        var plan = await ArmarPlan(DeAruba(aruba.Switches, gl.Datos), EsSwitch, MarcaAruba);
        await Aplicar(plan);
        await audit.RegistrarAsync("INVENTARIO_ARUBA", "inventario:switches",
            $"{plan.Actualizar.Count} actualizados · {plan.NoEstan.Count} en Aruba sin CI en el inventario");
        return Ok(new { actualizados = plan.Actualizar.Count, noEstan = plan.NoEstan.Count });
    }

    // ─────────────── Cisco Meraki ───────────────
    static List<DispositivoNube> DeMeraki(IReadOnlyList<MerakiDispositivo> lista) =>
        lista.Select(m => new DispositivoNube(m.Serial, m.Nombre, m.Ip, m.Modelo, m.Mac, m.Firmware, m.Red,
            m.LicenciaVence is null ? null : "Licencia Meraki", m.LicenciaVence)).ToList();

    [HttpGet("meraki/sincronizar")]
    public async Task<IActionResult> VistaPreviaMeraki([FromServices] MerakiService meraki)
    {
        if (meraki.Dispositivos.Count == 0) return Mal(meraki.Error ?? "Meraki todavía no tiene datos: revisa la API key en Admin → Configuración → Meraki");
        var plan = await ArmarPlan(DeMeraki(meraki.Dispositivos), EsRed, MarcaMeraki);
        return Ok(VistaPrevia(plan, meraki.Dispositivos.Count, meraki.SincronizadoEn, null));
    }

    [HttpPost("meraki/sincronizar")]
    [Authorize(Roles = "admin")]
    public async Task<IActionResult> SincronizarMeraki([FromServices] MerakiService meraki)
    {
        if (meraki.Dispositivos.Count == 0) return Mal(meraki.Error ?? "Meraki todavía no tiene datos");
        var plan = await ArmarPlan(DeMeraki(meraki.Dispositivos), EsRed, MarcaMeraki);
        await Aplicar(plan);
        await audit.RegistrarAsync("INVENTARIO_MERAKI", "inventario:meraki",
            $"{plan.Actualizar.Count} actualizados · {plan.NoEstan.Count} en Meraki sin CI en el inventario");
        return Ok(new { actualizados = plan.Actualizar.Count, noEstan = plan.NoEstan.Count });
    }

    // ─────────────── Estado en vivo (por serie) ───────────────
    // Para la lista del inventario: si el equipo está en línea según Meraki o Aruba Central
    [HttpGet("nube/estado")]
    public IActionResult EstadoNube([FromServices] MerakiService meraki, [FromServices] ArubaCentralService aruba)
    {
        var porSerie = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        foreach (var s in aruba.Switches)
            porSerie[s.Serial] = new { fuente = "Aruba Central", estado = s.Estado, enLinea = s.EnLinea, visto = s.VistoEn };
        foreach (var m in meraki.Dispositivos)
            porSerie[m.Serial] = new { fuente = "Meraki", estado = m.Estado, enLinea = m.EnLinea, visto = m.UltimoReporte };
        return Ok(new { arubaEn = aruba.SincronizadoEn, merakiEn = meraki.SincronizadoEn, porSerie });
    }

    // Para "Ver en inventario" desde el modal de un equipo: el CI con esa IP (vigente primero)
    [HttpGet("activos/por-ip")]
    public async Task<IActionResult> PorIp([FromQuery] string? ip)
    {
        if (string.IsNullOrWhiteSpace(ip)) return NotFound();
        var a = await db.InvActivos.AsNoTracking().Where(x => !x.Eliminado && x.Ip == ip.Trim())
            .OrderBy(x => x.Estado == R.Retirado ? 1 : 0).ThenBy(x => x.Codigo)
            .Select(x => new { x.Id, x.Codigo, x.Nombre, x.Estado }).FirstOrDefaultAsync();
        return a is null ? NotFound() : Ok(a);
    }
}
