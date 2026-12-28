using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LiteDB;
using Microsoft.Extensions.Caching.Memory;
using NitkKaraoke.Shared.Models;

namespace NitkKaraoke.Services;

/// <summary>
/// 2-tier persistent search cache (L1 <see cref="IMemoryCache"/> + L2 LiteDB database at <c>App_Data/search-cache.db</c>)
/// with 24–72h TTL, blocked video tracking, and popular query tracking for autocomplete and trending endpoints.
/// </summary>
public sealed class PersistentSearchCache : IDisposable
{
    private const int MaxPopularQueries = 200;
    private const int MaxBlockedVideos = 1000;

    private static readonly JsonSerializerOptions LegacyJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = false
    };

    private sealed class LegacyDiskCacheEntry
    {
        public DateTime ExpiresAtUtc { get; set; }
        public YouTubeSearchResponse Response { get; set; } = new();
    }

    private sealed class SearchCacheDocument
    {
        [BsonId]
        public string Id { get; set; } = string.Empty;
        public DateTime ExpiresAtUtc { get; set; }
        public YouTubeSearchResponse Response { get; set; } = new();
    }

    private sealed class PopularQueryDocument
    {
        [BsonId]
        public string Id { get; set; } = string.Empty;
        public string Query { get; set; } = string.Empty;
        public int Count { get; set; }
    }

    private sealed class BlockedVideoDocument
    {
        [BsonId]
        public string Id { get; set; } = string.Empty;
        public DateTime ExpiresAtUtc { get; set; }
    }

    private readonly IMemoryCache _memoryCache;
    private readonly LiteDatabase _db;
    private readonly ILiteCollection<SearchCacheDocument> _searchEntries;
    private readonly ILiteCollection<PopularQueryDocument> _popularCollection;
    private readonly ILiteCollection<BlockedVideoDocument> _blockedCollection;
    private readonly TimeSpan _ttl;
    private readonly ConcurrentDictionary<string, int> _popularQueries = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, DateTime> _blockedVideos = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim _dbLock = new(1, 1);
    private bool _disposed;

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

        var appDataDir = Path.Combine(environment.ContentRootPath, "App_Data");
        Directory.CreateDirectory(appDataDir);

        var dbPath = Path.Combine(appDataDir, "search-cache.db");
        try
        {
            _db = new LiteDatabase(new ConnectionString
            {
                Filename = dbPath,
                Connection = ConnectionType.Shared
            });
        }
        catch (IOException)
        {
            _db = new LiteDatabase(new MemoryStream());
        }

        _searchEntries = _db.GetCollection<SearchCacheDocument>("search_entries");
        _searchEntries.EnsureIndex(x => x.ExpiresAtUtc);

        _popularCollection = _db.GetCollection<PopularQueryDocument>("popular_queries");
        _popularCollection.EnsureIndex(x => x.Count);

        _blockedCollection = _db.GetCollection<BlockedVideoDocument>("blocked_videos");
        _blockedCollection.EnsureIndex(x => x.ExpiresAtUtc);

        var legacyDir = Path.Combine(appDataDir, "search-cache");
        MigrateLegacyJsonCacheIfPresent(legacyDir);
        PurgeExpiredEntriesSync();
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

        var docId = ComputeHashKey(key);
        await _dbLock.WaitAsync(ct);
        try
        {
            if (_disposed) return null;

            var entry = _searchEntries.FindById(docId);
            if (entry is null)
            {
                return null;
            }

            var expiresAtUtc = NormalizeUtc(entry.ExpiresAtUtc);
            var now = DateTime.UtcNow;
            if (expiresAtUtc <= now)
            {
                _searchEntries.Delete(docId);
                return null;
            }

            var remaining = expiresAtUtc - now;
            _memoryCache.Set(memKey, entry.Response, remaining);
            return CloneAsCached(entry.Response);
        }
        catch (LiteException)
        {
            return null;
        }
        finally
        {
            _dbLock.Release();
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

        var doc = new SearchCacheDocument
        {
            Id = ComputeHashKey(key),
            ExpiresAtUtc = DateTime.UtcNow.Add(_ttl),
            Response = response
        };

        await _dbLock.WaitAsync(ct);
        try
        {
            if (_disposed) return;
            _searchEntries.Upsert(doc);
        }
        catch (LiteException)
        {
            // Non-fatal if disk write fails; L1 cache remains populated.
        }
        finally
        {
            _dbLock.Release();
        }
    }

    public void RecordSearchQuery(string query)
    {
        var trimmed = query.Trim();
        if (trimmed.Length < 2)
        {
            return;
        }

        var updatedCount = _popularQueries.AddOrUpdate(trimmed, 1, (_, count) => count + 1);
        _ = PersistPopularQueryAsync(trimmed, updatedCount);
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

    public void MarkVideoBlocked(string videoId)
    {
        if (string.IsNullOrWhiteSpace(videoId)) return;
        var cleanId = videoId.Trim();
        var expiresAtUtc = DateTime.UtcNow.AddDays(7);
        _blockedVideos[cleanId] = expiresAtUtc;
        _ = PersistBlockedVideoAsync(cleanId, expiresAtUtc);
    }

    public bool IsVideoBlocked(string videoId)
    {
        if (string.IsNullOrWhiteSpace(videoId)) return false;
        var cleanId = videoId.Trim();
        if (!_blockedVideos.TryGetValue(cleanId, out var expiresAtUtc))
        {
            return false;
        }

        if (expiresAtUtc <= DateTime.UtcNow)
        {
            _blockedVideos.TryRemove(cleanId, out _);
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

    private static string BuildCacheKey(string mode, string normalizedQuery, string? continuationToken)
    {
        var pagePart = string.IsNullOrWhiteSpace(continuationToken) ? "p0" : continuationToken.Trim();
        return $"{mode}:{normalizedQuery}:{pagePart}";
    }

    private static string ComputeHashKey(string cacheKey)
    {
        var hashBytes = SHA256.HashData(Encoding.UTF8.GetBytes(cacheKey));
        return Convert.ToHexString(hashBytes).ToLowerInvariant();
    }

    private static DateTime NormalizeUtc(DateTime value) =>
        value.Kind == DateTimeKind.Utc ? value : value.ToUniversalTime();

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

    private void MigrateLegacyJsonCacheIfPresent(string legacyDir)
    {
        if (!Directory.Exists(legacyDir))
        {
            return;
        }

        var now = DateTime.UtcNow;

        try
        {
            foreach (var filePath in Directory.EnumerateFiles(legacyDir, "*.json"))
            {
                var fileName = Path.GetFileName(filePath);
                if (string.Equals(fileName, "_popular.json", StringComparison.OrdinalIgnoreCase))
                {
                    ImportLegacyPopularFile(filePath);
                    continue;
                }

                if (string.Equals(fileName, "_blocked.json", StringComparison.OrdinalIgnoreCase))
                {
                    ImportLegacyBlockedFile(filePath, now);
                    continue;
                }

                ImportLegacySearchEntryFile(filePath, now);
            }

            ArchiveLegacyDirectory(legacyDir);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or LiteException)
        {
            // Non-fatal: leave legacy directory intact if migration could not finish cleanly.
        }
    }

    private void ImportLegacySearchEntryFile(string filePath, DateTime nowUtc)
    {
        try
        {
            var id = Path.GetFileNameWithoutExtension(filePath);
            if (string.IsNullOrWhiteSpace(id)) return;

            var json = File.ReadAllText(filePath);
            var entry = System.Text.Json.JsonSerializer.Deserialize<LegacyDiskCacheEntry>(json, LegacyJsonOptions);
            if (entry is null) return;

            var expiresAtUtc = NormalizeUtc(entry.ExpiresAtUtc);
            if (expiresAtUtc <= nowUtc) return;

            if (_searchEntries.FindById(id) is null)
            {
                _searchEntries.Upsert(new SearchCacheDocument
                {
                    Id = id,
                    ExpiresAtUtc = expiresAtUtc,
                    Response = entry.Response
                });
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or LiteException)
        {
            // Skip corrupt legacy entry
        }
    }

    private void ImportLegacyPopularFile(string popularFilePath)
    {
        try
        {
            var json = File.ReadAllText(popularFilePath);
            var dict = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, int>>(json, LegacyJsonOptions);
            if (dict is null) return;

            foreach (var (query, count) in dict
                .OrderByDescending(kvp => kvp.Value)
                .Take(MaxPopularQueries))
            {
                var trimmed = query.Trim();
                if (trimmed.Length < 2 || count <= 0) continue;

                var id = trimmed.ToLowerInvariant();
                var existing = _popularCollection.FindById(id);
                if (existing is null || existing.Count < count)
                {
                    _popularCollection.Upsert(new PopularQueryDocument
                    {
                        Id = id,
                        Query = trimmed,
                        Count = count
                    });
                }
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or LiteException)
        {
            // Skip corrupt legacy popular file
        }
    }

    private void ImportLegacyBlockedFile(string blockedFilePath, DateTime nowUtc)
    {
        try
        {
            var json = File.ReadAllText(blockedFilePath);
            var parsed = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, DateTime>>(json, LegacyJsonOptions);
            if (parsed is null) return;

            foreach (var (videoId, expiresAt) in parsed.Take(MaxBlockedVideos))
            {
                var cleanId = videoId.Trim();
                var expiresAtUtc = NormalizeUtc(expiresAt);
                if (string.IsNullOrWhiteSpace(cleanId) || expiresAtUtc <= nowUtc) continue;

                _blockedCollection.Upsert(new BlockedVideoDocument
                {
                    Id = cleanId,
                    ExpiresAtUtc = expiresAtUtc
                });
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or LiteException)
        {
            // Skip corrupt legacy blocked file
        }
    }

    private static void ArchiveLegacyDirectory(string legacyDir)
    {
        var parent = Path.GetDirectoryName(legacyDir);
        if (parent is null) return;

        var archivedDir = Path.Combine(parent, "search-cache.migrated");
        if (Directory.Exists(archivedDir))
        {
            archivedDir = Path.Combine(parent, $"search-cache.migrated-{DateTime.UtcNow:yyyyMMddHHmmss}");
        }

        Directory.Move(legacyDir, archivedDir);
    }

    private void PurgeExpiredEntriesSync()
    {
        var nowUtc = DateTime.UtcNow;
        try
        {
            _searchEntries.DeleteMany(x => x.ExpiresAtUtc <= nowUtc);
            _blockedCollection.DeleteMany(x => x.ExpiresAtUtc <= nowUtc);
        }
        catch (LiteException)
        {
            // Ignore cleanup errors
        }
    }

    private void LoadPopularQueriesSync()
    {
        try
        {
            foreach (var doc in _popularCollection.FindAll())
            {
                if (!string.IsNullOrWhiteSpace(doc.Query))
                {
                    _popularQueries[doc.Query] = doc.Count;
                }
            }
        }
        catch (LiteException)
        {
            // Start with empty popular list if DB read fails
        }
    }

    private void LoadBlockedVideosSync()
    {
        var now = DateTime.UtcNow;
        try
        {
            foreach (var doc in _blockedCollection.FindAll())
            {
                var expiresAtUtc = NormalizeUtc(doc.ExpiresAtUtc);
                if (!string.IsNullOrWhiteSpace(doc.Id) && expiresAtUtc > now)
                {
                    _blockedVideos[doc.Id] = expiresAtUtc;
                }
            }
        }
        catch (LiteException)
        {
            // Start with empty blocked list if DB read fails
        }
    }

    private async Task PersistPopularQueryAsync(string query, int count)
    {
        if (_disposed || !await _dbLock.WaitAsync(0))
        {
            return;
        }

        try
        {
            if (_disposed) return;

            _popularCollection.Upsert(new PopularQueryDocument
            {
                Id = query.ToLowerInvariant(),
                Query = query,
                Count = count
            });

            if (_popularCollection.Count() > MaxPopularQueries)
            {
                var toKeep = _popularCollection
                    .Query()
                    .OrderByDescending(x => x.Count)
                    .Limit(MaxPopularQueries)
                    .ToList()
                    .Select(x => x.Id)
                    .ToHashSet(StringComparer.Ordinal);

                foreach (var doc in _popularCollection.FindAll().ToList())
                {
                    if (!toKeep.Contains(doc.Id))
                    {
                        _popularCollection.Delete(doc.Id);
                    }
                }
            }
        }
        catch (LiteException)
        {
            // Best-effort persistence
        }
        finally
        {
            _dbLock.Release();
        }
    }

    private async Task PersistBlockedVideoAsync(string videoId, DateTime expiresAtUtc)
    {
        if (_disposed || !await _dbLock.WaitAsync(0))
        {
            return;
        }

        try
        {
            if (_disposed) return;

            _blockedCollection.Upsert(new BlockedVideoDocument
            {
                Id = videoId,
                ExpiresAtUtc = expiresAtUtc
            });

            var nowUtc = DateTime.UtcNow;
            _blockedCollection.DeleteMany(x => x.ExpiresAtUtc <= nowUtc);

            if (_blockedCollection.Count() > MaxBlockedVideos)
            {
                var toKeep = _blockedCollection
                    .Query()
                    .OrderByDescending(x => x.ExpiresAtUtc)
                    .Limit(MaxBlockedVideos)
                    .ToList()
                    .Select(x => x.Id)
                    .ToHashSet(StringComparer.Ordinal);

                foreach (var doc in _blockedCollection.FindAll().ToList())
                {
                    if (!toKeep.Contains(doc.Id))
                    {
                        _blockedCollection.Delete(doc.Id);
                    }
                }
            }
        }
        catch (LiteException)
        {
            // Best-effort persistence
        }
        finally
        {
            _dbLock.Release();
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _dbLock.Dispose();
        _db.Dispose();
    }
}
