using Microsoft.Extensions.Logging.Abstractions;
using Omnia.Client.Services;
using Omnia.Client.Tests.Fakes;
using Omnia.Shared.Contracts;

namespace Omnia.Client.Tests;

public sealed class ClipSyncServiceTests
{
    [Fact]
    public async Task StartAsync_ConnectsAndLoadsClips()
    {
        var api = new FakeApiClient { ClipsResult = [Clip("one")] };
        var realtime = new FakeRealtimeClient();
        var service = Create(api, realtime);

        await service.StartAsync(CancellationToken.None);

        Assert.Equal(1, realtime.ConnectCalls);
        
        Assert.Equal(1, api.GetClipsCalls);
        Assert.Single(service.Clips);
        Assert.Equal(ConnectionStatus.Connected, service.Status);
    }

    [Fact]
    public async Task StopAsync_DisconnectsRealtime()
    {
        var realtime = new FakeRealtimeClient();
        var service = Create(new FakeApiClient(), realtime);

        await service.StopAsync(CancellationToken.None);

        Assert.Equal(1, realtime.DisconnectCalls);
    }

    [Fact]
    public async Task Reconnected_RefetchesClipsAndReplacesList()
    {
        var api = new FakeApiClient { ClipsResult = [Clip("stale")] };
        var realtime = new FakeRealtimeClient();
        var service = Create(api, realtime);
        await service.StartAsync(CancellationToken.None);

        api.ClipsResult = [Clip("fresh-a"), Clip("fresh-b")];
        realtime.RaiseReconnected();

        Assert.Equal(2, api.GetClipsCalls);
        Assert.Equal(2, service.Clips.Count);
        Assert.Equal("fresh-a", service.Clips[0].Content);
        Assert.Equal("fresh-b", service.Clips[1].Content);
    }

    [Fact]
    public async Task ClipCreated_InsertsNewestFirst()
    {
        var api = new FakeApiClient { ClipsResult = [Clip("old")] };
        var realtime = new FakeRealtimeClient();
        var service = Create(api, realtime);
        await service.StartAsync(CancellationToken.None);

        realtime.RaiseClipCreated(Clip("new"));

        Assert.Equal(2, service.Clips.Count);
        Assert.Equal("new", service.Clips[0].Content);
        Assert.Equal("old", service.Clips[1].Content);
    }

    [Fact]
    public async Task ClipDeleted_RemovesMatchingClip()
    {
        var first = Clip("first");
        var second = Clip("second");
        var api = new FakeApiClient { ClipsResult = [first, second] };
        var realtime = new FakeRealtimeClient();
        var service = Create(api, realtime);
        await service.StartAsync(CancellationToken.None);

        realtime.RaiseClipDeleted(first.Id);

        Assert.Single(service.Clips);
        Assert.Equal(second.Id, service.Clips[0].Id);
    }

    [Fact]
    public async Task Status_MirrorsRealtimeClient()
    {
        var realtime = new FakeRealtimeClient();
        var service = Create(new FakeApiClient(), realtime);
        await service.StartAsync(CancellationToken.None);

        realtime.RaiseStatus(ConnectionStatus.Reconnecting);

        Assert.Equal(ConnectionStatus.Reconnecting, service.Status);
    }

    [Fact]
    public async Task ClipsChanged_RaisedOnReconnect()
    {
        var realtime = new FakeRealtimeClient();
        var service = Create(new FakeApiClient(), realtime);
        await service.StartAsync(CancellationToken.None);
        var changes = 0;
        service.ClipsChanged += (_, _) => changes++;

        realtime.RaiseReconnected();

        Assert.Equal(1, changes);
    }

    [Fact]
    public async Task Clips_ReturnsSnapshot_UnaffectedByLaterMutations()
    {
        var api = new FakeApiClient { ClipsResult = [Clip("one")] };
        var realtime = new FakeRealtimeClient();
        var service = Create(api, realtime);
        await service.StartAsync(CancellationToken.None);

        var snapshot = service.Clips;
        realtime.RaiseClipCreated(Clip("two"));

        Assert.Single(snapshot);
        Assert.Equal(2, service.Clips.Count);
    }

    [Fact]
    public async Task RefreshAsync_ConcurrentWithRealtimeMutations_NeverObservesTornList()
    {
        var api = new FakeApiClient { ClipsResult = [Clip("seed")] };
        var realtime = new FakeRealtimeClient();
        var service = Create(api, realtime);
        await service.StartAsync(CancellationToken.None);

        api.ClipsResult = Enumerable.Range(0, 500).Select(index => Clip($"refreshed-{index}")).ToList();

        var barrier = new Barrier(3);
        var refresher = Task.Run(() =>
        {
            barrier.SignalAndWait();
            for (var i = 0; i < 500; i++)
            {
                service.RefreshAsync(CancellationToken.None).GetAwaiter().GetResult();
            }
        });
        var creator = Task.Run(() =>
        {
            barrier.SignalAndWait();
            for (var i = 0; i < 500; i++)
            {
                realtime.RaiseClipCreated(Clip($"realtime-{i}"));
            }
        });
        var reader = Task.Run(() =>
        {
            barrier.SignalAndWait();
            for (var i = 0; i < 500; i++)
            {
                Assert.All(service.Clips, clip => Assert.False(string.IsNullOrEmpty(clip.Content)));
            }
        });

        await Task.WhenAll(refresher, creator, reader);

        Assert.NotEmpty(service.Clips);
    }

    [Fact]
    public async Task LoadMoreAsync_AppendsNextPageAndClearsCursor()
    {
        var first = Clip("first");
        var second = Clip("second");
        var api = new FakeApiClient { ClipsResult = [first], NextCursor = "10" };
        var service = Create(api, new FakeRealtimeClient());
        await service.StartAsync(CancellationToken.None);

        Assert.True(service.HasMore);

        api.ClipsPageFactory = (_, before) =>
        {
            Assert.Equal("10", before);
            return new ClipPage([second], null);
        };
        await service.LoadMoreAsync(CancellationToken.None);

        Assert.Equal(new[] { first.Id, second.Id }, service.Clips.Select(clip => clip.Id));
        Assert.False(service.HasMore);
    }

    [Fact]
    public async Task SessionExpired_IsForwardedFromRestClient()
    {
        var api = new FakeApiClient();
        var service = Create(api, new FakeRealtimeClient());
        await service.StartAsync(CancellationToken.None);
        var expired = false;
        service.SessionExpired += (_, _) => expired = true;

        api.RaiseSessionExpired();

        Assert.True(expired);
    }

    [Fact]
    public async Task SessionExpired_IsForwardedFromRealtimeClient()
    {
        var realtime = new FakeRealtimeClient();
        var service = Create(new FakeApiClient(), realtime);
        await service.StartAsync(CancellationToken.None);
        var expired = false;
        service.SessionExpired += (_, _) => expired = true;

        realtime.RaiseSessionExpired();

        Assert.True(expired);
    }

    [Fact]
    public async Task StartAsync_SeedsCachedClipsBeforeRefresh()
    {
        var cached = Clip("cached");
        var fresh = Clip("fresh");
        var cache = new FakeClipCache { Stored = [cached] };
        var api = new FakeApiClient();
        var service = Create(api, new FakeRealtimeClient(), cache);
        IReadOnlyList<ClipDto>? duringRefresh = null;
        api.ClipsPageFactory = (_, _) =>
        {
            duringRefresh = service.Clips;
            return new ClipPage([fresh], null);
        };

        await service.StartAsync(CancellationToken.None);

        Assert.Equal(cached.Id, Assert.Single(duringRefresh!).Id);
        Assert.Equal(fresh.Id, Assert.Single(service.Clips).Id);
        Assert.Equal(1, cache.LoadCalls);
    }

    [Fact]
    public async Task StartAsync_WhenApiFails_KeepsCachedClips()
    {
        var cached = Clip("cached");
        var cache = new FakeClipCache { Stored = [cached] };
        var api = new FakeApiClient { ThrowOnGetClips = new HttpRequestException("offline") };
        var service = Create(api, new FakeRealtimeClient(), cache);

        await Assert.ThrowsAsync<HttpRequestException>(() => service.StartAsync(CancellationToken.None));

        Assert.Equal(cached.Id, Assert.Single(service.Clips).Id);
    }

    [Fact]
    public async Task StartAsync_WhenRealtimeAndApiFail_KeepsCachedClips()
    {
        var cached = Clip("cached");
        var cache = new FakeClipCache { Stored = [cached] };
        var realtime = new FakeRealtimeClient { ThrowOnConnect = new HttpRequestException("hub unreachable") };
        var api = new FakeApiClient { ThrowOnGetClips = new ApiException("offline") };
        var service = Create(api, realtime, cache);

        await Assert.ThrowsAsync<HttpRequestException>(() => service.StartAsync(CancellationToken.None));

        Assert.Equal(cached.Id, Assert.Single(service.Clips).Id);
        Assert.Equal(0, api.GetClipsCalls);
    }

    [Fact]
    public async Task StartAsync_WhenCacheUnreadable_StillLoadsFromApi()
    {
        var api = new FakeApiClient { ClipsResult = [Clip("fresh")] };
        var cache = new FakeClipCache { ThrowOnLoad = new IOException("corrupt") };
        var service = Create(api, new FakeRealtimeClient(), cache);

        await service.StartAsync(CancellationToken.None);

        Assert.Single(service.Clips);
    }

    [Fact]
    public async Task RefreshAsync_ReplacesListAndSavesCache()
    {
        var api = new FakeApiClient { ClipsResult = [Clip("first")] };
        var cache = new FakeClipCache();
        var service = Create(api, new FakeRealtimeClient(), cache);
        await service.StartAsync(CancellationToken.None);

        api.ClipsResult = [Clip("second")];
        await service.RefreshAsync(CancellationToken.None);

        Assert.Equal("second", Assert.Single(cache.Stored).Content);
    }

    [Fact]
    public async Task ClipCreated_SavesCache()
    {
        var realtime = new FakeRealtimeClient();
        var cache = new FakeClipCache();
        var service = Create(new FakeApiClient { ClipsResult = [Clip("old")] }, realtime, cache);
        await service.StartAsync(CancellationToken.None);

        var created = Clip("new");
        realtime.RaiseClipCreated(created);
        await service.PendingCacheWrite;

        Assert.Equal(created.Id, cache.Stored[0].Id);
    }

    [Fact]
    public async Task ClipDeleted_SavesCache()
    {
        var first = Clip("first");
        var second = Clip("second");
        var realtime = new FakeRealtimeClient();
        var cache = new FakeClipCache();
        var service = Create(new FakeApiClient { ClipsResult = [first, second] }, realtime, cache);
        await service.StartAsync(CancellationToken.None);

        realtime.RaiseClipDeleted(first.Id);
        await service.PendingCacheWrite;

        Assert.DoesNotContain(cache.Stored, clip => clip.Id == first.Id);
        Assert.Equal(second.Id, Assert.Single(cache.Stored).Id);
    }

    [Fact]
    public async Task LoadMoreAsync_SavesCache()
    {
        var first = Clip("first");
        var second = Clip("second");
        var api = new FakeApiClient { ClipsResult = [first], NextCursor = "10" };
        var cache = new FakeClipCache();
        var service = Create(api, new FakeRealtimeClient(), cache);
        await service.StartAsync(CancellationToken.None);

        api.ClipsPageFactory = (_, _) => new ClipPage([second], null);
        await service.LoadMoreAsync(CancellationToken.None);

        Assert.Equal(new[] { first.Id, second.Id }, cache.Stored.Select(clip => clip.Id));
    }

    [Fact]
    public async Task StopAsync_ClearsCacheAndClips()
    {
        var cache = new FakeClipCache();
        var service = Create(new FakeApiClient { ClipsResult = [Clip("one")] }, new FakeRealtimeClient(), cache);
        await service.StartAsync(CancellationToken.None);

        await service.StopAsync(CancellationToken.None);

        Assert.Equal(1, cache.ClearCalls);
        Assert.Empty(cache.Stored);
        Assert.Empty(service.Clips);
    }

    [Fact]
    public async Task SessionExpired_ClearsCache()
    {
        var api = new FakeApiClient { ClipsResult = [Clip("one")] };
        var cache = new FakeClipCache();
        var service = Create(api, new FakeRealtimeClient(), cache);
        await service.StartAsync(CancellationToken.None);

        api.RaiseSessionExpired();
        await service.PendingCacheWrite;

        Assert.Equal(1, cache.ClearCalls);
        Assert.Empty(cache.Stored);
    }

    [Fact]
    public async Task StartAsync_WhenCacheWriteFails_StillLoadsClips()
    {
        var cache = new FakeClipCache { ThrowOnSave = new IOException("disk full") };
        var service = Create(new FakeApiClient { ClipsResult = [Clip("one")] }, new FakeRealtimeClient(), cache);

        await service.StartAsync(CancellationToken.None);

        Assert.Single(service.Clips);
    }

    [Fact]
    public async Task LoadCacheAsync_RestoresCachedClipsWithoutTouchingTheNetwork()
    {
        var cached = Clip("cached");
        var cache = new FakeClipCache { Stored = [cached] };
        var api = new FakeApiClient();
        var realtime = new FakeRealtimeClient();
        var service = Create(api, realtime, cache);
        var changed = 0;
        service.ClipsChanged += (_, _) => changed++;

        var loaded = await service.LoadCacheAsync(CancellationToken.None);

        Assert.True(loaded);
        Assert.Equal(cached.Id, Assert.Single(service.Clips).Id);
        Assert.Equal(1, changed);
        Assert.Equal(0, realtime.ConnectCalls);
        Assert.Equal(0, api.GetClipsCalls);
    }

    [Fact]
    public async Task LoadCacheAsync_EmptyCache_ReturnsFalse()
    {
        var service = Create(new FakeApiClient(), new FakeRealtimeClient());

        Assert.False(await service.LoadCacheAsync(CancellationToken.None));
        Assert.Empty(service.Clips);
    }

    [Fact]
    public async Task LoadCacheAsync_UnreadableCache_ReturnsFalseWithoutThrowing()
    {
        var cache = new FakeClipCache { ThrowOnLoad = new IOException("corrupt") };
        var service = Create(new FakeApiClient(), new FakeRealtimeClient(), cache);

        Assert.False(await service.LoadCacheAsync(CancellationToken.None));
        Assert.Empty(service.Clips);
    }

    private static ClipSyncService Create(FakeApiClient api, FakeRealtimeClient realtime, FakeClipCache? cache = null) =>
        new(api, realtime, cache ?? new FakeClipCache(), NullLogger<ClipSyncService>.Instance);

    private static ClipDto Clip(string content) => new(Guid.NewGuid(), content, null, DateTimeOffset.UtcNow);
}
