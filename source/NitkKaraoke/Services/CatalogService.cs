using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using NitkKaraoke.Shared.Models;

namespace NitkKaraoke.Services;

/// <summary>
/// Provides curated karaoke tracks and playlists with zero external API quota usage.
/// </summary>
public class CatalogService
{
    private const string PlaylistsCacheKey = "NitkKaraoke:CuratedPlaylists";
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(30);
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly IWebHostEnvironment _environment;
    private readonly IMemoryCache _cache;
    private readonly SemaphoreSlim _loadLock = new(1, 1);

    public CatalogService(IWebHostEnvironment environment, IMemoryCache cache)
    {
        _environment = environment;
        _cache = cache;
    }

    public static IReadOnlyList<CatalogTrack> GetCuratedTracks() =>
    [
        new() { YouTubeVideoId = "dQw4w9WgXcQ", Title = "Never Gonna Give You Up (Karaoke)", Artist = "Rick Astley", Category = "80s Pop", DurationSeconds = 213 },
        new() { YouTubeVideoId = "fJ9rUzIMcZQ", Title = "Bohemian Rhapsody (Karaoke)", Artist = "Queen", Category = "Rock Classics", DurationSeconds = 355 },
        new() { YouTubeVideoId = "kJQP7kiw5Fk", Title = "Despacito (Karaoke)", Artist = "Luis Fonsi", Category = "Pop", DurationSeconds = 229 },
        new() { YouTubeVideoId = "JGwWNGJdvx8", Title = "Shape of You (Karaoke)", Artist = "Ed Sheeran", Category = "Pop", DurationSeconds = 234 },
        new() { YouTubeVideoId = "hT_nvWreIhg", Title = "Counting Stars (Karaoke)", Artist = "OneRepublic", Category = "Pop Rock", DurationSeconds = 257 },
        new() { YouTubeVideoId = "YQHsXMglC9A", Title = "Hello (Karaoke)", Artist = "Adele", Category = "Ballad", DurationSeconds = 295 }
    ];

    /// <summary>
    /// Loads and caches curated playlists from wwwroot/data/playlists.json,
    /// falling back to <see cref="GetCuratedTracks"/> if the file is missing or unreadable.
    /// </summary>
    public async Task<IReadOnlyList<CuratedPlaylist>> GetPlaylistsAsync(CancellationToken ct = default)
    {
        if (_cache.TryGetValue(PlaylistsCacheKey, out IReadOnlyList<CuratedPlaylist>? cached) && cached is not null)
        {
            return cached;
        }

        await _loadLock.WaitAsync(ct);
        try
        {
            if (_cache.TryGetValue(PlaylistsCacheKey, out cached) && cached is not null)
            {
                return cached;
            }

            var loaded = await LoadPlaylistsFromDiskAsync(ct);
            _cache.Set(PlaylistsCacheKey, loaded, CacheDuration);
            return loaded;
        }
        finally
        {
            _loadLock.Release();
        }
    }

    /// <summary>
    /// Returns a flattened list of all curated catalog tracks across all playlists.
    /// </summary>
    public async Task<IReadOnlyList<CatalogTrack>> GetCatalogAsync(CancellationToken ct = default)
    {
        var playlists = await GetPlaylistsAsync(ct);
        return playlists
            .SelectMany(p => p.Tracks)
            .DistinctBy(t => t.YouTubeVideoId, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private async Task<IReadOnlyList<CuratedPlaylist>> LoadPlaylistsFromDiskAsync(CancellationToken ct)
    {
        var webRoot = _environment.WebRootPath
            ?? Path.Combine(_environment.ContentRootPath, "wwwroot");
        var filePath = Path.Combine(webRoot, "data", "playlists.json");

        if (!File.Exists(filePath))
        {
            return CreateFallbackPlaylists();
        }

        try
        {
            await using var stream = File.OpenRead(filePath);
            var playlists = await JsonSerializer.DeserializeAsync<List<CuratedPlaylist>>(stream, JsonOptions, ct);
            if (playlists is { Count: > 0 })
            {
                return playlists;
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            // Fall back to built-in curated tracks if playlists.json is corrupt or unreadable.
        }

        return CreateFallbackPlaylists();
    }

    private static IReadOnlyList<CuratedPlaylist> CreateFallbackPlaylists() =>
    [
        new CuratedPlaylist
        {
            Id = "curated-classics",
            Name = "Curated Classics",
            Description = "Built-in starter karaoke tracks.",
            Category = "Pop",
            Tracks = [.. GetCuratedTracks()]
        }
    ];
}
