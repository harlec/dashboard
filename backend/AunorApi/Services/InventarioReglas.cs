using System.Text.RegularExpressions;
using AunorApi.Models;
using Microsoft.EntityFrameworkCore;
using AunorApi.Data;

namespace AunorApi.Services;

// Reglas del identificador de activos. Es la misma nomenclatura del CMDB:
//   TIPO-SEDE-CATEGORÍA-ZONA-NNN   (ej. HW-LIM-SRV-NNN-001)
public static partial class InventarioReglas
{
    public const string SinZona = "NNN";
    public const int MaxCorrelativo = 99999;

    public static readonly IReadOnlyDictionary<string, string> PrefijoTipo = new Dictionary<string, string>
    {
        ["Hardware"] = "HW", ["Network"] = "NET", ["Service"] = "SRV", ["License"] = "LIC", ["Power"] = "PWR",
    };

    public static readonly IReadOnlyDictionary<string, string> Estados = new Dictionary<string, string>
    {
        ["Active"] = "Activo", ["Inactive"] = "Inactivo", ["Under Maintenance"] = "En mantenimiento", ["Retired"] = "Retirado",
    };

    public static readonly IReadOnlyDictionary<string, string> Criticidades = new Dictionary<string, string>
    {
        ["Critical"] = "Crítico", ["High"] = "Alto", ["Medium"] = "Medio", ["Low"] = "Bajo",
    };

    // Un guion dentro de un componente rompería el identificador
    [GeneratedRegex("^[A-Z0-9]{1,4}$")]
    private static partial Regex Componente();

    public static string LimpiarCodigo(string? s) => (s ?? "").Trim().ToUpperInvariant();
    public static bool CodigoValido(string codigo) => Componente().IsMatch(codigo);

    public static string Prefijo(string tipo, string sede, string categoria, string? zona) =>
        $"{PrefijoTipo[tipo]}-{sede}-{categoria}-{(string.IsNullOrEmpty(zona) ? SinZona : zona)}";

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
                ("Service", "APP", "Aplicación"), ("License", "SW", "Licencia de software"),
            })
                db.InvCategorias.Add(new InvCategoria { Tipo = tipo, Codigo = codigo, Nombre = nombre });
        }
        await db.SaveChangesAsync();
    }
}
