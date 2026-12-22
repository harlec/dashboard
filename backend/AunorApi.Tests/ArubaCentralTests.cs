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
    [InlineData("Feb 8, 2027 UTC", "2027-02-08")]          // co-termination
    [InlineData("Oct 15, 2029 UTC", "2029-10-15")]
    [InlineData("2027-03-01T00:00:00Z", "2027-03-01")]     // licencia por equipo
    [InlineData("N/A", null)]
    [InlineData(null, null)]
    public void La_fecha_de_licencia_de_Meraki_acepta_sus_dos_formatos(string? texto, string? esperado) =>
        Assert.Equal(esperado is null ? null : DateTime.Parse(esperado), MerakiService.FechaLicencia(texto));

    [Fact]
    public void Meraki_pagina_con_la_cabecera_Link()
    {
        var link = "<https://api.meraki.com/api/v1/organizations/1/devices?perPage=1000&startingAfter=0000>; rel=first, " +
                   "<https://api.meraki.com/api/v1/organizations/1/devices?perPage=1000&startingAfter=Q2KD-ZRYS-HZMX>; rel=next";
        Assert.Equal("https://api.meraki.com/api/v1/organizations/1/devices?perPage=1000&startingAfter=Q2KD-ZRYS-HZMX", MerakiService.SiguientePagina(link));
        Assert.Null(MerakiService.SiguientePagina("<https://api.meraki.com/x>; rel=first"));
        Assert.Null(MerakiService.SiguientePagina(null));
    }

    [Theory]
    [InlineData("ONLINE", true)]
    [InlineData("Online", true)]
    [InlineData("OFFLINE", false)]
    [InlineData(null, false)]
    public void El_estado_de_Aruba_se_compara_sin_mayusculas(string? estado, bool enLinea) =>
        Assert.Equal(enLinea, new ArubaSwitch("S1", null, null, estado, null, null, null, null, null, null).EnLinea);
}
