using AunorApi.Services;
using Xunit;

namespace AunorApi.Tests;

public class ArubaCentralTests
{
    [Theory]
    [InlineData("us4", "https://us4.api.central.arubanetworks.com")]
    [InlineData(" de1.api.central.arubanetworks.com/ ", "https://de1.api.central.arubanetworks.com")]
    [InlineData("https://ca1.api.central.arubanetworks.com/network-monitoring/v1/switches", "https://ca1.api.central.arubanetworks.com")]
    [InlineData("", null)]
    [InlineData("http://us4.api.central.arubanetworks.com", null)]   // solo HTTPS: el token va en la cabecera
    [InlineData("https://sso.common.cloud.hpe.com/as/token.oauth2", null)]   // la dirección del token no es la de la API
    public void La_direccion_de_la_API_acepta_el_cluster_el_host_o_la_URL(string valor, string? esperado) =>
        Assert.Equal(esperado, ArubaCentralService.NormalizarUrl(valor));

    [Theory]
    [InlineData("https://global.api.greenlake.hpe.com/authorization/v2/oauth2/abc123", "https://global.api.greenlake.hpe.com/authorization/v2/oauth2/abc123/token")]
    [InlineData("https://global.api.greenlake.hpe.com/authorization/v2/oauth2/abc123/token", "https://global.api.greenlake.hpe.com/authorization/v2/oauth2/abc123/token")]
    [InlineData("https://sso.common.cloud.hpe.com/as", "https://sso.common.cloud.hpe.com/as/token.oauth2")]
    [InlineData("", null)]
    [InlineData("http://global.api.greenlake.hpe.com/x", null)]
    public void La_url_del_token_de_GreenLake_sale_de_la_url_del_emisor(string emisor, string? esperado) =>
        Assert.Equal(esperado, GreenLakeService.UrlToken(emisor));

    [Theory]
    [InlineData("{\"suscripcion\":\"FOUNDATION_SWITCH_6100\",\"suscripcionVence\":\"2029-10-03\"}", "2029-10-03")]
    [InlineData("{\"firmware\":\"PL.10.13\"}", null)]
    [InlineData("no es json", null)]
    [InlineData(null, null)]
    public void La_fecha_de_vencimiento_de_la_suscripcion_se_lee_de_los_atributos(string? atributos, string? esperado) =>
        Assert.Equal(esperado is null ? null : DateTime.Parse(esperado), AunorApi.Services.InventarioReglas.SuscripcionVence(atributos));

    [Theory]
    [InlineData("ONLINE", true)]
    [InlineData("Online", true)]
    [InlineData("OFFLINE", false)]
    [InlineData(null, false)]
    public void El_estado_de_Aruba_se_compara_sin_mayusculas(string? estado, bool enLinea) =>
        Assert.Equal(enLinea, new ArubaSwitch("S1", null, null, estado, null, null, null, null, null, null).EnLinea);
}
