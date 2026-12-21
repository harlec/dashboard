namespace AunorApi.Models;

// Caída de una cámara por correo: más de 90 min sin correo. Inicio = último correo antes del silencio; Fin = primer
// correo después (null mientras siga caída). Horas en UTC.
//   Grupo "monitoreo": Camara = número con 2 cifras (CAM_MON_05 → "05")
//   Grupo "puentes":   Camara = código del correo (PTE_CARRIZAL_01 → "CARRIZAL_01")
// Tipo: Real | FallaLectura (todo el grupo sin correo, p. ej. límite diario de Gmail) | Mantenimiento (ver CaidasReglas)
public class CamaraCaida
{
    public int Id { get; set; }
    public string Grupo { get; set; } = "";
    public string Camara { get; set; } = "";
    public DateTime Inicio { get; set; }
    public DateTime? Fin { get; set; }
    public string Tipo { get; set; } = "Real";
    public string? Motivo { get; set; }
    public DateTime Creado { get; set; }
}

// Cada correo de cámara recibido (hora del evento, UTC): de aquí se calculan las caídas, y sirve para ver patrones
public class CamaraCorreo
{
    public long Id { get; set; }
    public string Grupo { get; set; } = "";      // monitoreo | puentes
    public string Camara { get; set; } = "";     // como en CamaraCaida
    public DateTime Fecha { get; set; }
}
