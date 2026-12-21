using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Bfs.Api.Sistema;
using ClosedXML.Excel;

namespace Bfs.Tests;

/// <summary>Excel automático: un Excel por mes en una carpeta (ej. Google Drive), actualizado con cada pesada.</summary>
public class ExcelAutomaticoTests
{
    [Fact]
    public async Task Guarda_el_excel_del_mes_y_lo_actualiza_con_cada_cambio()
    {
        await using var api = await TestApi.Iniciar();
        using var admin = await api.LoginAdmin();
        using var carpeta = new TempDir();

        // La carpeta tiene que existir (si Drive no está abierto, no se crea una carpeta suelta).
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync("/api/sistema/excel", new { carpeta = Path.Combine(carpeta.Path, "no-existe") })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync("/api/sistema/excel", new { carpeta = "relativa" })).StatusCode);
        (await admin.PutAsJsonAsync("/api/sistema/excel", new { carpeta = carpeta.Path })).EnsureSuccessStatusCode();

        var p = await Json(admin.PostAsJsonAsync("/api/pesadas/entrada", new { empresaId = TestApi.Empresa1, patenteChasis = "AB123CD", pesoEntrada = 30000 }));
        var id = p.GetProperty("id").GetGuid();
        await Json(admin.PostAsJsonAsync($"/api/pesadas/{id}/salida", new { pesoSalida = 12000 }));
        (await admin.PostAsync("/api/sistema/excel", null)).EnsureSuccessStatusCode();

        var hoy = DateTime.Now;
        var archivo = Path.Combine(carpeta.Path, ExcelEnCarpeta.NombreArchivo(hoy.Year, hoy.Month));
        Assert.True(File.Exists(archivo));
        Assert.Contains(Celdas(archivo), c => c == "AB123CD");
        Assert.Empty(Directory.GetFiles(carpeta.Path, "*.tmp"));

        // Una pesada nueva entra en el mismo archivo.
        await Json(admin.PostAsJsonAsync("/api/pesadas/entrada", new { empresaId = TestApi.Empresa1, patenteChasis = "AA111BB", pesoEntrada = 20000 }));
        (await admin.PostAsync("/api/sistema/excel", null)).EnsureSuccessStatusCode();
        Assert.Contains(Celdas(archivo), c => c == "AA111BB");

        // Abierto en Excel (bloqueado): avisa y lo deja para la próxima vuelta.
        using (new FileStream(archivo, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var r = await admin.PostAsync("/api/sistema/excel", null);
            Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
            Assert.Contains("cerralo", await r.Content.ReadAsStringAsync());
            var sistema = await Json(admin.GetAsync("/api/sistema"));
            Assert.Contains("cerralo", sistema.GetProperty("excelError").GetString());
        }
        (await admin.PostAsync("/api/sistema/excel", null)).EnsureSuccessStatusCode();
        Assert.Equal("", (await Json(admin.GetAsync("/api/sistema"))).GetProperty("excelError").GetString());

        // Vacío = apagado.
        (await admin.PutAsJsonAsync("/api/sistema/excel", new { carpeta = "" })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsync("/api/sistema/excel", null)).StatusCode);
    }

    private static List<string> Celdas(string archivo)
    {
        using var wb = new XLWorkbook(archivo);
        return wb.Worksheets.SelectMany(h => h.CellsUsed()).Select(c => c.GetString()).ToList();
    }

    private static async Task<JsonElement> Json(Task<HttpResponseMessage> request)
    {
        var res = await request;
        Assert.True(res.IsSuccessStatusCode, $"{(int)res.StatusCode}: {await res.Content.ReadAsStringAsync()}");
        return await res.Content.ReadFromJsonAsync<JsonElement>();
    }
}
