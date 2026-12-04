using Microsoft.Extensions.Logging.Abstractions;
using Omnia.Client.Services;
using Omnia.Client.Tests.Fakes;
using Omnia.Client.ViewModels;
using Omnia.Shared.Contracts;

namespace Omnia.Client.Tests;

/// <summary>
/// Exercises the real token store, clip cache, sync service and API client against an unreachable
/// server: the cold start a user sees when the API is down but a session and a cache already exist.
/// </summary>
public sealed class ColdStartOfflineTests : IDisposable
{
    private readonly string directory =
        Path.Combine(Path.GetTempPath(), "omnia-cold-start-" + Guid.NewGuid().ToString("N"));

    public ColdStartOfflineTests() => Directory.CreateDirectory(directory);

    public void Dispose()
    {
        try
        {
            Directory.Delete(directory, recursive: true);
        }
        catch (IOException)
        {
            // A leaked temp directory is not worth failing a test over.
        }
    }

    [Fact]
    public async Task StartAsync_ApiUnreachable_OpensWorkspaceWithCachedClipsAndNotice()
    {
        var tokenStore = new FileTokenStore(directory);
        await tokenStore.SaveTokenAsync("stored-token", CancellationToken.None);
        await tokenStore.SaveRefreshTokenAsync("refresh-token", CancellationToken.None);

        var cache = new FileClipCache(directory);
        var cached = new ClipDto(Guid.NewGuid(), "cached clip", null, DateTimeOffset.UtcNow);
        await cache.SaveAsync([cached], CancellationToken.None);

        using var http = new HttpClient
        {
            BaseAddress = new Uri("http://127.0.0.1:1/"),
            Timeout = TimeSpan.FromSeconds(5),
        };
        var api = new ApiClient(http, tokenStore, new FileDeviceIdStore(directory));
        await using var clipSync = new ClipSyncService(
            api, new FakeRealtimeClient(), cache, NullLogger<ClipSyncService>.Instance);

        var pages = new FakePageFactory();
        var notifications = new FakeNotificationService();
        var shell = new ShellViewModel(
            pages,
            tokenStore,
            api,
            clipSync,
            new ClipboardSyncCoordinator(
                new FakeClipboardMonitor(),
                new FakeAutoSyncSettings(),
                tokenStore,
                new FakeRealtimeClient(),
                api,
                new FakeClipboardDebounceDelay().WaitAsync,
                NullLogger<ClipboardSyncCoordinator>.Instance),
            ClipboardCapability.Supported,
            new SessionExpiryState(),
            notifications,
            new FakeUiDispatcher(),
            NullLogger<ShellViewModel>.Instance);

        await shell.StartAsync(CancellationToken.None);
        await shell.PendingBackgroundWork;

        Assert.Same(pages.Workspace, shell.CurrentPage);
        Assert.Equal(cached.Id, Assert.Single(clipSync.Clips).Id);
        Assert.Contains("Offline", Assert.Single(notifications.Notifications).Message);
        Assert.Equal("stored-token", await tokenStore.GetTokenAsync(CancellationToken.None));
        Assert.Equal(cached.Id, Assert.Single(await cache.LoadAsync(CancellationToken.None)).Id);
    }
}
