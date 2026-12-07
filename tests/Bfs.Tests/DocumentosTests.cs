using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Bfs.Core;
using Bfs.Core.Entities;
using Bfs.Documents;
using ClosedXML.Excel;

namespace Bfs.Tests;

public class DocumentosTests
{
    private static readonly DateTime Entrada = new(2026, 8, 13, 10, 31, 15);

    private static Pesada Cerrada(string modo = ModosPesaje.Normal) => new()
    {
        Id = Guid.NewGuid(), TicketNumero = "01-000001", Estado = EstadosPesada.Salida, Modo = modo, Tipo = "INGRESO",
        PatenteChasis = "ASD123", PatenteAcoplado = "QWE123", Conductor = "Alfonso Leonel", Documento = "3218752",
        Cliente = "Cliente Prueba", Transporte = "Propio", Producto = "Asfalto", Procedencia = "Mendoza", Destino = "Luján de Cuyo",
        PesoEntrada = 17020, PesoSalida = 51200, Bruto = 51200, Tara = 17020, Neto = 34180, Operador = "op@planta.com"
    };

    private static TicketDatos Datos(Pesada p) => new(
        p,
        new EmpresaTicket("Kraft Constructora SRL", "30-71061741-0", "San Francisco del Monte 2401", "General Gutierrez", "Mendoza", null, "kraft@kraftsrl.com"),
        "Comprobante de pesaje", "Gracias", null, Entrada, Entrada.AddSeconds(30), "30-11122233-4", "11-22233444-5", "0001", null);

    [Fact]
    public void Pdf_normal_tara_conocida_aduana_y_anulada()
    {
        AssertPdf(TicketPdf.Generar(Datos(Cerrada())));
        AssertPdf(TicketPdf.Generar(Datos(Cerrada(ModosPesaje.TaraConocida))));

        var anulada = Cerrada();
        anulada.Estado = EstadosPesada.Anulada;
        anulada.AnuladaPor = "sup@planta.com";
        anulada.MotivoAnulacion = "Error";
        AssertPdf(TicketPdf.Generar(Datos(anulada)));

        var aduana = Cerrada();
        aduana.TipoOperacion = TiposOperacion.Aduana;
        aduana.Comprobante = "0001-00054321";
        aduana.Aduana = new DatosAduana
        {
            Escenario = EscenariosAduana.IngresaConContenedor,
            Exportador = "EGNITRADE S.L.",
            ExportadorCuit = "30-71201396-2",
            DestinacionAduanera = "26052EC01001234A",
            OperacionId = "OP-9988",
            Ata = "ATA DEL LITORAL SRL",
            AtaCuit = "30-71534221-5",
            ChoferTipoDocumento = "DNI",
            ChoferNacionalidad = "ARGENTINO",
            ContenedorId = "IHOU105786-2",
            ContenedorTara = 3610,
            ContenedorNeto = 21000,
            ContenedorBruto = 24610
        };
        var pdfAduana = TicketPdf.Generar(Datos(aduana) with
        {
            AtaCodigo = "ATA-09",
            Aduana = new AduanaTicket("052", "5301M", "INTI-4455", "17/06/2028", "RES-AFIP-2026/88")
        });
        AssertPdf(pdfAduana);
        Assert.Equal(1, Paginas(pdfAduana));
        if (Environment.GetEnvironmentVariable("BFS_PDF_SALIDA") is { Length: > 0 } dirAduana)
        {
            File.WriteAllBytes(Path.Combine(dirAduana, "ticket-aduana.pdf"), pdfAduana);
        }
    }

    [Fact]
    public void Original_y_duplicado_en_una_sola_hoja_aunque_haya_mucho_texto()
    {
        var larga = Cerrada();
        larga.Observaciones = string.Join(" ", Enumerable.Repeat("Observación muy larga para probar que la copia se achica y no pasa a otra hoja.", 30));
        larga.EntradaManualPor = "sup@planta.com";
        larga.TaraPallets = 500;
        foreach (var p in new[] { Cerrada(), larga })
        {
            var pdf = TicketPdf.Generar(Datos(p));
            AssertPdf(pdf);
            Assert.Equal(1, Paginas(pdf));
            // Para mirarlo: BFS_PDF_SALIDA=<carpeta> dotnet test --filter Original_y_duplicado
            if (Environment.GetEnvironmentVariable("BFS_PDF_SALIDA") is { Length: > 0 } carpeta)
            {
                File.WriteAllBytes(Path.Combine(carpeta, $"ticket-{(p == larga ? "largo" : "normal")}.pdf"), pdf);
            }
        }
        Assert.Equal(QuestPDF.Helpers.PageSizes.A4.Height / 2, TicketPdf.MediaHoja);
    }

    private static int Paginas(byte[] pdf) =>
        System.Text.RegularExpressions.Regex.Matches(Encoding.Latin1.GetString(pdf), @"/Type\s*/Page(?![a-zA-Z])").Count;

    [Fact]
    public void Pdf_con_logo_del_cliente()
    {
        var png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");
        AssertPdf(TicketPdf.Generar(Datos(Cerrada()) with { Logo = png }));
    }

    [Theory]
    [InlineData("58", 32)]
    [InlineData("80", 48)]
    [InlineData(null, 48)]
    public void Termico_respeta_el_ancho_y_no_lleva_acentos(string? ancho, int columnas)
    {
        var bytes = TicketTermico.Generar(Datos(Cerrada()), ancho);
        Assert.All(bytes, b => Assert.True(b < 0x80, $"Byte no ASCII: {b:X2}"));

        // Sin los comandos ESC/POS, cada línea entra en el papel.
        var texto = Encoding.ASCII.GetString(bytes);
        var lineas = texto.Split('\n').Select(l => new string(l.Where(c => c >= ' ').ToArray())).ToList();
        Assert.Contains(lineas, l => l.Contains("01-000001"));
        Assert.Contains(lineas, l => l.Contains("NETO") && l.EndsWith("34180 kg"));
        Assert.Contains(lineas, l => l.Contains("Lujan de Cuyo") || l.Contains("Alfonso Leonel"));
        Assert.All(lineas.Where(l => !l.Contains("01-000001")), l => Assert.True(l.Length <= columnas + 3, $"Línea larga: '{l}'"));

        // Termina con el corte de papel.
        Assert.Equal(new byte[] { 0x1D, (byte)'V', 0x42, 0x00 }, bytes[^4..]);
    }

    private static Pesada ConTaraDeAcoplado()
    {
        var p = Cerrada(ModosPesaje.TaraConocida);
        p.PartesJson = new PartesPesada(null, new PesoPorPartes(ModosCaptura.Taras,
            [new PartePeso("Camión ASD123", 9800), new PartePeso("Acoplado QWE123", 7220)])).Escribir();
        return p;
    }

    [Fact]
    public void La_tara_de_camion_y_acoplado_sale_en_tickets_y_excel()
    {
        var p = ConTaraDeAcoplado();
        Assert.Equal("Camión ASD123 9.800 kg + Acoplado QWE123 7.220 kg", ModosCaptura.DetalleTaras(PartesPesada.Leer(p.PartesJson).Salida!));

        AssertPdf(TicketPdf.Generar(Datos(p)));

        var lineas = Encoding.ASCII.GetString(TicketTermico.Generar(Datos(p), "58")).Split('\n')
            .Select(l => new string(l.Where(c => c >= ' ').ToArray())).ToList();
        Assert.Contains(lineas, l => l.Contains("Camion ASD123") && l.EndsWith("9800 kg"));
        Assert.Contains(lineas, l => l.Contains("Acoplado QWE123") && l.EndsWith("7220 kg"));

        using var wb = new XLWorkbook(new MemoryStream(PesadasExcel.Generar([new(p, "Kraft", Entrada, Entrada)], "Pesadas")));
        Assert.Contains(wb.Worksheets.First().CellsUsed(), c => c.GetString().Contains("Acoplado QWE123 7.220 kg"));
    }

    [Fact]
    public void Ticket_de_campana_con_finca()
    {
        var p = ConTaraDeAcoplado();
        p.Modo = ModosPesaje.Campana;
        p.Finca = "La Esperanza";
        AssertPdf(TicketPdf.Generar(Datos(p)));

        var texto = Encoding.ASCII.GetString(TicketTermico.Generar(Datos(p), "80"));
        Assert.Contains("CAMPANA", texto);
        Assert.Contains("La Esperanza", texto);
        Assert.Contains("Acoplado QWE123", texto);

        using var wb = new XLWorkbook(new MemoryStream(PesadasExcel.Generar([new(p, "Kraft", Entrada, Entrada)], "Pesadas")));
        var hoja = wb.Worksheets.First();
        var col = hoja.CellsUsed().First(c => c.GetString() == "Finca").Address.ColumnNumber;
        Assert.Contains(hoja.Column(col).CellsUsed(), c => c.GetString() == "La Esperanza");
        Assert.Contains(hoja.CellsUsed(), c => c.GetString() == "Campaña");
    }

    [Fact]
    public void Ascii_saca_acentos_y_enies() => Assert.Equal("Perez Nandu Lujan", TicketTermico.Ascii("Pérez Ñandú Luján"));

    [Fact]
    public void Excel_con_columnas_totales_y_anuladas_sin_neto()
    {
        var anulada = Cerrada();
        anulada.TicketNumero = "01-000002";
        anulada.Estado = EstadosPesada.Anulada;
        var filas = new List<FilaExcel> { new(Cerrada(), "Kraft", Entrada, Entrada.AddMinutes(5)), new(anulada, "Kraft", Entrada, null) };

        using var wb = new XLWorkbook(new MemoryStream(PesadasExcel.Generar(filas, "Pesadas de prueba")));
        var ws = wb.Worksheet("Pesadas");
        Assert.Equal("Pesadas de prueba", ws.Cell(1, 1).GetString());
        Assert.Equal("Ticket", ws.Cell(3, 1).GetString());
        int Col(string nombre) => ws.Row(3).CellsUsed().First(c => c.GetString() == nombre).Address.ColumnNumber;
        var colNeto = Col("Neto (kg)");

        Assert.Equal("01-000001", ws.Cell(4, 1).GetString());
        Assert.Equal(34180, ws.Cell(4, colNeto).GetDouble());
        Assert.Equal(Entrada, ws.Cell(4, Col("Entrada")).GetDateTime());
        Assert.Equal("Anulada", ws.Cell(5, Col("Estado")).GetString());
        Assert.True(ws.Cell(5, colNeto).IsEmpty());
        Assert.StartsWith("SUM(", ws.Cell(6, colNeto).FormulaA1);
    }

    [Fact]
    public async Task Api_ticket_termica_y_excel()
    {
        await using var api = await TestApi.Iniciar();
        using var admin = await api.LoginAdmin();
        var agro = (await (await admin.PostAsJsonAsync("/api/catalogos/clientes", new { razonSocial = "Agro SA", cuit = "20123456786" })).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        await admin.PostAsJsonAsync("/api/catalogos/clientes", new { razonSocial = "Otra SRL" });
        var propia = await Entrada_(admin, "Agro SA");
        var ajena = await Entrada_(admin, "Otra SRL");

        var pdf = await admin.GetAsync($"/api/pesadas/{propia}/ticket");
        Assert.Equal("application/pdf", pdf.Content.Headers.ContentType?.MediaType);
        AssertPdf(await pdf.Content.ReadAsByteArrayAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/pesadas/{Guid.NewGuid()}/ticket")).StatusCode);

        // El usuario cliente ve su ticket; el de otro cliente "no existe".
        (await admin.PostAsJsonAsync("/api/usuarios", new { email = "c@agro.com", password = "clave123", nombre = "C", rol = "cliente", clienteId = agro })).EnsureSuccessStatusCode();
        using var cliente = await api.Login("c@agro.com", "clave123");
        Assert.Equal(HttpStatusCode.OK, (await cliente.GetAsync($"/api/pesadas/{propia}/ticket")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await cliente.GetAsync($"/api/pesadas/{ajena}/ticket")).StatusCode);

        // Térmica: deshabilitada, sin impresora elegida y con una que no existe.
        Assert.Contains("habilitada", await Texto(admin.PostAsync($"/api/pesadas/{propia}/termica", null)));
        await api.Configurar(new() { ["termica"] = "true" });
        Assert.Contains("elegir la impresora", await Texto(admin.PostAsync($"/api/pesadas/{propia}/termica", null)));
        await api.Configurar(new() { ["termica_impresora"] = "Impresora que no existe 123" });
        Assert.Contains("No se encontró", await Texto(admin.PostAsync($"/api/pesadas/{propia}/termica", null)));
        Assert.Equal(HttpStatusCode.Forbidden, (await cliente.PostAsync($"/api/pesadas/{propia}/termica", null)).StatusCode);

        // Excel: todo para el admin, solo lo suyo para el cliente, y vacío fuera de rango.
        Assert.Equal(2, FilasExcel(await admin.GetByteArrayAsync("/api/pesadas/excel")));
        Assert.Equal(1, FilasExcel(await cliente.GetByteArrayAsync("/api/pesadas/excel")));
        Assert.Equal(0, FilasExcel(await admin.GetByteArrayAsync("/api/pesadas/excel?desde=2020-01-01&hasta=2020-01-31")));
        var hoy = DateTime.Now.ToString("yyyy-MM-dd");
        Assert.Equal(2, FilasExcel(await admin.GetByteArrayAsync($"/api/pesadas/excel?desde={hoy}&hasta={hoy}")));
    }

    [Fact]
    public async Task Logo_del_cliente_se_guarda_sale_en_el_ticket_y_se_quita()
    {
        await using var api = await TestApi.Iniciar();
        using var vendor = await api.LoginVendor();
        using var admin = await api.LoginAdmin();
        var id = await Entrada_(admin, "Agro SA");
        var sinLogo = await admin.GetByteArrayAsync($"/api/pesadas/{id}/ticket");

        // Un PNG de 1x1 (así no depende de un archivo).
        using var png = new MemoryStream(Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg=="));
        HttpContent Archivo(byte[] bytes, string nombre) =>
            new MultipartFormDataContent { { new ByteArrayContent(bytes), "file", nombre } };

        Assert.Equal(HttpStatusCode.Forbidden, (await admin.PostAsync("/api/branding/logo", Archivo(png.ToArray(), "logo.png"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await vendor.PostAsync("/api/branding/logo", Archivo("<svg/>"u8.ToArray(), "logo.svg"))).StatusCode);
        (await vendor.PostAsync("/api/branding/logo", Archivo(png.ToArray(), "Logo Cliente.PNG"))).EnsureSuccessStatusCode();

        var branding = await vendor.GetFromJsonAsync<JsonElement>("/api/branding");
        Assert.Equal("/api/branding/logo", branding.GetProperty("logoUrl").GetString());
        Assert.Equal(png.ToArray(), await vendor.GetByteArrayAsync("/api/branding/logo"));
        // El ticket lleva la imagen: el PDF crece.
        Assert.True((await admin.GetByteArrayAsync($"/api/pesadas/{id}/ticket")).Length > sinLogo.Length);

        Assert.Equal(HttpStatusCode.NoContent, (await vendor.DeleteAsync("/api/branding/logo")).StatusCode);
        branding = await vendor.GetFromJsonAsync<JsonElement>("/api/branding");
        Assert.Equal(JsonValueKind.Null, branding.GetProperty("logoUrl").ValueKind);
        Assert.Equal(HttpStatusCode.NotFound, (await vendor.GetAsync("/api/branding/logo")).StatusCode);
    }

    private static async Task<Guid> Entrada_(HttpClient http, string cliente)
    {
        var res = await http.PostAsJsonAsync("/api/pesadas/entrada", new { empresaId = TestApi.Empresa1, patenteChasis = "AA111AA", cliente, pesoEntrada = 30000, taraPallets = 0 });
        res.EnsureSuccessStatusCode();
        return (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    private static async Task<string> Texto(Task<HttpResponseMessage> request)
    {
        var res = await request;
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        return await res.Content.ReadAsStringAsync();
    }

    private static int FilasExcel(byte[] xlsx)
    {
        using var wb = new XLWorkbook(new MemoryStream(xlsx));
        var ws = wb.Worksheet("Pesadas");
        return ws.Column(1).CellsUsed().Count(c => c.Address.RowNumber > 3 && c.GetString().Contains('-'));
    }

    private static void AssertPdf(byte[] pdf)
    {
        Assert.True(pdf.Length > 1000, "PDF demasiado chico");
        Assert.Equal("%PDF", Encoding.ASCII.GetString(pdf, 0, 4));
    }
}
