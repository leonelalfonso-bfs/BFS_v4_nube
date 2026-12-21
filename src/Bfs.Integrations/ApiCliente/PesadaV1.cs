using System.Text.Json;
using System.Text.Json.Serialization;
using Bfs.Core;
using Bfs.Core.Entities;

namespace Bfs.Integrations.ApiCliente;

/// <summary>
/// La pesada en el formato público de BFS (v1): es lo que recibe el sistema del cliente por el envío automático
/// y lo que devuelve la API de consulta. Los nombres de los campos no cambian dentro de la v1.
/// </summary>
public sealed record PesadaV1(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("ticket")] string Ticket,
    [property: JsonPropertyName("estado")] string Estado,
    [property: JsonPropertyName("modo")] string Modo,
    [property: JsonPropertyName("tipo")] string Tipo,
    [property: JsonPropertyName("empresa")] EmpresaV1 Empresa,
    [property: JsonPropertyName("unidad")] string Unidad,
    [property: JsonPropertyName("entrada")] PasadaV1 Entrada,
    [property: JsonPropertyName("salida")] PasadaV1? Salida,
    [property: JsonPropertyName("bruto")] int? Bruto,
    [property: JsonPropertyName("tara")] int? Tara,
    [property: JsonPropertyName("tara_pallets")] int TaraPallets,
    [property: JsonPropertyName("neto")] int? Neto,
    [property: JsonPropertyName("patente_chasis")] string PatenteChasis,
    [property: JsonPropertyName("patente_acoplado")] string? PatenteAcoplado,
    [property: JsonPropertyName("remito")] string? Remito,
    [property: JsonPropertyName("conductor")] string? Conductor,
    [property: JsonPropertyName("tipo_documento")] string? TipoDocumento,
    [property: JsonPropertyName("documento")] string? Documento,
    [property: JsonPropertyName("nacionalidad")] string? Nacionalidad,
    [property: JsonPropertyName("cliente")] string? Cliente,
    [property: JsonPropertyName("transporte")] string? Transporte,
    [property: JsonPropertyName("producto")] string? Producto,
    [property: JsonPropertyName("procedencia")] string? Procedencia,
    [property: JsonPropertyName("destino")] string? Destino,
    [property: JsonPropertyName("finca")] string? Finca,
    [property: JsonPropertyName("observaciones")] string? Observaciones,
    [property: JsonPropertyName("anulacion")] AnulacionV1? Anulacion,
    [property: JsonPropertyName("modificada_en")] string ModificadaEn)
{
    /// <summary>Fechas en hora local de la planta, ISO 8601 con zona: 2026-12-21T10:31:15-03:00.</summary>
    public static string Fecha(DateTimeOffset d) => d.ToLocalTime().ToString("yyyy-MM-ddTHH:mm:sszzz");

    /// <param name="modificadaEn">Para el envío: el JSON se arma antes de guardar, cuando la pesada todavía tiene la hora del cambio anterior.</param>
    public static PesadaV1 Desde(Pesada p, string empresa, string? empresaCuit, DateTimeOffset? modificadaEn = null)
    {
        var cerrada = p.Estado == EstadosPesada.Salida || (p.Estado == EstadosPesada.Anulada && p.SalidaEn != null);
        return new PesadaV1(
            p.Id,
            p.TicketNumero,
            p.Estado switch { EstadosPesada.Salida => "cerrada", EstadosPesada.Anulada => "anulada", _ => "pendiente" },
            p.Modo switch
            {
                ModosPesaje.TaraConocida => "tara_conocida",
                ModosPesaje.Campana => "campana",
                ModosPesaje.ControlEjes => "control_ejes",
                _ => "normal"
            },
            p.Tipo,
            new EmpresaV1(empresa, Vacio(empresaCuit)),
            "kg",
            new PasadaV1(Fecha(p.EntradaEn), p.PesoEntrada, Vacio(p.Balanza), p.EntradaManualPor != null, p.Operador),
            cerrada && p.SalidaEn is { } salida && p.PesoSalida is { } pesoSalida
                ? new PasadaV1(Fecha(salida), pesoSalida, Vacio(p.BalanzaSalida), p.SalidaManualPor != null, p.OperadorSalida ?? p.Operador)
                : null,
            p.Bruto,
            p.Tara,
            p.TaraPallets,
            p.Neto,
            p.PatenteChasis,
            Vacio(p.PatenteAcoplado),
            Vacio(p.Comprobante),
            Vacio(p.Conductor),
            Vacio(p.TipoDocumento),
            Vacio(p.Documento),
            Vacio(p.Nacionalidad),
            Vacio(p.Cliente),
            Vacio(p.Transporte),
            Vacio(p.Producto),
            Vacio(p.Procedencia),
            Vacio(p.Destino),
            Vacio(p.Finca),
            Vacio(p.Observaciones),
            p.Estado == EstadosPesada.Anulada
                ? new AnulacionV1(p.AnuladaEn is { } a ? Fecha(a) : null, Vacio(p.AnuladaPor), Vacio(p.MotivoAnulacion))
                : null,
            Fecha(modificadaEn ?? (p.ModificadoEn == default ? p.EntradaEn : p.ModificadoEn)));
    }

    private static string? Vacio(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}

public sealed record EmpresaV1(
    [property: JsonPropertyName("nombre")] string Nombre,
    [property: JsonPropertyName("cuit")] string? Cuit);

/// <param name="Manual">El peso se cargó a mano (no vino de la balanza).</param>
public sealed record PasadaV1(
    [property: JsonPropertyName("fecha")] string Fecha,
    [property: JsonPropertyName("peso")] int Peso,
    [property: JsonPropertyName("balanza")] string? Balanza,
    [property: JsonPropertyName("manual")] bool Manual,
    [property: JsonPropertyName("operador")] string? Operador);

public sealed record AnulacionV1(
    [property: JsonPropertyName("fecha")] string? Fecha,
    [property: JsonPropertyName("por")] string? Por,
    [property: JsonPropertyName("motivo")] string? Motivo);

/// <summary>Lo que llega por el envío automático: qué pasó, un id para no procesarlo dos veces y la pesada completa.</summary>
public sealed record EnvioV1(
    [property: JsonPropertyName("evento")] string Evento,
    [property: JsonPropertyName("id_envio")] Guid IdEnvio,
    [property: JsonPropertyName("fecha_evento")] string FechaEvento,
    [property: JsonPropertyName("pesada")] PesadaV1 Pesada);

public static class EventosApi
{
    /// <summary>Entrada registrada, todavía sin salida (solo si se activó el envío de entradas).</summary>
    public const string Entrada = "pesada.entrada";

    /// <summary>Pesada terminada: tiene bruto, tara y neto.</summary>
    public const string Cerrada = "pesada.cerrada";

    /// <summary>Se corrigieron datos (nunca los pesos): llega la pesada entera con los datos nuevos.</summary>
    public const string Corregida = "pesada.corregida";

    public const string Anulada = "pesada.anulada";

    /// <summary>El botón "Probar envío": no es una pesada real.</summary>
    public const string Prueba = "prueba";
}

public static class JsonApiV1
{
    /// <summary>Los campos vacíos van como null: el formato es siempre el mismo.</summary>
    public static readonly JsonSerializerOptions Opciones = new() { WriteIndented = false };
}
