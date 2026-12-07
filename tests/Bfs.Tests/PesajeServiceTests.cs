using Bfs.Api.Config;
using Bfs.Api.Licencias;
using Bfs.Api.Pesadas;
using Bfs.Core;
using Bfs.Core.Entities;
using Bfs.Infrastructure.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting.Internal;

namespace Bfs.Tests;

/// <summary>Reglas que dependen de lo que marca la balanza: acá la balanza la maneja el test.</summary>
public class PesajeServiceTests : IAsyncLifetime
{
    private readonly TempDir _tmp = new();
    private readonly BalanzaFija _balanza = new();
    private BfsDbContext _db = null!;
    private PesajeService _pesaje = null!;
    private static readonly Operador Op = new("op@planta.com", PuedePesoManual: false);

    public async Task InitializeAsync()
    {
        var o = new DbContextOptionsBuilder<BfsDbContext>();
        BfsDatabase.Configurar(o, ModoDespliegue.Nodo, BfsDatabase.SqliteConnectionString(_tmp.File("bfs.db")));
        o.AddInterceptors(new SyncStampInterceptor(NodoInfo.Ninguno));
        _db = new BfsDbContext(o.Options);
        await DbInitializer.SeedAsync(_db);

        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Bfs:Licencia:Requerida"] = "false" }).Build();
        var licencia = new LicenciaService(new BfsOptions(), new BfsPaths(_tmp.Path), config, new HostingEnvironment { EnvironmentName = "Development" });
        _pesaje = new PesajeService(_db, _balanza, new ConfigService(_db), licencia, new PasswordHasher<Usuario>());
    }

    public async Task DisposeAsync()
    {
        await _db.DisposeAsync();
        _tmp.Dispose();
    }

    private static EntradaRequest Entrada() =>
        new(TestApi.Empresa1, "AB123CD", null, null, null, null, null, null, null, null, null, null, null, null, 0);

    [Fact]
    public async Task Con_peso_estable_toma_el_de_la_balanza()
    {
        _balanza.Marcar(31000, estable: true);
        var r = await _pesaje.RegistrarEntradaAsync(Entrada(), Op);
        Assert.Null(r.Error);
        Assert.Equal(31000, r.Pesada!.PesoEntrada);
        Assert.Equal("Fija", r.Pesada.Balanza);
    }

    [Fact]
    public async Task Peso_inestable_no_se_captura()
    {
        _balanza.Marcar(31000, estable: false);
        var r = await _pesaje.RegistrarEntradaAsync(Entrada(), Op);
        Assert.Equal("El peso todavía no está estable", r.Error);
        Assert.Empty(await _db.Pesadas.ToListAsync());
    }

    [Fact]
    public async Task Si_bfs_no_exige_estable_lo_toma_igual()
    {
        _db.Configuraciones.Single(c => c.Clave == ConfigKeys.ExigirEstable).Valor = "false";
        await _db.SaveChangesAsync();
        _balanza.Marcar(31000, estable: false);
        Assert.Null((await _pesaje.RegistrarEntradaAsync(Entrada(), Op)).Error);
    }

    [Theory]
    [InlineData("error", 0, "no está leyendo")]
    [InlineData("sin señal", 31000, "no está leyendo")]
    [InlineData("abierta", 0, "marca 0 kg")]
    [InlineData("abierta", -20, "marca -20 kg")]
    public async Task No_se_captura_de_una_balanza_que_no_esta_bien(string estado, int kg, string error)
    {
        _balanza.Marcar(kg, estable: true, estado);
        var r = await _pesaje.RegistrarEntradaAsync(Entrada(), Op);
        Assert.Contains(error, r.Error);
    }

    [Fact]
    public async Task La_salida_tambien_exige_estable()
    {
        _balanza.Marcar(31000, estable: true);
        var id = (await _pesaje.RegistrarEntradaAsync(Entrada(), Op)).Pesada!.Id;

        _balanza.Marcar(12000, estable: false);
        Assert.Equal("El peso todavía no está estable", (await _pesaje.RegistrarSalidaAsync(id, new SalidaRequest(null, null), Op)).Error);

        _balanza.Marcar(12000, estable: true);
        var salida = await _pesaje.RegistrarSalidaAsync(id, new SalidaRequest(null, null), Op);
        Assert.Equal(19000, salida.Pesada!.Neto);
        Assert.Equal(Op.Email, salida.Pesada.OperadorSalida);
        Assert.Equal("Fija", salida.Pesada.BalanzaSalida);
    }

    [Fact]
    public async Task Peso_capturado_persiste_aunque_el_camion_se_retire_de_la_balanza()
    {
        _db.Configuraciones.Single(c => c.Clave == ConfigKeys.TaraConocida).Valor = "true";
        await _db.SaveChangesAsync();

        // Entrada: se captura con el camión arriba y enseguida el camión baja (0 kg, inestable).
        _balanza.Marcar(43800, estable: true);
        var (capEntrada, errCap1) = await _pesaje.CapturarAsync(null, Op);
        Assert.Null(errCap1);

        _balanza.Marcar(0, estable: false, "sin señal");
        Assert.Contains("no está leyendo", (await _pesaje.RegistrarEntradaAsync(Entrada(), Op)).Error);

        var entrada = await _pesaje.RegistrarEntradaAsync(Entrada() with { CapturaId = capEntrada!.Id }, Op);
        Assert.Null(entrada.Error);
        Assert.Equal(43800, entrada.Pesada!.PesoEntrada);
        Assert.Equal("Fija", entrada.Pesada.Balanza);

        // Salida: se captura la tara y el camión se retira antes de aceptar.
        _balanza.Marcar(15340, estable: true);
        var (capSalida, errCap2) = await _pesaje.CapturarAsync(null, Op);
        Assert.Null(errCap2);

        _balanza.Marcar(0, estable: false);
        var salida = await _pesaje.RegistrarSalidaAsync(entrada.Pesada.Id, new SalidaRequest(null, null, CapturaId: capSalida!.Id), Op);
        Assert.Null(salida.Error);
        Assert.Equal(15340, salida.Pesada!.PesoSalida);
        Assert.Equal(28460, salida.Pesada.Neto);

        // Tomar tara también conserva el peso capturado aunque el vehículo ya se haya retirado.
        _balanza.Marcar(14200, estable: true);
        var (capTara, _) = await _pesaje.CapturarAsync(null, Op);
        _balanza.Marcar(0, estable: false);
        var (tara, errTara) = await _pesaje.TomarTaraAsync(new TomarTaraRequest("AA111AA", "Chasis", CapturaId: capTara!.Id), Op);
        Assert.Null(errTara);
        Assert.Equal(14200, tara!.Kilogramos);
    }

    private async Task Configurar(string clave, string valor)
    {
        _db.Configuraciones.Single(c => c.Clave == clave).Valor = valor;
        await _db.SaveChangesAsync();
    }

    private async Task<TaraConocida> Tomar(string id, int kg, string? restar = null)
    {
        _balanza.Marcar(kg, estable: true);
        var (tara, error) = await _pesaje.TomarTaraAsync(new TomarTaraRequest(id, null, RestarTaraDe: restar), Op);
        Assert.Null(error);
        return tara!;
    }

    private static TaraConocidaRequest ConAcoplado(string camion, string? acoplado) =>
        new(Entrada() with { PatenteChasis = camion, PatenteAcoplado = acoplado });

    [Fact]
    public async Task Cosecha_la_tara_es_la_del_camion_mas_la_del_acoplado()
    {
        await Configurar(ConfigKeys.TaraConocida, "true");
        await Configurar(ConfigKeys.TaraAcoplado, "true");
        await Tomar("CAM001", 9800);
        await Tomar("CAM002", 10100);
        // El acoplado se toma por diferencia: camión 1 + acoplado vacíos menos la tara del camión 1.
        var acop = await Tomar("ACO001", 17020, restar: "cam001");
        Assert.Equal(7220, acop.Kilogramos);
        Assert.Contains("CAM001", acop.Descripcion);

        // Y después se combina con cualquier otro camión.
        _balanza.Marcar(45000, estable: true);
        var r = await _pesaje.RegistrarConTaraConocidaAsync(ConAcoplado("CAM002", "ACO001"), Op);
        Assert.Null(r.Error);
        Assert.Equal(17320, r.Pesada!.Tara);
        Assert.Equal(27680, r.Pesada.Neto);
        var detalle = PartesPesada.Leer(r.Pesada.PartesJson).Salida!;
        Assert.Equal(ModosCaptura.Taras, detalle.Modo);
        Assert.Equal([("Camión CAM002", 10100), ("Acoplado ACO001", 7220)], detalle.Partes.Select(x => (x.Etiqueta, x.Kilogramos)));

        // Sin acoplado pesa con la del camión solo.
        var solo = await _pesaje.RegistrarConTaraConocidaAsync(ConAcoplado("CAM001", null), Op);
        Assert.Equal(9800, solo.Pesada!.Tara);
    }

    [Fact]
    public async Task Cosecha_sin_tara_del_acoplado_no_pesa()
    {
        await Configurar(ConfigKeys.TaraConocida, "true");
        await Configurar(ConfigKeys.TaraAcoplado, "true");
        await Tomar("CAM001", 9800);
        _balanza.Marcar(45000, estable: true);
        var r = await _pesaje.RegistrarConTaraConocidaAsync(ConAcoplado("CAM001", "ACO009"), Op);
        Assert.Equal("No hay tara guardada para el acoplado ACO009", r.Error);
    }

    [Fact]
    public async Task Sin_la_opcion_el_acoplado_no_suma()
    {
        await Configurar(ConfigKeys.TaraConocida, "true");
        await Tomar("CAM001", 9800);
        await Tomar("ACO001", 7000);
        _balanza.Marcar(45000, estable: true);
        var r = await _pesaje.RegistrarConTaraConocidaAsync(ConAcoplado("CAM001", "ACO001"), Op);
        Assert.Equal(9800, r.Pesada!.Tara);
        Assert.Null(PartesPesada.Leer(r.Pesada.PartesJson).Salida);
    }

    [Fact]
    public async Task Tomar_tara_por_diferencia_valida_el_camion()
    {
        await Configurar(ConfigKeys.TaraConocida, "true");
        await Tomar("CAM001", 9800);
        _balanza.Marcar(17000, estable: true);
        Assert.Contains("No hay tara guardada del camión CAM009", (await _pesaje.TomarTaraAsync(new TomarTaraRequest("ACO001", null, RestarTaraDe: "CAM009"), Op)).Error!.Error);
        Assert.Contains("tiene que ser otro", (await _pesaje.TomarTaraAsync(new TomarTaraRequest("CAM001", null, RestarTaraDe: "CAM001"), Op)).Error!.Error);
        _balanza.Marcar(9000, estable: true);
        Assert.Contains("no supera la tara", (await _pesaje.TomarTaraAsync(new TomarTaraRequest("ACO001", null, RestarTaraDe: "CAM001"), Op)).Error!.Error);
        Assert.False(await _db.Taras.AnyAsync(t => t.Identificador == "ACO001"));
    }

    [Fact]
    public async Task Campana_suma_camion_y_acoplado_guarda_la_finca_y_no_pide_los_demas_campos()
    {
        await Configurar(ConfigKeys.Campana, "true");
        // Producto obligatorio para las pesadas normales: en campaña no se pide.
        var campos = FieldCatalog.Parse(null).Select(f => f.Key == "producto" ? f with { Required = true } : f).ToList();
        await Configurar(ConfigKeys.FieldsJson, System.Text.Json.JsonSerializer.Serialize(campos));
        // Con la campaña sola (sin tara conocida) también se toman taras.
        await Tomar("CAM001", 9800);
        await Tomar("ACO001", 17020, restar: "CAM001");

        _balanza.Marcar(41000, estable: true);
        var datos = ConAcoplado("CAM001", "ACO001").Datos with { Finca = "  La Esperanza ", Procedencia = "Lote 4" };
        var r = await _pesaje.RegistrarConTaraConocidaAsync(new TaraConocidaRequest(datos, Campana: true), Op);
        Assert.Null(r.Error);
        Assert.Equal(ModosPesaje.Campana, r.Pesada!.Modo);
        Assert.Equal("La Esperanza", r.Pesada.Finca);
        Assert.Equal(17020, r.Pesada.Tara);
        Assert.Equal(23980, r.Pesada.Neto);
        Assert.Equal(ModosCaptura.Taras, PartesPesada.Leer(r.Pesada.PartesJson).Salida!.Modo);
        Assert.Equal(["La Esperanza"], await _pesaje.FincasAsync());

        // La tara conocida común (apagada) sigue sin poder usarse.
        Assert.Equal("La tara conocida no está habilitada", (await _pesaje.RegistrarConTaraConocidaAsync(ConAcoplado("CAM001", null), Op)).Error);
    }

    [Fact]
    public async Task Sin_la_opcion_no_hay_pesada_de_campana()
    {
        await Configurar(ConfigKeys.TaraConocida, "true");
        await Tomar("CAM001", 9800);
        _balanza.Marcar(41000, estable: true);
        var r = await _pesaje.RegistrarConTaraConocidaAsync(ConAcoplado("CAM001", null) with { Campana = true }, Op);
        Assert.Equal("La pesada de campaña no está habilitada", r.Error);
    }

    private sealed class BalanzaFija : IBalanzas
    {
        private LecturaBalanza _lectura = LecturaBalanza.Ninguna;

        public void Marcar(int kg, bool estable, string estado = "abierta") =>
            _lectura = new LecturaBalanza(Guid.NewGuid(), "Fija", kg, estable, estado, "COM1", DateTimeOffset.UtcNow);

        public IReadOnlyList<LecturaBalanza> Lecturas => [_lectura];
        public LecturaBalanza Lectura(Guid? balanzaId = null) => _lectura;
        public IReadOnlyList<string> UltimasTramas(Guid balanzaId) => [];
        public IReadOnlyList<string> Puertos() => [];
        public void Aplicar(IReadOnlyList<BalanzaConfig> balanzas) { }
    }
}
