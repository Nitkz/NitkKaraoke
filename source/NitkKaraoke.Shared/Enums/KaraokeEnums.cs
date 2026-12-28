namespace NitkKaraoke.Shared.Enums;

/// <summary>
/// Role of a participant connected to a karaoke room.
/// </summary>
public enum RoomRole
{
    Screen = 0,
    Remote = 1
}

/// <summary>
/// Current playback state of the host TV/PC YouTube player.
/// </summary>
public enum PlaybackState
{
    Idle = 0,
    Playing = 1,
    Paused = 2
}
