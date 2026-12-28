using Microsoft.AspNetCore.SignalR;
using NitkKaraoke.Services;
using NitkKaraoke.Shared.Contracts;
using NitkKaraoke.Shared.Enums;
using NitkKaraoke.Shared.Models;
using NitkKaraoke.Shared.Services;

namespace NitkKaraoke.Hubs;

/// <summary>
/// SignalR Hub for real-time synchronization between TV/PC screen and mobile remotes.
/// </summary>
public sealed class KaraokeHub(IRoomManager roomManager, RoomLibraryTracker libraryTracker, PersistentSearchCache searchCache) : Hub<IKaraokeClient>, IKaraokeHub
{
    private static string GroupName(string roomCode) => $"room:{roomCode.Trim().ToUpperInvariant()}";

    private static int ActiveMembers(KaraokeRoomInfo room) =>
        (room.HasHostScreen ? 1 : 0) + room.ConnectedRemotesCount;

    private async Task BroadcastRoomAndLibraryAsync(KaraokeRoomInfo room, bool checkSongStarted = false, string? previousSongId = null)
    {
        var group = GroupName(room.RoomCode);
        await Clients.Group(group).OnRoomUpdated(room);

        if (checkSongStarted && room.CurrentSong is not null && room.CurrentSong.Id != previousSongId)
        {
            var lib = libraryTracker.RecordSongPlayed(room.RoomCode, room.CurrentSong, ActiveMembers(room));
            await Clients.Group(group).OnLibraryUpdated(lib);
        }
        else
        {
            var lib = libraryTracker.UpdateActiveMembers(room.RoomCode, ActiveMembers(room));
            await Clients.Group(group).OnLibraryUpdated(lib);
        }
    }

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
            await BroadcastRoomAndLibraryAsync(result.Room);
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
            await BroadcastRoomAndLibraryAsync(result.Room);
        }
        return result;
    }

    public async Task<RoomActionResult> EnqueueSong(EnqueueSongRequest request)
    {
        if (YouTubeUrlParser.TryExtractVideoId(request.YouTubeInput, out var videoId) &&
            searchCache.IsVideoBlocked(videoId))
        {
            return RoomActionResult.Fail("This video cannot be played in embedded players (Error 150). Please choose another version.");
        }

        var prevId = roomManager.GetRoomSnapshot(request.RoomCode)?.CurrentSong?.Id;
        var result = await roomManager.EnqueueSongAsync(Context.ConnectionId, request);
        if (result.Success && result.Room is not null)
        {
            await BroadcastRoomAndLibraryAsync(result.Room, checkSongStarted: true, previousSongId: prevId);
        }
        return result;
    }

    public async Task<RoomActionResult> EnqueueBatch(EnqueueBatchRequest request)
    {
        var prevId = roomManager.GetRoomSnapshot(request.RoomCode)?.CurrentSong?.Id;
        var result = await roomManager.EnqueueBatchAsync(Context.ConnectionId, request);
        if (result.Success && result.Room is not null)
        {
            await BroadcastRoomAndLibraryAsync(result.Room, checkSongStarted: true, previousSongId: prevId);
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

    public async Task<RoomActionResult> PlayNow(string roomCode, string songId)
    {
        var prevId = roomManager.GetRoomSnapshot(roomCode)?.CurrentSong?.Id;
        var result = await roomManager.PlayNowAsync(Context.ConnectionId, roomCode, songId);
        if (result.Success && result.Room is not null)
        {
            await BroadcastRoomAndLibraryAsync(result.Room, checkSongStarted: true, previousSongId: prevId);
        }
        return result;
    }

    public async Task<RoomActionResult> NextSong(string roomCode)
    {
        var prevId = roomManager.GetRoomSnapshot(roomCode)?.CurrentSong?.Id;
        var result = await roomManager.NextSongAsync(Context.ConnectionId, roomCode);
        if (result.Success && result.Room is not null)
        {
            await BroadcastRoomAndLibraryAsync(result.Room, checkSongStarted: true, previousSongId: prevId);
        }
        return result;
    }

    public async Task<RoomActionResult> ClearQueue(string roomCode)
    {
        var result = await roomManager.ClearQueueAsync(Context.ConnectionId, roomCode);
        if (result.Success && result.Room is not null)
        {
            await Clients.Group(GroupName(result.Room.RoomCode)).OnRoomUpdated(result.Room);
        }
        return result;
    }

    public async Task<RoomActionResult> ToggleShuffle(string roomCode, bool enabled)
    {
        var result = await roomManager.ToggleShuffleAsync(Context.ConnectionId, roomCode, enabled);
        if (result.Success && result.Room is not null)
        {
            await Clients.Group(GroupName(result.Room.RoomCode)).OnRoomUpdated(result.Room);
        }
        return result;
    }

    public async Task<RoomActionResult> UndoLastAction(string roomCode)
    {
        var result = await roomManager.UndoLastActionAsync(Context.ConnectionId, roomCode);
        if (result.Success && result.Room is not null)
        {
            await Clients.Group(GroupName(result.Room.RoomCode)).OnRoomUpdated(result.Room);
        }
        return result;
    }

    public Task<RoomActionResult> UnlockHost(string roomCode, string pin) =>
        roomManager.UnlockHostAsync(Context.ConnectionId, roomCode, pin);

    public async Task<RoomActionResult> SetHostPin(string roomCode, string? newPin)
    {
        var result = await roomManager.SetHostPinAsync(Context.ConnectionId, roomCode, newPin);
        if (result.Success && result.Room is not null)
        {
            var group = GroupName(result.Room.RoomCode);
            await Clients.Group(group).OnRoomUpdated(result.Room);
            await Clients.Group(group).OnHostPinChanged();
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

    public Task<RoomLibrarySnapshot> GetLibrary(string roomCode) =>
        Task.FromResult(libraryTracker.GetSnapshot(roomCode));

    public async Task<RoomLibrarySnapshot> ToggleFavorite(string roomCode, FavoriteTrack track)
    {
        var snapshot = libraryTracker.ToggleFavorite(roomCode, track);
        await Clients.Group(GroupName(roomCode)).OnLibraryUpdated(snapshot);
        return snapshot;
    }

    public async Task<RoomLibrarySnapshot> ClearHistory(string roomCode)
    {
        var snapshot = libraryTracker.ClearHistory(roomCode);
        await Clients.Group(GroupName(roomCode)).OnLibraryUpdated(snapshot);
        return snapshot;
    }

    public async Task SendVolumeCommand(string roomCode, int delta, bool isMuteToggle)
    {
        roomManager.TouchRoom(roomCode);
        await Clients.Group(GroupName(roomCode)).OnVolumeCommand(delta, isMuteToggle);
    }

    public async Task SendSeekCommand(string roomCode, double seconds)
    {
        roomManager.TouchRoom(roomCode);
        await Clients.Group(GroupName(roomCode)).OnSeekCommand(Math.Max(0, seconds));
    }

    public async Task SendTempoCommand(string roomCode, double playbackRate)
    {
        roomManager.TouchRoom(roomCode);
        await Clients.Group(GroupName(roomCode)).OnTempoCommand(Math.Clamp(playbackRate, 0.5, 2.0));
    }

    public async Task SendPlaybackProgress(string roomCode, double currentTime, double duration, double playbackRate)
    {
        await Clients.OthersInGroup(GroupName(roomCode)).OnPlaybackProgress(
            Math.Max(0, currentTime),
            Math.Max(0, duration),
            Math.Clamp(playbackRate, 0.5, 2.0));
    }

    public Task SendHeartbeat(string roomCode)
    {
        roomManager.TouchRoom(roomCode);
        return Task.CompletedTask;
    }

    public async Task SendReaction(string roomCode, string stickerKey, string senderName)
    {
        roomManager.TouchRoom(roomCode);
        var cleanKey = string.IsNullOrWhiteSpace(stickerKey) ? "heart" : stickerKey.Trim();
        var cleanSender = string.IsNullOrWhiteSpace(senderName) ? "Guest" : senderName.Trim();
        await Clients.Group(GroupName(roomCode)).OnReactionReceived(cleanKey, cleanSender);
    }

    public async Task TriggerSfx(string roomCode, string sfxKey, string senderName, double volumeScale)
    {
        roomManager.TouchRoom(roomCode);
        var cleanKey = string.IsNullOrWhiteSpace(sfxKey) ? "applause" : sfxKey.Trim();
        var cleanSender = string.IsNullOrWhiteSpace(senderName) ? "DJ" : senderName.Trim();
        var clampedScale = Math.Clamp(volumeScale, 0.0, 1.5);
        await Clients.Group(GroupName(roomCode)).OnSfxTriggered(cleanKey, cleanSender, clampedScale);
    }

    public async Task StopAllSfx(string roomCode)
    {
        roomManager.TouchRoom(roomCode);
        await Clients.Group(GroupName(roomCode)).OnSfxStopped();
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
