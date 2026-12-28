using NitkKaraoke.Shared.Contracts;
using NitkKaraoke.Shared.Enums;
using NitkKaraoke.Shared.Models;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.SignalR.Client;

namespace NitkKaraoke.Client.Services;

/// <summary>
/// Manages SignalR connection, room state, and playback commands for Blazor WebAssembly clients.
/// </summary>
public sealed class KaraokeClientService : IAsyncDisposable
{
    private readonly NavigationManager _navigationManager;
    private HubConnection? _hubConnection;
    private Timer? _heartbeatTimer;
    private JoinRoomRequest? _lastJoinRequest;

    public KaraokeRoomInfo? CurrentRoom { get; private set; }
    public RoomLibrarySnapshot? CurrentLibrary { get; private set; }
    public string? HostKey { get; private set; }
    public bool IsHostUnlocked { get; private set; }
    public HubConnectionState ConnectionState => _hubConnection?.State ?? HubConnectionState.Disconnected;
    public bool IsConnected => _hubConnection?.State == HubConnectionState.Connected;

    public event Action<KaraokeRoomInfo>? OnRoomUpdated;
    public event Action<RoomLibrarySnapshot>? OnLibraryUpdated;
    public event Action<string>? OnPlaybackCommand;
    public event Action<int, bool>? OnVolumeCommand;
    public event Action<double>? OnSeekCommand;
    public event Action<double>? OnTempoCommand;
    public event Action<double, double, double>? OnPlaybackProgress;
    public event Action<string>? OnError;
    public event Action? OnHostPinChanged;
    public event Action<string, string>? OnReactionReceived;
    public event Action<string, string, double>? OnSfxTriggered;
    public event Action? OnSfxStopped;
    public event Action<HubConnectionState>? OnConnectionStateChanged;

    public KaraokeClientService(NavigationManager navigationManager)
    {
        _navigationManager = navigationManager;
    }

    public async Task EnsureConnectedAsync()
    {
        if (_hubConnection is { State: HubConnectionState.Connected })
        {
            return;
        }

        if (_hubConnection is null)
        {
            var hubUrl = _navigationManager.ToAbsoluteUri("/hubs/karaoke");
            _hubConnection = new HubConnectionBuilder()
                .WithUrl(hubUrl)
                .WithAutomaticReconnect()
                .Build();

            _hubConnection.On<KaraokeRoomInfo>(nameof(IKaraokeClient.OnRoomUpdated), room =>
            {
                CurrentRoom = room;
                OnRoomUpdated?.Invoke(room);
            });

            _hubConnection.On<string>(nameof(IKaraokeClient.OnPlaybackCommand), command =>
            {
                OnPlaybackCommand?.Invoke(command);
            });

            _hubConnection.On<int, bool>(nameof(IKaraokeClient.OnVolumeCommand), (delta, isMuteToggle) =>
            {
                OnVolumeCommand?.Invoke(delta, isMuteToggle);
            });

            _hubConnection.On<double>(nameof(IKaraokeClient.OnSeekCommand), seconds =>
            {
                OnSeekCommand?.Invoke(seconds);
            });

            _hubConnection.On<double>(nameof(IKaraokeClient.OnTempoCommand), playbackRate =>
            {
                OnTempoCommand?.Invoke(playbackRate);
            });

            _hubConnection.On<double, double, double>(nameof(IKaraokeClient.OnPlaybackProgress), (currentTime, duration, playbackRate) =>
            {
                OnPlaybackProgress?.Invoke(currentTime, duration, playbackRate);
            });

            _hubConnection.On<string>(nameof(IKaraokeClient.OnErrorMessage), msg =>
            {
                OnError?.Invoke(msg);
            });

            _hubConnection.On("OnHostPinChanged", () =>
            {
                IsHostUnlocked = false;
                OnHostPinChanged?.Invoke();
            });

            _hubConnection.On<RoomLibrarySnapshot>(nameof(IKaraokeClient.OnLibraryUpdated), library =>
            {
                CurrentLibrary = library;
                OnLibraryUpdated?.Invoke(library);
            });

            _hubConnection.On<string, string>(nameof(IKaraokeClient.OnReactionReceived), (stickerKey, senderName) =>
            {
                OnReactionReceived?.Invoke(stickerKey, senderName);
            });

            _hubConnection.On<string, string, double>(nameof(IKaraokeClient.OnSfxTriggered), (sfxKey, senderName, volumeScale) =>
            {
                OnSfxTriggered?.Invoke(sfxKey, senderName, volumeScale);
            });

            _hubConnection.On(nameof(IKaraokeClient.OnSfxStopped), () =>
            {
                OnSfxStopped?.Invoke();
            });

            _hubConnection.Reconnecting += _ =>
            {
                OnConnectionStateChanged?.Invoke(HubConnectionState.Reconnecting);
                return Task.CompletedTask;
            };

            _hubConnection.Reconnected += async _ =>
            {
                OnConnectionStateChanged?.Invoke(HubConnectionState.Connected);
                if (_lastJoinRequest is not null)
                {
                    try
                    {
                        var res = await _hubConnection.InvokeAsync<RoomActionResult>(
                            nameof(IKaraokeHub.JoinRoom), _lastJoinRequest);
                        if (res.Success && res.Room is not null)
                        {
                            CurrentRoom = res.Room;
                            OnRoomUpdated?.Invoke(res.Room);
                        }
                    }
                    catch
                    {
                        // Ignore transient rejoin errors
                    }
                }
            };

            _hubConnection.Closed += _ =>
            {
                OnConnectionStateChanged?.Invoke(HubConnectionState.Disconnected);
                return Task.CompletedTask;
            };
        }

        if (_hubConnection.State == HubConnectionState.Disconnected)
        {
            await _hubConnection.StartAsync();
            OnConnectionStateChanged?.Invoke(_hubConnection.State);
        }
    }

    public async Task<RoomActionResult> CreateRoomAsync(string? pin = null)
    {
        await EnsureConnectedAsync();
        var result = await _hubConnection!.InvokeAsync<RoomActionResult>(
            nameof(IKaraokeHub.CreateRoom),
            new CreateRoomRequest { Pin = pin });

        if (result.Success && result.Room is not null)
        {
            CurrentRoom = result.Room;
            HostKey = result.HostKey;
            IsHostUnlocked = result.IsHostUnlocked ?? true;
            _lastJoinRequest = new JoinRoomRequest
            {
                RoomCode = result.Room.RoomCode,
                Role = RoomRole.Screen,
                HostKey = result.HostKey
            };
            StartHeartbeat(result.Room.RoomCode);
        }
        return result;
    }

    public async Task<RoomActionResult> JoinRoomAsync(JoinRoomRequest request)
    {
        await EnsureConnectedAsync();
        var result = await _hubConnection!.InvokeAsync<RoomActionResult>(
            nameof(IKaraokeHub.JoinRoom),
            request);

        if (result.Success && result.Room is not null)
        {
            CurrentRoom = result.Room;
            if (!string.IsNullOrEmpty(result.HostKey))
            {
                HostKey = result.HostKey;
            }
            IsHostUnlocked = result.IsHostUnlocked ?? (request.Role == RoomRole.Screen);

            _lastJoinRequest = new JoinRoomRequest
            {
                RoomCode = result.Room.RoomCode,
                Role = request.Role,
                Pin = request.Pin,
                HostKey = HostKey,
                DisplayName = request.DisplayName
            };
            StartHeartbeat(result.Room.RoomCode);
        }
        return result;
    }

    public async Task<RoomActionResult> EnqueueSongAsync(EnqueueSongRequest request)
    {
        await EnsureConnectedAsync();
        return await _hubConnection!.InvokeAsync<RoomActionResult>(
            nameof(IKaraokeHub.EnqueueSong),
            request);
    }

    public async Task<RoomActionResult> RemoveSongAsync(string roomCode, string songId)
    {
        await EnsureConnectedAsync();
        return await _hubConnection!.InvokeAsync<RoomActionResult>(
            nameof(IKaraokeHub.RemoveSong),
            roomCode, songId);
    }

    public async Task<RoomActionResult> MoveSongUpAsync(string roomCode, string songId)
    {
        await EnsureConnectedAsync();
        return await _hubConnection!.InvokeAsync<RoomActionResult>(
            nameof(IKaraokeHub.MoveSongUp),
            roomCode, songId);
    }

    public async Task<RoomActionResult> NextSongAsync(string roomCode)
    {
        await EnsureConnectedAsync();
        return await _hubConnection!.InvokeAsync<RoomActionResult>(
            nameof(IKaraokeHub.NextSong),
            roomCode);
    }

    public async Task<RoomActionResult> SetPlaybackStateAsync(string roomCode, PlaybackState state)
    {
        await EnsureConnectedAsync();
        return await _hubConnection!.InvokeAsync<RoomActionResult>(
            nameof(IKaraokeHub.SetPlaybackState),
            roomCode, state);
    }

    public async Task SendVolumeCommandAsync(string roomCode, int delta, bool isMuteToggle)
    {
        await EnsureConnectedAsync();
        await _hubConnection!.InvokeAsync(
            nameof(IKaraokeHub.SendVolumeCommand),
            roomCode, delta, isMuteToggle);
    }

    public async Task<RoomActionResult> EnqueueBatchAsync(EnqueueBatchRequest request)
    {
        await EnsureConnectedAsync();
        return await _hubConnection!.InvokeAsync<RoomActionResult>(
            "EnqueueBatch",
            request);
    }

    public async Task<RoomActionResult> PlayNowAsync(string roomCode, string songId)
    {
        await EnsureConnectedAsync();
        return await _hubConnection!.InvokeAsync<RoomActionResult>(
            "PlayNow",
            roomCode, songId);
    }

    public async Task<RoomActionResult> ClearQueueAsync(string roomCode)
    {
        await EnsureConnectedAsync();
        return await _hubConnection!.InvokeAsync<RoomActionResult>(
            "ClearQueue",
            roomCode);
    }

    public async Task<RoomActionResult> ToggleShuffleAsync(string roomCode, bool enabled)
    {
        await EnsureConnectedAsync();
        return await _hubConnection!.InvokeAsync<RoomActionResult>(
            "ToggleShuffle",
            roomCode, enabled);
    }

    public async Task<RoomActionResult> UndoLastActionAsync(string roomCode)
    {
        await EnsureConnectedAsync();
        return await _hubConnection!.InvokeAsync<RoomActionResult>(
            "UndoLastAction",
            roomCode);
    }

    public async Task<RoomActionResult> UnlockHostAsync(string roomCode, string pin)
    {
        await EnsureConnectedAsync();
        var result = await _hubConnection!.InvokeAsync<RoomActionResult>(
            "UnlockHost",
            roomCode, pin);

        if (result.Success)
        {
            IsHostUnlocked = result.IsHostUnlocked ?? true;
        }
        return result;
    }

    public async Task<RoomActionResult> SetHostPinAsync(string roomCode, string? newPin)
    {
        await EnsureConnectedAsync();
        return await _hubConnection!.InvokeAsync<RoomActionResult>(
            "SetHostPin",
            roomCode, newPin);
    }

    public async Task<RoomLibrarySnapshot> GetLibraryAsync(string roomCode)
    {
        await EnsureConnectedAsync();
        var lib = await _hubConnection!.InvokeAsync<RoomLibrarySnapshot>(
            nameof(IKaraokeHub.GetLibrary),
            roomCode);
        CurrentLibrary = lib;
        OnLibraryUpdated?.Invoke(lib);
        return lib;
    }

    public async Task<RoomLibrarySnapshot> ToggleFavoriteAsync(string roomCode, FavoriteTrack track)
    {
        await EnsureConnectedAsync();
        var lib = await _hubConnection!.InvokeAsync<RoomLibrarySnapshot>(
            nameof(IKaraokeHub.ToggleFavorite),
            roomCode, track);
        CurrentLibrary = lib;
        return lib;
    }

    public async Task<RoomLibrarySnapshot> ClearHistoryAsync(string roomCode)
    {
        await EnsureConnectedAsync();
        var lib = await _hubConnection!.InvokeAsync<RoomLibrarySnapshot>(
            nameof(IKaraokeHub.ClearHistory),
            roomCode);
        CurrentLibrary = lib;
        return lib;
    }

    public async Task SendReactionAsync(string roomCode, string stickerKey, string senderName)
    {
        if (_hubConnection?.State == HubConnectionState.Connected)
        {
            await _hubConnection.InvokeAsync(nameof(IKaraokeHub.SendReaction), roomCode, stickerKey, senderName);
        }
    }

    public async Task TriggerSfxAsync(string roomCode, string sfxKey, string senderName, double volumeScale = 1.0)
    {
        if (_hubConnection?.State == HubConnectionState.Connected)
        {
            await _hubConnection.InvokeAsync(nameof(IKaraokeHub.TriggerSfx), roomCode, sfxKey, senderName, volumeScale);
        }
    }

    public async Task StopAllSfxAsync(string roomCode)
    {
        if (_hubConnection?.State == HubConnectionState.Connected)
        {
            await _hubConnection.InvokeAsync(nameof(IKaraokeHub.StopAllSfx), roomCode);
        }
    }

    public async Task SendSeekCommandAsync(string roomCode, double seconds)
    {
        if (_hubConnection?.State == HubConnectionState.Connected)
        {
            await _hubConnection.InvokeAsync(nameof(IKaraokeHub.SendSeekCommand), roomCode, seconds);
        }
    }

    public async Task SendTempoCommandAsync(string roomCode, double playbackRate)
    {
        if (_hubConnection?.State == HubConnectionState.Connected)
        {
            await _hubConnection.InvokeAsync(nameof(IKaraokeHub.SendTempoCommand), roomCode, playbackRate);
        }
    }

    public async Task SendPlaybackProgressAsync(string roomCode, double currentTime, double duration, double playbackRate)
    {
        if (_hubConnection?.State == HubConnectionState.Connected)
        {
            await _hubConnection.InvokeAsync(nameof(IKaraokeHub.SendPlaybackProgress), roomCode, currentTime, duration, playbackRate);
        }
    }

    private void StartHeartbeat(string roomCode)
    {
        _heartbeatTimer?.Dispose();
        _heartbeatTimer = new Timer(async _ =>
        {
            if (_hubConnection?.State == HubConnectionState.Connected)
            {
                try
                {
                    await _hubConnection.InvokeAsync(nameof(IKaraokeHub.SendHeartbeat), roomCode);
                }
                catch
                {
                    // Ignore transient heartbeat errors
                }
            }
        }, null, TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(30));
    }

    public async ValueTask DisposeAsync()
    {
        if (_heartbeatTimer is not null)
        {
            await _heartbeatTimer.DisposeAsync();
        }

        if (_hubConnection is not null)
        {
            await _hubConnection.DisposeAsync();
        }
    }
}
