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

    private sealed record UndoSnapshot(
        List<SongItem> PreviousQueue,
        SongItem? PreviousCurrentSong,
        PlaybackState PreviousPlaybackState);

    private sealed class RoomState
    {
        public object SyncRoot { get; } = new();
        public string RoomCode { get; init; } = string.Empty;
        public string HostKey { get; init; } = string.Empty;
        public string? Pin { get; set; }
        public DateTime CreatedAtUtc { get; init; } = DateTime.UtcNow;
        public DateTime LastActivityUtc { get; set; } = DateTime.UtcNow;
        public string? HostConnectionId { get; set; }
        public HashSet<string> RemoteConnectionIds { get; } = [];
        public HashSet<string> UnlockedRemoteConnectionIds { get; } = [];
        public SongItem? CurrentSong { get; set; }
        public PlaybackState PlaybackState { get; set; } = PlaybackState.Idle;
        public List<SongItem> Queue { get; } = [];
        public bool IsShuffleEnabled { get; set; }
        public UndoSnapshot? LastUndo { get; set; }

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
            ConnectedRemotesCount = RemoteConnectionIds.Count,
            TotalQueuedDurationSeconds = Queue.Sum(s => Math.Max(0, s.DurationSeconds)),
            IsShuffleEnabled = IsShuffleEnabled,
            CanUndo = LastUndo is not null
        };
    }

    private readonly ConcurrentDictionary<string, RoomState> _rooms = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, string> _connectionToRoom = new(StringComparer.Ordinal);

    public int ActiveRoomCount => _rooms.Count;

    public Task<RoomActionResult> CreateRoomAsync(string connectionId, CreateRoomRequest request)
    {
        if (!ValidateAndNormalizePin(request.Pin, out var pin))
        {
            return Task.FromResult(RoomActionResult.Fail("Host PIN must be exactly 4 digits."));
        }

        var code = GenerateUniqueRoomCode();
        var hostKey = Convert.ToHexString(RandomNumberGenerator.GetBytes(12));

        var room = new RoomState
        {
            RoomCode = code,
            HostKey = hostKey,
            Pin = pin,
            HostConnectionId = connectionId
        };

        _rooms[code] = room;
        _connectionToRoom[connectionId] = code;

        return Task.FromResult(RoomActionResult.Ok(room.ToSnapshot(), hostKey, isHostUnlocked: true));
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
            bool isHostUnlocked;
            if (request.Role == RoomRole.Screen)
            {
                if (!string.IsNullOrEmpty(room.HostConnectionId) &&
                    room.HostConnectionId != connectionId &&
                    !string.Equals(room.HostKey, request.HostKey, StringComparison.Ordinal))
                {
                    return Task.FromResult(RoomActionResult.Fail("This room already has an active TV/PC screen."));
                }

                room.HostConnectionId = connectionId;
                isHostUnlocked = true;
            }
            else
            {
                if (!string.IsNullOrEmpty(room.Pin))
                {
                    if (!string.IsNullOrWhiteSpace(request.Pin))
                    {
                        if (!string.Equals(room.Pin, request.Pin.Trim(), StringComparison.Ordinal))
                        {
                            return Task.FromResult(RoomActionResult.Fail("Invalid host PIN."));
                        }

                        room.UnlockedRemoteConnectionIds.Add(connectionId);
                        isHostUnlocked = true;
                    }
                    else
                    {
                        room.UnlockedRemoteConnectionIds.Remove(connectionId);
                        isHostUnlocked = false;
                    }
                }
                else
                {
                    isHostUnlocked = true;
                }

                room.RemoteConnectionIds.Add(connectionId);
            }

            room.LastActivityUtc = DateTime.UtcNow;
            _connectionToRoom[connectionId] = code;

            var hostKey = request.Role == RoomRole.Screen ? room.HostKey : null;
            return Task.FromResult(RoomActionResult.Ok(room.ToSnapshot(), hostKey, isHostUnlocked));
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
                room.UnlockedRemoteConnectionIds.Remove(connectionId);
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

        var category = string.IsNullOrWhiteSpace(request.Category)
            ? null
            : request.Category.Trim();

        lock (room.SyncRoot)
        {
            if (request.PlayNext && !IsHostAuthorized(room, connectionId))
            {
                return Task.FromResult(RoomActionResult.Fail("Host PIN required to Play Next."));
            }

            if (room.CurrentSong is not null && room.Queue.Count >= MaxQueueLength)
            {
                return Task.FromResult(RoomActionResult.Fail($"Queue is full (max {MaxQueueLength} songs)."));
            }

            var song = new SongItem
            {
                YouTubeVideoId = videoId,
                Title = title,
                RequestedBy = requestedBy,
                DurationSeconds = Math.Max(0, request.DurationSeconds),
                Category = category,
                IsPinned = request.PlayNext && room.CurrentSong is not null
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

    public Task<RoomActionResult> EnqueueBatchAsync(string connectionId, EnqueueBatchRequest request)
    {
        var code = NormalizeCode(request.RoomCode);
        if (!_rooms.TryGetValue(code, out var room))
        {
            return Task.FromResult(RoomActionResult.Fail("Room not found."));
        }

        if (request.Tracks is null || request.Tracks.Count == 0)
        {
            return Task.FromResult(RoomActionResult.Fail("No tracks provided."));
        }

        var requestedBy = string.IsNullOrWhiteSpace(request.RequestedBy)
            ? "Guest"
            : request.RequestedBy.Trim();

        var candidates = new List<SongItem>(request.Tracks.Count);
        foreach (var track in request.Tracks)
        {
            if (!YouTubeUrlParser.TryExtractVideoId(track.YouTubeVideoId, out var videoId))
            {
                continue;
            }

            candidates.Add(new SongItem
            {
                YouTubeVideoId = videoId,
                Title = string.IsNullOrWhiteSpace(track.Title) ? $"YouTube ({videoId})" : track.Title.Trim(),
                RequestedBy = requestedBy,
                DurationSeconds = Math.Max(0, track.DurationSeconds),
                Category = string.IsNullOrWhiteSpace(track.Category) ? null : track.Category.Trim()
            });
        }

        if (candidates.Count == 0)
        {
            return Task.FromResult(RoomActionResult.Fail("No valid YouTube tracks provided."));
        }

        if (request.Shuffle && candidates.Count > 1)
        {
            ShuffleInPlace(candidates);
        }

        if (request.MaxCount is > 0 && candidates.Count > request.MaxCount.Value)
        {
            candidates = candidates.Take(request.MaxCount.Value).ToList();
        }

        lock (room.SyncRoot)
        {
            if (room.CurrentSong is not null && room.Queue.Count >= MaxQueueLength)
            {
                return Task.FromResult(RoomActionResult.Fail($"Queue is full (max {MaxQueueLength} songs)."));
            }

            SaveUndoSnapshot(room);

            var index = 0;
            if (room.CurrentSong is null && index < candidates.Count)
            {
                room.CurrentSong = candidates[index++];
                room.PlaybackState = PlaybackState.Playing;
            }

            var remainingSlots = MaxQueueLength - room.Queue.Count;
            if (remainingSlots > 0 && index < candidates.Count)
            {
                var toAdd = candidates.Skip(index).Take(remainingSlots);
                room.Queue.AddRange(toAdd);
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
            if (!IsHostAuthorized(room, connectionId))
            {
                return Task.FromResult(RoomActionResult.Fail("Host PIN required to remove songs."));
            }

            var idx = room.Queue.FindIndex(s => s.Id == songId);
            if (idx >= 0)
            {
                SaveUndoSnapshot(room);
                room.Queue.RemoveAt(idx);
            }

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
            if (!IsHostAuthorized(room, connectionId))
            {
                return Task.FromResult(RoomActionResult.Fail("Host PIN required to reorder the queue."));
            }

            var idx = room.Queue.FindIndex(s => s.Id == songId);
            if (idx > 0)
            {
                (room.Queue[idx - 1], room.Queue[idx]) = (room.Queue[idx], room.Queue[idx - 1]);
            }

            room.LastActivityUtc = DateTime.UtcNow;
            return Task.FromResult(RoomActionResult.Ok(room.ToSnapshot()));
        }
    }

    public Task<RoomActionResult> PlayNowAsync(string connectionId, string roomCode, string songId)
    {
        var code = NormalizeCode(roomCode);
        if (!_rooms.TryGetValue(code, out var room))
        {
            return Task.FromResult(RoomActionResult.Fail("Room not found."));
        }

        lock (room.SyncRoot)
        {
            if (!IsHostAuthorized(room, connectionId))
            {
                return Task.FromResult(RoomActionResult.Fail("Host PIN required to Play Now."));
            }

            if (room.CurrentSong?.Id == songId)
            {
                room.PlaybackState = PlaybackState.Playing;
                room.LastActivityUtc = DateTime.UtcNow;
                return Task.FromResult(RoomActionResult.Ok(room.ToSnapshot()));
            }

            var idx = room.Queue.FindIndex(s => s.Id == songId);
            if (idx < 0)
            {
                return Task.FromResult(RoomActionResult.Fail("Song not found in queue."));
            }

            var song = room.Queue[idx];
            room.Queue.RemoveAt(idx);
            room.CurrentSong = song;
            room.PlaybackState = PlaybackState.Playing;
            room.LastUndo = null;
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

            room.LastUndo = null;
            room.LastActivityUtc = DateTime.UtcNow;
            return Task.FromResult(RoomActionResult.Ok(room.ToSnapshot()));
        }
    }

    public Task<RoomActionResult> ClearQueueAsync(string connectionId, string roomCode)
    {
        var code = NormalizeCode(roomCode);
        if (!_rooms.TryGetValue(code, out var room))
        {
            return Task.FromResult(RoomActionResult.Fail("Room not found."));
        }

        lock (room.SyncRoot)
        {
            if (!IsHostAuthorized(room, connectionId))
            {
                return Task.FromResult(RoomActionResult.Fail("Host PIN required to clear the queue."));
            }

            if (room.Queue.Count > 0)
            {
                SaveUndoSnapshot(room);
                room.Queue.Clear();
            }

            room.LastActivityUtc = DateTime.UtcNow;
            return Task.FromResult(RoomActionResult.Ok(room.ToSnapshot()));
        }
    }

    public Task<RoomActionResult> ToggleShuffleAsync(string connectionId, string roomCode, bool enabled)
    {
        var code = NormalizeCode(roomCode);
        if (!_rooms.TryGetValue(code, out var room))
        {
            return Task.FromResult(RoomActionResult.Fail("Room not found."));
        }

        lock (room.SyncRoot)
        {
            if (!IsHostAuthorized(room, connectionId))
            {
                return Task.FromResult(RoomActionResult.Fail("Host PIN required to shuffle the queue."));
            }

            room.IsShuffleEnabled = enabled;
            if (enabled && room.Queue.Count > 1)
            {
                var pinned = room.Queue.Where(s => s.IsPinned).ToList();
                var unpinned = room.Queue.Where(s => !s.IsPinned).ToList();
                if (unpinned.Count > 1)
                {
                    ShuffleInPlace(unpinned);
                }

                room.Queue.Clear();
                room.Queue.AddRange(pinned);
                room.Queue.AddRange(unpinned);
            }

            room.LastActivityUtc = DateTime.UtcNow;
            return Task.FromResult(RoomActionResult.Ok(room.ToSnapshot()));
        }
    }

    public Task<RoomActionResult> UndoLastActionAsync(string connectionId, string roomCode)
    {
        var code = NormalizeCode(roomCode);
        if (!_rooms.TryGetValue(code, out var room))
        {
            return Task.FromResult(RoomActionResult.Fail("Room not found."));
        }

        lock (room.SyncRoot)
        {
            if (room.LastUndo is null)
            {
                return Task.FromResult(RoomActionResult.Fail("Nothing to undo."));
            }

            room.Queue.Clear();
            room.Queue.AddRange(room.LastUndo.PreviousQueue);
            room.CurrentSong = room.LastUndo.PreviousCurrentSong;
            room.PlaybackState = room.LastUndo.PreviousPlaybackState;
            room.LastUndo = null;

            room.LastActivityUtc = DateTime.UtcNow;
            return Task.FromResult(RoomActionResult.Ok(room.ToSnapshot()));
        }
    }

    public Task<RoomActionResult> UnlockHostAsync(string connectionId, string roomCode, string pin)
    {
        var code = NormalizeCode(roomCode);
        if (!_rooms.TryGetValue(code, out var room))
        {
            return Task.FromResult(RoomActionResult.Fail("Room not found."));
        }

        lock (room.SyncRoot)
        {
            if (string.IsNullOrEmpty(room.Pin))
            {
                return Task.FromResult(RoomActionResult.Ok(room.ToSnapshot(), isHostUnlocked: true));
            }

            if (!string.Equals(room.Pin, pin?.Trim(), StringComparison.Ordinal))
            {
                return Task.FromResult(RoomActionResult.Fail("Invalid host PIN."));
            }

            room.UnlockedRemoteConnectionIds.Add(connectionId);
            room.LastActivityUtc = DateTime.UtcNow;
            return Task.FromResult(RoomActionResult.Ok(room.ToSnapshot(), isHostUnlocked: true));
        }
    }

    public Task<RoomActionResult> SetHostPinAsync(string connectionId, string roomCode, string? newPin)
    {
        var code = NormalizeCode(roomCode);
        if (!_rooms.TryGetValue(code, out var room))
        {
            return Task.FromResult(RoomActionResult.Fail("Room not found."));
        }

        if (!ValidateAndNormalizePin(newPin, out var normalizedPin))
        {
            return Task.FromResult(RoomActionResult.Fail("Host PIN must be exactly 4 digits."));
        }

        lock (room.SyncRoot)
        {
            if (!IsHostAuthorized(room, connectionId))
            {
                return Task.FromResult(RoomActionResult.Fail("Host PIN required to change the room PIN."));
            }

            room.Pin = normalizedPin;
            room.UnlockedRemoteConnectionIds.Clear();
            room.LastActivityUtc = DateTime.UtcNow;

            var isCallerUnlocked = room.HostConnectionId == connectionId || string.IsNullOrEmpty(room.Pin);
            return Task.FromResult(RoomActionResult.Ok(room.ToSnapshot(), isHostUnlocked: isCallerUnlocked));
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

    private static bool IsHostAuthorized(RoomState room, string connectionId) =>
        room.HostConnectionId == connectionId ||
        string.IsNullOrEmpty(room.Pin) ||
        room.UnlockedRemoteConnectionIds.Contains(connectionId);

    private static bool ValidateAndNormalizePin(string? rawPin, out string? normalizedPin)
    {
        if (string.IsNullOrWhiteSpace(rawPin))
        {
            normalizedPin = null;
            return true;
        }

        var trimmed = rawPin.Trim();
        if (trimmed.Length == 4 && trimmed.All(char.IsDigit))
        {
            normalizedPin = trimmed;
            return true;
        }

        normalizedPin = null;
        return false;
    }

    private static void SaveUndoSnapshot(RoomState room) =>
        room.LastUndo = new UndoSnapshot([.. room.Queue], room.CurrentSong, room.PlaybackState);

    private static void ShuffleInPlace<T>(IList<T> list)
    {
        for (var i = list.Count - 1; i > 0; i--)
        {
            var j = RandomNumberGenerator.GetInt32(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }

    private static string NormalizeCode(string? code) =>
        string.IsNullOrWhiteSpace(code) ? string.Empty : code.Trim().ToUpperInvariant();
}
