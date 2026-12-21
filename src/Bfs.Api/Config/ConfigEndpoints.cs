using Bfs.Core;

namespace Bfs.Api.Config;

public static class ConfigEndpoints
{
    public static void MapConfigEndpoints(this RouteGroupBuilder api)
    {
        api.MapGet("/campos", async (ConfigService config) =>
            Results.Ok(FieldCatalog.Parse(await config.ValorAsync(ConfigKeys.FieldsJson))));

        api.MapGet("/config", async (ConfigService config) =>
        {
            var items = await config.GlobalAsync();
            return Results.Ok(items.ToDictionary(
                c => c.Key,
                c => c.Key is ConfigKeys.WormsApiKey or ConfigKeys.ApiEnvioClave or ConfigKeys.ApiConsultaClaveHash or ConfigKeys.ClaveManualHash or ConfigKeys.ClaveCorreccionHash or ConfigKeys.ClaveBorradoHash && c.Value.Length > 0 ? "********" : c.Value));
        }).RequireAuthorization(Permisos.ConfigBfs);

        api.MapPut("/config", async (Dictionary<string, string> body, ConfigService config) =>
        {
            // En la nube, una vez que la portería mandó su configuración, se cambia allá: acá se pisaría en la próxima sincronización.
            if (!string.IsNullOrEmpty(await config.ValorAsync(ConfigKeys.ConfigOrigen)))
                return Results.Conflict("La configuración se cambia en la portería y llega sola a la nube.");
            body.Remove(ConfigKeys.ConfigOrigen);
            await config.GuardarAsync(body);
            return Results.NoContent();
        }).RequireAuthorization(Permisos.ConfigBfs);
    }
}
