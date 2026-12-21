using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Bfs.Core;
using Bfs.Integrations;
using Bfs.Integrations.ApiCliente;

namespace Bfs.Tests;

/// <summary>API de BFS (v1): envío automático al cerrar la pesada y consulta con API key.</summary>
public class ApiBfsTests
{
    private static readonly Guid Empresa1 = TestApi.Empresa1;

    [Fact]
    public void Formato_v1_de_la_pesada()
    {
        var envio = new EnvioV1(EventosApi.Cerrada, Guid.NewGuid(), PesadaV1.Fecha(DateTimeOffset.UtcNow), PesadaV1.Desde(EjemploApi.Pesada(), "Acopio SA", "30-11111111-1"));
        var json = JsonDocument.Parse(JsonSerializer.Serialize(envio, JsonApiV1.Opciones)).RootElement;
        Assert.Equal("pesada.cerrada", json.GetProperty("evento").GetString());
        var p = json.GetProperty("pesada");
        Assert.Equal("00000000-0000-0000-0000-000000000001", p.GetProperty("id").GetString());
        Assert.Equal("cerrada", p.GetProperty("estado").GetString());
        Assert.Equal("kg", p.GetProperty("unidad").GetString());
        Assert.Equal(45320, p.GetProperty("bruto").GetInt32());
        Assert.Equal(15180, p.GetProperty("tara").GetInt32());
        Assert.Equal(30140, p.GetProperty("neto").GetInt32());
        Assert.Equal(45320, p.GetProperty("entrada").GetProperty("peso").GetInt32());
        Assert.Equal(15180, p.GetProperty("salida").GetProperty("peso").GetInt32());
        Assert.Matches(@"^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d[+-]\d\d:\d\d$", p.GetProperty("salida").GetProperty("fecha").GetString());
        Assert.Equal("AB123CD", p.GetProperty("patente_chasis").GetString());
        Assert.Equal("0001-00012345", p.GetProperty("remito").GetString());
        Assert.Equal("30-11111111-1", p.GetProperty("empresa").GetProperty("cuit").GetString());
        // El formato es siempre el mismo: lo que no se cargó va como null.
        Assert.Equal(JsonValueKind.Null, p.GetProperty("cliente").ValueKind);
        Assert.Equal(JsonValueKind.Null, p.GetProperty("anulacion").ValueKind);
    }

    private sealed class SistemaFalso(HttpStatusCode respuesta) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Recibidos { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Recibidos.Add(request);
            return Task.FromResult(new HttpResponseMessage(respuesta) { Content = new StringContent("detalle") });
        }
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, ResultadoEnvio.Enviado)]
    [InlineData(HttpStatusCode.NoContent, ResultadoEnvio.Enviado)]
    [InlineData(HttpStatusCode.Conflict, ResultadoEnvio.Enviado)]
    [InlineData(HttpStatusCode.Unauthorized, ResultadoEnvio.Rechazado)]
    [InlineData(HttpStatusCode.UnprocessableEntity, ResultadoEnvio.Rechazado)]
    [InlineData(HttpStatusCode.InternalServerError, ResultadoEnvio.Reintentar)]
    [InlineData(HttpStatusCode.BadGateway, ResultadoEnvio.Reintentar)]
    public async Task Envio_con_la_clave_en_el_header_elegido(HttpStatusCode respuesta, ResultadoEnvio esperado)
    {
        var sistema = new SistemaFalso(respuesta);
        var config = new Dictionary<string, string>
        {
            [ConfigKeys.ApiEnvioUrl] = "https://cliente.test/pesajes",
            [ConfigKeys.ApiEnvioHeader] = "Authorization",
            [ConfigKeys.ApiEnvioClave] = "Bearer abc"
        };
        var id = Guid.NewGuid();
        var r = await ApiClienteDestino.PostAsync("{}", EventosApi.Cerrada, id, config, new HttpClient(sistema), CancellationToken.None);

        Assert.Equal(esperado, r.Resultado);
        var req = sistema.Recibidos.Single();
        Assert.Equal(HttpMethod.Post, req.Method);
        Assert.Equal("Bearer abc", req.Headers.GetValues("Authorization").Single());
        Assert.Equal("pesada.cerrada", req.Headers.GetValues("X-Bfs-Evento").Single());
        Assert.Equal(id.ToString(), req.Headers.GetValues("X-Bfs-Envio-Id").Single());
    }

    [Fact]
    public async Task Se_encola_al_cerrar_corregir_y_anular_y_las_entradas_solo_si_se_piden()
    {
        await using var api = await TestApi.Iniciar();
        await api.Configurar(new()
        {
            [ConfigKeys.ApiEnvioHabilitado] = "true", [ConfigKeys.ApiEnvioUrl] = "http://127.0.0.1:9/pesajes", [ConfigKeys.ApiEnvioClave] = "secreta"
        });
        using var admin = await api.LoginAdmin();
        using var vendor = await api.LoginVendor();
        async Task<List<string>> Eventos() => (await Json(vendor.GetAsync("/api/integraciones"))).GetProperty("mensajes").EnumerateArray()
            .Where(m => m.GetProperty("destino").GetString() == ApiClienteDestino.Destino)
            .Select(m => m.GetProperty("evento").GetString()!).Reverse().ToList();

        var p = await Json(admin.PostAsJsonAsync("/api/pesadas/entrada", new { empresaId = Empresa1, patenteChasis = "AB123CD", pesoEntrada = 30000 }));
        var id = p.GetProperty("id").GetGuid();
        Assert.Empty(await Eventos());

        await Json(admin.PostAsJsonAsync($"/api/pesadas/{id}/salida", new { pesoSalida = 12000 }));
        Assert.Equal(["pesada.cerrada"], await Eventos());

        (await admin.PostAsJsonAsync($"/api/pesadas/{id}/anular", new { motivo = "Error de carga" })).EnsureSuccessStatusCode();
        Assert.Equal(["pesada.cerrada", "pesada.anulada"], await Eventos());

        await api.Configurar(new() { [ConfigKeys.ApiEnvioEntradas] = "true" });
        await Json(admin.PostAsJsonAsync("/api/pesadas/entrada", new { empresaId = Empresa1, patenteChasis = "AA111BB", pesoEntrada = 20000 }));
        Assert.Equal("pesada.entrada", (await Eventos()).Last());

        // La clave del sistema del cliente no se muestra.
        Assert.Equal("********", (await Json(vendor.GetAsync("/api/config"))).GetProperty(ConfigKeys.ApiEnvioClave).GetString());
    }

    [Fact]
    public async Task Consulta_con_api_key()
    {
        await using var api = await TestApi.Iniciar();
        using var admin = await api.LoginAdmin();
        using var vendor = await api.LoginVendor();
        using var externo = api.Cliente();

        // Apagada: nadie entra, ni con un token de usuario.
        Assert.Equal(HttpStatusCode.Forbidden, (await externo.GetAsync("/api/v1/pesadas")).StatusCode);

        var clave = (await Json(vendor.PostAsync("/api/integraciones/api/clave", null))).GetProperty("clave").GetString()!;
        await api.Configurar(new() { [ConfigKeys.ApiConsultaHabilitada] = "true", [ConfigKeys.ApiConsultaClaveHash] = "pisada" });
        Assert.Equal(HttpStatusCode.Unauthorized, (await externo.GetAsync("/api/v1/pesadas")).StatusCode);
        externo.DefaultRequestHeaders.Add("X-Api-Key", "otra");
        Assert.Equal(HttpStatusCode.Unauthorized, (await externo.GetAsync("/api/v1/pesadas")).StatusCode);
        externo.DefaultRequestHeaders.Remove("X-Api-Key");
        externo.DefaultRequestHeaders.Add("X-Api-Key", clave);
        Assert.True((await Json(externo.GetAsync("/api/v1/ping"))).GetProperty("ok").GetBoolean());

        var cerrada = await Json(admin.PostAsJsonAsync("/api/pesadas/entrada", new { empresaId = Empresa1, patenteChasis = "AB123CD", pesoEntrada = 30000, comprobante = "R-1" }));
        var id = cerrada.GetProperty("id").GetGuid();
        await Json(admin.PostAsJsonAsync($"/api/pesadas/{id}/salida", new { pesoSalida = 12000 }));
        await Json(admin.PostAsJsonAsync("/api/pesadas/entrada", new { empresaId = Empresa1, patenteChasis = "AA111BB", pesoEntrada = 20000 }));

        var lista = await Json(externo.GetAsync("/api/v1/pesadas"));
        Assert.Equal(1, lista.GetProperty("total").GetInt32()); // por defecto, solo las cerradas
        var p = lista.GetProperty("pesadas")[0];
        Assert.Equal(id, p.GetProperty("id").GetGuid());
        Assert.Equal(18000, p.GetProperty("neto").GetInt32());
        Assert.Equal("R-1", p.GetProperty("remito").GetString());

        Assert.Equal(2, (await Json(externo.GetAsync("/api/v1/pesadas?estado=todas"))).GetProperty("total").GetInt32());
        Assert.Equal(1, (await Json(externo.GetAsync("/api/v1/pesadas?estado=todas&patente=aa%20111bb"))).GetProperty("total").GetInt32());
        Assert.Equal(0, (await Json(externo.GetAsync("/api/v1/pesadas?desde=2000-01-01&hasta=2000-01-31"))).GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.BadRequest, (await externo.GetAsync("/api/v1/pesadas?desde=ayer")).StatusCode);
        Assert.Equal(id, (await Json(externo.GetAsync($"/api/v1/pesadas/{id}"))).GetProperty("id").GetGuid());
        Assert.Equal(HttpStatusCode.NotFound, (await externo.GetAsync($"/api/v1/pesadas/{Guid.NewGuid()}")).StatusCode);
    }

    private static async Task<JsonElement> Json(Task<HttpResponseMessage> request)
    {
        var res = await request;
        Assert.True(res.IsSuccessStatusCode, $"{(int)res.StatusCode}: {await res.Content.ReadAsStringAsync()}");
        return await res.Content.ReadFromJsonAsync<JsonElement>();
    }
}
