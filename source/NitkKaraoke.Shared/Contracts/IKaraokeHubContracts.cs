using NitkKaraoke.Shared.Enums;
using NitkKaraoke.Shared.Models;

namespace NitkKaraoke.Shared.Contracts;

/// <summary>
/// Client-side SignalR callbacks pushed by the KaraokeHub.
/// </summary>
public interface IKaraokeClient
{
    Task OnRoomUpdated(KaraokeRoomInfo room);
    Task OnPlaybackCommand(string command);
    Task OnVolumeCommand(int deltaOrPercent, bool isMuteToggle);
    Task OnErrorMessage(string message);
}

/// <summary>
/// Server-side SignalR Hub contract for karaoke room management and queue sync.
/// </summary>
public interface IKaraokeHub
{
    Task<RoomActionResult> CreateRoom(CreateRoomRequest request);
    Task<RoomActionResult> JoinRoom(JoinRoomRequest request);
    Task<RoomActionResult> LeaveRoom(string roomCode);
    Task<RoomActionResult> EnqueueSong(EnqueueSongRequest request);
    Task<RoomActionResult> RemoveSong(string roomCode, string songId);
    Task<RoomActionResult> MoveSongUp(string roomCode, string songId);
    Task<RoomActionResult> NextSong(string roomCode);
    Task<RoomActionResult> SetPlaybackState(string roomCode, PlaybackState state);
    Task SendVolumeCommand(string roomCode, int delta, bool isMuteToggle);
    Task SendHeartbeat(string roomCode);
}
