using System.ComponentModel.DataAnnotations.Schema;

namespace AunorApi.Models;

// Poste SOS con módulo GSM. Manda un SMS periódico ("estoy vivo") que un celular Android dedicado reenvía a Sigma;
// si pasa mucho sin SMS, ese mismo celular lo llama para comprobar que sigue vivo.
// Fechas en hora de Lima (el contenedor corre con TZ=America/Lima), igual que el resto de Sigma.
public class PosteSos
{
    public int Numero { get; set; }                  // el número que viene en el SMS ("Poste: 22"); no es identity
    public string? TelefonoSms { get; set; }         // remitente del último SMS
    public string? NumeroLlamada { get; set; }       // opcional: si existe se marca este número en vez del remitente
    public bool Activo { get; set; } = true;         // un poste dado de baja ni se llama ni cuenta en los totales

    public DateTime? UltimoSms { get; set; }
    public string? UltimoSmsTexto { get; set; }
    public int? Senal { get; set; }                  // "Sgn:25"
    public decimal? Bateria { get; set; }            // "Bat:13.7v"
    public decimal? BatMax { get; set; }             // "BatMax:14.5v - ..." (opcional; la fecha no se guarda)
    public decimal? BatMin { get; set; }             // "BatMin:12.4v - ..." (opcional)

    public DateTime? LlamadaFecha { get; set; }
    public bool? LlamadaOk { get; set; }
    public int? LlamadaDuracionSeg { get; set; }
    public byte LlamadaIntentos { get; set; }        // fallos seguidos
    public DateTime? NoConfirmadoDesde { get; set; } // primera llamada "posible buzón" de la racha actual

    // Perfil de respuesta (no se guarda; se calcula de sus últimas llamadas contestadas): fracción que duró ≤ DuracionMaxPosteSeg.
    // Hay postes que contestan en 5–7 s ("rápidos") y otros en 8–9 s ("lentos"), lo mismo que el buzón del operador.
    [NotMapped] public double? FraccionCortas { get; set; }
}

// Cada SMS recibido (heartbeat): para medir SMS perdidos y ver la tendencia de batería y señal
public class PosteSosSms
{
    public long Id { get; set; }
    public int PosteNumero { get; set; }
    public DateTime Fecha { get; set; }
    public string? Telefono { get; set; }
    public int? Senal { get; set; }
    public decimal? Bateria { get; set; }
    public decimal? BatMin { get; set; }
    public decimal? BatMax { get; set; }
}

// Caída de un poste: más de UmbralCaidaMin (150 min: dos SMS seguidos) sin SMS (ver CaidasReglas). La calcula PostesSosCaidasService a partir de
// PosteSosSms, así que se puede recalcular hacia atrás. Hora de Lima.
public class PosteSosCaida
{
    public int Id { get; set; }
    public int PosteNumero { get; set; }
    public DateTime Inicio { get; set; }             // último SMS antes del silencio
    public DateTime? Fin { get; set; }               // primer SMS después; null mientras siga caído
    public string Tipo { get; set; } = "Real";       // Real | FallaLectura | SoloSms | Mantenimiento (CaidasReglas)
    public string? Motivo { get; set; }              // nota manual (causa encontrada en campo)

    // Estado del poste al caer y al volver: para buscar patrones (batería baja de madrugada, poca señal...)
    public int? SenalInicio { get; set; }
    public decimal? BateriaInicio { get; set; }
    public int? SenalFin { get; set; }
    public decimal? BateriaFin { get; set; }
    public decimal? BatMinFin { get; set; }          // "BatMin" que trae el SMS de regreso

    // Llamadas de verificación durante la caída: si contestó, el poste estaba vivo y lo que falló fue el SMS
    public int LlamadasContestadas { get; set; }
    public int LlamadasSinRespuesta { get; set; }
    public DateTime Actualizado { get; set; }
}

// Historial de llamadas de verificación: sirve para medir cuántos SMS se pierden
public class PosteSosLlamada
{
    public int Id { get; set; }
    public int PosteNumero { get; set; }
    public DateTime Fecha { get; set; }
    public int DuracionSeg { get; set; }
    public bool Ok { get; set; }
}
