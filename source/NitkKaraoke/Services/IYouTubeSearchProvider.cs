using NitkKaraoke.Shared.Models;

namespace NitkKaraoke.Services;

/// <summary>
/// Result returned by an individual <see cref="IYouTubeSearchProvider"/> implementation.
/// </summary>
public sealed class YouTubeSearchProviderResult
{
    public List<YouTubeSearchItem> Items { get; set; } = [];
    public string? ContinuationToken { get; set; }
    public int HiddenCount { get; set; }
}

/// <summary>
/// Pluggable provider for external YouTube video search (Official Data API v3, Innertube fallback, etc.).
/// </summary>
public interface IYouTubeSearchProvider
{
    /// <summary>
    /// Short identifier of this provider (e.g. "youtube-api" or "innertube").
    /// </summary>
    string Name { get; }

    /// <summary>
    /// Searches YouTube for the given query and optional continuation token.
    /// Returns <c>null</c> if the provider is unconfigured, quota-exhausted, or failed.
    /// </summary>
    Task<YouTubeSearchProviderResult?> SearchAsync(
        string effectiveQuery,
        string? continuationToken,
        CancellationToken ct = default);
}
