using System.Collections.Concurrent;

namespace NitkKaraoke.Services;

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
/// In-memory store for signed-in user profiles and their bookmarked rooms.
/// </summary>
public sealed class UserProfileService
{
    public const int MaxSavedRooms = 5;

    private readonly ConcurrentDictionary<string, UserProfileDto> _memoryProfiles = new(StringComparer.Ordinal);

    public Task<UserProfileDto> UpsertUserProfileAsync(
        string googleSubject,
        string email,
        string name,
        string? avatarUrl,
        CancellationToken ct = default)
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

        return Task.FromResult(updated);
    }

    public Task<UserProfileDto?> GetUserProfileAsync(
        string googleSubject,
        CancellationToken ct = default)
    {
        return Task.FromResult(_memoryProfiles.TryGetValue(googleSubject, out var profile) ? profile : null);
    }

    public Task<IReadOnlyList<SavedRoomEntry>> UpdateSavedRoomsAsync(
        string googleSubject,
        IEnumerable<SavedRoomEntry> rooms,
        CancellationToken ct = default)
    {
        var normalized = NormalizeRooms(rooms);

        _memoryProfiles.AddOrUpdate(
            googleSubject,
            _ => new UserProfileDto(googleSubject, string.Empty, string.Empty, null, normalized),
            (_, existing) => existing with { SavedRooms = normalized });

        return Task.FromResult(normalized);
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
