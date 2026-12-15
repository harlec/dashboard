using System.Text.RegularExpressions;
using AunorApi.Models;
using Microsoft.EntityFrameworkCore;
using AunorApi.Data;

namespace AunorApi.Services;

// Reglas del identificador de activos:
//   TIPO-CATEGORÍA-NNN   (ej. HW-NB-001)
// No lleva sede ni zona: el equipo se traslada y el código no cambia.
public static partial class InventarioReglas
{
    public const string SinZona = "NNN";
    public const string Retirado = "Retirado";
    public const int MaxCorrelativo = 99999;

    public static readonly IReadOnlyDictionary<string, string> PrefijoTipo = new Dictionary<string, string>
    {
        ["Hardware"] = "HW", ["Network"] = "NET", ["Service"] = "SRV", ["License"] = "LIC", ["Power"] = "PWR",
    };

    // El valor guardado de tipo es el del CMDB (inglés); esto es solo lo que ve el usuario
    public static readonly IReadOnlyDictionary<string, string> NombreTipo = new Dictionary<string, string>
    {
        ["Hardware"] = "Equipos", ["Network"] = "Redes", ["Service"] = "Servicios", ["License"] = "Licencias", ["Power"] = "Energía",
    };

    public static readonly IReadOnlyDictionary<string, string> Estados = new Dictionary<string, string>
    {
        ["En uso"] = "En uso", ["En stock"] = "En stock", ["En reparación"] = "En reparación", [Retirado] = "Retirado",
    };

    public static readonly IReadOnlyDictionary<string, string> Criticidades = new Dictionary<string, string>
    {
        ["Alta"] = "Alta", ["Media"] = "Media", ["Baja"] = "Baja",
    };

    // Campos que cada categoría puede mostrar u ocultar. Categoría, sede, nombre, estado y notas salen siempre.
    public static readonly IReadOnlyDictionary<string, string> Campos = new Dictionary<string, string>
    {
        ["virtualizacion"] = "Tipo de servidor (físico o virtual)", ["zona"] = "Zona / vía", ["instaladoEn"] = "Instalado en", ["responsable"] = "Responsable", ["criticidad"] = "Criticidad",
        ["numeroLinea"] = "N.º de línea", ["operador"] = "Operador", ["plan"] = "Plan tarifario", ["centroCosto"] = "Centro de costo",
        ["marca"] = "Marca", ["modelo"] = "Modelo", ["serie"] = "Número de serie", ["hostname"] = "Hostname",
        ["dominio"] = "Dominio", ["ip"] = "Dirección IP", ["mac"] = "MAC", ["codigoInventario"] = "Código de inventario",
        ["fechaCompra"] = "Fecha de compra", ["garantiaFin"] = "Fin de garantía", ["costo"] = "Costo",
    };

    public static readonly IReadOnlyDictionary<string, string> Virtualizaciones = new Dictionary<string, string>
    {
        ["Fisico"] = "Físico", ["VMware"] = "Virtual VMware", ["HyperV"] = "Virtual Hyper-V",
    };

    // Dominios de red que se pueden elegir
    public static readonly string[] Dominios = ["tcptoll.aunor", "pe.aleatica.com"];

    public static bool EsVirtual(string? v) => v is "VMware" or "HyperV";

    // Clase CMDB que recibe una categoría nueva si no se elige (ver migration_inventario_cmdb.sql)
    public static string ClasePorTipo(string tipo) => tipo switch
    {
        "Network" => "red", "Service" => "tel", "License" => "sw", "Power" => "cam", _ => "cmp",
    };

    // Lo que no tiene una máquina virtual: no se muestra, no se exige y no se guarda
    public static readonly string[] SoloFisico = ["marca", "modelo", "serie", "codigoInventario", "fechaCompra", "garantiaFin", "costo"];

    // Lo que muestra una categoría sin configurar. Debe coincidir con "porDefecto" de Ajustes.tsx
    public static string[] CamposPorDefecto(string tipo, string categoria) => Campos.Keys.Where(k => k switch
    {
        "numeroLinea" or "operador" or "plan" or "centroCosto" => false,
        "dominio" => tipo is "Hardware" or "Network",
        "virtualizacion" => tipo == "Hardware" && categoria == "SRV",
        _ => true,
    }).ToArray();

    public const string CamposLineaMovil = "instaladoEn,responsable,numeroLinea,operador,plan,centroCosto,costo";

    public static string[] CamposDe(InvCategoria c) =>
        c.Campos is null ? CamposPorDefecto(c.Tipo, c.Codigo) : c.Campos.Split(',', StringSplitOptions.RemoveEmptyEntries);

    // Un guion dentro de un componente rompería el identificador
    [GeneratedRegex("^[A-Z0-9]{1,4}$")]
    private static partial Regex Componente();

    public static string LimpiarCodigo(string? s) => (s ?? "").Trim().ToUpperInvariant();
    public static bool CodigoValido(string codigo) => Componente().IsMatch(codigo);

    public static string Prefijo(string tipo, string categoria) => $"{PrefijoTipo[tipo]}-{categoria}";

    public static string Armar(string prefijo, int correlativo) => $"{prefijo}-{correlativo:D3}";

    /// <summary>Siguiente correlativo libre: el mayor usado + 1 (los huecos no se rellenan).</summary>
    public static int Siguiente(string prefijo, IEnumerable<string> existentes)
    {
        var max = 0;
        foreach (var c in existentes)
            if (c.StartsWith(prefijo + "-", StringComparison.OrdinalIgnoreCase)
                && int.TryParse(c[(prefijo.Length + 1)..], out var n) && n > max)
                max = n;
        return max + 1;
    }
}

// Catálogos iniciales. Cada tabla se siembra solo si está vacía: lo que se edite en Ajustes manda.
public static class InventarioSeed
{
    public static async Task AplicarAsync(AppDbContext db)
    {
        if (!await db.InvSedes.AnyAsync())
        {
            // Mismos códigos de sede que usa la Bitácora
            foreach (var (codigo, nombre) in new[] { ("LIM", "Lima"), ("NCH", "Nuevo Chimbote"), ("FOR", "Fortaleza"),
                         ("HUA", "Huarmey"), ("402", "KM 402"), ("SAN", "Santa"), ("VIR", "Virú") })
                db.InvSedes.Add(new InvSede { Codigo = codigo, Nombre = nombre });
        }
        if (!await db.InvCategorias.AnyAsync())
        {
            foreach (var (tipo, codigo, nombre) in new[]
            {
                ("Hardware", "SRV", "Servidor"), ("Hardware", "PC", "PC"), ("Hardware", "NB", "Laptop"),
                ("Hardware", "PRN", "Impresora"), ("Hardware", "CAM", "Cámara CCTV"), ("Hardware", "OCR", "Cámara OCR"),
                ("Hardware", "BAR", "Barrera vehicular"), ("Hardware", "SOS", "Dispositivo SOS"),
                ("Hardware", "DSP", "Señalización electrónica"),
                ("Network", "SW", "Switch"), ("Network", "RTR", "Router"), ("Network", "FW", "Firewall"),
                ("Network", "AP", "Access point"), ("Network", "LNK", "Enlace WAN/MPLS"),
                ("Power", "UPS", "UPS"), ("Power", "GEN", "Generador"),
                ("Service", "APP", "Aplicación"), ("License", "SW", "Licencia de software"), ("Service", "LM", "Línea móvil"),
            })
                db.InvCategorias.Add(new InvCategoria { Tipo = tipo, Codigo = codigo, Nombre = nombre, Campos = codigo == "LM" ? InventarioReglas.CamposLineaMovil : null });
        }
        if (!await db.InvAreas.AnyAsync())
        {
            foreach (var nombre in new[] { "Administración", "Contabilidad", "Dirección General de Concesión", "Finanzas", "Gerencia Jurídica",
                         "Gerencia Técnica", "Mantenimiento", "Operaciones", "Personas y Cultura", "Planeación y Control de Gestión",
                         "Safety", "Sostenibilidad", "Tecnología de Información" })
                db.InvAreas.Add(new InvArea { Nombre = nombre });
        }
        if (!await db.InvModelos.AnyAsync())
            db.InvModelos.AddRange(InventarioModelos.Iniciales().Select(x => new InvModelo { Marca = x.Marca, Nombre = x.Modelo }));
        await db.SaveChangesAsync();
    }
}
