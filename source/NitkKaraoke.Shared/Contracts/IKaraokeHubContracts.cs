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
    Task OnSeekCommand(double seconds);
    Task OnTempoCommand(double playbackRate);
    Task OnPlaybackProgress(double currentTime, double duration, double playbackRate);
    Task OnErrorMessage(string message);
    Task OnHostPinChanged();
    Task OnLibraryUpdated(RoomLibrarySnapshot library);
    Task OnReactionReceived(string stickerKey, string senderName);
    Task OnSfxTriggered(string sfxKey, string senderName, double volumeScale);
    Task OnSfxStopped();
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
    Task<RoomActionResult> EnqueueBatch(EnqueueBatchRequest request);
    Task<RoomActionResult> RemoveSong(string roomCode, string songId);
    Task<RoomActionResult> MoveSongUp(string roomCode, string songId);
    Task<RoomActionResult> PlayNow(string roomCode, string songId);
    Task<RoomActionResult> NextSong(string roomCode);
    Task<RoomActionResult> ClearQueue(string roomCode);
    Task<RoomActionResult> ToggleShuffle(string roomCode, bool enabled);
    Task<RoomActionResult> UndoLastAction(string roomCode);
    Task<RoomActionResult> UnlockHost(string roomCode, string pin);
    Task<RoomActionResult> SetHostPin(string roomCode, string? newPin);
    Task<RoomActionResult> SetPlaybackState(string roomCode, PlaybackState state);
    Task<RoomLibrarySnapshot> GetLibrary(string roomCode);
    Task<RoomLibrarySnapshot> ToggleFavorite(string roomCode, FavoriteTrack track);
    Task<RoomLibrarySnapshot> ClearHistory(string roomCode);
    Task SendVolumeCommand(string roomCode, int delta, bool isMuteToggle);
    Task SendSeekCommand(string roomCode, double seconds);
    Task SendTempoCommand(string roomCode, double playbackRate);
    Task SendPlaybackProgress(string roomCode, double currentTime, double duration, double playbackRate);
    Task SendHeartbeat(string roomCode);
    Task SendReaction(string roomCode, string stickerKey, string senderName);
    Task TriggerSfx(string roomCode, string sfxKey, string senderName, double volumeScale);
    Task StopAllSfx(string roomCode);
}
