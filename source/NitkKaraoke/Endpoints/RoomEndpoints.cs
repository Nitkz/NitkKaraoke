using NitkKaraoke.Services;

namespace NitkKaraoke.Endpoints;

public static class RoomEndpoints
{
    public static IEndpointRouteBuilder MapRoomEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/rooms/{code}", (string code, IRoomManager roomManager) =>
        {
            var room = roomManager.GetRoomSnapshot(code);
            return room is null
                ? Results.NotFound(new { error = $"Room {code.ToUpperInvariant()} not found." })
                : Results.Ok(room);
        }).RequireRateLimiting("api");

        return app;
    }
}
