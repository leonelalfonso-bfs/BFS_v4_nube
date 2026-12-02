using System.Text.Json;
using Bfs.Api.Config;
using Bfs.Core;
using Bfs.Core.Entities;
using Bfs.Infrastructure.Data;
using Bfs.Infrastructure.Sincronizacion;

namespace Bfs.Api.Nube;

/// <summary>La configuración que mandó una portería, como quedó guardada en la nube (sin el logo, que va en su archivo).</summary>
public record FichaPorteria(Guid NodoId, string Nombre, DateTimeOffset RecibidaEn, ConfigPorteria Config, string? Logo);

/// <summary>
/// La configuración se hace en cada portería y sube a la nube con la sincronización. La nube guarda la de cada portería
/// (para el ticket de sus pesadas y la ficha técnica) y copia la última a la configuración del cliente, que ahí es de solo lectura.
/// </summary>
public static class ConfigPorterias
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public static string Carpeta(BfsPaths paths, string codigoTenant)
    {
        var dir = Path.Combine(paths.Branding, codigoTenant, "porterias");
        Directory.CreateDirectory(dir);
        return dir;
    }

    public static async Task GuardarAsync(BfsDbContext db, BfsPaths paths, string codigoTenant, Guid nodoId, string nombre, ConfigPorteria recibida)
    {
        var dir = Carpeta(paths, codigoTenant);
        var valores = recibida.Valores.Where(v => !ConfigPorteria.EsSecreta(v.Key)).ToDictionary(v => v.Key, v => v.Value);

        string? logo = null;
        byte[]? bytesLogo = null;
        var ext = Path.GetExtension(recibida.LogoNombre ?? "").ToLowerInvariant();
        if (recibida.LogoBase64 is { Length: > 0 } b64 && ext is ".png" or ".jpg" or ".jpeg" or ".webp")
        {
            try { bytesLogo = Convert.FromBase64String(b64); } catch (FormatException) { }
        }
        foreach (var viejo in Directory.GetFiles(dir, $"{nodoId}-logo.*")) File.Delete(viejo);
        if (bytesLogo != null)
        {
            logo = $"{nodoId}-logo{ext}";
            await File.WriteAllBytesAsync(Path.Combine(dir, logo), bytesLogo);
        }

        var ahora = DateTimeOffset.UtcNow;
        var ficha = new FichaPorteria(nodoId, nombre, ahora, recibida with { Valores = valores, LogoBase64 = null }, logo);
        await File.WriteAllTextAsync(Path.Combine(dir, $"{nodoId}.json"), JsonSerializer.Serialize(ficha, Json));

        // La configuración del cliente en la nube pasa a ser la de la última portería que la mandó (pantallas, Excel, tickets).
        var branding = Path.Combine(paths.Branding, codigoTenant);
        foreach (var viejo in Directory.GetFiles(branding, "logo.*"))
        {
            try { File.Delete(viejo); } catch (IOException) { }
        }
        var logoCliente = "";
        if (bytesLogo != null)
        {
            logoCliente = "logo" + ext;
            await File.WriteAllBytesAsync(Path.Combine(branding, logoCliente), bytesLogo);
        }
        valores[ConfigKeys.LogoFile] = logoCliente;
        valores[ConfigKeys.ConfigOrigen] = JsonSerializer.Serialize(new { porteria = nombre, recibida = ahora });
        await new ConfigService(db).GuardarAsync(valores);
    }

    public static FichaPorteria? Leer(BfsPaths paths, string codigoTenant, Guid nodoId)
    {
        var archivo = Path.Combine(paths.Branding, codigoTenant, "porterias", $"{nodoId}.json");
        if (!File.Exists(archivo)) return null;
        try { return JsonSerializer.Deserialize<FichaPorteria>(File.ReadAllText(archivo), Json); }
        catch (JsonException) { return null; }
    }

    /// <summary>La de la portería que hizo la pesada (por el id que queda grabado en la pesada).</summary>
    public static FichaPorteria? DeLaPesada(BfsPaths paths, string codigoTenant, Pesada p)
    {
        if (p.OrigenNodoId is not { } origen) return null;
        var dir = Path.Combine(paths.Branding, codigoTenant, "porterias");
        if (!Directory.Exists(dir)) return null;
        foreach (var archivo in Directory.GetFiles(dir, "*.json"))
        {
            try
            {
                var f = JsonSerializer.Deserialize<FichaPorteria>(File.ReadAllText(archivo), Json);
                if (f?.Config.NodoLocal == origen) return f;
            }
            catch (JsonException) { }
        }
        return null;
    }

    public static async Task<byte[]?> LogoAsync(BfsPaths paths, string codigoTenant, FichaPorteria f) =>
        f.Logo is { } logo && File.Exists(Path.Combine(paths.Branding, codigoTenant, "porterias", logo))
            ? await File.ReadAllBytesAsync(Path.Combine(paths.Branding, codigoTenant, "porterias", logo))
            : null;
}
