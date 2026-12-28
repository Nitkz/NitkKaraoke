using System.Threading.RateLimiting;
using Microsoft.EntityFrameworkCore;
using NitkKaraoke.Client.Services;
using NitkKaraoke.Components;
using NitkKaraoke.Data;
using NitkKaraoke.Endpoints;
using NitkKaraoke.Filters;
using NitkKaraoke.Hubs;
using NitkKaraoke.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.AspNetCore.SignalR;
using MudBlazor.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents()
    .AddInteractiveWebAssemblyComponents();

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    // Clear default loopbacks so Docker, Caddy, and Cloudflare proxy headers are accepted.
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

builder.Services.AddMudServices();
builder.Services.AddSingleton<RateLimitHubFilter>();
var signalRBuilder = builder.Services.AddSignalR(options =>
{
    options.MaximumReceiveMessageSize = 32 * 1024;
    options.KeepAliveInterval = TimeSpan.FromSeconds(15);
    options.AddFilter<RateLimitHubFilter>();
});

var redisConnectionString = builder.Configuration["Redis:ConnectionString"];
if (!string.IsNullOrWhiteSpace(redisConnectionString))
{
    // Optional multi-node SignalR backplane:
    // Install `Microsoft.AspNetCore.SignalR.StackExchangeRedis` and uncomment:
    // signalRBuilder.AddStackExchangeRedis(redisConnectionString, options =>
    // {
    //     options.Configuration.ChannelPrefix = StackExchange.Redis.RedisChannel.Literal("NitkKaraoke");
    // });
    _ = signalRBuilder;
}

builder.Services.AddResponseCompression(opts =>
{
    opts.MimeTypes = ResponseCompressionDefaults.MimeTypes.Concat(["application/octet-stream"]);
});

builder.Services.AddMemoryCache();
builder.Services.AddOutputCache();
builder.Services.AddDataProtection();
builder.Services.AddHealthChecks();
builder.Services.AddHttpClient("google-auth", client =>
{
    client.Timeout = TimeSpan.FromSeconds(8);
});
var sqliteConn = builder.Configuration.GetConnectionString("Sqlite");
if (!string.IsNullOrWhiteSpace(sqliteConn))
{
    builder.Services.AddDbContext<KaraokeDbContext>(opt => opt.UseSqlite(sqliteConn));
}
builder.Services.AddSingleton<OptionalPersistenceService>();
builder.Services.AddHttpClient("youtube-oembed", client =>
{
    client.Timeout = TimeSpan.FromSeconds(5);
});
builder.Services.AddHttpClient("youtube-api", client =>
{
    client.Timeout = TimeSpan.FromSeconds(8);
});
builder.Services.AddHttpClient("youtube-innertube", client =>
{
    client.Timeout = TimeSpan.FromSeconds(8);
    client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36");
});
builder.Services.AddSingleton<YouTubeMetaService>();
builder.Services.AddSingleton<CatalogService>();
builder.Services.AddSingleton<PersistentSearchCache>();
builder.Services.AddSingleton<OfficialApiYouTubeSearchProvider>();
builder.Services.AddSingleton<InnertubeFallbackSearchProvider>();
builder.Services.AddSingleton<YouTubeSearchService>();

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddFixedWindowLimiter("api", opt =>
    {
        opt.Window = TimeSpan.FromMinutes(1);
        opt.PermitLimit = 120;
        opt.QueueLimit = 0;
    });
});

builder.Services.AddSingleton<IRoomManager, InMemoryRoomManager>();
builder.Services.AddSingleton<RoomLibraryTracker>();
builder.Services.AddSingleton<TvPairingService>();
builder.Services.AddHostedService<RoomCleanupService>();

builder.Services.AddScoped(sp =>
{
    var nav = sp.GetRequiredService<NavigationManager>();
    return new HttpClient { BaseAddress = new Uri(nav.BaseUri) };
});
builder.Services.AddScoped<KaraokeClientService>();
builder.Services.AddScoped<TasteProfileService>();
builder.Services.AddScoped<LanguageService>();

var app = builder.Build();

app.UseForwardedHeaders();

app.Use(async (context, next) =>
{
    context.Response.Headers.ContentSecurityPolicy =
        "default-src 'self'; " +
        "script-src 'self' 'unsafe-inline' 'wasm-unsafe-eval' https://www.youtube.com https://s.ytimg.com https://accounts.google.com; " +
        "style-src 'self' 'unsafe-inline' https://fonts.googleapis.com https://accounts.google.com; " +
        "font-src 'self' data: https://fonts.gstatic.com; " +
        "img-src 'self' data: blob: https://i.ytimg.com https://*.googleusercontent.com; " +
        "frame-src 'self' https://www.youtube.com https://www.youtube-nocookie.com https://accounts.google.com; " +
        "connect-src 'self' ws: wss: https://accounts.google.com https://www.youtube.com https://www.youtube-nocookie.com; " +
        "object-src 'none'; " +
        "base-uri 'self'; " +
        "frame-ancestors 'self'";
    await next();
});

if (app.Environment.IsDevelopment())
{
    app.UseWebAssemblyDebugging();
}
else
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
}

app.UseResponseCompression();
app.UseRateLimiter();
app.UseOutputCache();
app.UseAntiforgery();

app.UseStaticFiles();
app.MapStaticAssets();

app.MapHealthChecks("/health");

app.MapGet("/api/catalog", async (CatalogService catalogService, CancellationToken ct) =>
    Results.Ok(await catalogService.GetCatalogAsync(ct)))
    .CacheOutput(policy => policy.Expire(TimeSpan.FromMinutes(30)))
    .RequireRateLimiting("api");

app.MapGet("/api/playlists", async (CatalogService catalogService, CancellationToken ct) =>
    Results.Ok(await catalogService.GetPlaylistsAsync(ct)))
    .CacheOutput(policy => policy.Expire(TimeSpan.FromMinutes(30)))
    .RequireRateLimiting("api");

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

app.MapGet("/api/rooms/{code}", (string code, IRoomManager roomManager) =>
{
    var room = roomManager.GetRoomSnapshot(code);
    return room is null ? Results.NotFound(new { error = $"Room {code.ToUpperInvariant()} not found." }) : Results.Ok(room);
}).RequireRateLimiting("api");

app.MapHub<KaraokeHub>("/hubs/karaoke");
app.MapHub<TvPairingHub>("/hubs/tv-pairing");
app.MapAuthAndFeedbackEndpoints();

app.MapRazorComponents<App>()
    .AddInteractiveWebAssemblyRenderMode()
    .AddAdditionalAssemblies(typeof(NitkKaraoke.Client._Imports).Assembly);

app.Run();
