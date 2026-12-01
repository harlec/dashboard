namespace AunorApi.Models;

// Inventario de activos de TI. Nombres y valores compatibles con el CMDB (para enlazarlos después).
// Catálogos: nunca se borran, se desactivan (Activo=false).

public class InvSede
{
    public int Id { get; set; }
    public string Codigo { get; set; } = "";   // componente SEDE del identificador
    public string Nombre { get; set; } = "";
    public bool Activo { get; set; } = true;
}

public class InvZona
{
    public int Id { get; set; }
    public int SedeId { get; set; }
    public string Codigo { get; set; } = "";   // componente ZONA; sin zona se usa "NNN"
    public string Nombre { get; set; } = "";
    public bool Activo { get; set; } = true;
    public InvSede Sede { get; set; } = null!;
}

public class InvCategoria
{
    public int Id { get; set; }
    public string Tipo { get; set; } = "";     // Hardware | Network | Service | License | Power
    public string Codigo { get; set; } = "";   // componente CATEGORÍA
    public string Nombre { get; set; } = "";
    public bool Activo { get; set; } = true;
}

// Responsable de activos: una persona o un puesto compartido por el que rotan varias
// (patrulla, módulo, cuadrilla). En un puesto, Apellidos guarda su nombre y Nombres queda vacío.
public class InvPersona
{
    public int Id { get; set; }
    public bool EsGrupo { get; set; }
    public string? Integrantes { get; set; }   // solo puestos compartidos, uno por línea
    public string Apellidos { get; set; } = "";
    public string Nombres { get; set; } = "";
    public string? CodigoSap { get; set; }
    public string? Area { get; set; }
    public string? Puesto { get; set; }
    public string? Correo { get; set; }
    public int? SedeId { get; set; }
    public bool Activo { get; set; } = true;
    public InvSede? Sede { get; set; }
}

public class InvActivo
{
    public int Id { get; set; }
    public string Codigo { get; set; } = "";   // se genera al dar de alta y ya no cambia
    public string Nombre { get; set; } = "";
    public int CategoriaId { get; set; }       // define el tipo
    public int SedeId { get; set; }
    public int? ZonaId { get; set; }
    public int? PersonaId { get; set; }
    public string Estado { get; set; } = "Active";        // Active | Inactive | Under Maintenance | Retired
    public string Criticidad { get; set; } = "Medium";    // Critical | High | Medium | Low
    public string? Marca { get; set; }
    public string? Modelo { get; set; }
    public string? Serie { get; set; }
    public string? Hostname { get; set; }
    public string? Ip { get; set; }
    public string? Mac { get; set; }
    public string? CodigoInventario { get; set; }
    public DateTime? FechaCompra { get; set; }
    public DateTime? GarantiaFin { get; set; }
    public string? Notas { get; set; }
    public int CreadoPorUsuarioId { get; set; }
    public DateTime CreadoEn { get; set; }
    public DateTime ModificadoEn { get; set; }
    public bool Eliminado { get; set; }        // borrado lógico: el código no se reutiliza

    public InvCategoria Categoria { get; set; } = null!;
    public InvSede Sede { get; set; } = null!;
    public InvZona? Zona { get; set; }
    public InvPersona? Persona { get; set; }
}
