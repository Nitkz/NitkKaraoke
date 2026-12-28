namespace NitkKaraoke.Shared.Models;

/// <summary>
/// A song saved to a room's favorites list for quick re-queuing.
/// </summary>
public class FavoriteTrack
{
    public string YouTubeVideoId { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Artist { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public int DurationSeconds { get; set; }
    public DateTime AddedAtUtc { get; set; } = DateTime.UtcNow;

    public string ThumbnailUrl => string.IsNullOrEmpty(YouTubeVideoId)
        ? string.Empty
        : $"https://i.ytimg.com/vi/{YouTubeVideoId}/mqdefault.jpg";
}

/// <summary>
/// An entry in a room's play history, aggregated by video with play count.
/// </summary>
public class PlayHistoryEntry
{
    public string YouTubeVideoId { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string RequestedBy { get; set; } = "Guest";
    public string Category { get; set; } = string.Empty;
    public int DurationSeconds { get; set; }
    public int PlayCount { get; set; }
    public DateTime LastPlayedUtc { get; set; } = DateTime.UtcNow;

    public string ThumbnailUrl => string.IsNullOrEmpty(YouTubeVideoId)
        ? string.Empty
        : $"https://i.ytimg.com/vi/{YouTubeVideoId}/mqdefault.jpg";
}

/// <summary>
/// Leaderboard entry for a singer in the room.
/// </summary>
public class SingerStat
{
    public string Name { get; set; } = string.Empty;
    public int SongsCount { get; set; }
}

/// <summary>
/// Breakdown entry for a song genre/category in the room.
/// </summary>
public class GenreStat
{
    public string Category { get; set; } = string.Empty;
    public int SongsCount { get; set; }
}

/// <summary>
/// Real-time party analytics for a karaoke room.
/// </summary>
public class PartyStatsDto
{
    public int TotalSongsPlayed { get; set; }
    public int ActiveMembersCount { get; set; }
    public List<SingerStat> TopSingers { get; set; } = [];
    public List<GenreStat> TopGenres { get; set; } = [];
    public List<PlayHistoryEntry> MostRepeated { get; set; } = [];
}

/// <summary>
/// Complete synchronized snapshot of a room's library (favorites, history, and party stats).
/// </summary>
public class RoomLibrarySnapshot
{
    public string RoomCode { get; set; } = string.Empty;
    public List<FavoriteTrack> Favorites { get; set; } = [];
    public List<PlayHistoryEntry> History { get; set; } = [];
    public PartyStatsDto Stats { get; set; } = new();
}
