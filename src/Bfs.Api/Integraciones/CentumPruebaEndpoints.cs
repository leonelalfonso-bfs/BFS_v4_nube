using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Bfs.Api.Config;
using Bfs.Core;
using Bfs.Core.Entities;
using Bfs.Infrastructure.Data;
using Bfs.Integrations;
using Bfs.Integrations.Centum;
using Microsoft.EntityFrameworkCore;

namespace Bfs.Api.Integraciones;

/// <summary>
/// Configuración → API → Probar Centum (edición INAGRO), como el "Probador de API" de la 3.x: se elige una pesada cerrada,
/// se ve el JSON exacto que va a Centum (con los avisos de los campos obligatorios) y, si se quiere, se manda a mano
/// al webhook (o a otra dirección de prueba) mostrando la respuesta tal cual.
/// </summary>
public static class CentumPruebaEndpoints
{
    private static readonly JsonSerializerOptions Compacto = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private static readonly JsonSerializerOptions Indentado = new(Compacto) { WriteIndented = true };

    public record PesadaPrueba(Guid Id, string Ticket, DateTimeOffset? Salida, string Empresa, string? Sociedad, string? Cliente, string? Producto, int? Neto);
    public record EnvioPrevio(string Estado, DateTimeOffset CreadoEn, int Intentos, string? Error);
    public record VistaPrevia(Guid Id, string Ticket, string? Sociedad, bool Envia, string? Motivo, bool CentumActivo, string Json, IReadOnlyList<string> Avisos, IReadOnlyList<EnvioPrevio> Envios);
    public record PedidoPrueba(string? Url);
    public record RespuestaPrueba(string Url, int? Status, bool Ok, long Milisegundos, string Respuesta, string Enviado);

    public static void MapCentumPruebaEndpoints(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/centum/prueba").RequireAuthorization(Permisos.ConfigBfs);

        g.MapGet("/pesadas", async (string? q, BfsDbContext db) =>
        {
            var pesadas = db.Pesadas.AsNoTracking().Where(p => p.Estado == EstadosPesada.Salida && p.AnuladaEn == null);
            if (!string.IsNullOrWhiteSpace(q)) pesadas = pesadas.Where(p => p.TicketNumero.Contains(q.Trim()));
            var lista = await pesadas
                .OrderByDescending(p => p.SalidaEn)
                .Take(100)
                .Join(db.Empresas.IgnoreQueryFilters(), p => p.EmpresaId, e => e.Id,
                    (p, e) => new PesadaPrueba(p.Id, p.TicketNumero, p.SalidaEn, e.Nombre, e.CodigoSociedad, p.Cliente, p.Producto, p.Neto))
                .ToListAsync();
            return Results.Ok(lista.OrderByDescending(p => p.Salida));
        });

        g.MapGet("/{id:guid}", async (Guid id, BfsDbContext db, BfsOptions opciones, ConfigService config) =>
            await ArmarAsync(db, opciones, id) is { } vista
                ? Results.Ok(vista with { CentumActivo = (await config.GlobalAsync()).GetValueOrDefault(ConfigKeys.CentumEnabled) == "true" })
                : Results.NotFound());

        // Manda el JSON directo, sin pasar por la cola: es una prueba y la respuesta se muestra tal cual.
        g.MapPost("/{id:guid}/enviar", async (Guid id, PedidoPrueba pedido, BfsDbContext db, BfsOptions opciones, ConfigService config, IHttpClientFactory http) =>
        {
            var vista = await ArmarAsync(db, opciones, id);
            if (vista == null) return Results.NotFound();
            var webhook = (await config.GlobalAsync()).GetValueOrDefault(ConfigKeys.CentumEndpoint);
            var url = string.IsNullOrWhiteSpace(pedido.Url) ? webhook : pedido.Url.Trim();
            var alWebhookReal = !string.IsNullOrWhiteSpace(webhook) && string.Equals(url, webhook.Trim(), StringComparison.OrdinalIgnoreCase);
            if (string.IsNullOrWhiteSpace(url)) return Results.BadRequest("Falta la dirección: configurá el webhook de Centum o escribí una de prueba");
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
                return Results.BadRequest("La dirección tiene que empezar con http:// o https://");

            var enviado = await JsonCompactoAsync(db, opciones, id);
            var cliente = http.CreateClient(CentumDestino.Destino);
            cliente.Timeout = TimeSpan.FromSeconds(30);
            var reloj = Stopwatch.StartNew();
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, uri) { Content = new StringContent(enviado, Encoding.UTF8, "application/json") };
                request.Headers.Accept.ParseAdd("application/json");
                using var response = await cliente.SendAsync(request);
                var cuerpo = await response.Content.ReadAsStringAsync();
                if (response.IsSuccessStatusCode && alWebhookReal) await RegistrarEnviadaAsync(db, id, vista.Ticket, enviado);
                return Results.Ok(new RespuestaPrueba(url, (int)response.StatusCode, response.IsSuccessStatusCode, reloj.ElapsedMilliseconds, Lindo(cuerpo), enviado));
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
            {
                var motivo = ex is TaskCanceledException ? "No respondió en 30 segundos" : ex.Message;
                return Results.Ok(new RespuestaPrueba(url, null, false, reloj.ElapsedMilliseconds, motivo, enviado));
            }
        });
    }

    /// <summary>
    /// Si la prueba llegó bien al webhook real, la pesada ya está en Centum: lo que tenía en la cola (pendiente o rechazado)
    /// pasa a enviado para que no se mande otra vez solo, y si no tenía nada queda anotado el envío.
    /// </summary>
    public static async Task RegistrarEnviadaAsync(BfsDbContext db, Guid pesadaId, string ticket, string json)
    {
        var ahora = DateTimeOffset.UtcNow;
        var abiertos = await db.Outbox
            .Where(o => o.Destino == CentumDestino.Destino && o.PesadaId == pesadaId
                        && (o.Estado == EstadosOutbox.Pendiente || o.Estado == EstadosOutbox.Error))
            .ToListAsync();
        foreach (var m in abiertos)
        {
            m.Estado = EstadosOutbox.Enviado;
            m.PayloadJson = json;
            m.UltimoError = "Enviada a mano desde Probar envío";
        }
        if (abiertos.Count == 0)
        {
            db.Outbox.Add(new OutboxMessage
            {
                Id = Guid.NewGuid(), Destino = CentumDestino.Destino, PesadaId = pesadaId, TicketNumero = ticket,
                Evento = CentumDestino.Evento, PayloadJson = json, Estado = EstadosOutbox.Enviado, Intentos = 1,
                CreadoEn = ahora, ProximoIntento = ahora, UltimoError = "Enviada a mano desde Probar envío"
            });
        }
        await db.SaveChangesAsync();
    }

    private static async Task<(Pesada Pesada, string? Sociedad)?> CargarAsync(BfsDbContext db, Guid id)
    {
        var p = await db.Pesadas.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (p == null) return null;
        var sociedad = await db.Empresas.AsNoTracking().IgnoreQueryFilters().Where(e => e.Id == p.EmpresaId).Select(e => e.CodigoSociedad).FirstOrDefaultAsync();
        return (p, sociedad);
    }

    private static async Task<string> JsonCompactoAsync(BfsDbContext db, BfsOptions opciones, Guid id)
    {
        var (p, sociedad) = (await CargarAsync(db, id))!.Value;
        return JsonSerializer.Serialize(CentumMapper.FromPesada(p, sociedad, opciones.HoraLocal(p.EntradaEn)), Compacto);
    }

    private static async Task<VistaPrevia?> ArmarAsync(BfsDbContext db, BfsOptions opciones, Guid id)
    {
        if (await CargarAsync(db, id) is not var (p, sociedad)) return null;
        var payload = CentumMapper.FromPesada(p, sociedad, opciones.HoraLocal(p.EntradaEn));

        string? motivo = p.Estado != EstadosPesada.Salida ? "La pesada no está cerrada: Centum la recibe recién al cerrar la salida"
            : p.AnuladaEn != null ? "La pesada está anulada"
            : !Inagro.SociedadEnvia(sociedad) ? (string.IsNullOrWhiteSpace(sociedad) ? "La empresa no tiene sociedad cargada (Planta)" : "La empresa está como 'No vincula Centum'")
            : null;

        var envios = await db.Outbox.AsNoTracking()
            .Where(o => o.Destino == CentumDestino.Destino && o.PesadaId == p.Id)
            .OrderByDescending(o => o.CreadoEn)
            .Select(o => new EnvioPrevio(o.Estado, o.CreadoEn, o.Intentos, o.UltimoError))
            .ToListAsync();

        return new VistaPrevia(p.Id, p.TicketNumero, sociedad, motivo == null, motivo, false,
            JsonSerializer.Serialize(payload, Indentado), Avisos(payload), envios);
    }

    /// <summary>Los obligatorios de la planilla de Centum que quedarían vacíos o con un formato que no esperan.</summary>
    public static List<string> Avisos(IReadOnlyDictionary<string, object> d)
    {
        string Texto(string campo) => d.TryGetValue(campo, out var v) ? Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture) ?? "" : "";
        var avisos = new List<string>();
        if (Texto("numero_remito").Trim('0', '-').Length == 0) avisos.Add("numero_remito vacío: falta el remito");
        if (Texto("producto_codigo").Trim('0').Length == 0) avisos.Add("producto_codigo vacío: el producto no tiene código de Centum");
        if (Texto("peso_neto_kg").Trim('0', ',', '.').Length == 0) avisos.Add("peso_neto_kg en cero");
        var mov = Texto("tipo_movimiento_id");
        var cuit = mov switch { "1" => Texto("cuit_proveedor"), "2" => Texto("cuit_cliente"), _ => Texto("cliente") };
        if (cuit.Trim('0').Length == 0) avisos.Add(mov == "1" ? "Falta el CUIT del proveedor" : "Falta el CUIT del cliente");
        return avisos;
    }

    private static string Lindo(string cuerpo)
    {
        if (cuerpo.Length > 20000) cuerpo = cuerpo[..20000] + "…";
        try
        {
            using var doc = JsonDocument.Parse(cuerpo);
            return JsonSerializer.Serialize(doc.RootElement, Indentado);
        }
        catch (JsonException) { return cuerpo; }
    }
}
