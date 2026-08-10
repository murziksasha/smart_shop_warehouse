using System.Collections.Concurrent;

namespace SoftForTorg.Server.Services;

/// <summary>
/// In-memory rate limit for login (per IP + login). Protects against brute force on LAN/local deploy.
/// </summary>
public sealed class LoginRateLimiter
{
    private readonly ConcurrentDictionary<string, AttemptWindow> _windows = new(StringComparer.OrdinalIgnoreCase);
    private readonly int _maxAttempts;
    private readonly TimeSpan _window;
    private readonly TimeSpan _lockout;

    public LoginRateLimiter(IConfiguration config)
    {
        _maxAttempts = Math.Max(3, config.GetValue("Security:LoginMaxAttempts", 10));
        var windowMin = Math.Max(1, config.GetValue("Security:LoginWindowMinutes", 15));
        var lockoutMin = Math.Max(1, config.GetValue("Security:LoginLockoutMinutes", 15));
        _window = TimeSpan.FromMinutes(windowMin);
        _lockout = TimeSpan.FromMinutes(lockoutMin);
    }

    public (bool Allowed, int? RetryAfterSeconds) Check(string clientKey)
    {
        Prune();
        if (!_windows.TryGetValue(clientKey, out var w))
            return (true, null);

        if (w.LockedUntilUtc is { } until && until > DateTime.UtcNow)
            return (false, (int)Math.Ceiling((until - DateTime.UtcNow).TotalSeconds));

        if (w.LockedUntilUtc is { } expired && expired <= DateTime.UtcNow)
        {
            _windows.TryRemove(clientKey, out _);
            return (true, null);
        }

        return (true, null);
    }

    public void RecordFailure(string clientKey)
    {
        var now = DateTime.UtcNow;
        _windows.AddOrUpdate(
            clientKey,
            _ => new AttemptWindow { Count = 1, WindowStartUtc = now },
            (_, existing) =>
            {
                if (existing.LockedUntilUtc is { } until && until > now)
                    return existing;

                if (now - existing.WindowStartUtc > _window)
                    return new AttemptWindow { Count = 1, WindowStartUtc = now };

                existing.Count++;
                if (existing.Count >= _maxAttempts)
                    existing.LockedUntilUtc = now.Add(_lockout);
                return existing;
            });
    }

    public void Reset(string clientKey) => _windows.TryRemove(clientKey, out _);

    private void Prune()
    {
        if (_windows.Count < 500) return;
        var now = DateTime.UtcNow;
        foreach (var kv in _windows)
        {
            var w = kv.Value;
            var stale = (w.LockedUntilUtc is null || w.LockedUntilUtc <= now)
                        && now - w.WindowStartUtc > _window;
            if (stale) _windows.TryRemove(kv.Key, out _);
        }
    }

    private sealed class AttemptWindow
    {
        public int Count;
        public DateTime WindowStartUtc;
        public DateTime? LockedUntilUtc;
    }
}
