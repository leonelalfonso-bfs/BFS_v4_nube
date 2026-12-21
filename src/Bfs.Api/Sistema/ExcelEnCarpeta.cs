using System.Globalization;
using Bfs.Api.Config;
using Bfs.Api.Documentos;
using Bfs.Api.Reportes;
using Bfs.Core;
using Bfs.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Bfs.Api.Sistema;

/// <summary>
/// Excel automático: en la carpeta configurada (por ejemplo la de Google Drive) queda un Excel por mes,
/// "Pesadas 2026-12.xlsx", igual al de la pantalla Pesadas. Cada vez que cambia una pesada (entrada, cierre,
/// corrección, anulación) se vuelve a escribir el de su mes. El mes es el de la entrada, como en los filtros.
/// </summary>
public class ExcelEnCarpeta(BfsDbContext db, ConfigService config, DocumentosService documentos, BfsOptions options)
{
    /// <summary>La primera vez se escriben los meses de este último año que tengan pesadas.</summary>
    public const int MesesAlActivar = 12;

    public static string NombreArchivo(int anio, int mes) => $"Pesadas {anio:0000}-{mes:00}.xlsx";

    /// <summary>Escribe los meses que cambiaron. Devuelve el error, o null si salió bien (o si está apagado).</summary>
    /// <param name="mesActual">También el mes en curso aunque no haya cambios (botón "Guardar ahora").</param>
    public async Task<string?> ActualizarAsync(bool mesActual = false, CancellationToken ct = default)
    {
        var c = await config.GlobalAsync(ct);
        var carpeta = c.GetValueOrDefault(ConfigKeys.ExcelCarpeta, "").Trim();
        if (carpeta.Length == 0) return mesActual ? "No hay carpeta configurada" : null;

        var ultimoCambio = await db.Pesadas.MaxAsync(p => (DateTimeOffset?)p.ModificadoEn, ct);
        DateTimeOffset? hasta = DateTimeOffset.TryParse(c.GetValueOrDefault(ConfigKeys.ExcelHasta), CultureInfo.InvariantCulture, DateTimeStyles.None, out var h) ? h : null;
        if (!mesActual && hasta != null && (ultimoCambio == null || ultimoCambio <= hasta)) return null;

        var meses = new SortedSet<(int Anio, int Mes)>();
        if (mesActual)
        {
            var hoy = options.HoraLocal(DateTimeOffset.UtcNow);
            meses.Add((hoy.Year, hoy.Month));
        }
        var desdeAlActivar = DateTimeOffset.UtcNow.AddMonths(-MesesAlActivar);
        var cambiadas = hasta == null
            ? db.Pesadas.Where(p => p.EntradaEn >= desdeAlActivar)
            : db.Pesadas.Where(p => p.ModificadoEn > hasta);
        foreach (var entrada in await cambiadas.Select(p => p.EntradaEn).ToListAsync(ct))
        {
            var local = options.HoraLocal(entrada);
            meses.Add((local.Year, local.Month));
        }

        string? error = null;
        if (!Directory.Exists(carpeta))
        {
            error = $"No existe la carpeta {carpeta} (¿está abierto Google Drive?)";
        }
        else
        {
            foreach (var (anio, mes) in meses)
            {
                var desde = new DateOnly(anio, mes, 1);
                var xlsx = await documentos.ExcelAsync(new FiltroPesadas(desde, desde.AddMonths(1).AddDays(-1)));
                error = Escribir(Path.Combine(carpeta, NombreArchivo(anio, mes)), xlsx);
                if (error != null) break;
            }
        }

        var guardar = new Dictionary<string, string>();
        if (error == null)
        {
            if (ultimoCambio != null) guardar[ConfigKeys.ExcelHasta] = ultimoCambio.Value.ToString("O");
            if (meses.Count > 0) guardar[ConfigKeys.ExcelUltimo] = DateTimeOffset.UtcNow.ToString("O");
        }
        // Mientras siga el mismo error no se vuelve a grabar cada 15 segundos.
        if ((error ?? "") != c.GetValueOrDefault(ConfigKeys.ExcelError, "")) guardar[ConfigKeys.ExcelError] = error ?? "";
        if (guardar.Count > 0) await config.GuardarAsync(guardar);
        return error;
    }

    /// <summary>
    /// Se escribe aparte y después se reemplaza: Drive nunca sube un archivo a medio escribir.
    /// Si el Excel está abierto en la PC, no se puede reemplazar: queda para la próxima vuelta.
    /// </summary>
    private static string? Escribir(string destino, byte[] contenido)
    {
        var temporal = Path.Combine(Path.GetDirectoryName(destino)!, $"~bfs-{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllBytes(temporal, contenido);
            File.Move(temporal, destino, overwrite: true);
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            try { File.Delete(temporal); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            return $"No se pudo guardar {Path.GetFileName(destino)} (si está abierto en Excel, cerralo): {ex.Message}";
        }
    }
}

/// <summary>Cada 15 segundos: si cambió alguna pesada, actualiza el Excel de su mes en la carpeta.</summary>
public class ExcelAutomatico(IServiceScopeFactory scopes, ILogger<ExcelAutomatico> log) : BackgroundService
{
    public static readonly TimeSpan Intervalo = TimeSpan.FromSeconds(15);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        string? ultimoError = null;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopes.CreateScope();
                var error = await scope.ServiceProvider.GetRequiredService<ExcelEnCarpeta>().ActualizarAsync(ct: stoppingToken);
                if (error != null && error != ultimoError) log.LogWarning("Excel automático: {Error}", error);
                ultimoError = error;
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                log.LogError(ex, "Error en el Excel automático");
            }

            try { await Task.Delay(Intervalo, stoppingToken); }
            catch (OperationCanceledException) { break; }
        }
    }
}
