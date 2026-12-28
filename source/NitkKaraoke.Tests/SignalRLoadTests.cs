using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR.Client;
using NitkKaraoke.Hubs;
using NitkKaraoke.Shared.Enums;
using NitkKaraoke.Shared.Models;
using Xunit;

namespace NitkKaraoke.Tests;

public class SignalRLoadTests(WebApplicationFactory<KaraokeHub> factory)
    : IClassFixture<WebApplicationFactory<KaraokeHub>>
{
    private HubConnection CreateHubConnection(Uri hubUrl) =>
        new HubConnectionBuilder()
            .WithUrl(hubUrl, options =>
            {
                options.HttpMessageHandlerFactory = _ => factory.Server.CreateHandler();
                options.Transports = HttpTransportType.LongPolling;
            })
            .Build();

    [Fact]
    public async Task HealthEndpoint_ReturnsOk()
    {
        using var client = factory.CreateClient();
        var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task ConcurrentRoomsAndRemotes_BurstEnqueue_RemainsConsistent()
    {
        const int roomCount = 50;
        const int remotesPerRoom = 4; // 50 * 4 = 200 concurrent remotes

        using var httpClient = factory.CreateClient();
        var hubUrl = new Uri(httpClient.BaseAddress!, "/hubs/karaoke");

        var hostConnections = new List<HubConnection>(roomCount);
        var remoteConnections = new List<HubConnection>(roomCount * remotesPerRoom);

        try
        {
            // 1. Start 50 host connections and create 50 rooms concurrently
            for (var i = 0; i < roomCount; i++)
            {
                hostConnections.Add(CreateHubConnection(hubUrl));
            }

            await Task.WhenAll(hostConnections.Select(c => c.StartAsync()));

            var createResults = await Task.WhenAll(
                hostConnections.Select(c => c.InvokeAsync<RoomActionResult>("CreateRoom", new CreateRoomRequest())));

            Assert.All(createResults, r => Assert.True(r.Success, r.Error));
            var roomCodes = createResults.Select(r => r.Room!.RoomCode).ToArray();

            // 2. Connect 200 SignalR remotes (4 per room) and join concurrently
            var remoteAssignments = new List<(HubConnection Conn, string RoomCode, int Index)>(roomCount * remotesPerRoom);
            for (var r = 0; r < roomCount; r++)
            {
                for (var j = 0; j < remotesPerRoom; j++)
                {
                    var conn = CreateHubConnection(hubUrl);
                    remoteConnections.Add(conn);
                    remoteAssignments.Add((conn, roomCodes[r], r * remotesPerRoom + j));
                }
            }

            await Task.WhenAll(remoteConnections.Select(c => c.StartAsync()));

            var joinResults = await Task.WhenAll(remoteAssignments.Select(item =>
                item.Conn.InvokeAsync<RoomActionResult>("JoinRoom", new JoinRoomRequest
                {
                    RoomCode = item.RoomCode,
                    Role = RoomRole.Remote,
                    DisplayName = $"Guest-{item.Index}"
                })));

            Assert.All(joinResults, r => Assert.True(r.Success, r.Error));

            // 3. Burst-enqueue 1 song from each of the 200 remotes simultaneously
            var enqueueResults = await Task.WhenAll(remoteAssignments.Select(item =>
                item.Conn.InvokeAsync<RoomActionResult>("EnqueueSong", new EnqueueSongRequest
                {
                    RoomCode = item.RoomCode,
                    YouTubeInput = $"load{item.Index:D7}",
                    Title = $"Load Song {item.Index}",
                    RequestedBy = $"Guest-{item.Index}",
                    DurationSeconds = 200
                })));

            Assert.All(enqueueResults, r => Assert.True(r.Success, r.Error));

            // 4. Verify every room snapshot via HTTP API is consistent
            var snapshotTasks = roomCodes.Select(code => httpClient.GetFromJsonAsync<KaraokeRoomInfo>($"/api/rooms/{code}"));
            var snapshots = await Task.WhenAll(snapshotTasks);

            foreach (var room in snapshots)
            {
                Assert.NotNull(room);
                Assert.True(room.HasHostScreen);
                Assert.Equal(remotesPerRoom, room.ConnectedRemotesCount);
                Assert.NotNull(room.CurrentSong);
                Assert.Equal(remotesPerRoom - 1, room.Queue.Count);
            }
        }
        finally
        {
            await Task.WhenAll(
                hostConnections.Concat(remoteConnections).Select(async c =>
                {
                    try
                    {
                        await c.DisposeAsync();
                    }
                    catch
                    {
                        // Ignore disposal errors during test teardown
                    }
                }));
        }
    }
}
