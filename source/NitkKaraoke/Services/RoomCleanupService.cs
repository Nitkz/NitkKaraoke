using NitkKaraoke.Services;

namespace NitkKaraoke.Services;

/// <summary>
/// Periodically evicts idle rooms to keep memory bounded under high traffic.
/// </summary>
public sealed class RoomCleanupService(
    IRoomManager roomManager,
    ILogger<RoomCleanupService> logger) : BackgroundService
{
    private static readonly TimeSpan SweepInterval = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan MaxIdleAge = TimeSpan.FromHours(6);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(SweepInterval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            var removed = roomManager.CleanupExpiredRooms(MaxIdleAge);
            if (removed > 0)
            {
                logger.LogInformation("Evicted {Count} idle karaoke rooms. Active rooms: {Active}",
                    removed, roomManager.ActiveRoomCount);
            }
        }
    }
}
