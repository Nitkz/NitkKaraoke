using Microsoft.AspNetCore.SignalR;
using NitkKaraoke.Services;

namespace NitkKaraoke.Hubs;

/// <summary>
/// Result returned to a phone or laptop caller after attempting to push a room code to a paired TV.
/// </summary>
public sealed record SendRoomToTvResult(bool Success, string? RoomCode = null, string? Error = null);

/// <summary>
/// SignalR Hub (/hubs/tv-pairing) for 6-digit Smart TV pairing and room handoff.
/// </summary>
public sealed class TvPairingHub(TvPairingService tvPairingService) : Hub
{
    /// <summary>
    /// Registers the calling TV browser and returns a fresh 6-digit pairing code with a 10-minute TTL.
    /// </summary>
    public Task<TvPairingCodeResult> RegisterTv()
    {
        var result = tvPairingService.CreatePairingCode(Context.ConnectionId);
        return Task.FromResult(result);
    }

    /// <summary>
    /// Validates and consumes a TV pairing code, then pushes the target room code to the waiting TV.
    /// </summary>
    public async Task<SendRoomToTvResult> SendRoomToTv(string pairingCode, string roomCode)
    {
        var (success, tvConnectionId, error) = tvPairingService.ResolveAndConsumeCode(pairingCode, roomCode);
        if (!success || string.IsNullOrWhiteSpace(tvConnectionId))
        {
            return new SendRoomToTvResult(false, null, error ?? "Unable to pair with TV.");
        }

        var normalizedRoom = roomCode.Trim().ToUpperInvariant();
        await Clients.Client(tvConnectionId).SendAsync("ReceiveRoomCode", normalizedRoom);

        return new SendRoomToTvResult(true, normalizedRoom, null);
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        tvPairingService.RemoveConnection(Context.ConnectionId);
        await base.OnDisconnectedAsync(exception);
    }
}
