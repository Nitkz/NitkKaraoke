using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using NitkKaraoke.Services;
using NitkKaraoke.Shared.Models;
using Xunit;

namespace NitkKaraoke.Tests;

public sealed class PersistentSearchCacheTests : IDisposable
{
    private readonly string _tempRoot;

    public PersistentSearchCacheTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), $"nitk-cache-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempRoot);
    }

    private sealed class TestWebHostEnvironment(string contentRootPath) : IWebHostEnvironment
    {
        public string ApplicationName { get; set; } = "NitkKaraoke.Tests";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public string WebRootPath { get; set; } = contentRootPath;
        public string EnvironmentName { get; set; } = "Testing";
        public string ContentRootPath { get; set; } = contentRootPath;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private PersistentSearchCache CreateCache()
    {
        var memCache = new MemoryCache(new MemoryCacheOptions());
        var env = new TestWebHostEnvironment(_tempRoot);
        var config = new ConfigurationBuilder().Build();
        return new PersistentSearchCache(memCache, env, config);
    }

    [Fact]
    public async Task SetAsync_And_GetAsync_PersistsToLiteDbAcrossInstances()
    {
        var response = new YouTubeSearchResponse
        {
            Query = "dynamite",
            Mode = "karaoke",
            Provider = "innertube",
            Items =
            [
                new YouTubeSearchItem
                {
                    VideoId = "gdZLi9oWNZg",
                    Title = "Dynamite Karaoke",
                    ChannelTitle = "Karaoke Channel",
                    DurationSeconds = 223
                }
            ]
        };

        using (var cache1 = CreateCache())
        {
            await cache1.SetAsync("karaoke", "dynamite", null, response);
        }

        Assert.True(File.Exists(Path.Combine(_tempRoot, "App_Data", "search-cache.db")));

        using (var cache2 = CreateCache())
        {
            var loaded = await cache2.GetAsync("karaoke", "dynamite", null);
            Assert.NotNull(loaded);
            Assert.True(loaded.FromCache);
            Assert.Equal("innertube", loaded.Provider);
            Assert.Single(loaded.Items);
            Assert.Equal("gdZLi9oWNZg", loaded.Items[0].VideoId);
        }
    }

    [Fact]
    public async Task RecordSearchQuery_And_MarkVideoBlocked_PersistAcrossInstances()
    {
        using (var cache1 = CreateCache())
        {
            cache1.RecordSearchQuery("Nont Tanont");
            cache1.RecordSearchQuery("Nont Tanont");
            cache1.MarkVideoBlocked("blocked12345");
            await Task.Delay(150);
        }

        using (var cache2 = CreateCache())
        {
            var popular = cache2.GetPopularQueries();
            Assert.Contains(popular, p => p.Query == "Nont Tanont" && p.Count == 2);

            var matching = cache2.GetMatchingQueries("nont");
            Assert.Contains("Nont Tanont", matching);

            Assert.True(cache2.IsVideoBlocked("blocked12345"));
            var filtered = cache2.FilterBlocked(
                [
                    new YouTubeSearchItem { VideoId = "blocked12345", Title = "Blocked" },
                    new YouTubeSearchItem { VideoId = "allowed12345", Title = "Allowed" }
                ],
                out var removed);

            Assert.Equal(1, removed);
            Assert.Single(filtered);
            Assert.Equal("allowed12345", filtered[0].VideoId);
        }
    }

    [Fact]
    public async Task LegacyJsonCache_MigratesToLiteDbAndArchivesDirectory()
    {
        var legacyDir = Path.Combine(_tempRoot, "App_Data", "search-cache");
        Directory.CreateDirectory(legacyDir);

        var validHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("karaoke:palmy:p0"))).ToLowerInvariant();
        var expiredHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("karaoke:expired:p0"))).ToLowerInvariant();

        await File.WriteAllTextAsync(
            Path.Combine(legacyDir, $"{validHash}.json"),
            JsonSerializer.Serialize(new
            {
                ExpiresAtUtc = DateTime.UtcNow.AddHours(24),
                Response = new YouTubeSearchResponse
                {
                    Query = "palmy",
                    Mode = "karaoke",
                    Provider = "youtube",
                    Items = [new YouTubeSearchItem { VideoId = "palmy123456", Title = "ซ่อนกลิ่น" }]
                }
            }));

        await File.WriteAllTextAsync(
            Path.Combine(legacyDir, $"{expiredHash}.json"),
            JsonSerializer.Serialize(new
            {
                ExpiresAtUtc = DateTime.UtcNow.AddHours(-1),
                Response = new YouTubeSearchResponse { Query = "expired", Mode = "karaoke" }
            }));

        await File.WriteAllTextAsync(
            Path.Combine(legacyDir, "_popular.json"),
            JsonSerializer.Serialize(new Dictionary<string, int> { ["Palmy"] = 5 }));

        await File.WriteAllTextAsync(
            Path.Combine(legacyDir, "_blocked.json"),
            JsonSerializer.Serialize(new Dictionary<string, DateTime>
            {
                ["badVid00001"] = DateTime.UtcNow.AddDays(3),
                ["oldVid00002"] = DateTime.UtcNow.AddDays(-1)
            }));

        using var cache = CreateCache();

        Assert.False(Directory.Exists(legacyDir));
        Assert.True(Directory.Exists(Path.Combine(_tempRoot, "App_Data", "search-cache.migrated")));
        Assert.True(File.Exists(Path.Combine(_tempRoot, "App_Data", "search-cache.db")));

        var migratedHit = await cache.GetAsync("karaoke", "palmy", null);
        Assert.NotNull(migratedHit);
        Assert.Single(migratedHit.Items);
        Assert.Equal("palmy123456", migratedHit.Items[0].VideoId);

        var expiredHit = await cache.GetAsync("karaoke", "expired", null);
        Assert.Null(expiredHit);

        Assert.Contains(cache.GetPopularQueries(), q => q.Query == "Palmy" && q.Count == 5);
        Assert.True(cache.IsVideoBlocked("badVid00001"));
        Assert.False(cache.IsVideoBlocked("oldVid00002"));
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempRoot))
            {
                Directory.Delete(_tempRoot, recursive: true);
            }
        }
        catch
        {
            // Ignore temp cleanup errors on Windows
        }
    }
}
