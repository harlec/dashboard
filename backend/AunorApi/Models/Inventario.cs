namespace AunorApi.Models;

// Inventario de activos de TI. Nombres y valores compatibles con el CMDB (para enlazarlos después).
// Catálogos: nunca se borran, se desactivan (Activo=false).

public class InvSede
{
    public int Id { get; set; }
    public string Codigo { get; set; } = "";   // código corto de la sede
    public string Nombre { get; set; } = "";
    public bool Activo { get; set; } = true;
}

public class InvZona
{
    public int Id { get; set; }
    public int SedeId { get; set; }
    public string Codigo { get; set; } = "";   // código corto de la zona o vía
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
    public string? Campos { get; set; }        // campos que muestra su formulario, separados por coma; null = los de siempre
    public int? ClaseId { get; set; }          // clase CMDB (Cómputo, Red, Telecom…): pestañas y columnas de la lista
    public bool Activo { get; set; } = true;
}

// Áreas de la organización (Tecnologías de Información, Finanzas…). InvPersona.Area guarda el nombre;
// al renombrar un área se actualizan sus personas.
public class InvArea
{
    public int Id { get; set; }
    public string Nombre { get; set; } = "";
    public bool Activo { get; set; } = true;
}

// Marcas y modelos para elegir al registrar. El activo guarda el texto; al renombrar se actualizan sus activos.
public class InvModelo
{
    public int Id { get; set; }
    public string Marca { get; set; } = "";
    public string Nombre { get; set; } = "";   // vacío: la marca sin modelo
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
    public string Estado { get; set; } = "En uso";        // En uso | En stock | En reparación | Retirado
    public string Criticidad { get; set; } = "Media";     // Alta | Media | Baja
    public string? Marca { get; set; }
    public string? Modelo { get; set; }
    public string? Serie { get; set; }
    public string? Hostname { get; set; }
    public string? Ip { get; set; }
    public string? Mac { get; set; }
    public string? CodigoInventario { get; set; }
    public DateTime? FechaCompra { get; set; }
    public DateTime? GarantiaFin { get; set; }
    public decimal? Costo { get; set; }
    public string Moneda { get; set; } = "USD";          // USD | PEN
    public string? Notas { get; set; }
    public string? CentroCosto { get; set; }
    public string? NumeroLinea { get; set; }   // línea móvil; no se repite
    public string? PlanTarifario { get; set; }
    public string? Dominio { get; set; }
    public string? Virtualizacion { get; set; }  // servidores: Fisico | VMware | HyperV
    public int? HostId { get; set; }             // servidor físico donde corre una máquina virtual
    public int? InstaladoEnId { get; set; }      // equipo o punto que lo lleva: chip en router, router en poste
    public string? Operador { get; set; }        // línea móvil: Entel, Claro…
    public string? ZonaTexto { get; set; }       // ubicación libre: "km 530+350 · Centro del óvalo", "Vía 3 · S-N"
    public string? Atributos { get; set; }       // JSON con los atributos de la clase que no tienen columna propia
    public bool PosibleDuplicado { get; set; }   // mismo número de línea o serie que otro, o marcado REPETIDO
    public string? CustodioArea { get; set; }    // custodio cuando es un área y no una persona
    public string? Pendientes { get; set; }      // datos que faltan, separados por coma (InventarioReglas.Pendientes); null = completo
    public string? Revision { get; set; }        // avisos por revisar, JSON [{campos:[], nota}] (InventarioReglas.LeerRevision)
    public int CreadoPorUsuarioId { get; set; }
    public DateTime CreadoEn { get; set; }
    public DateTime ModificadoEn { get; set; }
    public bool Eliminado { get; set; }        // borrado lógico: el código no se reutiliza

    public InvCategoria Categoria { get; set; } = null!;
    public InvSede Sede { get; set; } = null!;
    public InvZona? Zona { get; set; }
    public InvPersona? Persona { get; set; }
}

// ── CMDB (sqlserver/migration_inventario_cmdb.sql) ──

// Clase de CI: agrupa categorías con los mismos atributos. AtributosDef es un JSON:
// [{ clave, etiqueta, tipo: texto|numero|fecha|lista|bool, origen: col|json|rel, en_lista: 1-4, orden, obligatorio, opciones }]
public class InvClase
{
    public int Id { get; set; }
    public string Clave { get; set; } = "";
    public string Nombre { get; set; } = "";
    public int Orden { get; set; }
    public string AtributosDef { get; set; } = "[]";
    public bool Activo { get; set; } = true;
}

public class InvRelacionTipo
{
    public int Id { get; set; }
    public string Clave { get; set; } = "";     // instalado_en | corre_en | depende_de | conecta_a | licencia_asignada
    public string Directo { get; set; } = "";   // "Instalado en"
    public string Inverso { get; set; } = "";   // "Tiene instalado"
}

public class InvRelacion
{
    public int Id { get; set; }
    public int OrigenId { get; set; }
    public int? DestinoId { get; set; }          // null si el destino aún no es un CI
    public string? DestinoTexto { get; set; }
    public int TipoId { get; set; }
    public DateTime CreadoEn { get; set; }
    public InvRelacionTipo Tipo { get; set; } = null!;
}

public class InvHistorial
{
    public long Id { get; set; }
    public int ActivoId { get; set; }
    public string Usuario { get; set; } = "";
    public string Accion { get; set; } = "";     // alta | edicion | cambio_estado | reasignacion | retiro
    public string? Detalle { get; set; }         // JSON {campo: [antes, después]}
    public DateTime Fecha { get; set; }
}
