using NitkKaraoke.Services;

namespace NitkKaraoke.Endpoints;

public static class CatalogEndpoints
{
    public static IEndpointRouteBuilder MapCatalogEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/catalog", async (CatalogService catalogService, CancellationToken ct) =>
            Results.Ok(await catalogService.GetCatalogAsync(ct)))
            .CacheOutput(policy => policy.Expire(TimeSpan.FromMinutes(30)))
            .RequireRateLimiting("api");

        app.MapGet("/api/playlists", async (CatalogService catalogService, CancellationToken ct) =>
            Results.Ok(await catalogService.GetPlaylistsAsync(ct)))
            .CacheOutput(policy => policy.Expire(TimeSpan.FromMinutes(30)))
            .RequireRateLimiting("api");

        return app;
    }
}
