using System.Collections.Concurrent;
using Microsoft.AspNetCore.SignalR;

namespace NitkKaraoke.Filters;

/// <summary>
/// Per-connection sliding-window rate limiter for high-frequency SignalR hub methods
/// so a single client cannot flood a karaoke room.
/// </summary>
public sealed class RateLimitHubFilter : IHubFilter
{
    private static readonly IReadOnlyDictionary<string, RateLimitRule> Rules =
        new Dictionary<string, RateLimitRule>(StringComparer.Ordinal)
        {
            ["EnqueueSong"] = new(MaxRequests: 10, Window: TimeSpan.FromSeconds(10)),
            ["EnqueueBatch"] = new(MaxRequests: 3, Window: TimeSpan.FromSeconds(15)),
            ["SendReaction"] = new(MaxRequests: 15, Window: TimeSpan.FromSeconds(10)),
            ["TriggerSfx"] = new(MaxRequests: 8, Window: TimeSpan.FromSeconds(10))
        };

    private readonly ConcurrentDictionary<string, ConcurrentDictionary<string, SlidingWindow>> _connections = new();
    private readonly ILogger<RateLimitHubFilter> _logger;

    public RateLimitHubFilter(ILogger<RateLimitHubFilter> logger)
    {
        _logger = logger;
    }

    public async ValueTask<object?> InvokeMethodAsync(
        HubInvocationContext invocationContext,
        Func<HubInvocationContext, ValueTask<object?>> next)
    {
        var methodName = invocationContext.HubMethodName;
        if (Rules.TryGetValue(methodName, out var rule))
        {
            var connectionId = invocationContext.Context.ConnectionId;
            var methodWindows = _connections.GetOrAdd(
                connectionId,
                _ => new ConcurrentDictionary<string, SlidingWindow>(StringComparer.Ordinal));
            var window = methodWindows.GetOrAdd(methodName, _ => new SlidingWindow());

            if (!window.TryAcquire(rule.MaxRequests, rule.Window))
            {
                _logger.LogWarning(
                    "SignalR rate limit exceeded for connection {ConnectionId} on {MethodName}.",
                    connectionId,
                    methodName);

                throw new HubException($"Rate limit exceeded for {methodName}. Please wait a moment and try again.");
            }
        }

        return await next(invocationContext);
    }

    public Task OnDisconnectedAsync(
        HubLifetimeContext context,
        Exception? exception,
        Func<HubLifetimeContext, Exception?, Task> next)
    {
        _connections.TryRemove(context.Context.ConnectionId, out _);
        return next(context, exception);
    }

    private readonly record struct RateLimitRule(int MaxRequests, TimeSpan Window);

    private sealed class SlidingWindow
    {
        private readonly Lock _lock = new();
        private readonly Queue<long> _timestamps = new();

        public bool TryAcquire(int maxRequests, TimeSpan window)
        {
            var now = Environment.TickCount64;
            var windowMs = (long)window.TotalMilliseconds;

            lock (_lock)
            {
                while (_timestamps.Count > 0 && now - _timestamps.Peek() >= windowMs)
                {
                    _timestamps.Dequeue();
                }

                if (_timestamps.Count >= maxRequests)
                {
                    return false;
                }

                _timestamps.Enqueue(now);
                return true;
            }
        }
    }
}
