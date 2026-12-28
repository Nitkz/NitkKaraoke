using System.Threading.RateLimiting;
using NitkKaraoke.Client.Services;
using NitkKaraoke.Components;
using NitkKaraoke.Hubs;
using NitkKaraoke.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.ResponseCompression;
using MudBlazor.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents()
    .AddInteractiveWebAssemblyComponents();

builder.Services.AddMudServices();
builder.Services.AddSignalR(options =>
{
    options.MaximumReceiveMessageSize = 32 * 1024;
    options.KeepAliveInterval = TimeSpan.FromSeconds(15);
});

builder.Services.AddResponseCompression(opts =>
{
    opts.MimeTypes = ResponseCompressionDefaults.MimeTypes.Concat(["application/octet-stream"]);
});

builder.Services.AddMemoryCache();
builder.Services.AddOutputCache();
builder.Services.AddHealthChecks();
builder.Services.AddHttpClient("youtube-oembed", client =>
{
    client.Timeout = TimeSpan.FromSeconds(5);
});
builder.Services.AddSingleton<YouTubeMetaService>();
builder.Services.AddSingleton<CatalogService>();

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
builder.Services.AddHostedService<RoomCleanupService>();

builder.Services.AddScoped(sp =>
{
    var nav = sp.GetRequiredService<NavigationManager>();
    return new HttpClient { BaseAddress = new Uri(nav.BaseUri) };
});
builder.Services.AddScoped<KaraokeClientService>();
builder.Services.AddScoped<TasteProfileService>();

var app = builder.Build();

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

app.MapGet("/api/rooms/{code}", (string code, IRoomManager roomManager) =>
{
    var room = roomManager.GetRoomSnapshot(code);
    return room is null ? Results.NotFound(new { error = $"Room {code.ToUpperInvariant()} not found." }) : Results.Ok(room);
}).RequireRateLimiting("api");

app.MapHub<KaraokeHub>("/hubs/karaoke");

app.MapRazorComponents<App>()
    .AddInteractiveWebAssemblyRenderMode()
    .AddAdditionalAssemblies(typeof(NitkKaraoke.Client._Imports).Assembly);

app.Run();
