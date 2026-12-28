using System.Text.Json;
using LiteDB;

namespace NitkKaraoke.Services;

/// <summary>
/// Persists user feedback submissions to a LiteDB database at <c>App_Data/feedback.db</c>.
/// </summary>
public sealed class FeedbackService : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private sealed class FeedbackDocument
    {
        [BsonId]
        public ObjectId Id { get; set; } = ObjectId.NewObjectId();
        public string Category { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;
        public string? RoomCode { get; set; }
        public string? UserEmail { get; set; }
        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    }

    private sealed class LegacyFeedbackLine
    {
        public string? Category { get; set; }
        public string? Message { get; set; }
        public string? RoomCode { get; set; }
        public string? UserEmail { get; set; }
        public DateTime? CreatedAtUtc { get; set; }
    }

    private readonly LiteDatabase _db;
    private readonly ILiteCollection<FeedbackDocument> _feedbackCollection;
    private readonly ILogger<FeedbackService> _logger;
    private readonly SemaphoreSlim _dbLock = new(1, 1);
    private bool _disposed;

    public FeedbackService(
        IWebHostEnvironment env,
        ILogger<FeedbackService> logger)
    {
        _logger = logger;

        var appDataDir = Path.Combine(env.ContentRootPath, "App_Data");
        Directory.CreateDirectory(appDataDir);
        var dbPath = Path.Combine(appDataDir, "feedback.db");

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

        _feedbackCollection = _db.GetCollection<FeedbackDocument>("feedbacks");
        _feedbackCollection.EnsureIndex(x => x.CreatedAtUtc);

        var legacyJsonlPath = Path.Combine(appDataDir, "feedback.jsonl");
        MigrateLegacyFeedbackJsonl(legacyJsonlPath);
    }

    public async Task SaveFeedbackAsync(
        string category,
        string message,
        string? roomCode,
        string? userEmail,
        CancellationToken ct = default)
    {
        var createdAt = DateTime.UtcNow;

        _logger.LogInformation(
            "Feedback received: Category={Category}, RoomCode={RoomCode}, User={UserEmail}, Message={Message}",
            category,
            roomCode ?? "-",
            userEmail ?? "guest",
            message);

        var entry = new FeedbackDocument
        {
            Category = category,
            Message = message,
            RoomCode = roomCode,
            UserEmail = userEmail,
            CreatedAtUtc = createdAt
        };

        try
        {
            await _dbLock.WaitAsync(ct);
            try
            {
                if (_disposed) return;
                _feedbackCollection.Insert(entry);
            }
            finally
            {
                _dbLock.Release();
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to write feedback to LiteDB in App_Data.");
        }
    }

    private void MigrateLegacyFeedbackJsonl(string legacyJsonlPath)
    {
        if (!File.Exists(legacyJsonlPath))
        {
            return;
        }

        try
        {
            foreach (var line in File.ReadLines(legacyJsonlPath))
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                try
                {
                    var parsed = System.Text.Json.JsonSerializer.Deserialize<LegacyFeedbackLine>(line, JsonOptions);
                    if (parsed is null || string.IsNullOrWhiteSpace(parsed.Message)) continue;

                    _feedbackCollection.Insert(new FeedbackDocument
                    {
                        Category = string.IsNullOrWhiteSpace(parsed.Category) ? "general" : parsed.Category,
                        Message = parsed.Message,
                        RoomCode = parsed.RoomCode,
                        UserEmail = parsed.UserEmail,
                        CreatedAtUtc = parsed.CreatedAtUtc?.ToUniversalTime() ?? DateTime.UtcNow
                    });
                }
                catch (System.Text.Json.JsonException)
                {
                    // Skip malformed line
                }
            }

            File.Delete(legacyJsonlPath);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to migrate legacy feedback.jsonl to LiteDB.");
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _db.Dispose();
        _dbLock.Dispose();
    }
}
