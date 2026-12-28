using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Caching.Memory;
using NitkKaraoke.Shared.Models;
using NitkKaraoke.Shared.Services;

namespace NitkKaraoke.Services;

/// <summary>
/// Resolves YouTube video titles via public oEmbed with 24-hour memory caching (zero API quota).
/// </summary>
public sealed class YouTubeMetaService(
    IHttpClientFactory httpClientFactory,
    IMemoryCache cache)
{
    private static readonly TimeSpan CacheDuration = TimeSpan.FromHours(24);

    private sealed class OEmbedPayload
    {
        [JsonPropertyName("title")]
        public string? Title { get; set; }

        [JsonPropertyName("author_name")]
        public string? AuthorName { get; set; }

        [JsonPropertyName("thumbnail_url")]
        public string? ThumbnailUrl { get; set; }
    }

    public async Task<YouTubeMetaDto?> GetMetadataAsync(string input, CancellationToken cancellationToken = default)
    {
        if (!YouTubeUrlParser.TryExtractVideoId(input, out var videoId))
        {
            return null;
        }

        var cacheKey = $"yt:meta:{videoId}";
        if (cache.TryGetValue(cacheKey, out YouTubeMetaDto? cached))
        {
            return cached;
        }

        try
        {
            var client = httpClientFactory.CreateClient("youtube-oembed");
            var url = $"https://www.youtube.com/oembed?url=https://www.youtube.com/watch?v={videoId}&format=json";
            using var response = await client.GetAsync(url, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            var payload = await JsonSerializer.DeserializeAsync<OEmbedPayload>(stream, cancellationToken: cancellationToken);
            if (payload is null || string.IsNullOrWhiteSpace(payload.Title))
            {
                return null;
            }

            var meta = new YouTubeMetaDto
            {
                VideoId = videoId,
                Title = payload.Title.Trim(),
                AuthorName = payload.AuthorName?.Trim() ?? string.Empty,
                ThumbnailUrl = payload.ThumbnailUrl ?? $"https://i.ytimg.com/vi/{videoId}/mqdefault.jpg"
            };

            cache.Set(cacheKey, meta, CacheDuration);
            return meta;
        }
        catch
        {
            return null;
        }
    }
}
