using System.Text;
using AunorApi.Services;
using MimeKit;
using Xunit;

namespace AunorApi.Tests;

// Lectura de los correos de las cámaras (mismas reglas que el sistema anterior en PHP)
public class CamarasCorreoTests
{
    static MimeMessage Correo(MimeEntity cuerpo) => new() { Subject = "Prueba_de_mantenimiento", Body = cuerpo };

    [Fact]
    public void Encuentra_la_camara_en_texto_plano() =>
        Assert.Equal(7, CamaraWorkerService.ParseCameraId(CamaraWorkerService.TextoCompleto(
            Correo(new TextPart("plain") { Text = "Evento CAM_MON_07 15/12/2026 18:20:00" }))));

    [Fact]
    public void Encuentra_la_camara_solo_en_html() =>
        Assert.Equal(48, CamaraWorkerService.ParseCameraId(CamaraWorkerService.TextoCompleto(
            Correo(new TextPart("html") { Text = "<p>cam_mon_48</p>" }))));

    [Fact]
    public void Encuentra_la_camara_en_un_adjunto_base64()
    {
        var adjunto = new MimePart("text", "plain")
        {
            Content = new MimeContent(new MemoryStream(Encoding.UTF8.GetBytes("Reporte CAM_MON_23"))),
            ContentTransferEncoding = ContentEncoding.Base64, FileName = "reporte.txt",
        };
        var cuerpo = new Multipart("mixed") { new TextPart("plain") { Text = "Ver adjunto" }, adjunto };
        Assert.Equal(23, CamaraWorkerService.ParseCameraId(CamaraWorkerService.TextoCompleto(Correo(cuerpo))));
    }

    [Fact]
    public void Usa_la_hora_del_evento_en_hora_de_Lima()
    {
        var correo = new DateTime(2026, 12, 15, 23, 25, 0, DateTimeKind.Utc);
        // 18:20 en Lima = 23:20 UTC
        Assert.Equal(new DateTime(2026, 12, 15, 23, 20, 0), CamaraWorkerService.FechaEvento("CAM_MON_07 15/12/2026 18:20:00", correo));
    }

    [Theory]
    [InlineData("CAM_MON_07 sin fecha")]
    [InlineData("CAM_MON_07 01/01/2020 10:00:00")]   // reloj de la cámara desfasado
    [InlineData("CAM_MON_07 31/02/2026 10:00:00")]   // fecha imposible
    public void Sin_fecha_creible_usa_la_hora_del_correo(string texto)
    {
        var correo = new DateTime(2026, 12, 15, 23, 25, 0, DateTimeKind.Utc);
        Assert.Equal(correo, CamaraWorkerService.FechaEvento(texto, correo));
    }

    [Fact]
    public void Lee_los_rangos_de_camaras() =>
        Assert.Equal(new[] { 18, 19, 20, 48, 49 }, CamaraWorkerService.ParseIds("18-20, 48,49").OrderBy(x => x));
}
