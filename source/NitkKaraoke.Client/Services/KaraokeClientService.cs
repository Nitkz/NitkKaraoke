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
    public string? HostKey { get; private set; }
    public HubConnectionState ConnectionState => _hubConnection?.State ?? HubConnectionState.Disconnected;
    public bool IsConnected => _hubConnection?.State == HubConnectionState.Connected;

    public event Action<KaraokeRoomInfo>? OnRoomUpdated;
    public event Action<string>? OnPlaybackCommand;
    public event Action<int, bool>? OnVolumeCommand;
    public event Action<string>? OnError;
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

            _hubConnection.On<string>(nameof(IKaraokeClient.OnErrorMessage), msg =>
            {
                OnError?.Invoke(msg);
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
