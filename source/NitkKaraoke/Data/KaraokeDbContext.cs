using System.Collections.Concurrent;
using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace NitkKaraoke.Data;

public sealed class UserProfileEntity
{
    public int Id { get; set; }

    [MaxLength(128)]
    public string GoogleSubject { get; set; } = string.Empty;

    [MaxLength(256)]
    public string Email { get; set; } = string.Empty;

    [MaxLength(256)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(1024)]
    public string? AvatarUrl { get; set; }

    public string SavedRoomsJson { get; set; } = "[]";

    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}

public sealed class FeedbackEntity
{
    public int Id { get; set; }

    [MaxLength(32)]
    public string Category { get; set; } = "other";

    [MaxLength(2000)]
    public string Message { get; set; } = string.Empty;

    [MaxLength(16)]
    public string? RoomCode { get; set; }

    [MaxLength(256)]
    public string? UserEmail { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}

public sealed class KaraokeDbContext : DbContext
{
    public KaraokeDbContext(DbContextOptions<KaraokeDbContext> options)
        : base(options)
    {
    }

    public DbSet<UserProfileEntity> UserProfiles => Set<UserProfileEntity>();
    public DbSet<FeedbackEntity> Feedbacks => Set<FeedbackEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<UserProfileEntity>(entity =>
        {
            entity.ToTable("user_profiles");
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.GoogleSubject).IsUnique();
            entity.Property(e => e.GoogleSubject).IsRequired().HasMaxLength(128);
            entity.Property(e => e.Email).IsRequired().HasMaxLength(256);
            entity.Property(e => e.Name).IsRequired().HasMaxLength(256);
            entity.Property(e => e.AvatarUrl).HasMaxLength(1024);
            entity.Property(e => e.SavedRoomsJson).IsRequired();
        });

        modelBuilder.Entity<FeedbackEntity>(entity =>
        {
            entity.ToTable("feedbacks");
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.CreatedAtUtc);
            entity.Property(e => e.Category).IsRequired().HasMaxLength(32);
            entity.Property(e => e.Message).IsRequired().HasMaxLength(2000);
            entity.Property(e => e.RoomCode).HasMaxLength(16);
            entity.Property(e => e.UserEmail).HasMaxLength(256);
        });
    }
}

public sealed record SavedRoomEntry(
    string Code,
    string? Name = null,
    DateTime? LastVisitedUtc = null);

public sealed record UserProfileDto(
    string Subject,
    string Email,
    string Name,
    string? AvatarUrl,
    IReadOnlyList<SavedRoomEntry> SavedRooms);

/// <summary>
/// Provides optional persistence backed by <see cref="KaraokeDbContext"/> when registered,
/// while falling back gracefully to in-memory / App_Data JSONL storage so guest mode works with zero DB config.
/// </summary>
public sealed class OptionalPersistenceService
{
    public const int MaxSavedRooms = 5;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IWebHostEnvironment _env;
    private readonly ILogger<OptionalPersistenceService> _logger;
    private readonly SemaphoreSlim _dbInitLock = new(1, 1);
    private readonly SemaphoreSlim _fileLock = new(1, 1);
    private readonly ConcurrentDictionary<string, UserProfileDto> _memoryProfiles = new(StringComparer.Ordinal);
    private volatile bool _dbInitialized;

    public OptionalPersistenceService(
        IServiceScopeFactory scopeFactory,
        IWebHostEnvironment env,
        ILogger<OptionalPersistenceService> logger)
    {
        _scopeFactory = scopeFactory;
        _env = env;
        _logger = logger;
    }

    public async Task<UserProfileDto> UpsertUserProfileAsync(
        string googleSubject,
        string email,
        string name,
        string? avatarUrl,
        CancellationToken ct = default)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetService<KaraokeDbContext>();

        if (db is null)
        {
            var updated = _memoryProfiles.AddOrUpdate(
                googleSubject,
                _ => new UserProfileDto(googleSubject, email, name, avatarUrl, []),
                (_, existing) => existing with
                {
                    Email = email,
                    Name = name,
                    AvatarUrl = avatarUrl
                });

            return updated;
        }

        await EnsureDatabaseCreatedAsync(db, ct);

        var entity = await db.UserProfiles
            .FirstOrDefaultAsync(u => u.GoogleSubject == googleSubject, ct);

        if (entity is null)
        {
            entity = new UserProfileEntity
            {
                GoogleSubject = googleSubject,
                Email = email,
                Name = name,
                AvatarUrl = avatarUrl,
                SavedRoomsJson = "[]",
                UpdatedAtUtc = DateTime.UtcNow
            };
            db.UserProfiles.Add(entity);
        }
        else
        {
            entity.Email = email;
            entity.Name = name;
            entity.AvatarUrl = avatarUrl;
            entity.UpdatedAtUtc = DateTime.UtcNow;
        }

        await db.SaveChangesAsync(ct);

        return new UserProfileDto(
            entity.GoogleSubject,
            entity.Email,
            entity.Name,
            entity.AvatarUrl,
            DeserializeRooms(entity.SavedRoomsJson));
    }

    public async Task<UserProfileDto?> GetUserProfileAsync(
        string googleSubject,
        CancellationToken ct = default)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetService<KaraokeDbContext>();

        if (db is null)
        {
            return _memoryProfiles.TryGetValue(googleSubject, out var profile) ? profile : null;
        }

        await EnsureDatabaseCreatedAsync(db, ct);

        var entity = await db.UserProfiles
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.GoogleSubject == googleSubject, ct);

        if (entity is null)
        {
            return null;
        }

        return new UserProfileDto(
            entity.GoogleSubject,
            entity.Email,
            entity.Name,
            entity.AvatarUrl,
            DeserializeRooms(entity.SavedRoomsJson));
    }

    public async Task<IReadOnlyList<SavedRoomEntry>> UpdateSavedRoomsAsync(
        string googleSubject,
        IEnumerable<SavedRoomEntry> rooms,
        CancellationToken ct = default)
    {
        var normalized = NormalizeRooms(rooms);

        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetService<KaraokeDbContext>();

        if (db is null)
        {
            _memoryProfiles.AddOrUpdate(
                googleSubject,
                _ => new UserProfileDto(googleSubject, string.Empty, string.Empty, null, normalized),
                (_, existing) => existing with { SavedRooms = normalized });

            return normalized;
        }

        await EnsureDatabaseCreatedAsync(db, ct);

        var entity = await db.UserProfiles
            .FirstOrDefaultAsync(u => u.GoogleSubject == googleSubject, ct);

        if (entity is null)
        {
            entity = new UserProfileEntity
            {
                GoogleSubject = googleSubject,
                SavedRoomsJson = JsonSerializer.Serialize(normalized, JsonOptions),
                UpdatedAtUtc = DateTime.UtcNow
            };
            db.UserProfiles.Add(entity);
        }
        else
        {
            entity.SavedRoomsJson = JsonSerializer.Serialize(normalized, JsonOptions);
            entity.UpdatedAtUtc = DateTime.UtcNow;
        }

        await db.SaveChangesAsync(ct);
        return normalized;
    }

    public async Task SaveFeedbackAsync(
        string category,
        string message,
        string? roomCode,
        string? userEmail,
        CancellationToken ct = default)
    {
        var createdAt = DateTime.UtcNow;

        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetService<KaraokeDbContext>();

        if (db is not null)
        {
            await EnsureDatabaseCreatedAsync(db, ct);

            db.Feedbacks.Add(new FeedbackEntity
            {
                Category = category,
                Message = message,
                RoomCode = roomCode,
                UserEmail = userEmail,
                CreatedAtUtc = createdAt
            });

            await db.SaveChangesAsync(ct);
            return;
        }

        _logger.LogInformation(
            "Feedback received (no DB configured): Category={Category}, RoomCode={RoomCode}, User={UserEmail}, Message={Message}",
            category,
            roomCode ?? "-",
            userEmail ?? "guest",
            message);

        await AppendFeedbackFallbackAsync(new
        {
            category,
            message,
            roomCode,
            userEmail,
            createdAtUtc = createdAt
        }, ct);
    }

    private async Task EnsureDatabaseCreatedAsync(KaraokeDbContext db, CancellationToken ct)
    {
        if (_dbInitialized)
        {
            return;
        }

        await _dbInitLock.WaitAsync(ct);
        try
        {
            if (!_dbInitialized)
            {
                await db.Database.EnsureCreatedAsync(ct);
                _dbInitialized = true;
            }
        }
        finally
        {
            _dbInitLock.Release();
        }
    }

    private async Task AppendFeedbackFallbackAsync(object entry, CancellationToken ct)
    {
        try
        {
            var appDataDir = Path.Combine(_env.ContentRootPath, "App_Data");
            Directory.CreateDirectory(appDataDir);
            var filePath = Path.Combine(appDataDir, "feedback.jsonl");
            var line = JsonSerializer.Serialize(entry, JsonOptions) + Environment.NewLine;

            await _fileLock.WaitAsync(ct);
            try
            {
                await File.AppendAllTextAsync(filePath, line, ct);
            }
            finally
            {
                _fileLock.Release();
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to write feedback fallback file in App_Data.");
        }
    }

    private static IReadOnlyList<SavedRoomEntry> DeserializeRooms(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            var parsed = JsonSerializer.Deserialize<List<SavedRoomEntry>>(json, JsonOptions);
            return parsed is null ? [] : NormalizeRooms(parsed);
        }
        catch
        {
            return [];
        }
    }

    private static IReadOnlyList<SavedRoomEntry> NormalizeRooms(IEnumerable<SavedRoomEntry> rooms)
    {
        var result = new List<SavedRoomEntry>(MaxSavedRooms);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var room in rooms)
        {
            var code = room.Code?.Trim().ToUpperInvariant();
            if (string.IsNullOrWhiteSpace(code) || code.Length > 16 || !seen.Add(code))
            {
                continue;
            }

            var name = string.IsNullOrWhiteSpace(room.Name) ? null : room.Name.Trim();
            if (name is { Length: > 64 })
            {
                name = name[..64];
            }

            result.Add(new SavedRoomEntry(code, name, room.LastVisitedUtc ?? DateTime.UtcNow));
            if (result.Count >= MaxSavedRooms)
            {
                break;
            }
        }

        return result;
    }
}
