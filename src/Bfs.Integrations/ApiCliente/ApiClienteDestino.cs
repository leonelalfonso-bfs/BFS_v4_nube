using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Bfs.Core;
using Bfs.Core.Entities;
using Bfs.Infrastructure.Data;

namespace Bfs.Integrations.ApiCliente;

/// <summary>
/// Envío automático al sistema del cliente: POST del JSON <see cref="EnvioV1"/> a la URL configurada, con su clave en un header.
/// 2xx o 409 (ya lo tenía) = recibido; 400/401/403/404/422... = rechazado (queda para revisar); otro = se reintenta.
/// </summary>
public sealed class ApiClienteDestino : IDestinoIntegracion
{
    public const string Destino = "api";
    public const string HeaderPorDefecto = "X-Api-Key";

    public string Nombre => Destino;

    public bool Habilitado(IReadOnlyDictionary<string, string> c) =>
        c.GetValueOrDefault(ConfigKeys.ApiEnvioHabilitado) == "true" && Uri.TryCreate(c.GetValueOrDefault(ConfigKeys.ApiEnvioUrl), UriKind.Absolute, out _);

    public Task<Envio> EnviarAsync(OutboxMessage m, IReadOnlyDictionary<string, string> c, HttpClient http, CancellationToken ct) =>
        PostAsync(m.PayloadJson, m.Evento, m.Id, c, http, ct);

    public static async Task<Envio> PostAsync(string json, string evento, Guid idEnvio, IReadOnlyDictionary<string, string> c, HttpClient http, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, c[ConfigKeys.ApiEnvioUrl])
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };
        var clave = c.GetValueOrDefault(ConfigKeys.ApiEnvioClave, "");
        if (clave.Length > 0)
        {
            var header = c.GetValueOrDefault(ConfigKeys.ApiEnvioHeader, "").Trim();
            request.Headers.TryAddWithoutValidation(header.Length > 0 ? header : HeaderPorDefecto, clave);
        }
        request.Headers.TryAddWithoutValidation("X-Bfs-Evento", evento);
        request.Headers.TryAddWithoutValidation("X-Bfs-Envio-Id", idEnvio.ToString());
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        using var response = await http.SendAsync(request, ct);
        var code = (int)response.StatusCode;
        if (code is >= 200 and < 300 or 409) return new Envio(ResultadoEnvio.Enviado, $"{code}");
        var cuerpo = Recortar(await response.Content.ReadAsStringAsync(ct));
        return code is 400 or 401 or 403 or 404 or 405 or 410 or 413 or 415 or 422
            ? new Envio(ResultadoEnvio.Rechazado, $"{code}: {(code is 401 or 403 ? "clave rechazada por el sistema del cliente" : cuerpo)}")
            : new Envio(ResultadoEnvio.Reintentar, $"El sistema del cliente respondió {code}");
    }

    private static string Recortar(string s) => s.Length > 500 ? s[..500] + "…" : s;
}

public static class ApiClienteOutbox
{
    public static bool Activo(IReadOnlyDictionary<string, string> c) =>
        c.GetValueOrDefault(ConfigKeys.ApiEnvioHabilitado) == "true";

    public static bool MandaEntradas(IReadOnlyDictionary<string, string> c) =>
        c.GetValueOrDefault(ConfigKeys.ApiEnvioEntradas) == "true";

    /// <summary>Encola el evento (se guarda junto con la pesada). El JSON se arma ahora: es la foto de la pesada en ese momento.</summary>
    public static void Encolar(BfsDbContext db, Pesada pesada, string evento, string empresa, string? empresaCuit)
    {
        var id = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var envio = new EnvioV1(evento, id, PesadaV1.Fecha(now), PesadaV1.Desde(pesada, empresa, empresaCuit, now));
        db.Outbox.Add(new OutboxMessage
        {
            Id = id,
            Destino = ApiClienteDestino.Destino,
            PesadaId = pesada.Id,
            TicketNumero = pesada.TicketNumero,
            Evento = evento,
            PayloadJson = JsonSerializer.Serialize(envio, JsonApiV1.Opciones),
            Estado = EstadosOutbox.Pendiente,
            CreadoEn = now,
            ProximoIntento = now
        });
    }
}
