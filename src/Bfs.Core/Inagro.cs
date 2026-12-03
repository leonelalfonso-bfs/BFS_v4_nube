namespace Bfs.Core;

/// <summary>Id de operación de INAGRO (tipo_movimiento_id de Centum).</summary>
public static class MovimientosInagro
{
    public const int Compras = 1;
    public const int Ventas = 2;
    public const int Traspaso = 3;

    public static IReadOnlyDictionary<int, string> Nombres { get; } = new Dictionary<int, string>
    {
        [Compras] = "Compras",
        [Ventas] = "Ventas",
        [Traspaso] = "OT (orden de traspaso)"
    };

    /// <summary>Como lo imprimía el ticket de la 3.x.</summary>
    public static string? Ticket(int? m) => m switch
    {
        Compras => "Compra (1)",
        Ventas => "Venta (2)",
        Traspaso => "Traspaso (3)",
        _ => null
    };

    /// <summary>El peso de origen solo se carga en compras y órdenes de traspaso.</summary>
    public static bool LlevaPesoOrigen(int? m) => m is Compras or Traspaso;

    /// <summary>INGRESO / EGRESO de la 4.0 según el movimiento: una venta sale; compras y traspasos entran.</summary>
    public static string Tipo(int? m) => m == Ventas ? "EGRESO" : "INGRESO";
}

/// <summary>Reglas y formatos de los datos de INAGRO.</summary>
public static class Inagro
{
    /// <summary>Plantas de INAGRO. Se elige una por instalación (Configuración → General).</summary>
    public static IReadOnlyList<string> Plantas { get; } = ["1: Alvear", "2: Campana"];

    public const string PlantaPorDefecto = "1: Alvear";

    /// <summary>Webhook productivo de Centum que tenía fijo <c>PesajeScene.java</c> en la 3.x de INAGRO.</summary>
    public const string WebhookCentumPorDefecto = "https://automate.gauchocode.com/webhook/balanzas-inagro-fbd8-4ad3-95d5-f9c5df8d6885";

    /// <summary>
    /// Códigos de sociedad (tipo_sociedad_id) como los entiende Centum: 1 S.R.L., 2 S.A., 3 No vincula, 4 Otros.
    /// Ojo: el desplegable de la 3.x los numeraba distinto (1 S.A., 2 S.R.L., 3 Otros, 4 No vincula); ver <see cref="CodigoDesde3x"/>.
    /// </summary>
    public const string SociedadSrl = "1";
    public const string SociedadSa = "2";
    public const string SociedadNoVincula = "3";
    public const string SociedadOtros = "4";

    /// <summary>Empresas con las que arranca una instalación nueva: las sociedades de Centum.</summary>
    public static IReadOnlyList<(string Nombre, string Codigo)> SociedadesIniciales { get; } =
    [
        ("Inagro S.R.L.", SociedadSrl),
        ("Inagro S.A.", SociedadSa),
        ("No Vincula Centum", SociedadNoVincula),
        ("Otros", SociedadOtros)
    ];

    /// <summary>Se envía a Centum solo si la empresa tiene código de sociedad y no es "No vincula".</summary>
    public static bool SociedadEnvia(string? codigo) =>
        !string.IsNullOrWhiteSpace(codigo) && codigo.Trim() != SociedadNoVincula;

    /// <summary>
    /// La sociedad que eligió el operador en la 3.x (su tipo_sociedad_id: "1: Inagro S.A.", "2: Inagro S.R.L.",
    /// "3: Otros", "4: No Vincula Centum"), pasada al código de Centum.
    /// </summary>
    public static string? CodigoDesde3x(int? tipoSociedad3x) => tipoSociedad3x switch
    {
        1 => SociedadSa,
        2 => SociedadSrl,
        3 => SociedadOtros,
        4 => SociedadNoVincula,
        _ => null
    };

    /// <summary>El código de Centum que le corresponde a una empresa por su nombre (null si el nombre no lo dice).</summary>
    public static string? CodigoPorNombre(string? nombre)
    {
        var n = new string((nombre ?? "").ToLowerInvariant().Where(char.IsLetter).ToArray());
        if (n.Contains("novinc")) return SociedadNoVincula;
        if (n.Contains("otro")) return SociedadOtros;
        if (n.EndsWith("srl")) return SociedadSrl;
        if (n.EndsWith("sa")) return SociedadSa;
        return null;
    }

    /// <summary>Solo los dígitos, cortando al largo máximo.</summary>
    public static string Digitos(string? s, int max) =>
        new string((s ?? "").Where(char.IsDigit).Take(max).ToArray());

    /// <summary>
    /// Remito "PPPPP-NNNNNNNN" (punto de venta de 5 y número de 8), como lo formatea la 3.x.
    /// Con guion se rellena cada parte; sin guion se toman 13 dígitos. Vacío = "00000-00000000".
    /// </summary>
    public static string Remito(string? remito)
    {
        if (string.IsNullOrWhiteSpace(remito)) return "00000-00000000";
        var partes = remito.Split('-');
        if (partes.Length >= 2)
        {
            var pv = Ultimos(Digitos(partes[0], int.MaxValue), 5).PadLeft(5, '0');
            var nro = Ultimos(Digitos(partes[1], int.MaxValue), 8).PadLeft(8, '0');
            return $"{pv}-{nro}";
        }
        var todo = Digitos(remito, 13).PadLeft(13, '0');
        return $"{todo[..5]}-{todo[5..]}";
    }

    private static string Ultimos(string s, int n) => s.Length > n ? s[^n..] : s;
}
