using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Xml;
using NitkKaraoke.Shared.Models;

namespace NitkKaraoke.Services;

/// <summary>
/// Official YouTube Data API v3 search provider with round-robin multi-key rotation
/// and automatic per-key daily quota exhaustion tracking on HTTP 403.
/// </summary>
public sealed class OfficialApiYouTubeSearchProvider : IYouTubeSearchProvider
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IConfiguration _configuration;
    private readonly ILogger<OfficialApiYouTubeSearchProvider> _logger;
    private readonly ConcurrentDictionary<string, DateOnly> _exhaustedKeys = new();
    private readonly ConcurrentDictionary<string, (DateOnly Day, int Units)> _dailyUsage = new();
    private int _roundRobinIndex = -1;

    public string Name => "youtube-api";

    public OfficialApiYouTubeSearchProvider(
        IHttpClientFactory httpClientFactory,
        IConfiguration configuration,
        ILogger<OfficialApiYouTubeSearchProvider> logger)
    {
        _httpClientFactory = httpClientFactory;
        _configuration = configuration;
        _logger = logger;
    }

    public async Task<YouTubeSearchProviderResult?> SearchAsync(
        string effectiveQuery,
        string? continuationToken,
        CancellationToken ct = default)
    {
        var keys = GetConfiguredKeys();
        if (keys.Length == 0)
        {
            return null;
        }

        var dailyLimit = _configuration.GetValue<int?>("YouTube:DailyQuotaLimitPerKey") ?? 9500;
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var startIdx = Math.Abs(Interlocked.Increment(ref _roundRobinIndex));

        for (var attempt = 0; attempt < keys.Length; attempt++)
        {
            var key = keys[(startIdx + attempt) % keys.Length];
            if (IsKeyExhausted(key, today, dailyLimit))
            {
                continue;
            }

            try
            {
                var result = await ExecuteSearchWithKeyAsync(key, effectiveQuery, continuationToken, today, ct);
                if (result is not null)
                {
                    return result;
                }
            }
            catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.Forbidden)
            {
                _exhaustedKeys[key] = today;
                _logger.LogWarning("YouTube API key exhausted (HTTP 403); rotating to next key.");
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
            {
                _logger.LogWarning(ex, "YouTube Data API v3 search failed; trying next key or fallback.");
            }
        }

        return null;
    }

    private string[] GetConfiguredKeys()
    {
        var keys = _configuration.GetSection("YouTube:ApiKeys").Get<string[]>() ?? [];
        return keys
            .Where(k => !string.IsNullOrWhiteSpace(k))
            .Select(k => k.Trim())
            .Distinct()
            .ToArray();
    }

    private bool IsKeyExhausted(string key, DateOnly today, int dailyLimit)
    {
        if (_exhaustedKeys.TryGetValue(key, out var exhaustedDay) && exhaustedDay == today)
        {
            return true;
        }

        if (_dailyUsage.TryGetValue(key, out var usage) && usage.Day == today && usage.Units >= dailyLimit)
        {
            return true;
        }

        return false;
    }

    private void RecordQuotaUnits(string key, DateOnly today, int units)
    {
        _dailyUsage.AddOrUpdate(
            key,
            _ => (today, units),
            (_, prev) => prev.Day == today ? (today, prev.Units + units) : (today, units));
    }

    private async Task<YouTubeSearchProviderResult?> ExecuteSearchWithKeyAsync(
        string apiKey,
        string effectiveQuery,
        string? pageToken,
        DateOnly today,
        CancellationToken ct)
    {
        var client = _httpClientFactory.CreateClient("youtube-api");
        var url = new StringBuilder("https://www.googleapis.com/youtube/v3/search?part=snippet&type=video&videoEmbeddable=true&maxResults=15");
        url.Append("&q=").Append(Uri.EscapeDataString(effectiveQuery));
        url.Append("&key=").Append(Uri.EscapeDataString(apiKey));
        if (!string.IsNullOrWhiteSpace(pageToken))
        {
            url.Append("&pageToken=").Append(Uri.EscapeDataString(pageToken));
        }

        using var response = await client.GetAsync(url.ToString(), ct);
        if (response.StatusCode == HttpStatusCode.Forbidden)
        {
            throw new HttpRequestException("YouTube Data API quota exceeded", null, HttpStatusCode.Forbidden);
        }

        if (!response.IsSuccessStatusCode)
        {
            return null;
        }

        RecordQuotaUnits(apiKey, today, 100);

        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
        var root = doc.RootElement;

        var nextPageToken = root.TryGetProperty("nextPageToken", out var nextProp)
            ? nextProp.GetString()
            : null;

        var items = new List<YouTubeSearchItem>();
        if (root.TryGetProperty("items", out var itemsProp) && itemsProp.ValueKind == JsonValueKind.Array)
        {
            foreach (var itemEl in itemsProp.EnumerateArray())
            {
                if (!itemEl.TryGetProperty("id", out var idEl) ||
                    !idEl.TryGetProperty("videoId", out var vidEl))
                {
                    continue;
                }

                var videoId = vidEl.GetString();
                if (string.IsNullOrWhiteSpace(videoId) || !itemEl.TryGetProperty("snippet", out var snippet))
                {
                    continue;
                }

                var title = snippet.TryGetProperty("title", out var t) ? WebUtility.HtmlDecode(t.GetString() ?? "") : "";
                var channel = snippet.TryGetProperty("channelTitle", out var c) ? WebUtility.HtmlDecode(c.GetString() ?? "") : "";
                var thumb = $"https://i.ytimg.com/vi/{videoId}/mqdefault.jpg";

                items.Add(new YouTubeSearchItem
                {
                    VideoId = videoId,
                    Title = title,
                    ChannelTitle = channel,
                    ThumbnailUrl = thumb,
                    IsFromLibrary = false,
                    IsEmbeddable = true
                });
            }
        }

        var hiddenCount = 0;
        if (items.Count > 0)
        {
            hiddenCount = await EnrichVideoDetailsAndFilterAsync(client, apiKey, items, today, ct);
        }

        return new YouTubeSearchProviderResult
        {
            Items = items,
            ContinuationToken = nextPageToken,
            HiddenCount = hiddenCount
        };
    }

    private async Task<int> EnrichVideoDetailsAndFilterAsync(
        HttpClient client,
        string apiKey,
        List<YouTubeSearchItem> items,
        DateOnly today,
        CancellationToken ct)
    {
        try
        {
            var ids = string.Join(",", items.Select(i => i.VideoId));
            var url = $"https://www.googleapis.com/youtube/v3/videos?part=contentDetails,status&id={Uri.EscapeDataString(ids)}&key={Uri.EscapeDataString(apiKey)}";
            using var response = await client.GetAsync(url, ct);
            if (!response.IsSuccessStatusCode)
            {
                return 0;
            }

            RecordQuotaUnits(apiKey, today, 1);

            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
            if (!doc.RootElement.TryGetProperty("items", out var detailsProp) || detailsProp.ValueKind != JsonValueKind.Array)
            {
                return 0;
            }

            var detailMap = new Dictionary<string, (int Duration, bool Embeddable)>(StringComparer.Ordinal);
            foreach (var el in detailsProp.EnumerateArray())
            {
                var id = el.TryGetProperty("id", out var idProp) ? idProp.GetString() : null;
                if (string.IsNullOrWhiteSpace(id))
                {
                    continue;
                }

                var durationSec = 0;
                if (el.TryGetProperty("contentDetails", out var cd) &&
                    cd.TryGetProperty("duration", out var durProp))
                {
                    durationSec = ParseIso8601Duration(durProp.GetString());
                }

                var embeddable = true;
                if (el.TryGetProperty("status", out var status) &&
                    status.TryGetProperty("embeddable", out var embProp) &&
                    embProp.ValueKind is JsonValueKind.True or JsonValueKind.False)
                {
                    embeddable = embProp.GetBoolean();
                }

                detailMap[id] = (durationSec, embeddable);
            }

            var hiddenCount = 0;
            for (var i = items.Count - 1; i >= 0; i--)
            {
                if (!detailMap.TryGetValue(items[i].VideoId, out var info))
                {
                    continue;
                }

                if (!info.Embeddable)
                {
                    items.RemoveAt(i);
                    hiddenCount++;
                    continue;
                }

                items[i].DurationSeconds = info.Duration;
                items[i].IsEmbeddable = true;
            }

            return hiddenCount;
        }
        catch
        {
            return 0;
        }
    }

    private static int ParseIso8601Duration(string? iso)
    {
        if (string.IsNullOrWhiteSpace(iso))
        {
            return 0;
        }

        try
        {
            return (int)XmlConvert.ToTimeSpan(iso).TotalSeconds;
        }
        catch
        {
            return 0;
        }
    }
}

/// <summary>
/// Quota-free YouTube Innertube (<c>youtubei/v1/search</c>) fallback provider with continuation pagination support.
/// Used when official API keys are unconfigured or exhausted and <c>YouTube:EnableFallbackSearch</c> is enabled.
/// </summary>
public sealed class InnertubeFallbackSearchProvider : IYouTubeSearchProvider
{
    private const string InnertubeSearchUrl = "https://www.youtube.com/youtubei/v1/search?prettyPrint=false";
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<InnertubeFallbackSearchProvider> _logger;

    public string Name => "innertube";

    public InnertubeFallbackSearchProvider(
        IHttpClientFactory httpClientFactory,
        ILogger<InnertubeFallbackSearchProvider> logger)
    {
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    public async Task<YouTubeSearchProviderResult?> SearchAsync(
        string effectiveQuery,
        string? continuationToken,
        CancellationToken ct = default)
    {
        try
        {
            var client = _httpClientFactory.CreateClient("youtube-innertube");
            object payload = string.IsNullOrWhiteSpace(continuationToken)
                ? new
                {
                    context = new
                    {
                        client = new
                        {
                            clientName = "WEB",
                            clientVersion = "2.20241126.01.00",
                            hl = "en",
                            gl = "US"
                        }
                    },
                    query = effectiveQuery
                }
                : new
                {
                    context = new
                    {
                        client = new
                        {
                            clientName = "WEB",
                            clientVersion = "2.20241126.01.00",
                            hl = "en",
                            gl = "US"
                        }
                    },
                    continuation = continuationToken
                };

            using var content = new StringContent(
                JsonSerializer.Serialize(payload),
                Encoding.UTF8,
                "application/json");

            using var response = await client.PostAsync(InnertubeSearchUrl, content, ct);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);

            var items = new List<YouTubeSearchItem>();
            var seenIds = new HashSet<string>(StringComparer.Ordinal);
            string? nextContinuation = null;

            ExtractFromElement(doc.RootElement, items, seenIds, ref nextContinuation);

            return new YouTubeSearchProviderResult
            {
                Items = items.Take(20).ToList(),
                ContinuationToken = nextContinuation,
                HiddenCount = 0
            };
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            _logger.LogWarning(ex, "Innertube fallback search failed.");
            return null;
        }
    }

    private static void ExtractFromElement(
        JsonElement element,
        List<YouTubeSearchItem> items,
        HashSet<string> seenIds,
        ref string? nextContinuation)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            if (element.TryGetProperty("videoRenderer", out var videoRenderer) &&
                videoRenderer.ValueKind == JsonValueKind.Object)
            {
                var parsed = ParseVideoRenderer(videoRenderer);
                if (parsed is not null && seenIds.Add(parsed.VideoId))
                {
                    items.Add(parsed);
                }
            }

            if (nextContinuation is null &&
                element.TryGetProperty("continuationCommand", out var contCmd) &&
                contCmd.TryGetProperty("token", out var tokenProp))
            {
                var token = tokenProp.GetString();
                if (!string.IsNullOrWhiteSpace(token))
                {
                    nextContinuation = token;
                }
            }

            foreach (var prop in element.EnumerateObject())
            {
                if (prop.Name is "videoRenderer" or "continuationCommand")
                {
                    continue;
                }

                ExtractFromElement(prop.Value, items, seenIds, ref nextContinuation);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var child in element.EnumerateArray())
            {
                ExtractFromElement(child, items, seenIds, ref nextContinuation);
            }
        }
    }

    private static YouTubeSearchItem? ParseVideoRenderer(JsonElement renderer)
    {
        if (!renderer.TryGetProperty("videoId", out var vidProp))
        {
            return null;
        }

        var videoId = vidProp.GetString();
        if (string.IsNullOrWhiteSpace(videoId) || videoId.Length != 11)
        {
            return null;
        }

        var title = ReadTextField(renderer, "title");
        if (string.IsNullOrWhiteSpace(title))
        {
            return null;
        }

        var channel = ReadTextField(renderer, "ownerText");
        if (string.IsNullOrWhiteSpace(channel))
        {
            channel = ReadTextField(renderer, "longBylineText");
        }

        var durationText = ReadTextField(renderer, "lengthText");
        var durationSeconds = ParseDurationText(durationText);

        return new YouTubeSearchItem
        {
            VideoId = videoId,
            Title = title,
            ChannelTitle = channel,
            ThumbnailUrl = $"https://i.ytimg.com/vi/{videoId}/mqdefault.jpg",
            DurationSeconds = durationSeconds,
            IsFromLibrary = false,
            IsEmbeddable = true
        };
    }

    private static string ReadTextField(JsonElement parent, string propertyName)
    {
        if (!parent.TryGetProperty(propertyName, out var field) || field.ValueKind != JsonValueKind.Object)
        {
            return string.Empty;
        }

        if (field.TryGetProperty("simpleText", out var simple))
        {
            return simple.GetString()?.Trim() ?? string.Empty;
        }

        if (field.TryGetProperty("runs", out var runs) && runs.ValueKind == JsonValueKind.Array)
        {
            var sb = new StringBuilder();
            foreach (var run in runs.EnumerateArray())
            {
                if (run.TryGetProperty("text", out var textProp))
                {
                    sb.Append(textProp.GetString());
                }
            }
            return sb.ToString().Trim();
        }

        return string.Empty;
    }

    private static int ParseDurationText(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return 0;
        }

        var parts = text.Split(':');
        if (parts.Length == 2 &&
            int.TryParse(parts[0], out var m) &&
            int.TryParse(parts[1], out var s))
        {
            return m * 60 + s;
        }

        if (parts.Length == 3 &&
            int.TryParse(parts[0], out var h) &&
            int.TryParse(parts[1], out var m3) &&
            int.TryParse(parts[2], out var s3))
        {
            return h * 3600 + m3 * 60 + s3;
        }

        return 0;
    }
}

/// <summary>
/// Quota-safe YouTube search orchestrator:
/// Stage 1 searches local <see cref="CatalogService"/> first (0 external calls);
/// Stage 2 checks <see cref="PersistentSearchCache"/>, then Official YouTube Data API v3, then Innertube fallback.
/// </summary>
public sealed class YouTubeSearchService
{
    private readonly CatalogService _catalogService;
    private readonly PersistentSearchCache _searchCache;
    private readonly OfficialApiYouTubeSearchProvider _officialProvider;
    private readonly InnertubeFallbackSearchProvider _fallbackProvider;
    private readonly IConfiguration _configuration;

    public YouTubeSearchService(
        CatalogService catalogService,
        PersistentSearchCache searchCache,
        OfficialApiYouTubeSearchProvider officialProvider,
        InnertubeFallbackSearchProvider fallbackProvider,
        IConfiguration configuration)
    {
        _catalogService = catalogService;
        _searchCache = searchCache;
        _officialProvider = officialProvider;
        _fallbackProvider = fallbackProvider;
        _configuration = configuration;
    }

    public async Task<YouTubeSearchResponse> SearchAsync(
        string? query,
        string? mode,
        bool more,
        string? continuation,
        CancellationToken ct = default)
    {
        var normalizedMode = NormalizeMode(mode);
        var trimmedQuery = (query ?? string.Empty).Trim();
        var normalizedQuery = NormalizeQuery(trimmedQuery);

        if (string.IsNullOrWhiteSpace(trimmedQuery) && string.IsNullOrWhiteSpace(continuation))
        {
            var starter = await SearchLocalLibraryAsync(string.Empty, ct);
            return ApplyBlockedFilter(new YouTubeSearchResponse
            {
                Query = string.Empty,
                Mode = normalizedMode,
                FromLibrary = true,
                Provider = "library",
                Items = starter.Take(12).ToList()
            });
        }

        // Stage 1: Local curated catalog first (0 external requests)
        List<YouTubeSearchItem> localMatches = [];
        if (string.IsNullOrWhiteSpace(continuation))
        {
            localMatches = await SearchLocalLibraryAsync(trimmedQuery, ct);
            if (!more && localMatches.Count > 0)
            {
                _searchCache.RecordSearchQuery(trimmedQuery);
                return ApplyBlockedFilter(new YouTubeSearchResponse
                {
                    Query = trimmedQuery,
                    Mode = normalizedMode,
                    FromLibrary = true,
                    FromCache = false,
                    Provider = "library",
                    Items = localMatches
                });
            }
        }

        // Stage 2: Check 2-tier persistent cache first
        var cached = await _searchCache.GetAsync(normalizedMode, normalizedQuery, continuation, ct);
        if (cached is not null)
        {
            _searchCache.RecordSearchQuery(trimmedQuery);
            return ApplyBlockedFilter(cached);
        }

        var effectiveQuery = BuildEffectiveQuery(trimmedQuery, normalizedMode);
        YouTubeSearchProviderResult? providerResult = null;
        var providerName = string.Empty;

        // Try Official YouTube Data API v3 pool first
        providerResult = await _officialProvider.SearchAsync(effectiveQuery, continuation, ct);
        if (providerResult is not null && providerResult.Items.Count > 0)
        {
            providerName = _officialProvider.Name;
        }
        else if (_configuration.GetValue("YouTube:EnableFallbackSearch", true))
        {
            // Quota-free Innertube fallback
            var fallbackResult = await _fallbackProvider.SearchAsync(effectiveQuery, continuation, ct);
            if (fallbackResult is not null && fallbackResult.Items.Count > 0)
            {
                providerResult = fallbackResult;
                providerName = _fallbackProvider.Name;
            }
        }

        if (providerResult is not null && providerResult.Items.Count > 0)
        {
            var response = new YouTubeSearchResponse
            {
                Query = trimmedQuery,
                Mode = normalizedMode,
                FromLibrary = false,
                FromCache = false,
                Provider = providerName,
                ContinuationToken = providerResult.ContinuationToken,
                HiddenCount = providerResult.HiddenCount,
                Items = providerResult.Items
            };

            await _searchCache.SetAsync(normalizedMode, normalizedQuery, continuation, response, ct);
            _searchCache.RecordSearchQuery(trimmedQuery);
            return ApplyBlockedFilter(response);
        }

        // Graceful final fallback to local matches if external providers returned nothing
        return ApplyBlockedFilter(new YouTubeSearchResponse
        {
            Query = trimmedQuery,
            Mode = normalizedMode,
            FromLibrary = true,
            FromCache = false,
            Provider = "library-fallback",
            Items = localMatches
        });
    }

    public void ReportBlockedVideo(string videoId) => _searchCache.MarkVideoBlocked(videoId);

    private YouTubeSearchResponse ApplyBlockedFilter(YouTubeSearchResponse response)
    {
        var filtered = _searchCache.FilterBlocked(response.Items, out var removedCount);
        if (removedCount == 0)
        {
            return response;
        }

        return new YouTubeSearchResponse
        {
            Query = response.Query,
            Mode = response.Mode,
            FromLibrary = response.FromLibrary,
            FromCache = response.FromCache,
            Provider = response.Provider,
            ContinuationToken = response.ContinuationToken,
            HiddenCount = response.HiddenCount + removedCount,
            Items = filtered
        };
    }

    public async Task<IReadOnlyList<string>> SuggestAsync(string? query, int limit = 8, CancellationToken ct = default)
    {
        var trimmed = (query ?? string.Empty).Trim();
        var results = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // 1. Cached popular queries matching prefix/term
        foreach (var cachedQuery in _searchCache.GetMatchingQueries(trimmed, limit))
        {
            if (seen.Add(cachedQuery))
            {
                results.Add(cachedQuery);
            }
        }

        // 2. Curated catalog titles & artists
        if (results.Count < limit)
        {
            var catalog = await _catalogService.GetCatalogAsync(ct);
            foreach (var track in catalog)
            {
                var candidates = new[] { track.Title, track.Artist };
                foreach (var candidate in candidates)
                {
                    if (string.IsNullOrWhiteSpace(candidate))
                    {
                        continue;
                    }

                    if (string.IsNullOrWhiteSpace(trimmed) ||
                        candidate.Contains(trimmed, StringComparison.OrdinalIgnoreCase))
                    {
                        if (seen.Add(candidate))
                        {
                            results.Add(candidate);
                            if (results.Count >= limit)
                            {
                                return results;
                            }
                        }
                    }
                }
            }
        }

        return results.Take(limit).ToList();
    }

    public async Task<IReadOnlyList<TopSearchItem>> GetTopSearchesAsync(int limit = 10, CancellationToken ct = default)
    {
        var popular = _searchCache.GetPopularQueries(limit).ToList();
        if (popular.Count >= limit)
        {
            return popular;
        }

        var seen = popular.Select(p => p.Query).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var catalog = await _catalogService.GetCatalogAsync(ct);
        foreach (var track in catalog)
        {
            if (popular.Count >= limit)
            {
                break;
            }

            if (seen.Add(track.Title))
            {
                popular.Add(new TopSearchItem { Query = track.Title, Count = 0 });
            }
        }

        return popular;
    }

    private async Task<List<YouTubeSearchItem>> SearchLocalLibraryAsync(string query, CancellationToken ct)
    {
        var catalog = await _catalogService.GetCatalogAsync(ct);
        if (string.IsNullOrWhiteSpace(query))
        {
            return catalog.Select(MapCatalogTrack).ToList();
        }

        var tokens = query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return catalog
            .Where(t => tokens.All(tok =>
                t.Title.Contains(tok, StringComparison.OrdinalIgnoreCase) ||
                t.Artist.Contains(tok, StringComparison.OrdinalIgnoreCase) ||
                t.Category.Contains(tok, StringComparison.OrdinalIgnoreCase)))
            .Select(MapCatalogTrack)
            .ToList();
    }

    private static YouTubeSearchItem MapCatalogTrack(Shared.Models.CatalogTrack track) => new()
    {
        VideoId = track.YouTubeVideoId,
        Title = track.Title,
        ChannelTitle = track.Artist,
        ThumbnailUrl = $"https://i.ytimg.com/vi/{track.YouTubeVideoId}/mqdefault.jpg",
        DurationSeconds = track.DurationSeconds,
        IsFromLibrary = true,
        IsEmbeddable = true
    };

    private static string NormalizeMode(string? mode) => mode?.Trim().ToLowerInvariant() switch
    {
        "all" => "all",
        "listen" => "listen",
        _ => "karaoke"
    };

    private static string NormalizeQuery(string query) =>
        string.Join(' ', query.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries));

    private static string BuildEffectiveQuery(string query, string mode)
    {
        if (mode != "karaoke" || string.IsNullOrWhiteSpace(query))
        {
            return query;
        }

        if (query.Contains("karaoke", StringComparison.OrdinalIgnoreCase) ||
            query.Contains("คาราโอเกะ", StringComparison.OrdinalIgnoreCase))
        {
            return query;
        }

        return $"{query} karaoke";
    }
}
