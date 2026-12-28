using NitkKaraoke.Services;
using NitkKaraoke.Shared.Enums;
using NitkKaraoke.Shared.Models;
using Xunit;

namespace NitkKaraoke.Tests;

public class RoomManagerTests
{
    private readonly InMemoryRoomManager _manager = new();

    private static string MakeVideoId(int index) => $"vid{index:D8}";

    [Fact]
    public async Task CreateRoomAsync_ValidPin_CreatesLockedRoomWithHostKey()
    {
        var result = await _manager.CreateRoomAsync("host-1", new CreateRoomRequest { Pin = "1234" });

        Assert.True(result.Success);
        Assert.NotNull(result.Room);
        Assert.Equal(6, result.Room.RoomCode.Length);
        Assert.True(result.Room.IsLocked);
        Assert.True(result.Room.HasHostScreen);
        Assert.True(result.IsHostUnlocked);
        Assert.False(string.IsNullOrWhiteSpace(result.HostKey));
        Assert.Equal(1, _manager.ActiveRoomCount);
    }

    [Theory]
    [InlineData("123")]
    [InlineData("12345")]
    [InlineData("12ab")]
    public async Task CreateRoomAsync_InvalidPin_Fails(string invalidPin)
    {
        var result = await _manager.CreateRoomAsync("host-1", new CreateRoomRequest { Pin = invalidPin });

        Assert.False(result.Success);
        Assert.Equal(0, _manager.ActiveRoomCount);
    }

    [Fact]
    public async Task JoinRoomAsync_ScreenReclaimWithHostKey_Succeeds()
    {
        var created = await _manager.CreateRoomAsync("host-1", new CreateRoomRequest());
        var code = created.Room!.RoomCode;

        var unauthorizedScreen = await _manager.JoinRoomAsync("host-2", new JoinRoomRequest
        {
            RoomCode = code,
            Role = RoomRole.Screen,
            HostKey = "WRONG_KEY"
        });
        Assert.False(unauthorizedScreen.Success);

        var reclaimed = await _manager.JoinRoomAsync("host-2", new JoinRoomRequest
        {
            RoomCode = code,
            Role = RoomRole.Screen,
            HostKey = created.HostKey
        });
        Assert.True(reclaimed.Success);
        Assert.True(reclaimed.IsHostUnlocked);
        Assert.Equal(created.HostKey, reclaimed.HostKey);
    }

    [Fact]
    public async Task JoinRoomAsync_RemoteWithAndWithoutPin_SetsLockStateCorrectly()
    {
        var created = await _manager.CreateRoomAsync("host-1", new CreateRoomRequest { Pin = "4321" });
        var code = created.Room!.RoomCode;

        var wrongPin = await _manager.JoinRoomAsync("rem-1", new JoinRoomRequest
        {
            RoomCode = code,
            Role = RoomRole.Remote,
            Pin = "0000"
        });
        Assert.False(wrongPin.Success);

        var noPin = await _manager.JoinRoomAsync("rem-1", new JoinRoomRequest
        {
            RoomCode = code,
            Role = RoomRole.Remote
        });
        Assert.True(noPin.Success);
        Assert.False(noPin.IsHostUnlocked);
        Assert.Equal(1, noPin.Room!.ConnectedRemotesCount);

        var validPin = await _manager.JoinRoomAsync("rem-2", new JoinRoomRequest
        {
            RoomCode = code,
            Role = RoomRole.Remote,
            Pin = "4321"
        });
        Assert.True(validPin.Success);
        Assert.True(validPin.IsHostUnlocked);
        Assert.Equal(2, validPin.Room!.ConnectedRemotesCount);
    }

    [Fact]
    public async Task EnqueueSongAsync_ParallelBurst_IsThreadSafeAndConsistent()
    {
        var created = await _manager.CreateRoomAsync("host-1", new CreateRoomRequest());
        var code = created.Room!.RoomCode;

        const int totalSongs = 50;
        var tasks = Enumerable.Range(1, totalSongs).Select(i =>
            _manager.EnqueueSongAsync($"rem-{i}", new EnqueueSongRequest
            {
                RoomCode = code,
                YouTubeInput = MakeVideoId(i),
                Title = $"Song {i}",
                RequestedBy = $"User {i}",
                DurationSeconds = 180
            }));

        var results = await Task.WhenAll(tasks);

        Assert.All(results, r => Assert.True(r.Success));

        var snapshot = _manager.GetRoomSnapshot(code);
        Assert.NotNull(snapshot);
        Assert.NotNull(snapshot.CurrentSong);
        Assert.Equal(totalSongs - 1, snapshot.Queue.Count);

        var allVideoIds = snapshot.Queue.Select(s => s.YouTubeVideoId)
            .Append(snapshot.CurrentSong.YouTubeVideoId)
            .ToHashSet(StringComparer.Ordinal);
        Assert.Equal(totalSongs, allVideoIds.Count);
    }

    [Fact]
    public async Task EnqueueSongAsync_Enforces100SongQueueCap()
    {
        var created = await _manager.CreateRoomAsync("host-1", new CreateRoomRequest());
        var code = created.Room!.RoomCode;

        // 1st song becomes CurrentSong, next 100 fill Queue to MaxQueueLength (100).
        for (var i = 0; i < 101; i++)
        {
            var res = await _manager.EnqueueSongAsync("host-1", new EnqueueSongRequest
            {
                RoomCode = code,
                YouTubeInput = MakeVideoId(i),
                Title = $"Track {i}"
            });
            Assert.True(res.Success);
        }

        var overflow = await _manager.EnqueueSongAsync("host-1", new EnqueueSongRequest
        {
            RoomCode = code,
            YouTubeInput = MakeVideoId(999),
            Title = "Overflow Track"
        });

        Assert.False(overflow.Success);
        Assert.Contains("100", overflow.Error);
        Assert.Equal(100, _manager.GetRoomSnapshot(code)!.Queue.Count);
    }

    [Fact]
    public async Task PlayNextAndPlayNow_ManageQueueOrderAndPlayback()
    {
        var created = await _manager.CreateRoomAsync("host-1", new CreateRoomRequest { Pin = "1111" });
        var code = created.Room!.RoomCode;

        await _manager.JoinRoomAsync("rem-1", new JoinRoomRequest { RoomCode = code, Role = RoomRole.Remote });

        // First song -> CurrentSong
        await _manager.EnqueueSongAsync("host-1", new EnqueueSongRequest { RoomCode = code, YouTubeInput = MakeVideoId(1), Title = "Current" });
        await _manager.EnqueueSongAsync("host-1", new EnqueueSongRequest { RoomCode = code, YouTubeInput = MakeVideoId(2), Title = "Regular" });

        // Locked remote cannot PlayNext
        var denied = await _manager.EnqueueSongAsync("rem-1", new EnqueueSongRequest
        {
            RoomCode = code,
            YouTubeInput = MakeVideoId(3),
            Title = "Pinned",
            PlayNext = true
        });
        Assert.False(denied.Success);

        // Host can PlayNext -> inserted at index 0 and pinned
        var playNext = await _manager.EnqueueSongAsync("host-1", new EnqueueSongRequest
        {
            RoomCode = code,
            YouTubeInput = MakeVideoId(3),
            Title = "Pinned",
            PlayNext = true
        });
        Assert.True(playNext.Success);
        Assert.Equal("Pinned", playNext.Room!.Queue[0].Title);
        Assert.True(playNext.Room.Queue[0].IsPinned);

        // PlayNow on Regular (index 1) promotes it to CurrentSong
        var regularId = playNext.Room.Queue[1].Id;
        var playNow = await _manager.PlayNowAsync("host-1", code, regularId);
        Assert.True(playNow.Success);
        Assert.Equal("Regular", playNow.Room!.CurrentSong!.Title);
        Assert.Equal(PlaybackState.Playing, playNow.Room.PlaybackState);
        Assert.Single(playNow.Room.Queue);
    }

    [Fact]
    public async Task ToggleShuffleAsync_PreservesPinnedPlayNextTracksAtFront()
    {
        var created = await _manager.CreateRoomAsync("host-1", new CreateRoomRequest());
        var code = created.Room!.RoomCode;

        await _manager.EnqueueSongAsync("host-1", new EnqueueSongRequest { RoomCode = code, YouTubeInput = MakeVideoId(1), Title = "Playing" });
        for (var i = 2; i <= 10; i++)
        {
            await _manager.EnqueueSongAsync("host-1", new EnqueueSongRequest { RoomCode = code, YouTubeInput = MakeVideoId(i), Title = $"Unpinned {i}" });
        }

        await _manager.EnqueueSongAsync("host-1", new EnqueueSongRequest
        {
            RoomCode = code,
            YouTubeInput = MakeVideoId(99),
            Title = "Pinned Next",
            PlayNext = true
        });

        var shuffled = await _manager.ToggleShuffleAsync("host-1", code, enabled: true);

        Assert.True(shuffled.Success);
        Assert.True(shuffled.Room!.IsShuffleEnabled);
        Assert.Equal("Pinned Next", shuffled.Room.Queue[0].Title);
        Assert.True(shuffled.Room.Queue[0].IsPinned);
        Assert.Equal(10, shuffled.Room.Queue.Count);
    }

    [Fact]
    public async Task UndoLastActionAsync_RestoresRemovedSongClearedQueueAndBatchEnqueue()
    {
        var created = await _manager.CreateRoomAsync("host-1", new CreateRoomRequest());
        var code = created.Room!.RoomCode;

        await _manager.EnqueueSongAsync("host-1", new EnqueueSongRequest { RoomCode = code, YouTubeInput = MakeVideoId(1), Title = "S1" });
        await _manager.EnqueueSongAsync("host-1", new EnqueueSongRequest { RoomCode = code, YouTubeInput = MakeVideoId(2), Title = "S2" });
        var q3 = await _manager.EnqueueSongAsync("host-1", new EnqueueSongRequest { RoomCode = code, YouTubeInput = MakeVideoId(3), Title = "S3" });

        // 1. Undo RemoveSong
        var s2Id = q3.Room!.Queue[0].Id;
        var afterRemove = await _manager.RemoveSongAsync("host-1", code, s2Id);
        Assert.Single(afterRemove.Room!.Queue);
        Assert.True(afterRemove.Room.CanUndo);

        var afterUndoRemove = await _manager.UndoLastActionAsync("host-1", code);
        Assert.True(afterUndoRemove.Success);
        Assert.Equal(2, afterUndoRemove.Room!.Queue.Count);
        Assert.Equal("S2", afterUndoRemove.Room.Queue[0].Title);
        Assert.False(afterUndoRemove.Room.CanUndo);

        // 2. Undo ClearQueue
        var afterClear = await _manager.ClearQueueAsync("host-1", code);
        Assert.Empty(afterClear.Room!.Queue);

        var afterUndoClear = await _manager.UndoLastActionAsync("host-1", code);
        Assert.True(afterUndoClear.Success);
        Assert.Equal(2, afterUndoClear.Room!.Queue.Count);

        // 3. Undo EnqueueBatch
        var batch = await _manager.EnqueueBatchAsync("host-1", new EnqueueBatchRequest
        {
            RoomCode = code,
            Tracks =
            [
                new CatalogTrack { YouTubeVideoId = MakeVideoId(10), Title = "B1" },
                new CatalogTrack { YouTubeVideoId = MakeVideoId(11), Title = "B2" }
            ]
        });
        Assert.Equal(4, batch.Room!.Queue.Count);

        var afterUndoBatch = await _manager.UndoLastActionAsync("host-1", code);
        Assert.True(afterUndoBatch.Success);
        Assert.Equal(2, afterUndoBatch.Room!.Queue.Count);
    }

    [Fact]
    public async Task UnlockHostAndPinRotation_ImmediatelyRevokesRemoteAuthorization()
    {
        var created = await _manager.CreateRoomAsync("host-1", new CreateRoomRequest { Pin = "1234" });
        var code = created.Room!.RoomCode;

        await _manager.JoinRoomAsync("rem-1", new JoinRoomRequest { RoomCode = code, Role = RoomRole.Remote });
        await _manager.EnqueueSongAsync("host-1", new EnqueueSongRequest { RoomCode = code, YouTubeInput = MakeVideoId(1) });
        await _manager.EnqueueSongAsync("host-1", new EnqueueSongRequest { RoomCode = code, YouTubeInput = MakeVideoId(2) });

        // Remote cannot clear queue before unlock
        Assert.False((await _manager.ClearQueueAsync("rem-1", code)).Success);

        // Wrong PIN fails
        Assert.False((await _manager.UnlockHostAsync("rem-1", code, "9999")).Success);

        // Correct PIN unlocks remote
        var unlocked = await _manager.UnlockHostAsync("rem-1", code, "1234");
        Assert.True(unlocked.Success);
        Assert.True(unlocked.IsHostUnlocked);

        // Host rotates PIN -> immediately revokes unlocked remotes
        var rotated = await _manager.SetHostPinAsync("host-1", code, "5678");
        Assert.True(rotated.Success);
        Assert.True(rotated.IsHostUnlocked);

        // Remote is now unauthorized again
        var deniedAfterRotation = await _manager.ClearQueueAsync("rem-1", code);
        Assert.False(deniedAfterRotation.Success);

        // Remote can unlock with new PIN
        var reUnlocked = await _manager.UnlockHostAsync("rem-1", code, "5678");
        Assert.True(reUnlocked.Success);
        Assert.True((await _manager.ClearQueueAsync("rem-1", code)).Success);
    }

    [Fact]
    public async Task CleanupExpiredRooms_EvictsOnlyIdleDisconnectedRooms()
    {
        var active = await _manager.CreateRoomAsync("host-active", new CreateRoomRequest());
        var idle = await _manager.CreateRoomAsync("host-idle", new CreateRoomRequest());
        var idleCode = idle.Room!.RoomCode;

        // Disconnect host from idle room
        await _manager.HandleDisconnectAsync("host-idle");

        var evicted = _manager.CleanupExpiredRooms(TimeSpan.Zero);

        Assert.Equal(1, evicted);
        Assert.Null(_manager.GetRoomSnapshot(idleCode));
        Assert.NotNull(_manager.GetRoomSnapshot(active.Room!.RoomCode));
        Assert.Equal(1, _manager.ActiveRoomCount);
    }
}
