using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;

namespace NitkKaraoke.Services;

/// <summary>
/// Represents a generated 6-digit TV pairing code and its UTC expiration timestamp.
/// </summary>
public sealed record TvPairingCodeResult(string Code, DateTimeOffset ExpiresAtUtc);

/// <summary>
/// Thread-safe singleton service that manages short-lived 6-digit Smart TV pairing codes.
/// </summary>
public sealed class TvPairingService
{
    private static readonly TimeSpan CodeTtl = TimeSpan.FromMinutes(10);

    private readonly ConcurrentDictionary<string, PairingEntry> _codes = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, string> _connectionToCode = new(StringComparer.Ordinal);

    private sealed record PairingEntry(string ConnectionId, DateTimeOffset ExpiresAtUtc);

    /// <summary>
    /// Generates a unique 6-digit numeric pairing code for the given TV SignalR connection.
    /// Any previous active code for the same connection is replaced.
    /// </summary>
    public TvPairingCodeResult CreatePairingCode(string connectionId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionId);

        var now = DateTimeOffset.UtcNow;
        CleanupExpiredCodes(now);

        if (_connectionToCode.TryRemove(connectionId, out var previousCode))
        {
            _codes.TryRemove(previousCode, out _);
        }

        var expiresAtUtc = now.Add(CodeTtl);
        var entry = new PairingEntry(connectionId, expiresAtUtc);

        for (var attempt = 0; attempt < 64; attempt++)
        {
            var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6", CultureInfo.InvariantCulture);
            if (_codes.TryAdd(code, entry))
            {
                _connectionToCode[connectionId] = code;
                return new TvPairingCodeResult(code, expiresAtUtc);
            }
        }

        throw new InvalidOperationException("Unable to allocate a unique 6-digit TV pairing code.");
    }

    /// <summary>
    /// Validates and consumes a 6-digit pairing code, returning the target TV connection ID if valid.
    /// </summary>
    public (bool Success, string? TvConnectionId, string? Error) ResolveAndConsumeCode(string pairingCode, string roomCode)
    {
        var now = DateTimeOffset.UtcNow;
        CleanupExpiredCodes(now);

        var normalizedCode = pairingCode?.Trim() ?? string.Empty;
        if (normalizedCode.Length != 6 || !normalizedCode.All(char.IsAsciiDigit))
        {
            return (false, null, "Please enter a valid 6-digit pairing code.");
        }

        var normalizedRoom = roomCode?.Trim().ToUpperInvariant() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(normalizedRoom))
        {
            return (false, null, "Room code is required.");
        }

        if (!_codes.TryRemove(normalizedCode, out var entry))
        {
            return (false, null, "Pairing code not found or has expired.");
        }

        _connectionToCode.TryRemove(new KeyValuePair<string, string>(entry.ConnectionId, normalizedCode));

        if (entry.ExpiresAtUtc <= now)
        {
            return (false, null, "Pairing code has expired. Generate a new code on the TV.");
        }

        return (true, entry.ConnectionId, null);
    }

    /// <summary>
    /// Removes any active pairing code associated with a disconnected TV connection.
    /// </summary>
    public void RemoveConnection(string connectionId)
    {
        if (string.IsNullOrWhiteSpace(connectionId))
        {
            return;
        }

        if (_connectionToCode.TryRemove(connectionId, out var code)
            && _codes.TryGetValue(code, out var entry)
            && string.Equals(entry.ConnectionId, connectionId, StringComparison.Ordinal))
        {
            _codes.TryRemove(new KeyValuePair<string, PairingEntry>(code, entry));
        }
    }

    private void CleanupExpiredCodes(DateTimeOffset now)
    {
        foreach (var (code, entry) in _codes)
        {
            if (entry.ExpiresAtUtc <= now && _codes.TryRemove(new KeyValuePair<string, PairingEntry>(code, entry)))
            {
                _connectionToCode.TryRemove(new KeyValuePair<string, string>(entry.ConnectionId, code));
            }
        }
    }
}
