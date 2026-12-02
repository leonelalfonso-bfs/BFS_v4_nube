using Bfs.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Bfs.Api.Planta;

public record ChoferRecordado(string Conductor, string? Documento, string? TipoDocumento, string? Nacionalidad, string? Cuil);

/// <summary>
/// Los choferes que ya pasaron por la balanza, con los últimos datos que se cargaron de cada uno (de todas las empresas).
/// Sale del historial de pesadas, así no hace falta un catálogo aparte ni sincronizar nada más.
/// </summary>
public static class Choferes
{
    private const int PesadasARevisar = 20000;
    private const int Maximo = 5000;

    public static async Task<List<ChoferRecordado>> ListarAsync(BfsDbContext db)
    {
        var filas = await db.Pesadas.AsNoTracking().IgnoreQueryFilters()
            .Where(p => !p.Eliminado && p.Conductor != null && p.Conductor != "")
            .OrderByDescending(p => p.EntradaEn)
            .Take(PesadasARevisar)
            .Select(p => new ChoferRecordado(p.Conductor!, p.Documento, p.TipoDocumento, p.Nacionalidad, p.Inagro != null ? p.Inagro.CuilChofer : null))
            .ToListAsync();
        return Agrupar(filas);
    }

    /// <summary>Junta por nombre (sin distinguir mayúsculas ni espacios) y de cada dato se queda con el más reciente que no esté vacío.</summary>
    public static List<ChoferRecordado> Agrupar(IEnumerable<ChoferRecordado> masNuevasPrimero)
    {
        var porNombre = new Dictionary<string, ChoferRecordado>();
        foreach (var f in masNuevasPrimero)
        {
            var nombre = string.Join(' ', f.Conductor.Split(' ', StringSplitOptions.RemoveEmptyEntries));
            if (nombre.Length == 0) continue;
            var clave = nombre.ToUpperInvariant();
            if (!porNombre.TryGetValue(clave, out var c))
            {
                if (porNombre.Count >= Maximo) continue;
                porNombre[clave] = f with { Conductor = nombre };
                continue;
            }
            porNombre[clave] = c with
            {
                Documento = Primero(c.Documento, f.Documento),
                TipoDocumento = Primero(c.TipoDocumento, f.TipoDocumento),
                Nacionalidad = Primero(c.Nacionalidad, f.Nacionalidad),
                Cuil = Primero(c.Cuil, f.Cuil)
            };
        }
        return [.. porNombre.Values];
    }

    private static string? Primero(string? actual, string? otro) => string.IsNullOrWhiteSpace(actual) ? otro : actual;
}
