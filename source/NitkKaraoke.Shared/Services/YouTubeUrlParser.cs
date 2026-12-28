using System.Text.RegularExpressions;

namespace NitkKaraoke.Shared.Services;

/// <summary>
/// Extracts YouTube 11-character video IDs from URLs or raw IDs without hitting any external API.
/// </summary>
public static partial class YouTubeUrlParser
{
    [GeneratedRegex(@"^[A-Za-z0-9_-]{11}$")]
    private static partial Regex VideoIdRegex();

    [GeneratedRegex(@"(?:youtu\.be/|youtube\.com/(?:watch\?(?:.*&)?v=|embed/|shorts/|live/))([A-Za-z0-9_-]{11})", RegexOptions.IgnoreCase)]
    private static partial Regex YouTubeUrlRegex();

    /// <summary>
    /// Attempts to extract a valid 11-character YouTube video ID from a URL or raw ID string.
    /// </summary>
    public static bool TryExtractVideoId(string? input, out string videoId)
    {
        videoId = string.Empty;
        if (string.IsNullOrWhiteSpace(input))
        {
            return false;
        }

        var trimmed = input.Trim();
        if (VideoIdRegex().IsMatch(trimmed))
        {
            videoId = trimmed;
            return true;
        }

        var match = YouTubeUrlRegex().Match(trimmed);
        if (match.Success && match.Groups[1].Success)
        {
            videoId = match.Groups[1].Value;
            return true;
        }

        return false;
    }
}
