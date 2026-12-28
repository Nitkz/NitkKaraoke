using LiteDB;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging.Abstractions;
using NitkKaraoke.Data;
using Xunit;

namespace NitkKaraoke.Tests;

public sealed class OptionalPersistenceServiceTests : IDisposable
{
    private readonly string _tempRoot;

    public OptionalPersistenceServiceTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), $"nitk-feedback-test-{Guid.NewGuid():N}");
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

    [Fact]
    public async Task SaveFeedbackAsync_MigratesLegacyJsonlAndPersistsToLiteDb()
    {
        var appDataDir = Path.Combine(_tempRoot, "App_Data");
        Directory.CreateDirectory(appDataDir);
        var legacyJsonl = Path.Combine(appDataDir, "feedback.jsonl");
        await File.WriteAllTextAsync(
            legacyJsonl,
            "{\"category\":\"song\",\"message\":\"test\",\"roomCode\":null,\"userEmail\":null,\"createdAtUtc\":\"2026-12-28T11:50:52.1555883Z\"}\n");

        var services = new ServiceCollection().BuildServiceProvider();
        using (var persistence = new OptionalPersistenceService(
            services.GetRequiredService<IServiceScopeFactory>(),
            new TestWebHostEnvironment(_tempRoot),
            NullLogger<OptionalPersistenceService>.Instance))
        {
            await persistence.SaveFeedbackAsync("bug", "second feedback", "ABC123", "user@example.com");
        }

        Assert.False(File.Exists(legacyJsonl));
        var dbPath = Path.Combine(appDataDir, "feedback.db");
        Assert.True(File.Exists(dbPath));

        using var db = new LiteDatabase(new ConnectionString { Filename = dbPath, Connection = ConnectionType.Direct });
        var docs = db.GetCollection("feedbacks").FindAll().ToList();
        Assert.Equal(2, docs.Count);
        Assert.Contains(docs, d => d["Message"].AsString == "test" && d["Category"].AsString == "song");
        Assert.Contains(docs, d => d["Message"].AsString == "second feedback" && d["RoomCode"].AsString == "ABC123");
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
            // Ignore temp cleanup errors
        }
    }
}
