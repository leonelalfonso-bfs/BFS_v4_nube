using System.Security.Cryptography;
using System.Text;
using Bfs.Core;
using Bfs.Core.Entities;
using Bfs.Infrastructure.Data;
using Bfs.Integrations.ApiCliente;
using Microsoft.EntityFrameworkCore;

namespace Bfs.Api.Integraciones;

/// <summary>
/// API pública de consulta (v1): el sistema del cliente lee las pesadas con su API key en el header <c>X-Api-Key</c>.
/// Solo lectura. El formato es el mismo que el del envío automático (<see cref="PesadaV1"/>).
/// </summary>
public static class ApiV1Endpoints
{
    public const string HeaderClave = "X-Api-Key";
    public const int LimitePorDefecto = 100;
    public const int LimiteMaximo = 500;

    public static void MapApiV1Endpoints(this IEndpointRouteBuilder app, string version)
    {
        var v1 = app.MapGroup("/api/v1").AllowAnonymous().AddEndpointFilter(ValidarClave);

        v1.MapGet("/ping", () => Results.Ok(new { ok = true, version, hora = PesadaV1.Fecha(DateTimeOffset.UtcNow) }));

        // Filtros opcionales. "desde"/"hasta" (fecha o fecha y hora) son sobre la fecha de salida (cierre) de la pesada;
        // "modificadas_desde" trae todo lo que cambió después de ese momento (cierres, correcciones, anulaciones).
        v1.MapGet("/pesadas", async (HttpRequest r, BfsDbContext db) =>
        {
            var q = r.Query;
            var estado = (q["estado"].ToString() is { Length: > 0 } e ? e : "cerrada").ToLowerInvariant();
            var consulta = db.Pesadas.AsNoTracking().Include(p => p.Empresa).AsQueryable();
            consulta = estado switch
            {
                "cerrada" => consulta.Where(p => p.Estado == EstadosPesada.Salida),
                "pendiente" => consulta.Where(p => p.Estado == EstadosPesada.Entrada),
                "anulada" => consulta.Where(p => p.Estado == EstadosPesada.Anulada),
                "todas" => consulta,
                _ => null!
            };
            if (consulta == null) return Results.BadRequest(new { error = "estado: cerrada, pendiente, anulada o todas" });

            if (Fecha(q["desde"], out var desde) is { } e1) return e1;
            if (Fecha(q["hasta"], out var hasta, finDelDia: true) is { } e2) return e2;
            if (Fecha(q["modificadas_desde"], out var modificadas) is { } e3) return e3;
            if (desde != null) consulta = consulta.Where(p => (p.SalidaEn ?? p.EntradaEn) >= desde);
            if (hasta != null) consulta = consulta.Where(p => (p.SalidaEn ?? p.EntradaEn) <= hasta);
            if (modificadas != null) consulta = consulta.Where(p => p.ModificadoEn > modificadas);

            if (q["patente"].ToString() is { Length: > 0 } patente)
            {
                var pat = patente.Replace(" ", "").ToUpperInvariant();
                consulta = consulta.Where(p => p.PatenteChasis.Replace(" ", "") == pat || (p.PatenteAcoplado != null && p.PatenteAcoplado.Replace(" ", "") == pat));
            }
            if (q["remito"].ToString() is { Length: > 0 } remito) consulta = consulta.Where(p => p.Comprobante == remito.Trim());
            if (q["ticket"].ToString() is { Length: > 0 } ticket) consulta = consulta.Where(p => p.TicketNumero == ticket.Trim());

            var limite = int.TryParse(q["limite"], out var l) ? Math.Clamp(l, 1, LimiteMaximo) : LimitePorDefecto;
            var pagina = int.TryParse(q["pagina"], out var pg) ? Math.Max(1, pg) : 1;
            var total = await consulta.CountAsync();
            // Con "modificadas_desde" se recorre en el orden en que cambiaron; si no, por fecha de cierre.
            var ordenada = modificadas != null
                ? consulta.OrderBy(p => p.ModificadoEn).ThenBy(p => p.Id)
                : consulta.OrderBy(p => p.SalidaEn ?? p.EntradaEn).ThenBy(p => p.Id);
            var pesadas = await ordenada.Skip((pagina - 1) * limite).Take(limite).ToListAsync();
            return Results.Json(new
            {
                total,
                pagina,
                limite,
                pesadas = pesadas.Select(p => PesadaV1.Desde(p, p.Empresa?.Nombre ?? "", p.Empresa?.Cuit))
            }, JsonApiV1.Opciones);
        });

        v1.MapGet("/pesadas/{id:guid}", async (Guid id, BfsDbContext db) =>
        {
            var p = await db.Pesadas.AsNoTracking().Include(x => x.Empresa).FirstOrDefaultAsync(x => x.Id == id);
            return p == null
                ? Results.Json(new { error = "No existe una pesada con ese id" }, statusCode: 404)
                : Results.Json(PesadaV1.Desde(p, p.Empresa?.Nombre ?? "", p.Empresa?.Cuit), JsonApiV1.Opciones);
        });
    }

    private static async ValueTask<object?> ValidarClave(EndpointFilterInvocationContext ctx, EndpointFilterDelegate next)
    {
        var http = ctx.HttpContext;
        var config = http.RequestServices.GetRequiredService<BfsDbContext>().Configuraciones.AsNoTracking()
            .Where(c => c.EmpresaId == null && (c.Clave == ConfigKeys.ApiConsultaHabilitada || c.Clave == ConfigKeys.ApiConsultaClaveHash))
            .ToDictionary(c => c.Clave, c => c.Valor);
        if (config.GetValueOrDefault(ConfigKeys.ApiConsultaHabilitada) != "true" || string.IsNullOrEmpty(config.GetValueOrDefault(ConfigKeys.ApiConsultaClaveHash)))
            return Results.Json(new { error = "La API de consulta no está habilitada en esta balanza" }, statusCode: 403);

        var clave = http.Request.Headers[HeaderClave].ToString();
        if (clave.Length == 0 || !CryptographicOperations.FixedTimeEquals(
                Encoding.ASCII.GetBytes(Hash(clave)), Encoding.ASCII.GetBytes(config[ConfigKeys.ApiConsultaClaveHash])))
            return Results.Json(new { error = $"Falta el header {HeaderClave} o la clave no es válida" }, statusCode: 401);
        return await next(ctx);
    }

    public static string Hash(string clave) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(clave.Trim())));

    /// <summary>Clave nueva: "bfs_" + 32 bytes al azar. Se muestra una sola vez; se guarda el hash.</summary>
    public static string NuevaClave() => "bfs_" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(24));

    private static IResult? Fecha(string? texto, out DateTimeOffset? valor, bool finDelDia = false)
    {
        valor = null;
        if (string.IsNullOrWhiteSpace(texto)) return null;
        if (DateOnly.TryParseExact(texto, "yyyy-MM-dd", out var dia))
        {
            var local = dia.ToDateTime(finDelDia ? TimeOnly.MaxValue : TimeOnly.MinValue);
            valor = new DateTimeOffset(local, TimeZoneInfo.Local.GetUtcOffset(local));
            return null;
        }
        if (DateTimeOffset.TryParse(texto, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeLocal, out var d))
        {
            valor = d;
            return null;
        }
        return Results.BadRequest(new { error = $"Fecha inválida: {texto}. Usar 2026-12-21 o 2026-12-21T10:30:00-03:00" });
    }
}
