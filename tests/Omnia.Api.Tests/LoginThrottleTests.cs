using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Primitives;
using Omnia.Api.Services;

namespace Omnia.Api.Tests;

public sealed class LoginThrottleTests
{
    [Fact]
    public void RecordFailure_CreatesEntryWithBoundedLifetime()
    {
        var cache = new CapturingMemoryCache();
        var throttle = new LoginThrottle(cache);

        throttle.RecordFailure("user@example.com");

        Assert.NotNull(cache.LastEntry);
        Assert.Equal(LoginThrottle.Window * 2, cache.LastEntry!.AbsoluteExpirationRelativeToNow);
    }

    [Fact]
    public void RepeatedFailures_LockTheAccountUntilReset()
    {
        var cache = new CapturingMemoryCache();
        var throttle = new LoginThrottle(cache);

        for (var attempt = 0; attempt < LoginThrottle.MaxFailures; attempt++)
        {
            throttle.RecordFailure("locked@example.com");
        }

        Assert.True(throttle.IsLockedOut("locked@example.com"));

        throttle.Reset("locked@example.com");

        Assert.False(throttle.IsLockedOut("locked@example.com"));
    }

    [Fact]
    public void Failures_AreScopedToTheNormalizedEmail()
    {
        var cache = new CapturingMemoryCache();
        var throttle = new LoginThrottle(cache);

        for (var attempt = 0; attempt < LoginThrottle.MaxFailures; attempt++)
        {
            throttle.RecordFailure("one@example.com");
        }

        Assert.True(throttle.IsLockedOut("one@example.com"));
        Assert.False(throttle.IsLockedOut("two@example.com"));
    }

    private sealed class CapturingMemoryCache : IMemoryCache
    {
        private readonly Dictionary<object, object?> values = [];

        public CapturingEntry? LastEntry { get; private set; }

        public bool TryGetValue(object key, out object? value) => values.TryGetValue(key, out value);

        public ICacheEntry CreateEntry(object key)
        {
            LastEntry = new CapturingEntry(this, key);
            return LastEntry;
        }

        public void Remove(object key) => values.Remove(key);

        public void Dispose()
        {
        }

        private void Commit(object key, object? value) => values[key] = value;

        public sealed class CapturingEntry(CapturingMemoryCache owner, object key) : ICacheEntry
        {
            public object Key { get; } = key;

            public object? Value { get; set; }

            public DateTimeOffset? AbsoluteExpiration { get; set; }

            public TimeSpan? AbsoluteExpirationRelativeToNow { get; set; }

            public TimeSpan? SlidingExpiration { get; set; }

            public IList<IChangeToken> ExpirationTokens { get; } = [];

            public IList<PostEvictionCallbackRegistration> PostEvictionCallbacks { get; } = [];

            public CacheItemPriority Priority { get; set; }

            public long? Size { get; set; }

            public void Dispose() => owner.Commit(Key, Value);
        }
    }
}
