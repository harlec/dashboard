using System.Text.Json.Nodes;
using AunorApi.Models;
using AunorApi.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using R = AunorApi.Services.InventarioReglas;

namespace AunorApi.Controllers;

// Aruba Central → inventario: completa los switches con lo que reporta Aruba (marca, modelo, serie, MAC, IP, hostname,
// firmware) y, si está configurado, con lo de HPE GreenLake (garantía, fabricación, número de pieza y suscripción). Lo que está en Aruba y no en el inventario solo se avisa (se registra a mano). Primero se ve la vista
// previa (GET) y luego se aplica (POST, solo admin).
// Un switch de Aruba se une a un CI vigente de las categorías de switch (Network SW…) por serie, luego por nombre y luego por IP.
public partial class InventarioController
{
    const string MarcaAruba = "HPE Aruba";

    // Sede por el nombre que tiene el switch en Aruba ("401-FORTALEZA-6000-12G", "SW1-NUEVOCHIMBOTE-6000-48G"…)
    static readonly (string Texto, string Sede)[] SedesPorNombre =
        [("NUEVOCHIMBOTE", "NCH"), ("CHIMBOTE", "NCH"), ("FORTALEZA", "FOR"), ("HUARMEY", "HUA"), ("KM402", "402"),
         ("SANTA", "SAN"), ("VIRU", "VIR"), ("-LIM-", "LIM"), ("LIMA", "LIM")];

    record CambioAruba(InvActivo Activo, string Por, ArubaSwitch Sw, Dictionary<string, string?[]> Cambios);
    record FaltaAruba(ArubaSwitch Sw, string? Sede);
    record PlanAruba(List<CambioAruba> Actualizar, List<FaltaAruba> NoEstan, int SinCambios);

    async Task<PlanAruba> ArmarPlanAruba(IReadOnlyList<ArubaSwitch> switches, IReadOnlyDictionary<string, GreenLakeDispositivo>? greenlake)
    {
        var cats = await db.InvCategorias.Where(c => c.Tipo == "Network" && c.Codigo.StartsWith("SW")).ToListAsync();   // SWT, SWTC (switch, core)
        var catIds = cats.Select(c => c.Id).ToList();
        var vigentes = await db.InvActivos.Include(x => x.Categoria)
            .Where(x => !x.Eliminado && x.Estado != R.Retirado && catIds.Contains(x.CategoriaId)).ToListAsync();
        var sedes = await db.InvSedes.Where(x => x.Activo).ToListAsync();
        var usados = new HashSet<int>();
        var actualizar = new List<CambioAruba>();
        var noEstan = new List<FaltaAruba>();
        var sinCambios = 0;

        // Primero todos los que coinciden por serie, para que un nombre o IP compartidos (stacks) no se los lleven
        var orden = switches.OrderBy(s => vigentes.Any(a => Igual(a.Serie, s.Serial)) ? 0 : 1).ThenBy(s => s.Nombre).ToList();
        foreach (var s in orden)
        {
            InvActivo? Unico(Func<InvActivo, bool> f) { var c = vigentes.Where(a => !usados.Contains(a.Id) && f(a)).Take(2).ToList(); return c.Count == 1 ? c[0] : null; }
            var (a, por) = Unico(x => Igual(x.Serie, s.Serial)) is { } p1 ? (p1, "serie")
                : !string.IsNullOrWhiteSpace(s.Nombre) && Unico(x => Igual(x.Nombre, s.Nombre)) is { } p2 ? (p2, "nombre")
                : !string.IsNullOrWhiteSpace(s.Ip) && Unico(x => x.Ip == s.Ip) is { } p3 ? (p3, "IP")
                : ((InvActivo?)null, "");
            if (a is not null)
            {
                usados.Add(a.Id);
                var cambios = await CambiosAruba(a, s, greenlake?.GetValueOrDefault(s.Serial));
                if (cambios.Count == 0) sinCambios++; else actualizar.Add(new(a, por, s, cambios));
                continue;
            }
            var nombre = (s.Nombre ?? "").ToUpperInvariant();
            var codSede = SedesPorNombre.FirstOrDefault(x => nombre.Contains(x.Texto)).Sede;
            noEstan.Add(new(s, sedes.FirstOrDefault(x => x.Codigo == codSede)?.Nombre ?? s.Sitio));
        }
        return new(actualizar, noEstan, sinCambios);
    }

    static bool Igual(string? a, string? b) => !string.IsNullOrWhiteSpace(a) && !string.IsNullOrWhiteSpace(b) && string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);

    // Qué cambiaría en el CI. Marca, modelo y hostname solo se llenan si están vacíos; serie, MAC, IP y firmware siguen a Aruba.
    // De GreenLake: la garantía sigue al soporte vigente; la fecha de compra se llena con la de fabricación solo si está vacía.
    async Task<Dictionary<string, string?[]>> CambiosAruba(InvActivo a, ArubaSwitch s, GreenLakeDispositivo? gl = null)
    {
        var c = new Dictionary<string, string?[]>();
        void Si(string campo, string? antes, string? nuevo, bool soloVacio = false)
        {
            if (string.IsNullOrWhiteSpace(nuevo) || Igual(antes, nuevo)) return;
            if (soloVacio && !string.IsNullOrWhiteSpace(antes)) return;
            c[campo] = [antes, nuevo.Trim()];
        }
        Si("marca", a.Marca, MarcaAruba, soloVacio: true);
        Si("modelo", a.Modelo, s.Modelo, soloVacio: true);
        Si("hostname", a.Hostname, s.Nombre, soloVacio: true);
        Si("serie", a.Serie, s.Serial);
        Si("mac", a.Mac, s.Mac);
        Si("ip", a.Ip, s.Ip);
        if (await TieneAtributo(a.CategoriaId, "firmware"))
            Si("atributos.firmware", LeerAtributo(a.Atributos, "firmware"), s.Firmware);
        if (gl is not null)
        {
            Si("garantiaFin", Fecha(a.GarantiaFin), Fecha(gl.GarantiaFin));
            Si("fechaCompra", Fecha(a.FechaCompra), Fecha(gl.Fabricacion), soloVacio: true);
            foreach (var (clave, valor) in new[] { ("fabricacion", Iso(gl.Fabricacion)), ("numeroParte", gl.NumeroParte),
                                                   ("suscripcion", gl.Suscripcion), ("suscripcionVence", Iso(gl.SuscripcionVence)) })
                if (await TieneAtributo(a.CategoriaId, clave)) Si($"atributos.{clave}", LeerAtributo(a.Atributos, clave), valor);
        }
        return c;
    }

    static string? Iso(DateTime? f) => f?.ToString("yyyy-MM-dd");
    static DateTime? DeFecha(string s) => DateTime.TryParseExact(s, "dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var f) ? f : null;

    // GreenLake es opcional: sin configurar o con error, la sincronización sigue solo con Aruba
    static async Task<(IReadOnlyDictionary<string, GreenLakeDispositivo>? Datos, bool Configurado, string? Error)> LeerGreenLake(GreenLakeService gl, CancellationToken ct)
    {
        try { var d = await gl.DispositivosAsync(ct); return (d, d is not null, null); }
        catch (InvalidOperationException ex) { return (null, true, ex.Message); }
        catch (HttpRequestException ex) { return (null, true, $"No se pudo conectar con GreenLake: {ex.Message}"); }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested) { return (null, true, "GreenLake no respondió a tiempo"); }
    }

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

    [HttpGet("aruba/sincronizar")]
    public async Task<IActionResult> VistaPreviaAruba([FromServices] ArubaCentralService aruba, [FromServices] GreenLakeService greenlake, CancellationToken ct = default)
    {
        if (aruba.Switches.Count == 0) return Mal(aruba.Error ?? "Aruba Central todavía no tiene datos: revisa la configuración en Admin → Configuración → Aruba Central");
        var gl = await LeerGreenLake(greenlake, ct);
        var plan = await ArmarPlanAruba(aruba.Switches, gl.Datos);
        return Ok(new
        {
            greenlake = new { configurado = gl.Configurado, error = gl.Error, dispositivos = gl.Datos?.Count ?? 0 },
            sincronizadoEn = aruba.SincronizadoEn, total = aruba.Switches.Count, sinCambios = plan.SinCambios,
            actualizar = plan.Actualizar.Select(x => new { x.Activo.Id, x.Activo.Codigo, x.Activo.Nombre, x.Por, x.Cambios }),
            noEstan = plan.NoEstan.Select(x => new { x.Sw.Nombre, x.Sw.Ip, x.Sw.Serial, x.Sw.Modelo, x.Sw.Mac, x.Sede }),
        });
    }

    [HttpPost("aruba/sincronizar")]
    [Authorize(Roles = "admin")]
    public async Task<IActionResult> SincronizarAruba([FromServices] ArubaCentralService aruba, [FromServices] GreenLakeService greenlake, CancellationToken ct = default)
    {
        if (aruba.Switches.Count == 0) return Mal(aruba.Error ?? "Aruba Central todavía no tiene datos");
        var gl = await LeerGreenLake(greenlake, ct);
        var plan = await ArmarPlanAruba(aruba.Switches, gl.Datos);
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

        await audit.RegistrarAsync("INVENTARIO_ARUBA", "inventario:switches",
            $"{plan.Actualizar.Count} actualizados · {plan.NoEstan.Count} en Aruba sin CI en el inventario");
        return Ok(new { actualizados = plan.Actualizar.Count, noEstan = plan.NoEstan.Count });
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
