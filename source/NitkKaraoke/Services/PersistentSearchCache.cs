using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using NitkKaraoke.Shared.Models;

namespace NitkKaraoke.Services;

/// <summary>
/// 2-tier persistent search cache (L1 <see cref="IMemoryCache"/> + L2 disk JSON under <c>App_Data/search-cache</c>)
/// with 24–72h TTL and popular query tracking for autocomplete and trending endpoints.
/// </summary>
public sealed class PersistentSearchCache
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = false
    };

    private sealed class DiskCacheEntry
    {
        public DateTime ExpiresAtUtc { get; set; }
        public YouTubeSearchResponse Response { get; set; } = new();
    }

    private readonly IMemoryCache _memoryCache;
    private readonly string _cacheDirectory;
    private readonly string _popularFilePath;
    private readonly string _blockedFilePath;
    private readonly TimeSpan _ttl;
    private readonly ConcurrentDictionary<string, int> _popularQueries = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, DateTime> _blockedVideos = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim _diskLock = new(1, 1);

    public PersistentSearchCache(
        IMemoryCache memoryCache,
        IWebHostEnvironment environment,
        IConfiguration configuration)
    {
        _memoryCache = memoryCache;

        var configuredHours = configuration.GetValue<int?>("YouTube:SearchCacheTtlHours")
            ?? configuration.GetValue<int?>("YouTube:SearchCacheHours")
            ?? 48;
        var clampedHours = Math.Clamp(configuredHours, 24, 72);
        _ttl = TimeSpan.FromHours(clampedHours);

        _cacheDirectory = Path.Combine(environment.ContentRootPath, "App_Data", "search-cache");
        Directory.CreateDirectory(_cacheDirectory);
        _popularFilePath = Path.Combine(_cacheDirectory, "_popular.json");
        _blockedFilePath = Path.Combine(_cacheDirectory, "_blocked.json");

        LoadPopularQueriesSync();
        LoadBlockedVideosSync();
    }

    public async Task<YouTubeSearchResponse?> GetAsync(
        string mode,
        string normalizedQuery,
        string? continuationToken,
        CancellationToken ct = default)
    {
        var key = BuildCacheKey(mode, normalizedQuery, continuationToken);
        var memKey = $"yt:search:{key}";

        if (_memoryCache.TryGetValue(memKey, out YouTubeSearchResponse? cached) && cached is not null)
        {
            return CloneAsCached(cached);
        }

        var filePath = GetCacheFilePath(key);
        if (!File.Exists(filePath))
        {
            return null;
        }

        try
        {
            await using var stream = File.OpenRead(filePath);
            var entry = await JsonSerializer.DeserializeAsync<DiskCacheEntry>(stream, JsonOptions, ct);
            if (entry is null || entry.ExpiresAtUtc <= DateTime.UtcNow)
            {
                TryDeleteFile(filePath);
                return null;
            }

            var remaining = entry.ExpiresAtUtc - DateTime.UtcNow;
            _memoryCache.Set(memKey, entry.Response, remaining);
            return CloneAsCached(entry.Response);
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            return null;
        }
    }

    public async Task SetAsync(
        string mode,
        string normalizedQuery,
        string? continuationToken,
        YouTubeSearchResponse response,
        CancellationToken ct = default)
    {
        var key = BuildCacheKey(mode, normalizedQuery, continuationToken);
        var memKey = $"yt:search:{key}";

        _memoryCache.Set(memKey, response, _ttl);

        var entry = new DiskCacheEntry
        {
            ExpiresAtUtc = DateTime.UtcNow.Add(_ttl),
            Response = response
        };

        var filePath = GetCacheFilePath(key);
        await _diskLock.WaitAsync(ct);
        try
        {
            var json = JsonSerializer.Serialize(entry, JsonOptions);
            await File.WriteAllTextAsync(filePath, json, ct);
        }
        catch (IOException)
        {
            // Non-fatal if disk write fails; L1 cache remains populated.
        }
        finally
        {
            _diskLock.Release();
        }
    }

    public void RecordSearchQuery(string query)
    {
        var trimmed = query.Trim();
        if (trimmed.Length < 2)
        {
            return;
        }

        _popularQueries.AddOrUpdate(trimmed, 1, (_, count) => count + 1);
        _ = PersistPopularQueriesAsync();
    }

    public IReadOnlyList<TopSearchItem> GetPopularQueries(int limit = 10) =>
        _popularQueries
            .OrderByDescending(kvp => kvp.Value)
            .ThenBy(kvp => kvp.Key, StringComparer.OrdinalIgnoreCase)
            .Take(limit)
            .Select(kvp => new TopSearchItem { Query = kvp.Key, Count = kvp.Value })
            .ToList();

    public IReadOnlyList<string> GetMatchingQueries(string query, int limit = 8)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return _popularQueries
                .OrderByDescending(kvp => kvp.Value)
                .Take(limit)
                .Select(kvp => kvp.Key)
                .ToList();
        }

        return _popularQueries
            .Where(kvp => kvp.Key.Contains(query, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(kvp => kvp.Key.StartsWith(query, StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(kvp => kvp.Value)
            .Take(limit)
            .Select(kvp => kvp.Key)
            .ToList();
    }

    private static string BuildCacheKey(string mode, string normalizedQuery, string? continuationToken)
    {
        var pagePart = string.IsNullOrWhiteSpace(continuationToken) ? "p0" : continuationToken.Trim();
        return $"{mode}:{normalizedQuery}:{pagePart}";
    }

    private string GetCacheFilePath(string cacheKey)
    {
        var hashBytes = SHA256.HashData(Encoding.UTF8.GetBytes(cacheKey));
        var hashHex = Convert.ToHexString(hashBytes).ToLowerInvariant();
        return Path.Combine(_cacheDirectory, $"{hashHex}.json");
    }

    private static YouTubeSearchResponse CloneAsCached(YouTubeSearchResponse source) => new()
    {
        Query = source.Query,
        Mode = source.Mode,
        FromLibrary = source.FromLibrary,
        FromCache = true,
        Provider = source.Provider,
        ContinuationToken = source.ContinuationToken,
        HiddenCount = source.HiddenCount,
        Items = [.. source.Items]
    };

    private void LoadPopularQueriesSync()
    {
        if (!File.Exists(_popularFilePath))
        {
            return;
        }

        try
        {
            var json = File.ReadAllText(_popularFilePath);
            var dict = JsonSerializer.Deserialize<Dictionary<string, int>>(json, JsonOptions);
            if (dict is null)
            {
                return;
            }

            foreach (var (k, v) in dict)
            {
                _popularQueries[k] = v;
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            // Start with empty popular list if file is corrupt.
        }
    }

    private async Task PersistPopularQueriesAsync()
    {
        if (!await _diskLock.WaitAsync(0))
        {
            return;
        }

        try
        {
            var snapshot = _popularQueries
                .OrderByDescending(kvp => kvp.Value)
                .Take(200)
                .ToDictionary(kvp => kvp.Key, kvp => kvp.Value, StringComparer.OrdinalIgnoreCase);
            var json = JsonSerializer.Serialize(snapshot, JsonOptions);
            await File.WriteAllTextAsync(_popularFilePath, json);
        }
        catch (IOException)
        {
            // Best-effort persistence
        }
        finally
        {
            _diskLock.Release();
        }
    }

    public void MarkVideoBlocked(string videoId)
    {
        if (string.IsNullOrWhiteSpace(videoId)) return;
        _blockedVideos[videoId.Trim()] = DateTime.UtcNow.AddDays(7);
        _ = PersistBlockedVideosAsync();
    }

    public bool IsVideoBlocked(string videoId)
    {
        if (string.IsNullOrWhiteSpace(videoId)) return false;
        if (!_blockedVideos.TryGetValue(videoId.Trim(), out var expiresAtUtc))
        {
            return false;
        }
        if (expiresAtUtc <= DateTime.UtcNow)
        {
            _blockedVideos.TryRemove(videoId.Trim(), out _);
            return false;
        }
        return true;
    }

    public List<YouTubeSearchItem> FilterBlocked(IEnumerable<YouTubeSearchItem> items, out int removedCount)
    {
        var list = new List<YouTubeSearchItem>();
        removedCount = 0;
        foreach (var item in items)
        {
            if (IsVideoBlocked(item.VideoId))
            {
                removedCount++;
                continue;
            }
            list.Add(item);
        }
        return list;
    }

    private void LoadBlockedVideosSync()
    {
        try
        {
            if (!File.Exists(_blockedFilePath)) return;
            var json = File.ReadAllText(_blockedFilePath);
            var parsed = JsonSerializer.Deserialize<Dictionary<string, DateTime>>(json, JsonOptions);
            if (parsed is null) return;
            var now = DateTime.UtcNow;
            foreach (var kvp in parsed)
            {
                if (!string.IsNullOrWhiteSpace(kvp.Key) && kvp.Value > now)
                {
                    _blockedVideos[kvp.Key] = kvp.Value;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
        }
    }

    private async Task PersistBlockedVideosAsync()
    {
        if (!await _diskLock.WaitAsync(0)) return;
        try
        {
            var now = DateTime.UtcNow;
            var snapshot = _blockedVideos
                .Where(kvp => kvp.Value > now)
                .Take(1000)
                .ToDictionary(kvp => kvp.Key, kvp => kvp.Value, StringComparer.Ordinal);
            var json = JsonSerializer.Serialize(snapshot, JsonOptions);
            await File.WriteAllTextAsync(_blockedFilePath, json);
        }
        catch (IOException)
        {
        }
        finally
        {
            _diskLock.Release();
        }
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
            // Ignore cleanup errors
        }
    }
}
