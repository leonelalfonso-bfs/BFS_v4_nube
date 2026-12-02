using Bfs.Api.Planta;

namespace Bfs.Tests;

public class ChoferesTests
{
    [Fact]
    public void El_chofer_se_recuerda_por_nombre_con_sus_ultimos_datos()
    {
        // Más nuevas primero, como salen de la base.
        var filas = new[]
        {
            new ChoferRecordado("juan  perez", null, null, "Argentina", null),
            new ChoferRecordado("Juan Perez", "30111222", "DNI", "Paraguaya", "20301112223"),
            new ChoferRecordado("Ana Gomez", "28999000", "DNI", null, null),
            new ChoferRecordado("JUAN PEREZ", "11111111", "LE", null, null)
        };

        var choferes = Choferes.Agrupar(filas);

        Assert.Equal(2, choferes.Count);
        var juan = Assert.Single(choferes, c => c.Conductor == "juan perez");
        Assert.Equal("30111222", juan.Documento);
        Assert.Equal("DNI", juan.TipoDocumento);
        Assert.Equal("Argentina", juan.Nacionalidad);
        Assert.Equal("20301112223", juan.Cuil);
    }
}

public class CentumPruebaTests
{
    [Fact]
    public void Avisa_los_obligatorios_de_Centum_que_quedan_vacios()
    {
        var p = new Bfs.Core.Entities.Pesada { Neto = 0, Inagro = new Bfs.Core.Entities.DatosInagro { Movimiento = Bfs.Core.MovimientosInagro.Compras } };
        var json = Bfs.Integrations.Centum.CentumMapper.FromPesada(p, "1", new DateTime(2026, 12, 2, 10, 0, 0));

        var avisos = Bfs.Api.Integraciones.CentumPruebaEndpoints.Avisos(json);

        Assert.Contains(avisos, a => a.Contains("numero_remito"));
        Assert.Contains(avisos, a => a.Contains("producto_codigo"));
        Assert.Contains(avisos, a => a.Contains("peso_neto_kg"));
        Assert.Contains(avisos, a => a.Contains("proveedor"));
    }
}

public class CentumRespuestaTests
{
    [Fact]
    public void Si_el_flujo_de_Centum_falla_no_se_reintenta_solo()
    {
        var falla = Bfs.Integrations.Centum.CentumDestino.Interpretar(500, "{\"message\":\"Workflow execution failed\"}");
        Assert.Equal(Bfs.Integrations.ResultadoEnvio.Rechazado, falla.Resultado);

        Assert.Equal(Bfs.Integrations.ResultadoEnvio.Reintentar, Bfs.Integrations.Centum.CentumDestino.Interpretar(502, "Bad Gateway").Resultado);
        Assert.Equal(Bfs.Integrations.ResultadoEnvio.Enviado, Bfs.Integrations.Centum.CentumDestino.Interpretar(200, "").Resultado);
    }
}
