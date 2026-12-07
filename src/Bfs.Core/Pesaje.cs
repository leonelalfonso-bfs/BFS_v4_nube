namespace Bfs.Core;

public static class EstadosPesada
{
    /// <summary>Entró y espera la salida (pendiente).</summary>
    public const string Entrada = "ENTRADA";
    public const string Salida = "SALIDA";
    public const string Anulada = "ANULADA";
}

public static class ModosPesaje
{
    /// <summary>Entrada y salida en dos pasos.</summary>
    public const string Normal = "Normal";

    /// <summary>Un solo paso: bruto de la balanza, tara guardada del vehículo o carro.</summary>
    public const string TaraConocida = "TaraConocida";

    /// <summary>Un solo paso por ejes (control de carga): cada eje y el total, sin neto de mercadería.</summary>
    public const string ControlEjes = "ControlEjes";

    /// <summary>Campaña (cosecha): como tara conocida, con tara de camión + acoplado y solo los datos de la cosecha.</summary>
    public const string Campana = "Campana";

    /// <summary>Un solo paso con bruto de la balanza y tara guardada (tara conocida o campaña).</summary>
    public static bool ConTaraGuardada(string? modo) => modo is TaraConocida or Campana;

    /// <summary>Los datos que se cargan en una pesada de campaña (los demás campos no se muestran ni se exigen).</summary>
    public static readonly string[] CamposCampana =
        ["patenteChasis", "patenteAcoplado", "conductor", "documento", "nacionalidad", "finca", "transporte", "procedencia", "destino", "comprobante"];
}

public static class TiposOperacion
{
    public const string Normal = "Normal";
    public const string Aduana = "Aduana";
}

public static class EscenariosAduana
{
    public const string IngresaConContenedor = "Ingresa con Contenedor";
    public const string CargaContenedorLleno = "Carga Contenedor Lleno";

    public static IReadOnlyList<string> Todos { get; } = [IngresaConContenedor, CargaContenedorLleno];

    /// <summary>
    /// Neto y bruto del contenedor al cerrar la pesada, con la misma regla que la 3.x:
    /// si el camión entra con el contenedor, el neto de la pesada es el del contenedor;
    /// si lo carga lleno, el neto de la pesada es el bruto del contenedor.
    /// </summary>
    public static (int Bruto, int Neto)? Contenedor(string? escenario, int netoPesada, int taraContenedor) => escenario switch
    {
        IngresaConContenedor => (netoPesada + taraContenedor, netoPesada),
        CargaContenedorLleno => (netoPesada, netoPesada - taraContenedor),
        _ => null
    };
}

public static class Tickets
{
    /// <summary>"01-000123": el puesto adelante para que dos puestos (o uno sin internet) nunca repitan número.</summary>
    public static string Formatear(int puesto, int numero) => $"{puesto:D2}-{numero:D6}";

    /// <summary>Con <paramref name="soloNumero"/>, "78271": para seguir la numeración que traía el cliente (un solo puesto).</summary>
    public static string Formatear(int puesto, int numero, bool soloNumero) => soloNumero ? numero.ToString() : Formatear(puesto, numero);
}

/// <summary>Numeración compartida entre empresas (edición Inagro): el contador de cada puesto se guarda con esta empresa.</summary>
public static class ContadoresCompartidos
{
    public static readonly Guid Empresa = Guid.Empty;
}
