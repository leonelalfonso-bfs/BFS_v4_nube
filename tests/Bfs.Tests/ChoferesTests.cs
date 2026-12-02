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

public class CentumEnvioManualTests
{
    [Fact]
    public async Task La_prueba_que_llego_bien_saca_la_pesada_de_la_cola()
    {
        using var tmp = new TempDir();
        var o = new Microsoft.EntityFrameworkCore.DbContextOptionsBuilder<Bfs.Infrastructure.Data.BfsDbContext>();
        Bfs.Infrastructure.Data.BfsDatabase.Configurar(o, Bfs.Core.ModoDespliegue.Nodo, Bfs.Infrastructure.Data.BfsDatabase.SqliteConnectionString(tmp.File("bfs.db")));
        await using var db = new Bfs.Infrastructure.Data.BfsDbContext(o.Options);
        await Microsoft.EntityFrameworkCore.RelationalDatabaseFacadeExtensions.MigrateAsync(db.Database);

        var conCola = Guid.NewGuid();
        var sinCola = Guid.NewGuid();
        var ahora = DateTimeOffset.UtcNow;
        db.Outbox.Add(new Bfs.Core.Entities.OutboxMessage { Id = Guid.NewGuid(), Destino = "centum", PesadaId = conCola, TicketNumero = "1", Evento = "SALIDA", Estado = "pendiente", CreadoEn = ahora, ProximoIntento = ahora });
        await db.SaveChangesAsync();

        await Bfs.Api.Integraciones.CentumPruebaEndpoints.RegistrarEnviadaAsync(db, conCola, "1", "{}");
        await Bfs.Api.Integraciones.CentumPruebaEndpoints.RegistrarEnviadaAsync(db, sinCola, "2", "{}");

        var todos = db.Outbox.ToList();
        Assert.Equal(2, todos.Count);
        Assert.All(todos, m => Assert.Equal("enviado", m.Estado));
    }
}
