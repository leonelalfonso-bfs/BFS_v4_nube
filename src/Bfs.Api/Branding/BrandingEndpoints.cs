using Bfs.Api.Config;
using Bfs.Core;

namespace Bfs.Api.Branding;

public static class BrandingEndpoints
{
    public static void MapBrandingEndpoints(this WebApplication app)
    {
        app.MapGet("/api/branding", async (HttpContext http, BfsOptions options, Nube.TenantActual tenant) =>
        {
            // En la nube, antes de iniciar sesión no se sabe de qué cliente es: pantalla de BFS.
            if (options.Modo == ModoDespliegue.Nube && tenant.Codigo == null)
            {
                return Results.Ok(new { clienteNombre = "Balanzas Full Service", ticketTitulo = "Comprobante de pesaje", ticketPie = "", logoUrl = (string?)null });
            }
            var config = http.RequestServices.GetRequiredService<ConfigService>();
            var c = await config.GlobalAsync();
            var logo = c.GetValueOrDefault(ConfigKeys.LogoFile, "");
            return Results.Ok(new
            {
                clienteNombre = c.GetValueOrDefault(ConfigKeys.ClienteNombre, ""),
                ticketTitulo = c.GetValueOrDefault(ConfigKeys.TicketTitulo, "Comprobante de pesaje"),
                ticketPie = c.GetValueOrDefault(ConfigKeys.TicketPie, ""),
                // La imagen se pide sin la sesión: en la nube el cliente va en la dirección (el logo no es reservado, sale en los tickets).
                logoUrl = string.IsNullOrWhiteSpace(logo) ? null : tenant.Codigo == null ? "/api/branding/logo" : $"/api/branding/logo?c={tenant.Codigo}"
            });
        });

        app.MapGet("/api/branding/logo", async (HttpContext http, BfsOptions options, BfsPaths paths, Nube.TenantActual tenant, string? c) =>
        {
            string? path;
            string logo;
            if (options.Modo == ModoDespliegue.Nube && tenant.Codigo == null)
            {
                if (string.IsNullOrEmpty(c) || !System.Text.RegularExpressions.Regex.IsMatch(c, "^[a-z0-9_]{1,40}$")) return Results.NotFound();
                var dir = Path.Combine(paths.Branding, c);
                path = Directory.Exists(dir) ? Directory.GetFiles(dir, "logo.*").FirstOrDefault() : null;
                if (path == null) return Results.NotFound();
                logo = Path.GetFileName(path);
            }
            else
            {
                var config = http.RequestServices.GetRequiredService<ConfigService>();
                logo = await config.ValorAsync(ConfigKeys.LogoFile) ?? "";
                if (string.IsNullOrWhiteSpace(logo)) return Results.NotFound();
                path = Path.Combine(tenant.CarpetaBranding(paths), Path.GetFileName(logo));
            }
            if (!File.Exists(path)) return Results.NotFound();
            var content = Path.GetExtension(logo).ToLowerInvariant() switch
            {
                ".png" => "image/png",
                ".jpg" or ".jpeg" => "image/jpeg",
                ".webp" => "image/webp",
                ".svg" => "image/svg+xml",
                _ => "application/octet-stream"
            };
            return Results.File(path, content);
        });

        app.MapPost("/api/branding/logo", async (HttpRequest request, ConfigService config, BfsPaths paths, Nube.TenantActual tenant) =>
        {
            if (!string.IsNullOrEmpty(await config.ValorAsync(ConfigKeys.ConfigOrigen)))
                return Results.Conflict("El logo se cambia en la portería y llega solo a la nube.");
            if (!request.HasFormContentType) return Results.BadRequest("Archivo requerido");
            var form = await request.ReadFormAsync();
            var file = form.Files.GetFile("file") ?? form.Files.FirstOrDefault();
            if (file == null || file.Length == 0) return Results.BadRequest("Archivo requerido");
            if (file.Length > 2 * 1024 * 1024) return Results.BadRequest("El logo no puede superar 2 MB");
            var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
            // SVG no: el ticket PDF no lo puede dibujar y el cliente se quedaría sin logo en el papel.
            if (ext is not (".png" or ".jpg" or ".jpeg" or ".webp"))
            {
                return Results.BadRequest("Usá PNG, JPG o WEBP");
            }

            var dir = tenant.CarpetaBranding(paths);
            foreach (var old in Directory.GetFiles(dir, "logo.*"))
            {
                try { File.Delete(old); } catch { /* ignore locked files */ }
            }

            var name = "logo" + ext;
            await using (var stream = File.Create(Path.Combine(dir, name)))
            {
                await file.CopyToAsync(stream);
            }

            await config.GuardarAsync([new(ConfigKeys.LogoFile, name)]);
            return Results.Ok(new { logoUrl = "/api/branding/logo" });
        }).RequireAuthorization(Permisos.ConfigBfs).DisableAntiforgery();

        app.MapDelete("/api/branding/logo", async (ConfigService config, BfsPaths paths, Nube.TenantActual tenant) =>
        {
            if (!string.IsNullOrEmpty(await config.ValorAsync(ConfigKeys.ConfigOrigen)))
                return Results.Conflict("El logo se cambia en la portería y llega solo a la nube.");
            foreach (var old in Directory.GetFiles(tenant.CarpetaBranding(paths), "logo.*"))
            {
                try { File.Delete(old); } catch (IOException) { /* si está en uso queda, pero ya no se referencia */ }
            }
            await config.GuardarAsync([new(ConfigKeys.LogoFile, "")]);
            return Results.NoContent();
        }).RequireAuthorization(Permisos.ConfigBfs);
    }
}
