namespace NitkKaraoke.Shared.Models;

/// <summary>
/// Normalized search result item returned by <c>GET /api/yt/search</c>.
/// </summary>
public sealed class YouTubeSearchItem
{
    public string VideoId { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string ChannelTitle { get; set; } = string.Empty;
    public string ThumbnailUrl { get; set; } = string.Empty;
    public int DurationSeconds { get; set; }
    public bool IsFromLibrary { get; set; }
    public bool IsEmbeddable { get; set; } = true;
}

/// <summary>
/// Response envelope for <c>GET /api/yt/search</c>.
/// </summary>
public sealed class YouTubeSearchResponse
{
    public string Query { get; set; } = string.Empty;
    public string Mode { get; set; } = "karaoke";
    public bool FromLibrary { get; set; }
    public bool FromCache { get; set; }
    public string Provider { get; set; } = string.Empty;
    public string? ContinuationToken { get; set; }
    public int HiddenCount { get; set; }
    public List<YouTubeSearchItem> Items { get; set; } = [];
}

/// <summary>
/// Trending search query item returned by <c>GET /api/top</c>.
/// </summary>
public sealed class TopSearchItem
{
    public string Query { get; set; } = string.Empty;
    public int Count { get; set; }
}
