using System.Globalization;
using System.Security.Claims;
using System.Text;
using AunorApi.Data;
using AunorApi.Models;
using AunorApi.Services;
using System.Text.Json.Nodes;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using R = AunorApi.Services.InventarioReglas;

namespace AunorApi.Controllers;

public record InvActivoRequest(
    string? Nombre, int CategoriaId, int SedeId, int? ZonaId, int? PersonaId, string? Estado, string? Criticidad,
    string? Marca, string? Modelo, string? Serie, string? Hostname, string? Ip, string? Mac, string? CodigoInventario,
    DateTime? FechaCompra, DateTime? GarantiaFin, string? Notas, int? Correlativo = null, decimal? Costo = null, string? Moneda = null,
    string? CentroCosto = null, string? NumeroLinea = null, string? PlanTarifario = null,
    string? Dominio = null, string? Virtualizacion = null, int? HostId = null, int? InstaladoEnId = null, string? Operador = null,
    Dictionary<string, System.Text.Json.JsonElement>? Atributos = null, string? ZonaTexto = null, string? CustodioArea = null);

public record InvPersonaRequest(
    string? Apellidos, string? Nombres, string? CodigoSap, string? Area, string? Puesto, string? Correo, int? SedeId, bool? Activo,
    bool? EsGrupo = null, string? Integrantes = null);

public record InvIdsRequest(int[]? Ids);   // selección múltiple

// Cuerpo único para los catálogos (sedes, zonas, categorías; las áreas solo usan Nombre y Activo)
public record InvCatalogoRequest(string? Codigo, string? Nombre, string? Tipo, int? SedeId, bool? Activo, string[]? Campos = null, string? Marca = null, int? ClaseId = null);

// Inventario de activos. Roles "ti" y "admin" registran; solo "admin" cambia los catálogos y elimina.
[ApiController]
[Route("api/inventario")]
[Authorize(Roles = "admin,ti")]
public partial class InventarioController(AppDbContext db, AuditService audit, IConfiguration config) : ControllerBase
{
    int UsuarioId => int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : 0;

    static string? Limpio(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    IActionResult Mal(string m) => BadRequest(new { error = m });
    const string EstadoTodos = "todos";
    string NombreUsuario => User.FindFirstValue(ClaimTypes.Name) ?? User.Identity?.Name ?? $"usuario {UsuarioId}";

    [HttpGet("catalogos")]
    public async Task<IActionResult> Catalogos() => Ok(new
    {
        sedes = await db.InvSedes.AsNoTracking().OrderBy(x => x.Nombre).Select(x => new { x.Id, x.Codigo, x.Nombre, x.Activo }).ToListAsync(),
        zonas = await db.InvZonas.AsNoTracking().OrderBy(x => x.Codigo).Select(x => new { x.Id, x.SedeId, x.Codigo, x.Nombre, x.Activo }).ToListAsync(),
        categorias = (await db.InvCategorias.AsNoTracking().OrderBy(x => x.Tipo).ThenBy(x => x.Nombre).ToListAsync())
            .Select(x => new { x.Id, x.Tipo, x.Codigo, x.Nombre, x.Activo, x.ClaseId, campos = R.CamposDe(x) }),
        // Pestañas de la lista: las clases activas por orden, con la definición de sus atributos
        clases = (await db.InvClases.AsNoTracking().Where(x => x.Activo).OrderBy(x => x.Orden).ToListAsync())
            .Select(x => new { x.Id, x.Clave, x.Nombre, atributos = JsonNode.Parse(x.AtributosDef) }),
        campos = R.Campos.Select(c => new { id = c.Key, nombre = c.Value }),
        areas = await db.InvAreas.AsNoTracking().OrderBy(x => x.Nombre).Select(x => new { x.Id, x.Nombre, x.Activo }).ToListAsync(),
        modelos = await db.InvModelos.AsNoTracking().OrderBy(x => x.Marca).ThenBy(x => x.Nombre).Select(x => new { x.Id, x.Marca, x.Nombre, x.Activo }).ToListAsync(),
        dominios = R.Dominios,
        tipos = R.PrefijoTipo.Select(t => new { id = t.Key, prefijo = t.Value, nombre = R.NombreTipo[t.Key] }),
        estados = R.Estados.Select(e => new { id = e.Key, nombre = e.Value }),
        criticidades = R.Criticidades.Select(e => new { id = e.Key, nombre = e.Value }),
    });

    // ─────────────────────────── Identificador ───────────────────────────
    async Task<(string? Error, string Prefijo, InvCategoria? Cat)> PrefijoDe(int categoriaId, int sedeId, int? zonaId)
    {
        var cat = await db.InvCategorias.FirstOrDefaultAsync(x => x.Id == categoriaId);
        if (cat is null) return ("Elige la categoría", "", null);
        if (!await db.InvSedes.AnyAsync(x => x.Id == sedeId)) return ("Elige la sede", "", null);
        if (zonaId is { } z && !await db.InvZonas.AnyAsync(x => x.Id == z && x.SedeId == sedeId))
            return ("La zona no pertenece a la sede elegida", "", null);
        return (null, R.Prefijo(cat.Tipo, cat.Codigo), cat);
    }

    // Incluye los eliminados: un código ya usado no se vuelve a entregar
    async Task<int> SiguienteCorrelativo(string prefijo) =>
        R.Siguiente(prefijo, await db.InvActivos.Where(x => x.Codigo.StartsWith(prefijo + "-")).Select(x => x.Codigo).ToListAsync());

    [HttpGet("siguiente-codigo")]
    public async Task<IActionResult> SiguienteCodigo([FromQuery] int categoriaId)
    {
        var cat = await db.InvCategorias.AsNoTracking().FirstOrDefaultAsync(x => x.Id == categoriaId);
        if (cat is null) return Mal("Elige la categoría");
        var prefijo = R.Prefijo(cat.Tipo, cat.Codigo);
        var n = await SiguienteCorrelativo(prefijo);
        return Ok(new { codigo = R.Armar(prefijo, n), correlativo = n });
    }

    // ─────────────────────────── Activos ───────────────────────────
    // alerta: "revisar" (avisos), "faltan" (datos incompletos), "suscripcion" (la de Aruba Central vence en 90 días o ya venció)
    // o "todas"; incluye retirados, que también pueden tener avisos (salvo la de suscripción).
    // estado: vacío = vigentes (sin retirados), "todos" = incluye retirados. personaId 0 = sin custodio.
    IQueryable<InvActivo> Filtrar(string? q, string? tipo, int? sedeId, int? categoriaId, string? estado, int? personaId, string? operador = null,
        int? claseId = null, string? criticidad = null, string? alerta = null)
    {
        var r = db.InvActivos.AsNoTracking().Where(x => !x.Eliminado);
        if (!string.IsNullOrWhiteSpace(tipo))   r = r.Where(x => x.Categoria.Tipo == tipo);
        if (claseId is { } k)                   r = r.Where(x => x.Categoria.ClaseId == k);
        if (sedeId is { } s)                    r = r.Where(x => x.SedeId == s);
        if (categoriaId is { } c)               r = r.Where(x => x.CategoriaId == c);
        // La fecha va en el JSON como yyyy-MM-dd: se compara como texto
        var limiteSuscripcion = DateTime.Today.AddDays(R.DiasAvisoSuscripcion).ToString("yyyy-MM-dd");
        if (alerta == "revisar")                r = r.Where(x => x.Revision != null);
        else if (alerta == "faltan")            r = r.Where(x => x.Pendientes != null);
        else if (alerta == "suscripcion")       r = r.Where(x => x.Atributos != null && string.Compare(AppDbContext.JsonValue(x.Atributos, "$.suscripcionVence"), limiteSuscripcion) <= 0);
        else if (alerta == "todas")             r = r.Where(x => x.Revision != null || x.Pendientes != null
            || (x.Atributos != null && x.Estado != R.Retirado && string.Compare(AppDbContext.JsonValue(x.Atributos, "$.suscripcionVence"), limiteSuscripcion) <= 0));
        if (string.IsNullOrWhiteSpace(estado)) { if (string.IsNullOrWhiteSpace(alerta) || alerta == "suscripcion") r = r.Where(x => x.Estado != R.Retirado); }
        else if (estado != EstadoTodos)         r = r.Where(x => x.Estado == estado);
        if (!string.IsNullOrWhiteSpace(criticidad)) r = r.Where(x => x.Criticidad == criticidad);
        if (personaId == 0)                     r = r.Where(x => x.PersonaId == null && x.CustodioArea == null);
        else if (personaId is { } p)            r = r.Where(x => x.PersonaId == p);
        if (!string.IsNullOrWhiteSpace(operador)) r = r.Where(x => x.Operador == operador);
        // Cada palabra se busca por separado y deben cumplirse todas: "claro sos" = operador Claro y algo con SOS.
        // Entre comillas va como frase: entel "MON 32"
        foreach (var t in Terminos(q))
        {
            // Equipos o puntos que coinciden por nombre, código o categoría (poste SOS, puente…): también salen
            // lo instalado en ellos y lo instalado en lo que está en ellos (punto → router → línea)
            var coinciden = db.InvActivos.Where(h => !h.Eliminado && (h.Codigo.Contains(t) || h.Nombre.Contains(t) || h.Categoria.Nombre.Contains(t)))
                .Select(h => h.Id);
            r = r.Where(x => x.Codigo.Contains(t) || x.Nombre.Contains(t) || x.Categoria.Nombre.Contains(t)
                || (x.InstaladoEnId != null && coinciden.Contains(x.InstaladoEnId.Value))
                || (x.InstaladoEnId != null && db.InvActivos.Any(h => h.Id == x.InstaladoEnId && h.InstaladoEnId != null && coinciden.Contains(h.InstaladoEnId.Value)))
                || (x.Serie != null && x.Serie.Contains(t)) || (x.Hostname != null && x.Hostname.Contains(t))
                || (x.Ip != null && x.Ip.Contains(t)) || (x.NumeroLinea != null && x.NumeroLinea.Contains(t)) || (x.Operador != null && x.Operador.Contains(t)) || (x.ZonaTexto != null && x.ZonaTexto.Contains(t)) || (x.CodigoInventario != null && x.CodigoInventario.Contains(t))
                || (x.CustodioArea != null && x.CustodioArea.Contains(t))
                || (x.Persona != null && ((x.Persona.Apellidos + " " + x.Persona.Nombres).Contains(t)
                    || (x.Persona.Area != null && x.Persona.Area.Contains(t)) || (x.Persona.CodigoSap != null && x.Persona.CodigoSap.Contains(t))))
                // Marca, modelo y demás datos del equipo: "cisco switch", "meraki", "9200L"
                || (x.Marca != null && x.Marca.Contains(t)) || (x.Modelo != null && x.Modelo.Contains(t))
                || (x.Mac != null && x.Mac.Contains(t)) || (x.Dominio != null && x.Dominio.Contains(t))
                || (x.PlanTarifario != null && x.PlanTarifario.Contains(t)) || (x.CentroCosto != null && x.CentroCosto.Contains(t))
                || (x.Notas != null && x.Notas.Contains(t)) || (x.Atributos != null && x.Atributos.Contains(t))
                || x.Estado.Contains(t) || x.Sede.Nombre.Contains(t) || (x.Zona != null && x.Zona.Nombre.Contains(t))
                || db.InvClases.Any(k => k.Id == x.Categoria.ClaseId && k.Nombre.Contains(t)));
        }
        return r;
    }

    static IEnumerable<string> Terminos(string? q) => System.Text.RegularExpressions.Regex.Matches(q ?? "", "\"([^\"]+)\"|(\\S+)")
        .Select(m => (m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value).Trim().Trim('"'))
        .Where(t => t.Length > 0).Distinct().Take(8);

    static IQueryable<InvActivo> ConRelaciones(IQueryable<InvActivo> q) =>
        q.Include(x => x.Categoria).Include(x => x.Sede).Include(x => x.Zona).Include(x => x.Persona);

    static object Proyectar(InvActivo x) => new
    {
        x.Id, x.Codigo, x.Nombre, x.CategoriaId, categoria = x.Categoria.Nombre, tipo = x.Categoria.Tipo, x.Categoria.ClaseId, x.Atributos,
        x.SedeId, sede = x.Sede.Nombre, x.ZonaId, zona = x.Zona?.Nombre, x.ZonaTexto, x.PosibleDuplicado, x.CustodioArea,
        x.PersonaId, persona = x.Persona is null ? null : $"{x.Persona.Apellidos} {x.Persona.Nombres}".Trim(),
        x.Estado, x.Criticidad, x.Marca, x.Modelo, x.Serie, x.Hostname, x.Ip, x.Mac, x.CodigoInventario,
        x.FechaCompra, x.GarantiaFin, x.Costo, x.Moneda, x.Notas, x.CentroCosto, x.NumeroLinea, x.PlanTarifario,
        x.Dominio, x.Virtualizacion, x.HostId, x.InstaladoEnId, x.Operador,
        pendientes = (x.Pendientes ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(k => R.NombrePendiente.GetValueOrDefault(k, k)),
        revision = R.LeerRevision(x.Revision).Select(n => n.Nota),
    };

    // Orden de la vista por clase: una columna propia, un atributo del JSON o "instalado en". null = orden por defecto.
    IOrderedQueryable<InvActivo>? Ordenar(IOrderedQueryable<InvActivo> q, string? clave, bool desc)
    {
        if (string.IsNullOrWhiteSpace(clave) || !clave.All(c => char.IsAsciiLetterOrDigit(c) || c == '_')) return null;
        IOrderedQueryable<InvActivo> Por<T>(System.Linq.Expressions.Expression<Func<InvActivo, T>> k) => desc ? q.ThenByDescending(k) : q.ThenBy(k);
        return clave switch
        {
            "codigo" => Por(x => x.Codigo), "nombre" => Por(x => x.Nombre),
            "marca" => Por(x => x.Marca), "modelo" => Por(x => x.Modelo), "serie" => Por(x => x.Serie),
            "hostname" => Por(x => x.Hostname), "ip" => Por(x => x.Ip), "mac" => Por(x => x.Mac), "dominio" => Por(x => x.Dominio),
            "numeroLinea" => Por(x => x.NumeroLinea), "operador" => Por(x => x.Operador), "planTarifario" => Por(x => x.PlanTarifario),
            "centroCosto" => Por(x => x.CentroCosto), "codigoInventario" => Por(x => x.CodigoInventario),
            "fechaCompra" => Por(x => x.FechaCompra), "garantiaFin" => Por(x => x.GarantiaFin), "costo" => Por(x => x.Costo),
            "ubicacion" => Por(x => x.Sede.Nombre + " " + (x.ZonaTexto ?? "")), "estado" => Por(x => x.Estado),
            "instalado_en" => Por(x => db.InvActivos.Where(h => h.Id == x.InstaladoEnId).Select(h => h.Codigo).FirstOrDefault()),
            _ => Por(x => AppDbContext.JsonValue(x.Atributos, "$." + clave)),
        };
    }

    // Códigos de los servidores físicos donde corren las máquinas virtuales de la lista
    async Task<Dictionary<int, string>> CodigosDeHost(IEnumerable<InvActivo> filas)
    {
        var ids = filas.Where(x => x.HostId != null).Select(x => x.HostId!.Value).Distinct().ToList();
        return await db.InvActivos.AsNoTracking().Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Codigo);
    }

    // Nombre y código de los equipos donde están instalados los de la lista
    async Task<Dictionary<int, string>> Contenedores(IEnumerable<InvActivo> filas)
    {
        var ids = filas.Where(x => x.InstaladoEnId != null).Select(x => x.InstaladoEnId!.Value).Distinct().ToList();
        var cont = await db.InvActivos.AsNoTracking().Where(x => ids.Contains(x.Id)).Select(x => new { x.Id, x.Nombre, x.Codigo, x.InstaladoEnId }).ToListAsync();
        // el punto (poste o puente) donde está el equipo, para que la línea diga también dónde queda
        var padresIds = cont.Where(x => x.InstaladoEnId != null).Select(x => x.InstaladoEnId!.Value).Distinct().ToList();
        var padres = await db.InvActivos.AsNoTracking().Where(x => padresIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.ZonaTexto == null ? x.Nombre : $"{x.Nombre} · {x.ZonaTexto}");
        return cont.ToDictionary(x => x.Id, x => x.InstaladoEnId != null && padres.TryGetValue(x.InstaladoEnId.Value, out var punto)
            ? $"{x.Nombre} ({x.Codigo}) › {punto}" : $"{x.Nombre} ({x.Codigo})");
    }

    // Equipos y puntos donde se puede instalar algo (una línea no contiene nada)
    [HttpGet("equipos")]
    public async Task<IActionResult> Equipos() => Ok(await db.InvActivos.AsNoTracking()
        .Where(x => !x.Eliminado && x.NumeroLinea == null).OrderBy(x => x.Nombre)
        .Select(x => new { x.Id, x.Codigo, Nombre = x.ZonaTexto == null ? x.Nombre : x.Nombre + " · " + x.ZonaTexto }).ToListAsync());

    // Todo lo que cuelga de un equipo, por niveles: poste → router → línea
    [HttpGet("activos/{id:int}/instalados")]
    public async Task<IActionResult> Instalados(int id)
    {
        var lista = new List<object>();
        var vistos = new HashSet<int> { id };
        var padres = new List<int> { id };
        for (var nivel = 1; padres.Count > 0 && nivel <= 5; nivel++)
        {
            var hijos = await db.InvActivos.AsNoTracking().Include(x => x.Categoria)
                .Where(x => !x.Eliminado && x.InstaladoEnId != null && padres.Contains(x.InstaladoEnId.Value))
                .OrderBy(x => x.Nombre).ToListAsync();
            hijos = hijos.Where(x => vistos.Add(x.Id)).ToList();
            lista.AddRange(hijos.Select(x => new { x.Id, x.Codigo, x.Nombre, categoria = x.Categoria.Nombre, x.NumeroLinea, x.Operador, nivel, x.InstaladoEnId }));
            padres = hijos.Select(x => x.Id).ToList();
        }
        return Ok(lista);
    }

    // Servidores físicos que pueden alojar máquinas virtuales
    [HttpGet("hosts")]
    public async Task<IActionResult> Hosts() => Ok(await db.InvActivos.AsNoTracking()
        .Where(x => !x.Eliminado && x.Virtualizacion == "Fisico").OrderBy(x => x.Codigo)
        .Select(x => new { x.Id, x.Codigo, x.Nombre, x.Hostname }).ToListAsync());

    [HttpGet("activos")]
    public async Task<IActionResult> Activos(
        [FromQuery] string? q, [FromQuery] string? tipo, [FromQuery] int? sedeId, [FromQuery] int? categoriaId,
        [FromQuery] string? estado, [FromQuery] int? personaId, [FromQuery] string? operador,
        [FromQuery] int? claseId, [FromQuery] string? criticidad, [FromQuery] string? orden, [FromQuery] string? dir, [FromQuery] string? alerta,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 20)
    {
        pageSize = Math.Clamp(pageSize, 1, 100); page = Math.Max(1, page);
        var query = Filtrar(q, tipo, sedeId, categoriaId, estado, personaId, operador, claseId, criticidad, alerta);
        var total = await query.CountAsync();
        // Lo que coincide por código o número exacto va primero; después, lo instalado en ello
        var t = q?.Trim() ?? "";
        var conExacto = ConRelaciones(query).OrderBy(x => x.Codigo == t || x.NumeroLinea == t ? 0 : 1);
        var filas = await (Ordenar(conExacto, orden, dir == "desc") ?? conExacto.ThenByDescending(x => x.CreadoEn))
            .ThenByDescending(x => x.Id)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();
        var hosts = await CodigosDeHost(filas);
        return Ok(new { total, page, pageSize, items = filas.Select(Proyectar), hosts, contenedores = await Contenedores(filas) });
    }

    // Devuelve el primer error de validación o null
    async Task<string?> Validar(InvActivoRequest r)
    {
        if (r.Nombre?.Trim().Length > 150) return "El nombre admite hasta 150 caracteres";
        if (r.Estado is not null && !R.Estados.ContainsKey(r.Estado)) return "Estado inválido";
        if (r.Criticidad is not null && !R.Criticidades.ContainsKey(r.Criticidad)) return "Criticidad inválida";
        if (new[] { r.Marca, r.Modelo, r.Serie, r.Hostname, r.CodigoInventario }.Any(s => s?.Length > 100)) return "Marca, modelo, serie, hostname y código de inventario admiten hasta 100 caracteres";
        if (r.Ip?.Length > 45 || r.Mac?.Length > 45) return "IP y MAC admiten hasta 45 caracteres";
        if (r.CentroCosto?.Length > 50) return "El centro de costo admite hasta 50 caracteres";
        if (r.NumeroLinea?.Length > 20) return "El número de línea admite hasta 20 caracteres";
        if (r.PlanTarifario?.Length > 100) return "El plan tarifario admite hasta 100 caracteres";
        if (r.Operador?.Length > 50) return "El operador admite hasta 50 caracteres";
        if (r.InstaladoEnId is { } eq && !await db.InvActivos.AnyAsync(x => x.Id == eq && !x.Eliminado && x.NumeroLinea == null))
            return "El equipo donde está instalado no existe o es una línea";
        if (r.Notas?.Length > 1000) return "Las notas admiten hasta 1000 caracteres";
        if (r.ZonaTexto?.Trim().Length > 120) return "La ubicación admite hasta 120 caracteres";
        if (r.CustodioArea?.Trim().Length > 80) return "El área custodia admite hasta 80 caracteres";
        if (r.PersonaId is { } p && !await db.InvPersonas.AnyAsync(x => x.Id == p)) return "La persona no existe";
        if (r.Moneda is not null && r.Moneda is not ("USD" or "PEN")) return "Moneda inválida (USD o PEN)";
        if (r.Costo is < 0 or > 9_999_999_999m) return "El costo no es válido";
        if (r.FechaCompra?.Date > DateTime.Today) return "La fecha de compra no puede ser futura";
        if (r.FechaCompra is { } fc && r.GarantiaFin is { } gf && gf.Date < fc.Date) return "El fin de garantía no puede ser anterior a la compra";
        if (r.Dominio?.Length > 100) return "El dominio admite hasta 100 caracteres";
        if (r.Virtualizacion is not null && !R.Virtualizaciones.ContainsKey(r.Virtualizacion)) return "Tipo de servidor inválido";
        if (r.HostId is { } host && R.EsVirtual(r.Virtualizacion)
            && !await db.InvActivos.AnyAsync(x => x.Id == host && !x.Eliminado && x.Virtualizacion == "Fisico"))
            return "El host debe ser un servidor físico registrado";
        // Serie, compra, garantía o costo vacíos no impiden guardar: el activo queda con la alerta de datos faltantes
        return null;
    }

    static void Copiar(InvActivo a, InvActivoRequest r)
    {
        a.Nombre = r.Nombre?.Trim() ?? "";
        a.PersonaId = r.PersonaId;
        a.Estado = r.Estado ?? a.Estado; a.Criticidad = r.Criticidad ?? a.Criticidad;
        a.Marca = Limpio(r.Marca); a.Modelo = Limpio(r.Modelo); a.Serie = Limpio(r.Serie);
        a.Hostname = Limpio(r.Hostname); a.Ip = Limpio(r.Ip); a.Mac = Limpio(r.Mac);
        a.CodigoInventario = Limpio(r.CodigoInventario);
        a.FechaCompra = r.FechaCompra?.Date; a.GarantiaFin = r.GarantiaFin?.Date;
        a.Costo = r.Costo; a.Moneda = r.Moneda ?? a.Moneda;
        a.Notas = Limpio(r.Notas);
        a.Dominio = Limpio(r.Dominio);
        a.Virtualizacion = r.Virtualizacion;
        a.HostId = R.EsVirtual(r.Virtualizacion) ? r.HostId : null;
        if (R.EsVirtual(r.Virtualizacion))
            (a.Marca, a.Modelo, a.Serie, a.CodigoInventario, a.FechaCompra, a.GarantiaFin, a.Costo) = (null, null, null, null, null, null, null);
        a.CentroCosto = Limpio(r.CentroCosto); a.NumeroLinea = Limpio(r.NumeroLinea); a.PlanTarifario = Limpio(r.PlanTarifario);
        a.InstaladoEnId = r.InstaladoEnId; a.Operador = Limpio(r.Operador);
        // Sin el campo (null) se conserva; vacío lo borra. Así una pantalla que no los envía no los pierde.
        if (r.ZonaTexto is not null) a.ZonaTexto = Limpio(r.ZonaTexto);
        if (r.PersonaId is not null) a.CustodioArea = null;                      // persona o área, no ambas
        else if (r.CustodioArea is not null) a.CustodioArea = Limpio(r.CustodioArea);
    }

    // Dos equipos con la misma serie y marca suelen ser un alta repetida
    async Task<string?> SerieRepetida(InvActivoRequest r, int? exceptoId)
    {
        var serie = Limpio(r.Serie);
        if (serie is null) return null;
        var marca = Limpio(r.Marca);
        var otro = await db.InvActivos.Where(x => !x.Eliminado && x.Serie == serie && x.Marca == marca && x.Id != exceptoId)
            .Select(x => x.Codigo).FirstOrDefaultAsync();
        return otro is null ? null : $"Ese número de serie ya está registrado en {otro}";
    }

    Task<int> MaquinasEn(int hostId) => db.InvActivos.CountAsync(x => x.HostId == hostId && !x.Eliminado);

    Task<int> EquiposEn(int id) => db.InvActivos.CountAsync(x => x.InstaladoEnId == id && !x.Eliminado);

    // Un equipo no puede quedar instalado dentro de sí mismo, ni directamente ni a través de otros
    async Task<bool> FormaCiclo(int id, int? destino)
    {
        var vistos = new HashSet<int>();
        while (destino is { } d && vistos.Add(d))
        {
            if (d == id) return true;
            destino = await db.InvActivos.Where(x => x.Id == d).Select(x => x.InstaladoEnId).FirstOrDefaultAsync();
        }
        return false;
    }

    async Task<string?> LineaRepetida(InvActivoRequest r, int? exceptoId)
    {
        var linea = Limpio(r.NumeroLinea);
        if (linea is null) return null;
        var otro = await db.InvActivos.Where(x => !x.Eliminado && x.NumeroLinea == linea && x.Id != exceptoId)
            .Select(x => x.Codigo).FirstOrDefaultAsync();
        return otro is null ? null : $"Ese número de línea ya está registrado en {otro}";
    }

    [HttpPost("activos")]
    public async Task<IActionResult> Crear([FromBody] InvActivoRequest r)
    {
        if (await Validar(r) is { } e) return Mal(e);
        var (error, prefijo, cat) = await PrefijoDe(r.CategoriaId, r.SedeId, r.ZonaId);
        if (error is not null) return Mal(error);
        if (!cat!.Activo || !await db.InvSedes.AnyAsync(x => x.Id == r.SedeId && x.Activo)) return Mal("La sede o la categoría están desactivadas");
        if (r.Correlativo is { } c && (c < 1 || c > R.MaxCorrelativo)) return Mal($"El correlativo debe estar entre 1 y {R.MaxCorrelativo}");
        if (await SerieRepetida(r, null) is { } rep) return Mal(rep);
        if (await LineaRepetida(r, null) is { } lin) return Mal(lin);

        var ahora = DateTime.Now;
        var activo = new InvActivo { CategoriaId = r.CategoriaId, SedeId = r.SedeId, ZonaId = r.ZonaId, CreadoPorUsuarioId = UsuarioId, CreadoEn = ahora, ModificadoEn = ahora };
        Copiar(activo, r);
        if (R.CamposDe(cat).Contains("virtualizacion")) activo.Virtualizacion ??= "Fisico";
        if (activo.Nombre == "") activo.Nombre = cat.Nombre;   // sin nombre propio, el de la categoría
        if (await AplicarAtributos(activo, r.Atributos) is { } ea) return Mal(ea);
        activo.Pendientes = R.Pendientes(activo, cat);

        // El índice único protege de dos altas simultáneas; si chocan, se toma el siguiente número
        for (var intento = 1; ; intento++)
        {
            activo.Codigo = R.Armar(prefijo, r.Correlativo ?? await SiguienteCorrelativo(prefijo));
            if (await db.InvActivos.AnyAsync(x => x.Codigo == activo.Codigo)) return Mal($"El código {activo.Codigo} ya existe");
            if (intento == 1) db.InvActivos.Add(activo);
            try { await db.SaveChangesAsync(); break; }
            catch (DbUpdateException) when (intento < 3 && r.Correlativo is null) { }
        }
        RegistrarHistorial(activo.Id, "alta", null);
        await MarcarDuplicados(activo.Id, activo.NumeroLinea, activo.Serie);
        await db.SaveChangesAsync();
        await audit.RegistrarAsync("INVENTARIO_ALTA", $"activo:{activo.Id}", activo.Codigo);
        return Created($"/api/inventario/activos/{activo.Id}", new { activo.Id, activo.Codigo });
    }

    // Sede, zona y categoría se pueden corregir, pero el código impreso no cambia
    [HttpPut("activos/{id:int}")]
    public async Task<IActionResult> Editar(int id, [FromBody] InvActivoRequest r)
    {
        var activo = await db.InvActivos.FirstOrDefaultAsync(x => x.Id == id && !x.Eliminado);
        if (activo is null) return NotFound();
        if (await Validar(r) is { } e) return Mal(e);
        var (error, _, cat) = await PrefijoDe(r.CategoriaId, r.SedeId, r.ZonaId);
        if (error is not null) return Mal(error);
        if (await SerieRepetida(r, id) is { } rep) return Mal(rep);
        if (await LineaRepetida(r, id) is { } lin) return Mal(lin);

        if (r.Virtualizacion != "Fisico" && await MaquinasEn(id) is > 0 and var vms)
            return Mal($"Tiene {vms} máquina(s) virtual(es): muévelas antes de cambiar el tipo de servidor");
        if (await FormaCiclo(id, r.InstaladoEnId)) return Mal("Un equipo no puede estar instalado dentro de sí mismo");
        if (Limpio(r.NumeroLinea) is not null && await EquiposEn(id) > 0) return Mal("Tiene equipos instalados: no puede ser una línea");

        var antes = Foto(activo);
        var (lineaAntes, serieAntes) = (activo.NumeroLinea, activo.Serie);
        activo.CategoriaId = r.CategoriaId; activo.SedeId = r.SedeId; activo.ZonaId = r.ZonaId;
        Copiar(activo, r);
        if (activo.Nombre == "") activo.Nombre = cat!.Nombre;
        if (await AplicarAtributos(activo, r.Atributos) is { } ea) return Mal(ea);
        activo.ModificadoEn = DateTime.Now;
        await RegistrarCambios(activo, antes);
        activo.Pendientes = R.Pendientes(activo, cat!);
        await MarcarDuplicados(activo.Id, activo.NumeroLinea, activo.Serie, lineaAntes, serieAntes);
        await db.SaveChangesAsync();
        await audit.RegistrarAsync("INVENTARIO_MODIFICADO", $"activo:{id}", activo.Codigo);
        return Ok(new { activo.Id, activo.Codigo });
    }

    // Eliminar (registro por error o limpieza): solo admin. Borrado lógico: deja de verse y el código no se reutiliza.
    [HttpDelete("activos/{id:int}")]
    [Authorize(Roles = "admin")]
    public async Task<IActionResult> Eliminar(int id)
    {
        var (quitados, omitidos) = await QuitarVarios([id]);
        if (quitados.Count > 0) return NoContent();
        return omitidos.Count > 0 ? Mal(omitidos[0].Motivo) : NotFound();
    }

    // Selección múltiple. Quita los que puede y dice por qué no quitó los demás.
    [HttpPost("activos/eliminar")]
    [Authorize(Roles = "admin")]
    public async Task<IActionResult> EliminarVarios([FromBody] InvIdsRequest r)
    {
        var ids = (r.Ids ?? []).Distinct().ToList();
        if (ids.Count == 0) return Mal("Selecciona al menos un elemento");
        if (ids.Count > MaxEliminarJuntos) return Mal($"Se pueden eliminar hasta {MaxEliminarJuntos} a la vez");
        var (quitados, omitidos) = await QuitarVarios(ids);
        return Ok(new { quitados, omitidos });
    }

    const int MaxEliminarJuntos = 200;
    record InvOmitido(string Codigo, string Motivo);

    async Task<(List<string> Quitados, List<InvOmitido> Omitidos)> QuitarVarios(List<int> ids)
    {
        var activos = await db.InvActivos.Where(x => ids.Contains(x.Id) && !x.Eliminado).OrderBy(x => x.Codigo).ToListAsync();
        // Lo que depende de ellos: máquinas virtuales y equipos o líneas instalados
        var hijos = await db.InvActivos.AsNoTracking()
            .Where(x => !x.Eliminado && ((x.HostId != null && ids.Contains(x.HostId.Value)) || (x.InstaladoEnId != null && ids.Contains(x.InstaladoEnId.Value))))
            .Select(x => new { x.Id, x.HostId, x.InstaladoEnId }).ToListAsync();
        // Un equipo se puede quitar si todo lo que depende de él también se quita (router y su línea juntos).
        // Si un hijo no se puede quitar, su padre tampoco: se repite hasta que no cambie nada.
        var quedan = activos.Select(a => a.Id).ToHashSet();
        var omitidos = new Dictionary<int, InvOmitido>();
        for (var cambio = true; cambio;)
        {
            cambio = false;
            foreach (var a in activos.Where(a => quedan.Contains(a.Id)).ToList())
            {
                var vms = hijos.Count(h => h.HostId == a.Id && !quedan.Contains(h.Id));
                var dentro = hijos.Count(h => h.InstaladoEnId == a.Id && !quedan.Contains(h.Id));
                if (vms + dentro == 0) continue;
                omitidos[a.Id] = new(a.Codigo, vms > 0
                    ? $"Tiene {vms} máquina(s) virtual(es): muévelas antes de quitarlo"
                    : $"Tiene {dentro} equipo(s) o línea(s) instalados: muévelos antes de quitarlo");
                quedan.Remove(a.Id);
                cambio = true;
            }
        }

        var quitar = activos.Where(a => quedan.Contains(a.Id)).ToList();
        foreach (var a in quitar)
        {
            a.Eliminado = true; a.ModificadoEn = DateTime.Now;
            await MarcarDuplicados(a.Id, a.NumeroLinea, a.Serie);
        }
        await db.SaveChangesAsync();
        foreach (var a in quitar) await audit.RegistrarAsync("INVENTARIO_ELIMINADO", $"activo:{a.Id}", a.Codigo);
        return (quitar.Select(a => a.Codigo).ToList(), omitidos.Values.OrderBy(o => o.Codigo).ToList());
    }

    // ─────────────────────────── Dashboard / exportación ───────────────────────────
    [HttpGet("resumen")]
    public async Task<IActionResult> Resumen()
    {
        var hoy = DateTime.Today;
        var filas = await db.InvActivos.AsNoTracking().Where(x => !x.Eliminado)
            .Select(x => new { x.Estado, x.Criticidad, x.PersonaId, x.GarantiaFin, x.Pendientes, x.Revision, x.Atributos, Tipo = x.Categoria.Tipo, Categoria = x.Categoria.Nombre, Sede = x.Sede.Nombre })
            .ToListAsync();
        static object[] Conteo(IEnumerable<string> claves) =>
            claves.GroupBy(k => k).OrderByDescending(g => g.Count()).ThenBy(g => g.Key)
                  .Select(g => (object)new { nombre = g.Key, total = g.Count() }).ToArray();
        var vigentes = filas.Where(x => x.Estado != R.Retirado).ToList();
        var suscripciones = vigentes.Select(x => R.SuscripcionVence(x.Atributos)).Where(f => f != null).Select(f => f!.Value).ToList();
        return Ok(new
        {
            total = vigentes.Count,
            retirados = filas.Count - vigentes.Count,
            criticos = vigentes.Count(x => x.Criticidad == "Alta"),
            sinResponsable = vigentes.Count(x => x.PersonaId == null),
            garantiaVencida = vigentes.Count(x => x.GarantiaFin < hoy),
            garantiaPorVencer = vigentes.Count(x => x.GarantiaFin >= hoy && x.GarantiaFin <= hoy.AddDays(90)),
            suscripcionVencida = suscripciones.Count(f => f < hoy),
            suscripcionPorVencer = suscripciones.Count(f => f >= hoy && f <= hoy.AddDays(R.DiasAvisoSuscripcion)),
            suscripciones = suscripciones.Count,
            porRevisar = filas.Count(x => x.Revision != null),
            conFaltantes = filas.Count(x => x.Pendientes != null),
            porSede = Conteo(vigentes.Select(x => x.Sede)),
            porTipo = Conteo(vigentes.Select(x => R.NombreTipo.GetValueOrDefault(x.Tipo, x.Tipo))),
            porCategoria = Conteo(vigentes.Select(x => x.Categoria)),
            porEstado = Conteo(filas.Select(x => R.Estados.GetValueOrDefault(x.Estado, x.Estado))),
        });
    }

    // ─────────────────────────── Personas ───────────────────────────
    [HttpGet("personas")]
    public async Task<IActionResult> Personas() => Ok(await db.InvPersonas.AsNoTracking()
        .OrderBy(x => x.Apellidos).ThenBy(x => x.Nombres)
        .Select(x => new
        {
            x.Id, x.EsGrupo, x.Integrantes, x.Apellidos, x.Nombres, x.CodigoSap, x.Area, x.Puesto, x.Correo, x.SedeId, x.Activo,
            sede = x.Sede != null ? x.Sede.Nombre : null,
            activos = db.InvActivos.Count(a => a.PersonaId == x.Id && !a.Eliminado),
        }).ToListAsync());

    [HttpPost("personas")]
    public Task<IActionResult> CrearPersona([FromBody] InvPersonaRequest r) => GuardarPersona(null, r);

    [HttpPut("personas/{id:int}")]
    public Task<IActionResult> EditarPersona(int id, [FromBody] InvPersonaRequest r) => GuardarPersona(id, r);

    async Task<IActionResult> GuardarPersona(int? id, InvPersonaRequest r)
    {
        var apellidos = r.Apellidos?.Trim() ?? ""; var nombres = r.Nombres?.Trim() ?? "";
        if (new[] { r.CodigoSap, r.Area, r.Puesto, r.Correo }.Any(s => s?.Length > 100)) return Mal("Los campos admiten hasta 100 caracteres");
        if (r.SedeId is { } s && !await db.InvSedes.AnyAsync(x => x.Id == s)) return Mal("Sede inválida");
        var p = id is null ? new InvPersona() : await db.InvPersonas.FindAsync(id);
        if (p is null) return NotFound();
        var area = Limpio(r.Area);
        if (area is not null && area != p.Area && !await db.InvAreas.AnyAsync(x => x.Nombre == area && x.Activo)) return Mal("Elige un área de la lista");
        var esGrupo = r.EsGrupo ?? p.EsGrupo;
        if (esGrupo)
        {
            if (apellidos.Length is 0 or > 100) return Mal("Escribe el nombre del puesto (máx. 100)");
            if (r.Integrantes?.Length > 2000) return Mal("Los integrantes admiten hasta 2000 caracteres");
            nombres = "";
        }
        else if (apellidos.Length is 0 or > 100 || nombres.Length is 0 or > 100)
            return Mal("Apellidos y nombres son obligatorios (máx. 100)");
        p.EsGrupo = esGrupo; p.Integrantes = esGrupo ? Limpio(r.Integrantes) : null;
        p.Apellidos = apellidos; p.Nombres = nombres; p.CodigoSap = Limpio(r.CodigoSap); p.Area = area;
        p.Puesto = Limpio(r.Puesto); p.Correo = Limpio(r.Correo); p.SedeId = r.SedeId; p.Activo = r.Activo ?? p.Activo;
        if (id is null) db.InvPersonas.Add(p);
        await db.SaveChangesAsync();
        await audit.RegistrarAsync(id is null ? "INVENTARIO_PERSONA_CREADA" : "INVENTARIO_PERSONA_MODIFICADA", $"persona:{p.Id}", $"{apellidos} {nombres}");
        return Ok(new { p.Id });
    }

    // ─────────────────────────── Catálogos (solo admin) ───────────────────────────
    [HttpPost("catalogos/{catalogo}")]
    [Authorize(Roles = "admin")]
    public Task<IActionResult> CrearCatalogo(string catalogo, [FromBody] InvCatalogoRequest r) => GuardarCatalogo(catalogo, null, r);

    [HttpPut("catalogos/{catalogo}/{id:int}")]
    [Authorize(Roles = "admin")]
    public Task<IActionResult> EditarCatalogo(string catalogo, int id, [FromBody] InvCatalogoRequest r) => GuardarCatalogo(catalogo, id, r);

    // Trae las vías de Configuración (peajes) como zonas de la sede equivalente. Se puede repetir: no duplica ni pisa lo editado.
    [HttpPost("zonas/importar-vias")]
    [Authorize(Roles = "admin")]
    public async Task<IActionResult> ImportarVias()
    {
        static string Clave(string? s)
        {
            var d = (s ?? "").Normalize(NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark);
            return new string(d.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant().Replace("km", "");
        }
        var sedes = await db.InvSedes.ToListAsync();
        var vias = await db.Vias.AsNoTracking().Include(v => v.Estacion).Where(v => v.Activo && v.Estacion.Activo)
            .OrderBy(v => v.EstacionId).ThenBy(v => v.Numero).ToListAsync();
        var existentes = (await db.InvZonas.AsNoTracking().Select(z => new { z.SedeId, z.Codigo }).ToListAsync()).Select(z => (z.SedeId, z.Codigo)).ToHashSet();
        int creadas = 0, yaEstaban = 0;
        List<string> sinSede = [], omitidas = [];
        foreach (var v in vias)
        {
            var sede = sedes.FirstOrDefault(s => Clave(s.Nombre) == Clave(v.Estacion.Nombre) || Clave(s.Codigo) == Clave(v.Estacion.Nombre));
            if (sede is null) { if (!sinSede.Contains(v.Estacion.Nombre)) sinSede.Add(v.Estacion.Nombre); continue; }
            var codigo = R.LimpiarCodigo(v.Numero);
            if (!R.CodigoValido(codigo) || codigo == R.SinZona) { omitidas.Add($"{v.Estacion.Nombre} {v.Numero}"); continue; }
            if (!existentes.Add((sede.Id, codigo))) { yaEstaban++; continue; }
            db.InvZonas.Add(new InvZona { SedeId = sede.Id, Codigo = codigo, Nombre = string.IsNullOrWhiteSpace(v.Nombre) ? $"Vía {v.Numero}" : v.Nombre.Trim() });
            creadas++;
        }
        await db.SaveChangesAsync();
        await audit.RegistrarAsync("INVENTARIO_CATALOGO", "zonas:importar-vias", $"{creadas} creadas, {yaEstaban} ya estaban");
        return Ok(new { creadas, yaEstaban, sinSede, omitidas });
    }

    async Task<IActionResult> GuardarArea(int? id, InvCatalogoRequest r)
    {
        var e = id is null ? new InvArea() : await db.InvAreas.FindAsync(id);
        if (e is null) return NotFound();
        var nombre = r.Nombre?.Trim() ?? e.Nombre;
        if (nombre.Length is 0 or > 100) return Mal("El nombre es obligatorio (máx. 100)");
        var minus = nombre.ToLower();
        if (await db.InvAreas.AnyAsync(x => x.Nombre.ToLower() == minus && x.Id != id)) return Mal("Ya existe un área con ese nombre");
        var anterior = e.Nombre;
        e.Nombre = nombre; e.Activo = r.Activo ?? e.Activo;
        if (id is null) db.InvAreas.Add(e);
        else if (anterior != nombre)
            foreach (var p in await db.InvPersonas.Where(x => x.Area == anterior).ToListAsync()) p.Area = nombre;
        await db.SaveChangesAsync();
        await audit.RegistrarAsync("INVENTARIO_CATALOGO", $"areas:{id}", nombre);
        return Ok(new { ok = true });
    }

    async Task<IActionResult> GuardarModelo(int? id, InvCatalogoRequest r)
    {
        var e = id is null ? new InvModelo() : await db.InvModelos.FindAsync(id);
        if (e is null) return NotFound();
        var marca = r.Marca?.Trim() ?? e.Marca;
        var nombre = r.Nombre?.Trim() ?? e.Nombre;
        if (marca.Length is 0 or > 100) return Mal("La marca es obligatoria (máx. 100)");
        if (nombre.Length > 100) return Mal("El modelo admite hasta 100 caracteres");
        var (m, n) = (marca.ToLower(), nombre.ToLower());
        if (await db.InvModelos.AnyAsync(x => x.Marca.ToLower() == m && x.Nombre.ToLower() == n && x.Id != id)) return Mal("Esa marca y modelo ya están en la lista");
        // Corregir el nombre corrige también los activos que lo tenían
        if (id is not null && (marca != e.Marca || nombre != e.Nombre))
        {
            var (marcaAntes, modeloAntes) = (e.Marca, e.Nombre == "" ? null : e.Nombre);
            foreach (var a in await db.InvActivos.Where(x => x.Marca == marcaAntes && x.Modelo == modeloAntes).ToListAsync())
            { a.Marca = marca; a.Modelo = Limpio(nombre); }
        }
        e.Marca = marca; e.Nombre = nombre; e.Activo = r.Activo ?? e.Activo;
        if (id is null) db.InvModelos.Add(e);
        await db.SaveChangesAsync();
        await audit.RegistrarAsync("INVENTARIO_CATALOGO", $"modelos:{id}", $"{marca} {nombre}");
        return Ok(new { ok = true });
    }

    async Task<IActionResult> GuardarCatalogo(string catalogo, int? id, InvCatalogoRequest r)
    {
        if (catalogo == "areas") return await GuardarArea(id, r);
        if (catalogo == "modelos") return await GuardarModelo(id, r);
        var codigo = R.LimpiarCodigo(r.Codigo);
        var nombre = r.Nombre?.Trim() ?? "";
        if (!R.CodigoValido(codigo)) return Mal("El código debe tener de 1 a 4 letras o números, sin espacios ni guiones");
        if (nombre.Length is 0 or > 100) return Mal("El nombre es obligatorio (máx. 100)");

        switch (catalogo)
        {
            case "sedes":
            {
                if (await db.InvSedes.AnyAsync(x => x.Codigo == codigo && x.Id != id)) return Mal("Ya existe una sede con ese código");
                var e = id is null ? new InvSede() : await db.InvSedes.FindAsync(id);
                if (e is null) return NotFound();
                e.Codigo = codigo; e.Nombre = nombre; e.Activo = r.Activo ?? e.Activo;
                if (id is null) db.InvSedes.Add(e);
                break;
            }
            case "zonas":
            {
                if (codigo == R.SinZona) return Mal($"“{R.SinZona}” está reservado para los activos sin zona");
                var e = id is null ? new InvZona() : await db.InvZonas.FindAsync(id);
                if (e is null) return NotFound();
                var sedeId = id is null ? r.SedeId ?? 0 : e.SedeId;     // una zona no cambia de sede
                if (!await db.InvSedes.AnyAsync(x => x.Id == sedeId)) return Mal("Elige la sede de la zona");
                if (await db.InvZonas.AnyAsync(x => x.SedeId == sedeId && x.Codigo == codigo && x.Id != id)) return Mal("Esa sede ya tiene una zona con ese código");
                e.SedeId = sedeId; e.Codigo = codigo; e.Nombre = nombre; e.Activo = r.Activo ?? e.Activo;
                if (id is null) db.InvZonas.Add(e);
                break;
            }
            case "categorias":
            {
                var e = id is null ? new InvCategoria() : await db.InvCategorias.FindAsync(id);
                if (e is null) return NotFound();
                var tipo = r.Tipo ?? e.Tipo;
                if (!R.PrefijoTipo.ContainsKey(tipo)) return Mal("Elige el tipo");
                if (id is not null && tipo != e.Tipo && await db.InvActivos.AnyAsync(x => x.CategoriaId == id))
                    return Mal("No se puede cambiar el tipo de una categoría con activos");
                if (await db.InvCategorias.AnyAsync(x => x.Tipo == tipo && x.Codigo == codigo && x.Id != id)) return Mal("Ya existe una categoría con ese código en ese tipo");
                if (r.Campos is { } campos)
                {
                    if (campos.Any(x => !R.Campos.ContainsKey(x))) return Mal("Hay un campo que no existe");
                    e.Campos = string.Join(',', R.Campos.Keys.Where(campos.Contains));
                }
                if (r.ClaseId is { } claseId)
                {
                    if (claseId != 0 && !await db.InvClases.AnyAsync(x => x.Id == claseId)) return Mal("La clase no existe");
                    e.ClaseId = claseId == 0 ? null : claseId;
                }
                else if (id is null)   // sin elegir: la clase habitual de su tipo
                    e.ClaseId = await db.InvClases.Where(x => x.Clave == R.ClasePorTipo(tipo)).Select(x => (int?)x.Id).FirstOrDefaultAsync();
                e.Tipo = tipo; e.Codigo = codigo; e.Nombre = nombre; e.Activo = r.Activo ?? e.Activo;
                if (id is null) db.InvCategorias.Add(e); else await RecalcularPendientes(e);
                break;
            }
            default: return NotFound();
        }
        await db.SaveChangesAsync();
        await audit.RegistrarAsync("INVENTARIO_CATALOGO", $"{catalogo}:{id}", $"{codigo} {nombre}");
        return Ok(new { ok = true });
    }
}
