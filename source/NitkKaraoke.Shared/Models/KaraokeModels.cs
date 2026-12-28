using NitkKaraoke.Shared.Enums;

namespace NitkKaraoke.Shared.Models;

/// <summary>
/// A queued or currently playing YouTube karaoke track.
/// </summary>
public class SongItem
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..10];
    public string YouTubeVideoId { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string RequestedBy { get; set; } = "Guest";
    public DateTime AddedAtUtc { get; set; } = DateTime.UtcNow;

    public string ThumbnailUrl => string.IsNullOrEmpty(YouTubeVideoId)
        ? string.Empty
        : $"https://i.ytimg.com/vi/{YouTubeVideoId}/mqdefault.jpg";
}

/// <summary>
/// Public snapshot of a karaoke room's state synchronized over SignalR.
/// </summary>
public class KaraokeRoomInfo
{
    public string RoomCode { get; set; } = string.Empty;
    public bool IsLocked { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime LastActivityUtc { get; set; } = DateTime.UtcNow;
    public SongItem? CurrentSong { get; set; }
    public PlaybackState PlaybackState { get; set; } = PlaybackState.Idle;
    public List<SongItem> Queue { get; set; } = [];
    public bool HasHostScreen { get; set; }
    public int ConnectedRemotesCount { get; set; }
}

/// <summary>
/// Request payload to create a new karaoke room.
/// </summary>
public class CreateRoomRequest
{
    public string? Pin { get; set; }
}

/// <summary>
/// Request payload to join an existing karaoke room.
/// </summary>
public class JoinRoomRequest
{
    public string RoomCode { get; set; } = string.Empty;
    public RoomRole Role { get; set; } = RoomRole.Remote;
    public string? Pin { get; set; }
    public string? HostKey { get; set; }
    public string? DisplayName { get; set; }
}

/// <summary>
/// Request payload to add a YouTube song to the room queue.
/// </summary>
public class EnqueueSongRequest
{
    public string RoomCode { get; set; } = string.Empty;
    public string YouTubeInput { get; set; } = string.Empty;
    public string? Title { get; set; }
    public string? RequestedBy { get; set; }
    public bool PlayNext { get; set; }
}

/// <summary>
/// Cached YouTube oEmbed metadata returned by /api/yt/meta.
/// </summary>
public class YouTubeMetaDto
{
    public string VideoId { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string AuthorName { get; set; } = string.Empty;
    public string ThumbnailUrl { get; set; } = string.Empty;
}

/// <summary>
/// Standard response envelope for SignalR room actions.
/// </summary>
public class RoomActionResult
{
    public bool Success { get; set; }
    public string? Error { get; set; }
    public KaraokeRoomInfo? Room { get; set; }
    public string? HostKey { get; set; }

    public static RoomActionResult Ok(KaraokeRoomInfo room, string? hostKey = null) =>
        new() { Success = true, Room = room, HostKey = hostKey };

    public static RoomActionResult Fail(string error) =>
        new() { Success = false, Error = error };
}

/// <summary>
/// Pre-built catalog track so users can browse popular songs with zero YouTube API quota cost.
/// </summary>
public class CatalogTrack
{
    public string YouTubeVideoId { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Artist { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
}
