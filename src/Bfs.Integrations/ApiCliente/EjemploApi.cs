using Bfs.Core;
using Bfs.Core.Entities;

namespace Bfs.Integrations.ApiCliente;

/// <summary>Una pesada ficticia, cerrada, para el botón "Probar envío" y la documentación.</summary>
public static class EjemploApi
{
    public static Pesada Pesada()
    {
        var entrada = DateTimeOffset.Now.AddMinutes(-42);
        var salida = DateTimeOffset.Now;
        return new Pesada
        {
            Id = Guid.Parse("00000000-0000-0000-0000-000000000001"),
            TicketNumero = "PRUEBA",
            Tipo = "INGRESO",
            Estado = EstadosPesada.Salida,
            Modo = ModosPesaje.Normal,
            PatenteChasis = "AB123CD",
            PatenteAcoplado = "AC456EF",
            Conductor = "Juan Pérez",
            TipoDocumento = "DNI",
            Documento = "20123456",
            Nacionalidad = "Argentina",
            Transporte = "Transportes del Sur",
            Producto = "Maíz",
            Procedencia = "Campo La Esperanza",
            Comprobante = "0001-00012345",
            Operador = "operador@planta",
            OperadorSalida = "operador@planta",
            Balanza = "Balanza 1",
            BalanzaSalida = "Balanza 1",
            PesoEntrada = 45320,
            PesoSalida = 15180,
            Bruto = 45320,
            Tara = 15180,
            Neto = 30140,
            EntradaEn = entrada,
            SalidaEn = salida,
            ModificadoEn = salida
        };
    }
}
