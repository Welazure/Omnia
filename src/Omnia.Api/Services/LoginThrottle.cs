using Microsoft.Extensions.Caching.Memory;

namespace Omnia.Api.Services;

/// <summary>
/// Bounds password guessing per account. The HTTP rate limiter bounds it per client address;
/// this bounds it per normalized email so a botnet cannot spread attempts across many IPs.
/// State is in-process: for a multi-instance deployment back this with a distributed cache.
/// </summary>
public sealed class LoginThrottle(IMemoryCache cache)
{
    internal const int MaxFailures = 5;

    internal static readonly TimeSpan Window = TimeSpan.FromMinutes(5);

    public bool IsLockedOut(string normalizedEmail) =>
        cache.TryGetValue(Key(normalizedEmail), out Attempts? attempts) && attempts!.IsLockedOut(DateTimeOffset.UtcNow);

    public TimeSpan RetryAfter(string normalizedEmail)
    {
        if (cache.TryGetValue(Key(normalizedEmail), out Attempts? attempts))
        {
            return attempts!.RetryAfter(DateTimeOffset.UtcNow);
        }

        return Window;
    }

    public void RecordFailure(string normalizedEmail)
    {
        var attempts = cache.GetOrCreate(Key(normalizedEmail), entry =>
        {
            // Do not let a flood of unique emails grow the cache forever. Twice the lockout
            // window keeps a live lockout intact while allowing idle entries to be evicted.
            entry.AbsoluteExpirationRelativeToNow = Window * 2;
            return new Attempts();
        });
        attempts!.RecordFailure(DateTimeOffset.UtcNow);
    }

    public void Reset(string normalizedEmail) => cache.Remove(Key(normalizedEmail));

    private static string Key(string normalizedEmail) => "login-failures:" + normalizedEmail;

    private sealed class Attempts
    {
        private readonly object gate = new();
        private int failures;
        private DateTimeOffset windowEndsAt;

        public bool IsLockedOut(DateTimeOffset now)
        {
            lock (gate)
            {
                return failures >= MaxFailures && now < windowEndsAt;
            }
        }

        public TimeSpan RetryAfter(DateTimeOffset now)
        {
            lock (gate)
            {
                var remaining = windowEndsAt - now;
                return remaining > TimeSpan.Zero ? remaining : Window;
            }
        }

        public void RecordFailure(DateTimeOffset now)
        {
            lock (gate)
            {
                if (now >= windowEndsAt)
                {
                    failures = 0;
                    windowEndsAt = now + Window;
                }

                failures++;
            }
        }
    }
}
