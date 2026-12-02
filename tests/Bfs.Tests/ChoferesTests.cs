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
