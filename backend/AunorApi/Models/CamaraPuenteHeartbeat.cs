namespace AunorApi.Models;

// Último correo de cada cámara de puente ("PTE_CARRIZAL_01" en el correo → Codigo "CARRIZAL_01")
public class CamaraPuenteHeartbeat
{
    public string Codigo { get; set; } = "";
    public DateTime? UltimoEmail { get; set; }
    public string? Asunto { get; set; }
    public string? Remitente { get; set; }
    public DateTime Actualizado { get; set; }
}
