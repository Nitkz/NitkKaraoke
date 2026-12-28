using System.Net;
using System.Text;
using Microsoft.Extensions.Caching.Memory;
using NitkKaraoke.Services;
using NitkKaraoke.Shared.Services;
using Xunit;

namespace NitkKaraoke.Tests;

public class YouTubeUrlParserTests
{
    [Theory]
    [InlineData("https://www.youtube.com/watch?v=dQw4w9WgXcQ", "dQw4w9WgXcQ")]
    [InlineData("https://www.youtube.com/watch?feature=share&v=dQw4w9WgXcQ&t=42", "dQw4w9WgXcQ")]
    [InlineData("https://youtu.be/dQw4w9WgXcQ", "dQw4w9WgXcQ")]
    [InlineData("https://youtu.be/dQw4w9WgXcQ?t=15", "dQw4w9WgXcQ")]
    [InlineData("https://www.youtube.com/shorts/dQw4w9WgXcQ", "dQw4w9WgXcQ")]
    [InlineData("https://www.youtube.com/live/dQw4w9WgXcQ", "dQw4w9WgXcQ")]
    [InlineData("https://www.youtube.com/embed/dQw4w9WgXcQ", "dQw4w9WgXcQ")]
    [InlineData("dQw4w9WgXcQ", "dQw4w9WgXcQ")]
    [InlineData("  abc_123-XYZ  ", "abc_123-XYZ")]
    public void TryExtractVideoId_ValidInputs_ReturnsExpectedId(string input, string expectedId)
    {
        var ok = YouTubeUrlParser.TryExtractVideoId(input, out var videoId);

        Assert.True(ok);
        Assert.Equal(expectedId, videoId);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("short")]
    [InlineData("toolong123456")]
    [InlineData("https://example.com/watch?v=dQw4w9WgXcQ")]
    [InlineData("https://www.youtube.com/watch?v=bad")]
    public void TryExtractVideoId_InvalidInputs_ReturnsFalse(string? input)
    {
        var ok = YouTubeUrlParser.TryExtractVideoId(input, out var videoId);

        Assert.False(ok);
        Assert.Equal(string.Empty, videoId);
    }

    private sealed class CountingHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder)
        : HttpMessageHandler
    {
        public int CallCount { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            CallCount++;
            return Task.FromResult(responder(request));
        }
    }

    private sealed class StubHttpClientFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    [Fact]
    public async Task YouTubeMetaService_GetMetadataAsync_CachesResultAndAvoidsDuplicateHttpCalls()
    {
        const string json = """
            {
              "title": "Karaoke Hit Song",
              "author_name": "Karaoke Channel",
              "thumbnail_url": "https://i.ytimg.com/vi/dQw4w9WgXcQ/mqdefault.jpg"
            }
            """;

        var handler = new CountingHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        });

        using var cache = new MemoryCache(new MemoryCacheOptions());
        var service = new YouTubeMetaService(new StubHttpClientFactory(handler), cache);

        var first = await service.GetMetadataAsync("https://www.youtube.com/watch?v=dQw4w9WgXcQ");
        var second = await service.GetMetadataAsync("https://youtu.be/dQw4w9WgXcQ");
        var third = await service.GetMetadataAsync("dQw4w9WgXcQ");

        Assert.NotNull(first);
        Assert.Equal("dQw4w9WgXcQ", first.VideoId);
        Assert.Equal("Karaoke Hit Song", first.Title);
        Assert.Equal("Karaoke Channel", first.AuthorName);
        Assert.Same(first, second);
        Assert.Same(first, third);
        Assert.Equal(1, handler.CallCount);
    }

    [Fact]
    public async Task YouTubeMetaService_InvalidInputOrHttpError_ReturnsNullWithoutCaching()
    {
        var handler = new CountingHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound));
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var service = new YouTubeMetaService(new StubHttpClientFactory(handler), cache);

        var invalid = await service.GetMetadataAsync("not-a-valid-video");
        Assert.Null(invalid);
        Assert.Equal(0, handler.CallCount);

        var notFound = await service.GetMetadataAsync("dQw4w9WgXcQ");
        Assert.Null(notFound);
        Assert.Equal(1, handler.CallCount);
    }
}
