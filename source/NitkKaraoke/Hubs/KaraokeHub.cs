using Microsoft.AspNetCore.SignalR;
using NitkKaraoke.Services;
using NitkKaraoke.Shared.Contracts;
using NitkKaraoke.Shared.Enums;
using NitkKaraoke.Shared.Models;

namespace NitkKaraoke.Hubs;

/// <summary>
/// SignalR Hub for real-time synchronization between TV/PC screen and mobile remotes.
/// </summary>
public sealed class KaraokeHub(IRoomManager roomManager) : Hub<IKaraokeClient>, IKaraokeHub
{
    private static string GroupName(string roomCode) => $"room:{roomCode.Trim().ToUpperInvariant()}";

    public async Task<RoomActionResult> CreateRoom(CreateRoomRequest request)
    {
        var result = await roomManager.CreateRoomAsync(Context.ConnectionId, request);
        if (result.Success && result.Room is not null)
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, GroupName(result.Room.RoomCode));
            await Clients.Caller.OnRoomUpdated(result.Room);
        }
        return result;
    }

    public async Task<RoomActionResult> JoinRoom(JoinRoomRequest request)
    {
        var result = await roomManager.JoinRoomAsync(Context.ConnectionId, request);
        if (result.Success && result.Room is not null)
        {
            var group = GroupName(result.Room.RoomCode);
            await Groups.AddToGroupAsync(Context.ConnectionId, group);
            await Clients.Group(group).OnRoomUpdated(result.Room);
        }
        return result;
    }

    public async Task<RoomActionResult> LeaveRoom(string roomCode)
    {
        var result = await roomManager.LeaveRoomAsync(Context.ConnectionId, roomCode);
        var group = GroupName(roomCode);
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, group);

        if (result.Success && result.Room is not null)
        {
            await Clients.Group(group).OnRoomUpdated(result.Room);
        }
        return result;
    }

    public async Task<RoomActionResult> EnqueueSong(EnqueueSongRequest request)
    {
        var result = await roomManager.EnqueueSongAsync(Context.ConnectionId, request);
        if (result.Success && result.Room is not null)
        {
            await Clients.Group(GroupName(result.Room.RoomCode)).OnRoomUpdated(result.Room);
        }
        return result;
    }

    public async Task<RoomActionResult> RemoveSong(string roomCode, string songId)
    {
        var result = await roomManager.RemoveSongAsync(Context.ConnectionId, roomCode, songId);
        if (result.Success && result.Room is not null)
        {
            await Clients.Group(GroupName(result.Room.RoomCode)).OnRoomUpdated(result.Room);
        }
        return result;
    }

    public async Task<RoomActionResult> MoveSongUp(string roomCode, string songId)
    {
        var result = await roomManager.MoveSongUpAsync(Context.ConnectionId, roomCode, songId);
        if (result.Success && result.Room is not null)
        {
            await Clients.Group(GroupName(result.Room.RoomCode)).OnRoomUpdated(result.Room);
        }
        return result;
    }

    public async Task<RoomActionResult> NextSong(string roomCode)
    {
        var result = await roomManager.NextSongAsync(Context.ConnectionId, roomCode);
        if (result.Success && result.Room is not null)
        {
            await Clients.Group(GroupName(result.Room.RoomCode)).OnRoomUpdated(result.Room);
        }
        return result;
    }

    public async Task<RoomActionResult> SetPlaybackState(string roomCode, PlaybackState state)
    {
        var result = await roomManager.SetPlaybackStateAsync(Context.ConnectionId, roomCode, state);
        if (result.Success && result.Room is not null)
        {
            var group = GroupName(result.Room.RoomCode);
            await Clients.Group(group).OnRoomUpdated(result.Room);
            await Clients.Group(group).OnPlaybackCommand(state.ToString());
        }
        return result;
    }

    public async Task SendVolumeCommand(string roomCode, int delta, bool isMuteToggle)
    {
        roomManager.TouchRoom(roomCode);
        await Clients.Group(GroupName(roomCode)).OnVolumeCommand(delta, isMuteToggle);
    }

    public Task SendHeartbeat(string roomCode)
    {
        roomManager.TouchRoom(roomCode);
        return Task.CompletedTask;
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        var result = await roomManager.HandleDisconnectAsync(Context.ConnectionId);
        if (result.Success && result.Room is not null)
        {
            await Clients.Group(GroupName(result.Room.RoomCode)).OnRoomUpdated(result.Room);
        }

        await base.OnDisconnectedAsync(exception);
    }
}
