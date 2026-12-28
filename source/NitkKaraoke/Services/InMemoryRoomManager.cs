using System.Collections.Concurrent;
using System.Security.Cryptography;
using NitkKaraoke.Shared.Enums;
using NitkKaraoke.Shared.Models;
using NitkKaraoke.Shared.Services;

namespace NitkKaraoke.Services;

/// <summary>
/// High-concurrency in-memory room manager with per-room locking and connection tracking.
/// </summary>
public sealed class InMemoryRoomManager : IRoomManager
{
    private const int MaxQueueLength = 100;
    private const string RoomCodeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    private sealed class RoomState
    {
        public object SyncRoot { get; } = new();
        public string RoomCode { get; init; } = string.Empty;
        public string HostKey { get; init; } = string.Empty;
        public string? Pin { get; init; }
        public DateTime CreatedAtUtc { get; init; } = DateTime.UtcNow;
        public DateTime LastActivityUtc { get; set; } = DateTime.UtcNow;
        public string? HostConnectionId { get; set; }
        public HashSet<string> RemoteConnectionIds { get; } = [];
        public SongItem? CurrentSong { get; set; }
        public PlaybackState PlaybackState { get; set; } = PlaybackState.Idle;
        public List<SongItem> Queue { get; } = [];

        public KaraokeRoomInfo ToSnapshot() => new()
        {
            RoomCode = RoomCode,
            IsLocked = !string.IsNullOrEmpty(Pin),
            CreatedAtUtc = CreatedAtUtc,
            LastActivityUtc = LastActivityUtc,
            CurrentSong = CurrentSong,
            PlaybackState = PlaybackState,
            Queue = [.. Queue],
            HasHostScreen = !string.IsNullOrEmpty(HostConnectionId),
            ConnectedRemotesCount = RemoteConnectionIds.Count
        };
    }

    private readonly ConcurrentDictionary<string, RoomState> _rooms = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, string> _connectionToRoom = new(StringComparer.Ordinal);

    public int ActiveRoomCount => _rooms.Count;

    public Task<RoomActionResult> CreateRoomAsync(string connectionId, CreateRoomRequest request)
    {
        var code = GenerateUniqueRoomCode();
        var hostKey = Convert.ToHexString(RandomNumberGenerator.GetBytes(12));
        var pin = string.IsNullOrWhiteSpace(request.Pin) ? null : request.Pin.Trim();

        var room = new RoomState
        {
            RoomCode = code,
            HostKey = hostKey,
            Pin = pin,
            HostConnectionId = connectionId
        };

        _rooms[code] = room;
        _connectionToRoom[connectionId] = code;

        return Task.FromResult(RoomActionResult.Ok(room.ToSnapshot(), hostKey));
    }

    public Task<RoomActionResult> JoinRoomAsync(string connectionId, JoinRoomRequest request)
    {
        var code = NormalizeCode(request.RoomCode);
        if (!_rooms.TryGetValue(code, out var room))
        {
            return Task.FromResult(RoomActionResult.Fail($"Room {code} not found."));
        }

        lock (room.SyncRoot)
        {
            if (request.Role == RoomRole.Screen)
            {
                if (!string.IsNullOrEmpty(room.HostConnectionId) &&
                    room.HostConnectionId != connectionId &&
                    !string.Equals(room.HostKey, request.HostKey, StringComparison.Ordinal))
                {
                    return Task.FromResult(RoomActionResult.Fail("This room already has an active TV/PC screen."));
                }

                room.HostConnectionId = connectionId;
            }
            else
            {
                if (!string.IsNullOrEmpty(room.Pin) &&
                    !string.Equals(room.Pin, request.Pin?.Trim(), StringComparison.Ordinal))
                {
                    return Task.FromResult(RoomActionResult.Fail("Invalid room PIN."));
                }

                room.RemoteConnectionIds.Add(connectionId);
            }

            room.LastActivityUtc = DateTime.UtcNow;
            _connectionToRoom[connectionId] = code;

            var hostKey = request.Role == RoomRole.Screen ? room.HostKey : null;
            return Task.FromResult(RoomActionResult.Ok(room.ToSnapshot(), hostKey));
        }
    }

    public Task<RoomActionResult> LeaveRoomAsync(string connectionId, string roomCode)
    {
        var code = NormalizeCode(roomCode);
        _connectionToRoom.TryRemove(connectionId, out _);

        if (!_rooms.TryGetValue(code, out var room))
        {
            return Task.FromResult(RoomActionResult.Fail("Room not found."));
        }

        lock (room.SyncRoot)
        {
            if (room.HostConnectionId == connectionId)
            {
                room.HostConnectionId = null;
            }
            else
            {
                room.RemoteConnectionIds.Remove(connectionId);
            }

            room.LastActivityUtc = DateTime.UtcNow;
            return Task.FromResult(RoomActionResult.Ok(room.ToSnapshot()));
        }
    }

    public Task<RoomActionResult> HandleDisconnectAsync(string connectionId)
    {
        if (!_connectionToRoom.TryRemove(connectionId, out var code))
        {
            return Task.FromResult(RoomActionResult.Fail("Not in a room."));
        }

        return LeaveRoomAsync(connectionId, code);
    }

    public Task<RoomActionResult> EnqueueSongAsync(string connectionId, EnqueueSongRequest request)
    {
        var code = NormalizeCode(request.RoomCode);
        if (!_rooms.TryGetValue(code, out var room))
        {
            return Task.FromResult(RoomActionResult.Fail("Room not found."));
        }

        if (!YouTubeUrlParser.TryExtractVideoId(request.YouTubeInput, out var videoId))
        {
            return Task.FromResult(RoomActionResult.Fail("Please enter a valid YouTube URL or 11-character video ID."));
        }

        var title = string.IsNullOrWhiteSpace(request.Title)
            ? $"YouTube ({videoId})"
            : request.Title.Trim();

        var requestedBy = string.IsNullOrWhiteSpace(request.RequestedBy)
            ? "Guest"
            : request.RequestedBy.Trim();

        lock (room.SyncRoot)
        {
            if (room.Queue.Count >= MaxQueueLength)
            {
                return Task.FromResult(RoomActionResult.Fail($"Queue is full (max {MaxQueueLength} songs)."));
            }

            var song = new SongItem
            {
                YouTubeVideoId = videoId,
                Title = title,
                RequestedBy = requestedBy
            };

            if (room.CurrentSong is null)
            {
                room.CurrentSong = song;
                room.PlaybackState = PlaybackState.Playing;
            }
            else if (request.PlayNext)
            {
                room.Queue.Insert(0, song);
            }
            else
            {
                room.Queue.Add(song);
            }

            room.LastActivityUtc = DateTime.UtcNow;
            return Task.FromResult(RoomActionResult.Ok(room.ToSnapshot()));
        }
    }

    public Task<RoomActionResult> RemoveSongAsync(string connectionId, string roomCode, string songId)
    {
        var code = NormalizeCode(roomCode);
        if (!_rooms.TryGetValue(code, out var room))
        {
            return Task.FromResult(RoomActionResult.Fail("Room not found."));
        }

        lock (room.SyncRoot)
        {
            room.Queue.RemoveAll(s => s.Id == songId);
            room.LastActivityUtc = DateTime.UtcNow;
            return Task.FromResult(RoomActionResult.Ok(room.ToSnapshot()));
        }
    }

    public Task<RoomActionResult> MoveSongUpAsync(string connectionId, string roomCode, string songId)
    {
        var code = NormalizeCode(roomCode);
        if (!_rooms.TryGetValue(code, out var room))
        {
            return Task.FromResult(RoomActionResult.Fail("Room not found."));
        }

        lock (room.SyncRoot)
        {
            var idx = room.Queue.FindIndex(s => s.Id == songId);
            if (idx > 0)
            {
                (room.Queue[idx - 1], room.Queue[idx]) = (room.Queue[idx], room.Queue[idx - 1]);
            }

            room.LastActivityUtc = DateTime.UtcNow;
            return Task.FromResult(RoomActionResult.Ok(room.ToSnapshot()));
        }
    }

    public Task<RoomActionResult> NextSongAsync(string connectionId, string roomCode)
    {
        var code = NormalizeCode(roomCode);
        if (!_rooms.TryGetValue(code, out var room))
        {
            return Task.FromResult(RoomActionResult.Fail("Room not found."));
        }

        lock (room.SyncRoot)
        {
            if (room.Queue.Count > 0)
            {
                room.CurrentSong = room.Queue[0];
                room.Queue.RemoveAt(0);
                room.PlaybackState = PlaybackState.Playing;
            }
            else
            {
                room.CurrentSong = null;
                room.PlaybackState = PlaybackState.Idle;
            }

            room.LastActivityUtc = DateTime.UtcNow;
            return Task.FromResult(RoomActionResult.Ok(room.ToSnapshot()));
        }
    }

    public Task<RoomActionResult> SetPlaybackStateAsync(string connectionId, string roomCode, PlaybackState state)
    {
        var code = NormalizeCode(roomCode);
        if (!_rooms.TryGetValue(code, out var room))
        {
            return Task.FromResult(RoomActionResult.Fail("Room not found."));
        }

        lock (room.SyncRoot)
        {
            room.PlaybackState = state;
            room.LastActivityUtc = DateTime.UtcNow;
            return Task.FromResult(RoomActionResult.Ok(room.ToSnapshot()));
        }
    }

    public void TouchRoom(string roomCode)
    {
        var code = NormalizeCode(roomCode);
        if (_rooms.TryGetValue(code, out var room))
        {
            lock (room.SyncRoot)
            {
                room.LastActivityUtc = DateTime.UtcNow;
            }
        }
    }

    public KaraokeRoomInfo? GetRoomSnapshot(string roomCode)
    {
        var code = NormalizeCode(roomCode);
        if (!_rooms.TryGetValue(code, out var room))
        {
            return null;
        }

        lock (room.SyncRoot)
        {
            return room.ToSnapshot();
        }
    }

    public int CleanupExpiredRooms(TimeSpan maxIdleAge)
    {
        var cutoff = DateTime.UtcNow - maxIdleAge;
        var removed = 0;

        foreach (var kvp in _rooms)
        {
            bool shouldRemove;
            lock (kvp.Value.SyncRoot)
            {
                shouldRemove = kvp.Value.LastActivityUtc < cutoff
                    && string.IsNullOrEmpty(kvp.Value.HostConnectionId)
                    && kvp.Value.RemoteConnectionIds.Count == 0;
            }

            if (shouldRemove && _rooms.TryRemove(kvp.Key, out _))
            {
                removed++;
            }
        }

        return removed;
    }

    private string GenerateUniqueRoomCode()
    {
        Span<char> chars = stackalloc char[6];
        for (var attempt = 0; attempt < 20; attempt++)
        {
            for (var i = 0; i < chars.Length; i++)
            {
                chars[i] = RoomCodeAlphabet[RandomNumberGenerator.GetInt32(RoomCodeAlphabet.Length)];
            }

            var code = new string(chars);
            if (!_rooms.ContainsKey(code))
            {
                return code;
            }
        }

        return Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
    }

    private static string NormalizeCode(string? code) =>
        string.IsNullOrWhiteSpace(code) ? string.Empty : code.Trim().ToUpperInvariant();
}
