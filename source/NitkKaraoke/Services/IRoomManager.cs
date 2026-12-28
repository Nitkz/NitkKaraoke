using NitkKaraoke.Shared.Enums;
using NitkKaraoke.Shared.Models;

namespace NitkKaraoke.Services;

/// <summary>
/// Thread-safe karaoke room state manager.
/// </summary>
public interface IRoomManager
{
    Task<RoomActionResult> CreateRoomAsync(string connectionId, CreateRoomRequest request);
    Task<RoomActionResult> JoinRoomAsync(string connectionId, JoinRoomRequest request);
    Task<RoomActionResult> LeaveRoomAsync(string connectionId, string roomCode);
    Task<RoomActionResult> HandleDisconnectAsync(string connectionId);
    Task<RoomActionResult> EnqueueSongAsync(string connectionId, EnqueueSongRequest request);
    Task<RoomActionResult> EnqueueBatchAsync(string connectionId, EnqueueBatchRequest request);
    Task<RoomActionResult> RemoveSongAsync(string connectionId, string roomCode, string songId);
    Task<RoomActionResult> MoveSongUpAsync(string connectionId, string roomCode, string songId);
    Task<RoomActionResult> PlayNowAsync(string connectionId, string roomCode, string songId);
    Task<RoomActionResult> NextSongAsync(string connectionId, string roomCode);
    Task<RoomActionResult> ClearQueueAsync(string connectionId, string roomCode);
    Task<RoomActionResult> ToggleShuffleAsync(string connectionId, string roomCode, bool enabled);
    Task<RoomActionResult> UndoLastActionAsync(string connectionId, string roomCode);
    Task<RoomActionResult> UnlockHostAsync(string connectionId, string roomCode, string pin);
    Task<RoomActionResult> SetHostPinAsync(string connectionId, string roomCode, string? newPin);
    Task<RoomActionResult> SetPlaybackStateAsync(string connectionId, string roomCode, PlaybackState state);
    void TouchRoom(string roomCode);
    KaraokeRoomInfo? GetRoomSnapshot(string roomCode);
    int CleanupExpiredRooms(TimeSpan maxIdleAge);
    int ActiveRoomCount { get; }
}
