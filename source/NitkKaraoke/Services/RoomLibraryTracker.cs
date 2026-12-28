using System.Collections.Concurrent;
using NitkKaraoke.Shared.Models;

namespace NitkKaraoke.Services;

/// <summary>
/// Thread-safe per-room tracker for favorites, play history, and party stats.
/// </summary>
public class RoomLibraryTracker
{
    private readonly ConcurrentDictionary<string, RoomLibraryState> _rooms = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Records a played song into the room's history and party statistics.
    /// </summary>
    public RoomLibrarySnapshot RecordSongPlayed(string roomCode, SongItem song, int activeMembersCount)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(roomCode);
        ArgumentNullException.ThrowIfNull(song);

        var state = GetOrCreateState(roomCode);
        lock (state.Gate)
        {
            state.ActiveMembersCount = Math.Max(0, activeMembersCount);
            state.TotalSongsPlayed++;

            var singer = string.IsNullOrWhiteSpace(song.RequestedBy) ? "Guest" : song.RequestedBy.Trim();
            var category = string.IsNullOrWhiteSpace(song.Category) ? "General" : song.Category.Trim();
            var historyKey = !string.IsNullOrWhiteSpace(song.YouTubeVideoId)
                ? song.YouTubeVideoId.Trim()
                : song.Title.Trim();

            if (!string.IsNullOrEmpty(historyKey))
            {
                if (state.History.TryGetValue(historyKey, out var existing))
                {
                    existing.PlayCount++;
                    existing.LastPlayedUtc = DateTime.UtcNow;
                    existing.RequestedBy = singer;
                    if (!string.IsNullOrWhiteSpace(song.Title))
                    {
                        existing.Title = song.Title;
                    }
                    if (!string.IsNullOrWhiteSpace(song.Category))
                    {
                        existing.Category = category;
                    }
                    if (song.DurationSeconds > 0)
                    {
                        existing.DurationSeconds = song.DurationSeconds;
                    }
                }
                else
                {
                    state.History[historyKey] = new PlayHistoryEntry
                    {
                        YouTubeVideoId = song.YouTubeVideoId,
                        Title = song.Title,
                        RequestedBy = singer,
                        Category = category,
                        DurationSeconds = song.DurationSeconds,
                        PlayCount = 1,
                        LastPlayedUtc = DateTime.UtcNow
                    };
                }
            }

            state.SingerCounts[singer] = state.SingerCounts.GetValueOrDefault(singer) + 1;
            state.GenreCounts[category] = state.GenreCounts.GetValueOrDefault(category) + 1;

            return BuildSnapshotLocked(state);
        }
    }

    /// <summary>
    /// Updates the active members count for the room's party stats.
    /// </summary>
    public RoomLibrarySnapshot UpdateActiveMembers(string roomCode, int activeMembersCount)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(roomCode);

        var state = GetOrCreateState(roomCode);
        lock (state.Gate)
        {
            state.ActiveMembersCount = Math.Max(0, activeMembersCount);
            return BuildSnapshotLocked(state);
        }
    }

    /// <summary>
    /// Toggles a track in the room's favorites list and returns the updated snapshot.
    /// </summary>
    public RoomLibrarySnapshot ToggleFavorite(string roomCode, FavoriteTrack track)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(roomCode);
        ArgumentNullException.ThrowIfNull(track);

        var state = GetOrCreateState(roomCode);
        var key = !string.IsNullOrWhiteSpace(track.YouTubeVideoId)
            ? track.YouTubeVideoId.Trim()
            : track.Title.Trim();

        lock (state.Gate)
        {
            if (!string.IsNullOrEmpty(key))
            {
                if (!state.Favorites.Remove(key))
                {
                    state.Favorites[key] = new FavoriteTrack
                    {
                        YouTubeVideoId = track.YouTubeVideoId,
                        Title = track.Title,
                        Artist = track.Artist,
                        Category = track.Category,
                        DurationSeconds = track.DurationSeconds,
                        AddedAtUtc = DateTime.UtcNow
                    };
                }
            }

            return BuildSnapshotLocked(state);
        }
    }

    /// <summary>
    /// Clears the room's play history and returns the updated snapshot.
    /// </summary>
    public RoomLibrarySnapshot ClearHistory(string roomCode)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(roomCode);

        var state = GetOrCreateState(roomCode);
        lock (state.Gate)
        {
            state.History.Clear();
            return BuildSnapshotLocked(state);
        }
    }

    /// <summary>
    /// Returns a thread-safe snapshot of the room's library state.
    /// </summary>
    public RoomLibrarySnapshot GetSnapshot(string roomCode)
    {
        if (string.IsNullOrWhiteSpace(roomCode))
        {
            return new RoomLibrarySnapshot();
        }

        var normalized = NormalizeRoomCode(roomCode);
        if (!_rooms.TryGetValue(normalized, out var state))
        {
            return new RoomLibrarySnapshot { RoomCode = normalized };
        }

        lock (state.Gate)
        {
            return BuildSnapshotLocked(state);
        }
    }

    /// <summary>
    /// Removes all library state associated with a closed or expired room.
    /// </summary>
    public void RemoveRoom(string roomCode)
    {
        if (string.IsNullOrWhiteSpace(roomCode))
        {
            return;
        }

        _rooms.TryRemove(NormalizeRoomCode(roomCode), out _);
    }

    private RoomLibraryState GetOrCreateState(string roomCode)
    {
        var normalized = NormalizeRoomCode(roomCode);
        return _rooms.GetOrAdd(normalized, code => new RoomLibraryState(code));
    }

    private static string NormalizeRoomCode(string roomCode) => roomCode.Trim().ToUpperInvariant();

    private static RoomLibrarySnapshot BuildSnapshotLocked(RoomLibraryState state)
    {
        var favorites = state.Favorites.Values
            .OrderByDescending(f => f.AddedAtUtc)
            .Select(f => new FavoriteTrack
            {
                YouTubeVideoId = f.YouTubeVideoId,
                Title = f.Title,
                Artist = f.Artist,
                Category = f.Category,
                DurationSeconds = f.DurationSeconds,
                AddedAtUtc = f.AddedAtUtc
            })
            .ToList();

        var history = state.History.Values
            .OrderByDescending(h => h.LastPlayedUtc)
            .Select(CloneHistoryEntry)
            .ToList();

        var topSingers = state.SingerCounts
            .OrderByDescending(kvp => kvp.Value)
            .ThenBy(kvp => kvp.Key, StringComparer.OrdinalIgnoreCase)
            .Take(10)
            .Select(kvp => new SingerStat
            {
                Name = kvp.Key,
                SongsCount = kvp.Value
            })
            .ToList();

        var topGenres = state.GenreCounts
            .OrderByDescending(kvp => kvp.Value)
            .ThenBy(kvp => kvp.Key, StringComparer.OrdinalIgnoreCase)
            .Take(10)
            .Select(kvp => new GenreStat
            {
                Category = kvp.Key,
                SongsCount = kvp.Value
            })
            .ToList();

        var mostRepeated = state.History.Values
            .Where(h => h.PlayCount > 1)
            .OrderByDescending(h => h.PlayCount)
            .ThenByDescending(h => h.LastPlayedUtc)
            .Take(10)
            .Select(CloneHistoryEntry)
            .ToList();

        return new RoomLibrarySnapshot
        {
            RoomCode = state.RoomCode,
            Favorites = favorites,
            History = history,
            Stats = new PartyStatsDto
            {
                TotalSongsPlayed = state.TotalSongsPlayed,
                ActiveMembersCount = state.ActiveMembersCount,
                TopSingers = topSingers,
                TopGenres = topGenres,
                MostRepeated = mostRepeated
            }
        };
    }

    private static PlayHistoryEntry CloneHistoryEntry(PlayHistoryEntry entry) => new()
    {
        YouTubeVideoId = entry.YouTubeVideoId,
        Title = entry.Title,
        RequestedBy = entry.RequestedBy,
        Category = entry.Category,
        DurationSeconds = entry.DurationSeconds,
        PlayCount = entry.PlayCount,
        LastPlayedUtc = entry.LastPlayedUtc
    };

    private sealed class RoomLibraryState(string roomCode)
    {
        public object Gate { get; } = new();
        public string RoomCode { get; } = roomCode;
        public int TotalSongsPlayed { get; set; }
        public int ActiveMembersCount { get; set; }
        public Dictionary<string, FavoriteTrack> Favorites { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, PlayHistoryEntry> History { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, int> SingerCounts { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, int> GenreCounts { get; } = new(StringComparer.OrdinalIgnoreCase);
    }
}
