using System.Text.Json;
using Microsoft.JSInterop;

namespace NitkKaraoke.Client.Services;

/// <summary>
/// Persists recent karaoke rooms and user taste profile preferences in browser localStorage.
/// </summary>
public sealed class TasteProfileService
{
    public const string RecentRoomsStorageKey = "nitk:recentrooms";
    public const string TasteProfileStorageKey = "nitk:tasteprofile";
    private const int MaxRecentRooms = 5;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    private readonly IJSRuntime _js;

    public TasteProfileService(IJSRuntime js)
    {
        _js = js;
    }

    public async Task<List<RecentRoomEntry>> GetRecentRoomsAsync()
    {
        try
        {
            var raw = await _js.InvokeAsync<string?>("localStorage.getItem", RecentRoomsStorageKey);
            if (string.IsNullOrWhiteSpace(raw))
            {
                return [];
            }

            var items = JsonSerializer.Deserialize<List<RecentRoomEntry>>(raw, JsonOptions) ?? [];
            return items
                .Where(r => !string.IsNullOrWhiteSpace(r.RoomCode))
                .OrderByDescending(r => r.LastVisitedUtc)
                .Take(MaxRecentRooms)
                .ToList();
        }
        catch
        {
            return [];
        }
    }

    public async Task<List<RecentRoomEntry>> AddOrUpdateRecentRoomAsync(
        string roomCode,
        string role = "Screen",
        string? label = null)
    {
        if (string.IsNullOrWhiteSpace(roomCode))
        {
            return await GetRecentRoomsAsync();
        }

        var normalizedCode = roomCode.Trim().ToUpperInvariant();
        var rooms = await GetRecentRoomsAsync();
        var existing = rooms.FirstOrDefault(r =>
            string.Equals(r.RoomCode, normalizedCode, StringComparison.OrdinalIgnoreCase));

        rooms.RemoveAll(r =>
            string.Equals(r.RoomCode, normalizedCode, StringComparison.OrdinalIgnoreCase));

        var resolvedLabel = string.IsNullOrWhiteSpace(label) ? existing?.Label : label.Trim();

        rooms.Insert(0, new RecentRoomEntry
        {
            RoomCode = normalizedCode,
            LastVisitedUtc = DateTime.UtcNow,
            Role = string.IsNullOrWhiteSpace(role) ? "Screen" : role.Trim(),
            Label = resolvedLabel
        });

        var trimmed = rooms.Take(MaxRecentRooms).ToList();
        await SaveRecentRoomsAsync(trimmed);
        return trimmed;
    }

    public async Task<List<RecentRoomEntry>> RemoveRecentRoomAsync(string roomCode)
    {
        if (string.IsNullOrWhiteSpace(roomCode))
        {
            return await GetRecentRoomsAsync();
        }

        var normalizedCode = roomCode.Trim().ToUpperInvariant();
        var rooms = await GetRecentRoomsAsync();
        rooms.RemoveAll(r =>
            string.Equals(r.RoomCode, normalizedCode, StringComparison.OrdinalIgnoreCase));

        await SaveRecentRoomsAsync(rooms);
        return rooms;
    }

    public async Task<TasteProfile?> GetTasteProfileAsync()
    {
        try
        {
            var raw = await _js.InvokeAsync<string?>("localStorage.getItem", TasteProfileStorageKey);
            if (string.IsNullOrWhiteSpace(raw))
            {
                return null;
            }

            return JsonSerializer.Deserialize<TasteProfile>(raw, JsonOptions);
        }
        catch
        {
            return null;
        }
    }

    public async Task SaveTasteProfileAsync(TasteProfile profile)
    {
        profile.UpdatedAtUtc = DateTime.UtcNow;
        try
        {
            var json = JsonSerializer.Serialize(profile, JsonOptions);
            await _js.InvokeVoidAsync("localStorage.setItem", TasteProfileStorageKey, json);
        }
        catch
        {
            // Ignore storage quota or SSR interop errors
        }
    }

    public async Task ClearTasteProfileAsync()
    {
        try
        {
            await _js.InvokeVoidAsync("localStorage.removeItem", TasteProfileStorageKey);
        }
        catch
        {
            // Ignore storage errors
        }
    }

    private async Task SaveRecentRoomsAsync(List<RecentRoomEntry> rooms)
    {
        try
        {
            var json = JsonSerializer.Serialize(rooms, JsonOptions);
            await _js.InvokeVoidAsync("localStorage.setItem", RecentRoomsStorageKey, json);
        }
        catch
        {
            // Ignore storage quota or SSR interop errors
        }
    }
}

/// <summary>
/// A recently created or joined karaoke room stored in localStorage.
/// </summary>
public sealed class RecentRoomEntry
{
    public string RoomCode { get; set; } = string.Empty;
    public DateTime LastVisitedUtc { get; set; } = DateTime.UtcNow;
    public string Role { get; set; } = "Screen";
    public string? Label { get; set; }
}

/// <summary>
/// User's preferred karaoke genres, eras, and moods for playlist ranking.
/// </summary>
public sealed class TasteProfile
{
    public List<string> Genres { get; set; } = [];
    public List<string> Eras { get; set; } = [];
    public List<string> Moods { get; set; } = [];
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

    public bool HasPreferences => Genres.Count > 0 || Eras.Count > 0 || Moods.Count > 0;
}
