using System.Globalization;
using System.Text;
using Bfs.Core;

namespace Bfs.Infrastructure.Importacion;

/// <summary>
/// La configuración de la 3.0 "Automatización": no está en truckscale.db sino en dos archivos de Java al lado
/// (<c>config_modbus.properties</c> y <c>config_camara_ip.properties</c>, en bfs-truckscale-data).
/// </summary>
public static class Automatizacion3x
{
    public const string ArchivoModbus = "config_modbus.properties";
    public const string ArchivoCamaras = "config_camara_ip.properties";

    /// <summary>Endpoint de foto de las Dahua, las cámaras que usaba la 3.x (ella mostraba el video por RTSP).</summary>
    public const string SnapshotDahua = "/cgi-bin/snapshot.cgi";

    /// <summary>La configuración armada para la 4.0, o null si en esa carpeta no hay ninguno de los dos archivos.</summary>
    public static ConfigAutomatizacion? Leer(string carpeta)
    {
        var modbus = Path.Combine(carpeta, ArchivoModbus);
        var camaras = Path.Combine(carpeta, ArchivoCamaras);
        if (!File.Exists(modbus) && !File.Exists(camaras)) return null;

        var c = new ConfigAutomatizacion { SecuenciaAutomatica = false, CapturarFotos = false, Camaras = [] };
        var modbusActivo = false;

        if (File.Exists(modbus))
        {
            var p = PropiedadesJava.Leer(modbus);
            c.ModbusIp = Texto(p, "ip") ?? c.ModbusIp;
            c.ModbusPuerto = Entero(p, "puerto") ?? c.ModbusPuerto;
            c.ModbusUnidad = Entero(p, "unidad") ?? c.ModbusUnidad;
            modbusActivo = Si(p, "modbusHabilitado", true);

            // Mismo cableado fijo que la 3.x: semáforos en las salidas 1-4, barreras en las 5-8, sensores en las entradas 1-4.
            // En la 3.x lo que no decía nada contaba como instalado.
            c.Dispositivos = ConfigAutomatizacion.Predeterminados().Select(d =>
            {
                var i = d.Tipo == TiposDispositivo.Barrera ? d.Punto - 5 : d.Punto - 1;
                var clave = d.Tipo switch
                {
                    TiposDispositivo.Semaforo => $"semaforo.{i}.instalado",
                    TiposDispositivo.Barrera => $"barrera.{i}.instalada",
                    _ => $"sensor.{i}.instalado"
                };
                var nombre = d.Tipo == TiposDispositivo.Sensor
                    ? Propio(Texto(p, $"entrada.{d.Punto - 1}.nombre"), $"Entrada {d.Punto}")
                    : Propio(Texto(p, $"salida.{d.Punto - 1}.nombre"), $"Salida {d.Punto}");
                return d with { Nombre = nombre ?? d.Nombre, Instalado = modbusActivo && Si(p, clave, true) };
            }).ToList();
        }
        else
        {
            c.Dispositivos = ConfigAutomatizacion.Predeterminados().Select(d => d with { Instalado = false }).ToList();
        }

        if (File.Exists(camaras))
        {
            var p = PropiedadesJava.Leer(camaras);
            var puerto = Entero(p, "puerto") ?? 80;
            var endpoint = Endpoint(Texto(p, "endpoint"));
            Agregar(c, "Cámara 1", Texto(p, "ip"), puerto, endpoint, Texto(p, "usuario"), Texto(p, "contraseña"), Si(p, "habilitada", false));
            Agregar(c, "Cámara 2", Texto(p, "ip2"), puerto, endpoint, Texto(p, "usuario2"), Texto(p, "contraseña2"), Si(p, "habilitada2", false));
            c.CapturarFotos = Si(p, "capturarFotos", false);
        }

        c.Habilitada = modbusActivo || c.Camaras.Any(x => x.Habilitada);
        return c;
    }

    private static void Agregar(ConfigAutomatizacion c, string nombre, string? ip, int puerto, string endpoint, string? usuario, string? clave, bool habilitada)
    {
        if (string.IsNullOrWhiteSpace(ip)) return;
        var host = puerto is 80 or <= 0 ? ip.Trim() : $"{ip.Trim()}:{puerto}";
        c.Camaras.Add(new CamaraAutomatizacion(nombre, $"http://{host}{endpoint}", usuario, clave, habilitada));
    }

    /// <summary>El endpoint propio de la 3.x si era de foto; si no (vacío, o el video MJPEG), el snapshot de Dahua.</summary>
    private static string Endpoint(string? propio)
    {
        if (string.IsNullOrWhiteSpace(propio)) return SnapshotDahua;
        var e = propio.Trim();
        if (e.Contains("mjpg", StringComparison.OrdinalIgnoreCase) || e.Contains("video", StringComparison.OrdinalIgnoreCase)) return SnapshotDahua;
        return e.StartsWith('/') ? e : "/" + e;
    }

    /// <summary>El nombre que le puso el cliente, o null si es el genérico ("Salida 3").</summary>
    private static string? Propio(string? nombre, string generico) =>
        string.IsNullOrWhiteSpace(nombre) || nombre.Trim() == generico ? null : nombre.Trim();

    private static string? Texto(Dictionary<string, string> p, string clave) =>
        p.TryGetValue(clave, out var v) && !string.IsNullOrWhiteSpace(v) ? v.Trim() : null;

    private static int? Entero(Dictionary<string, string> p, string clave) =>
        int.TryParse(Texto(p, clave), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : null;

    private static bool Si(Dictionary<string, string> p, string clave, bool porDefecto) =>
        Texto(p, clave) is { } v ? v.Equals("true", StringComparison.OrdinalIgnoreCase) : porDefecto;
}

/// <summary>Lector de archivos <c>.properties</c> como los escribe <c>java.util.Properties.store</c> (ISO-8859-1, escapes \uXXXX).</summary>
public static class PropiedadesJava
{
    public static Dictionary<string, string> Leer(string archivo) =>
        Parsear(File.ReadAllText(archivo, Encoding.Latin1));

    public static Dictionary<string, string> Parsear(string texto)
    {
        var resultado = new Dictionary<string, string>();
        var lineas = texto.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        for (var i = 0; i < lineas.Length; i++)
        {
            var linea = lineas[i].TrimStart(' ', '\t', '\f');
            if (linea.Length == 0 || linea[0] is '#' or '!') continue;
            // Una barra invertida impar al final sigue en la línea de abajo.
            while (BarrasAlFinal(linea) % 2 == 1 && i + 1 < lineas.Length)
            {
                linea = linea[..^1] + lineas[++i].TrimStart(' ', '\t', '\f');
            }

            var k = 0;
            var escapado = false;
            for (; k < linea.Length; k++)
            {
                var ch = linea[k];
                if (escapado) { escapado = false; continue; }
                if (ch == '\\') { escapado = true; continue; }
                if (ch is '=' or ':' or ' ' or '\t' or '\f') break;
            }
            var clave = linea[..k];
            var v = k;
            while (v < linea.Length && linea[v] is ' ' or '\t' or '\f') v++;
            if (v < linea.Length && linea[v] is '=' or ':') v++;
            while (v < linea.Length && linea[v] is ' ' or '\t' or '\f') v++;
            resultado[Desescapar(clave)] = Desescapar(linea[v..]);
        }
        return resultado;
    }

    private static int BarrasAlFinal(string s)
    {
        var n = 0;
        for (var i = s.Length - 1; i >= 0 && s[i] == '\\'; i--) n++;
        return n;
    }

    private static string Desescapar(string s)
    {
        var sb = new StringBuilder(s.Length);
        for (var i = 0; i < s.Length; i++)
        {
            var ch = s[i];
            if (ch != '\\' || i + 1 >= s.Length) { sb.Append(ch); continue; }
            var sig = s[++i];
            switch (sig)
            {
                case 't': sb.Append('\t'); break;
                case 'n': sb.Append('\n'); break;
                case 'r': sb.Append('\r'); break;
                case 'f': sb.Append('\f'); break;
                case 'u' when i + 4 < s.Length && int.TryParse(s.AsSpan(i + 1, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var cod):
                    sb.Append((char)cod);
                    i += 4;
                    break;
                default: sb.Append(sig); break;
            }
        }
        return sb.ToString();
    }
}
