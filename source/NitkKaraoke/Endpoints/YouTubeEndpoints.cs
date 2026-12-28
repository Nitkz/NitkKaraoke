using NitkKaraoke.Services;

namespace NitkKaraoke.Endpoints;

public static class YouTubeEndpoints
{
    public static IEndpointRouteBuilder MapYouTubeEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/yt/meta", async (string videoId, YouTubeMetaService metaService, CancellationToken ct) =>
        {
            var meta = await metaService.GetMetadataAsync(videoId, ct);
            return meta is null ? Results.NotFound(new { error = "Unable to resolve YouTube metadata." }) : Results.Ok(meta);
        }).RequireRateLimiting("api");

        app.MapGet("/api/yt/search", async (
            string? q,
            string? mode,
            int? more,
            string? continuation,
            YouTubeSearchService searchService,
            CancellationToken ct) =>
        {
            var response = await searchService.SearchAsync(q, mode, more == 1, continuation, ct);
            return Results.Ok(response);
        }).RequireRateLimiting("api");

        app.MapGet("/api/suggest", async (string? q, YouTubeSearchService searchService, CancellationToken ct) =>
            Results.Ok(await searchService.SuggestAsync(q, 8, ct)))
            .RequireRateLimiting("api");

        app.MapGet("/api/top", async (YouTubeSearchService searchService, CancellationToken ct) =>
            Results.Ok(await searchService.GetTopSearchesAsync(10, ct)))
            .RequireRateLimiting("api");

        app.MapPost("/api/yt/blocked/{videoId}", (string videoId, YouTubeSearchService searchService) =>
        {
            searchService.ReportBlockedVideo(videoId);
            return Results.NoContent();
        }).RequireRateLimiting("api");

        return app;
    }
}
