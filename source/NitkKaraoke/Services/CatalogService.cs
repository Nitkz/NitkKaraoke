using NitkKaraoke.Shared.Models;

namespace NitkKaraoke.Services;

/// <summary>
/// Provides curated karaoke tracks with zero external API quota usage.
/// </summary>
public static class CatalogService
{
    public static IReadOnlyList<CatalogTrack> GetCuratedTracks() =>
    [
        new() { YouTubeVideoId = "dQw4w9WgXcQ", Title = "Never Gonna Give You Up (Karaoke)", Artist = "Rick Astley", Category = "80s Pop" },
        new() { YouTubeVideoId = "fJ9rUzIMcZQ", Title = "Bohemian Rhapsody (Karaoke)", Artist = "Queen", Category = "Rock Classics" },
        new() { YouTubeVideoId = "kJQP7kiw5Fk", Title = "Despacito (Karaoke)", Artist = "Luis Fonsi", Category = "Pop" },
        new() { YouTubeVideoId = "JGwWNGJdvx8", Title = "Shape of You (Karaoke)", Artist = "Ed Sheeran", Category = "Pop" },
        new() { YouTubeVideoId = "hT_nvWreIhg", Title = "Counting Stars (Karaoke)", Artist = "OneRepublic", Category = "Pop Rock" },
        new() { YouTubeVideoId = "YQHsXMglC9A", Title = "Hello (Karaoke)", Artist = "Adele", Category = "Ballad" }
    ];
}
