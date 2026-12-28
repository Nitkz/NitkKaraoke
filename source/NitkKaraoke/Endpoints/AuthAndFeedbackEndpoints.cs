using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.DataProtection;
using NitkKaraoke.Data;

namespace NitkKaraoke.Endpoints;

public static class AuthAndFeedbackEndpoints
{
    private const string SessionCookieName = "nk_session";
    private const string ProtectorPurpose = "NitkKaraoke.AuthSession.v1";

    private static readonly HashSet<string> AllowedFeedbackCategories = new(StringComparer.OrdinalIgnoreCase)
    {
        "praise",
        "bug",
        "song",
        "idea",
        "other"
    };

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static WebApplication MapAuthAndFeedbackEndpoints(this WebApplication app)
    {
        app.MapPost("/api/auth/google", HandleGoogleSignInAsync)
            .RequireRateLimiting("api");

        app.MapGet("/api/me", HandleGetMeAsync)
            .RequireRateLimiting("api");

        app.MapPut("/api/me/rooms", HandleUpdateRoomsAsync)
            .RequireRateLimiting("api");

        app.MapPost("/api/auth/logout", HandleLogout);

        app.MapPost("/api/feedback", HandleSubmitFeedbackAsync)
            .RequireRateLimiting("api");

        return app;
    }

    private static async Task<IResult> HandleGoogleSignInAsync(
        GoogleAuthRequest request,
        HttpContext httpContext,
        IHttpClientFactory httpClientFactory,
        IConfiguration configuration,
        IDataProtectionProvider dataProtectionProvider,
        OptionalPersistenceService persistence,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.IdToken))
        {
            return Results.BadRequest(new { error = "Missing Google ID token." });
        }

        var client = httpClientFactory.CreateClient("google-auth");
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(8));

        GoogleTokenInfo? tokenInfo;
        try
        {
            var url = $"https://oauth2.googleapis.com/tokeninfo?id_token={Uri.EscapeDataString(request.IdToken.Trim())}";
            using var response = await client.GetAsync(url, timeoutCts.Token);
            if (!response.IsSuccessStatusCode)
            {
                return Results.Unauthorized();
            }

            tokenInfo = await response.Content.ReadFromJsonAsync<GoogleTokenInfo>(JsonOptions, timeoutCts.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return Results.StatusCode(StatusCodes.Status504GatewayTimeout);
        }
        catch
        {
            return Results.Unauthorized();
        }

        if (tokenInfo is null || string.IsNullOrWhiteSpace(tokenInfo.Sub) || string.IsNullOrWhiteSpace(tokenInfo.Email))
        {
            return Results.Unauthorized();
        }

        if (!string.Equals(tokenInfo.EmailVerified, "true", StringComparison.OrdinalIgnoreCase))
        {
            return Results.Unauthorized();
        }

        var configuredClientId = configuration["Google:ClientId"];
        if (!string.IsNullOrWhiteSpace(configuredClientId) &&
            !string.Equals(tokenInfo.Aud, configuredClientId.Trim(), StringComparison.Ordinal))
        {
            return Results.Unauthorized();
        }

        if (long.TryParse(tokenInfo.Exp, out var expUnix) &&
            DateTimeOffset.FromUnixTimeSeconds(expUnix) <= DateTimeOffset.UtcNow)
        {
            return Results.Unauthorized();
        }

        var displayName = string.IsNullOrWhiteSpace(tokenInfo.Name) ? tokenInfo.Email : tokenInfo.Name.Trim();
        var profile = await persistence.UpsertUserProfileAsync(
            tokenInfo.Sub,
            tokenInfo.Email.Trim(),
            displayName,
            tokenInfo.Picture,
            ct);

        var session = new SessionPayload(
            profile.Subject,
            profile.Email,
            profile.Name,
            profile.AvatarUrl,
            DateTimeOffset.UtcNow.AddDays(30).ToUnixTimeSeconds());

        var protector = dataProtectionProvider.CreateProtector(ProtectorPurpose);
        var protectedToken = protector.Protect(JsonSerializer.Serialize(session, JsonOptions));

        httpContext.Response.Cookies.Append(SessionCookieName, protectedToken, new CookieOptions
        {
            HttpOnly = true,
            IsEssential = true,
            SameSite = SameSiteMode.Lax,
            Secure = httpContext.Request.IsHttps,
            Path = "/",
            MaxAge = TimeSpan.FromDays(30)
        });

        return Results.Ok(new
        {
            authenticated = true,
            subject = profile.Subject,
            email = profile.Email,
            name = profile.Name,
            avatarUrl = profile.AvatarUrl,
            savedRooms = profile.SavedRooms
        });
    }

    private static async Task<IResult> HandleGetMeAsync(
        HttpContext httpContext,
        IDataProtectionProvider dataProtectionProvider,
        OptionalPersistenceService persistence,
        CancellationToken ct)
    {
        var session = TryReadSession(httpContext, dataProtectionProvider);
        if (session is null)
        {
            return Results.Ok(new { authenticated = false });
        }

        var profile = await persistence.GetUserProfileAsync(session.Sub, ct);

        return Results.Ok(new
        {
            authenticated = true,
            subject = session.Sub,
            email = profile?.Email ?? session.Email,
            name = profile?.Name ?? session.Name,
            avatarUrl = profile?.AvatarUrl ?? session.AvatarUrl,
            savedRooms = profile?.SavedRooms ?? Array.Empty<SavedRoomEntry>()
        });
    }

    private static async Task<IResult> HandleUpdateRoomsAsync(
        UpdateSavedRoomsRequest request,
        HttpContext httpContext,
        IDataProtectionProvider dataProtectionProvider,
        OptionalPersistenceService persistence,
        CancellationToken ct)
    {
        var session = TryReadSession(httpContext, dataProtectionProvider);
        if (session is null)
        {
            return Results.Unauthorized();
        }

        var rooms = request.Rooms ?? [];
        var saved = await persistence.UpdateSavedRoomsAsync(session.Sub, rooms, ct);
        return Results.Ok(new { savedRooms = saved });
    }

    private static IResult HandleLogout(HttpContext httpContext)
    {
        httpContext.Response.Cookies.Delete(SessionCookieName, new CookieOptions
        {
            HttpOnly = true,
            SameSite = SameSiteMode.Lax,
            Secure = httpContext.Request.IsHttps,
            Path = "/"
        });

        return Results.Ok(new { authenticated = false });
    }

    private static async Task<IResult> HandleSubmitFeedbackAsync(
        FeedbackRequest request,
        HttpContext httpContext,
        IDataProtectionProvider dataProtectionProvider,
        OptionalPersistenceService persistence,
        CancellationToken ct)
    {
        var category = request.Category?.Trim().ToLowerInvariant() ?? string.Empty;
        if (!AllowedFeedbackCategories.Contains(category))
        {
            return Results.BadRequest(new
            {
                error = "Invalid feedback category. Allowed values: praise, bug, song, idea, other."
            });
        }

        var message = request.Message?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(message))
        {
            return Results.BadRequest(new { error = "Feedback message is required." });
        }

        if (message.Length > 2000)
        {
            return Results.BadRequest(new { error = "Feedback message must be 2000 characters or fewer." });
        }

        var roomCode = string.IsNullOrWhiteSpace(request.RoomCode)
            ? null
            : request.RoomCode.Trim().ToUpperInvariant();
        if (roomCode is { Length: > 16 })
        {
            roomCode = roomCode[..16];
        }

        var session = TryReadSession(httpContext, dataProtectionProvider);

        await persistence.SaveFeedbackAsync(category, message, roomCode, session?.Email, ct);

        return Results.Ok(new { success = true });
    }

    private static SessionPayload? TryReadSession(HttpContext httpContext, IDataProtectionProvider dataProtectionProvider)
    {
        if (!httpContext.Request.Cookies.TryGetValue(SessionCookieName, out var token) ||
            string.IsNullOrWhiteSpace(token))
        {
            return null;
        }

        try
        {
            var protector = dataProtectionProvider.CreateProtector(ProtectorPurpose);
            var json = protector.Unprotect(token);
            var payload = JsonSerializer.Deserialize<SessionPayload>(json, JsonOptions);

            if (payload is null ||
                string.IsNullOrWhiteSpace(payload.Sub) ||
                DateTimeOffset.FromUnixTimeSeconds(payload.Exp) <= DateTimeOffset.UtcNow)
            {
                return null;
            }

            return payload;
        }
        catch
        {
            return null;
        }
    }

    public sealed record GoogleAuthRequest(string IdToken);

    public sealed record UpdateSavedRoomsRequest(IReadOnlyList<SavedRoomEntry>? Rooms);

    public sealed record FeedbackRequest(string? Category, string? Message, string? RoomCode);

    private sealed record SessionPayload(
        string Sub,
        string Email,
        string Name,
        string? AvatarUrl,
        long Exp);

    private sealed class GoogleTokenInfo
    {
        [JsonPropertyName("sub")]
        public string? Sub { get; set; }

        [JsonPropertyName("email")]
        public string? Email { get; set; }

        [JsonPropertyName("email_verified")]
        public string? EmailVerified { get; set; }

        [JsonPropertyName("name")]
        public string? Name { get; set; }

        [JsonPropertyName("picture")]
        public string? Picture { get; set; }

        [JsonPropertyName("aud")]
        public string? Aud { get; set; }

        [JsonPropertyName("exp")]
        public string? Exp { get; set; }
    }
}
