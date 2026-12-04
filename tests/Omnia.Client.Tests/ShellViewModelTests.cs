using Microsoft.Extensions.Logging.Abstractions;
using Omnia.Client.Services;
using Omnia.Client.Tests.Fakes;
using Omnia.Client.ViewModels;
using Omnia.Shared.Contracts;

namespace Omnia.Client.Tests;

public sealed class ShellViewModelTests
{
    [Fact]
    public async Task Start_NoToken_ShowsLoginAndDoesNotStartSync()
    {
        var (shell, pages, _, clipSync, _) = Create();

        await shell.StartAsync(CancellationToken.None);

        Assert.Same(pages.Login, shell.CurrentPage);
        Assert.Equal(0, clipSync.StartCalls);
    }

    [Fact]
    public async Task Start_WithStoredToken_ShowsWorkspaceAndStartsSync()
    {
        var (shell, pages, tokenStore, clipSync, api) = Create();
        tokenStore.Token = "stored-token";
        api.MeResult = new UserDto(Guid.NewGuid(), "user@example.com");

        await shell.StartAsync(CancellationToken.None);

        Assert.Same(pages.Workspace, shell.CurrentPage);
        Assert.Equal(1, clipSync.StartCalls);
    }

    [Fact]
    public async Task Start_TransportFailure_OpensWorkspaceOfflineWithNotice()
    {
        var notifications = new FakeNotificationService();
        var pages = new FakePageFactory();
        var tokenStore = new FakeTokenStore { Token = "stored-token" };
        var clipSync = new FakeClipSyncService();
        var api = new FakeApiClient { ThrowOnGetMe = new ApiException("server unreachable") };
        var shell = CreateShell(
            pages, tokenStore, clipSync, new SessionExpiryState(), api: api, notifications: notifications);

        await shell.StartAsync(CancellationToken.None);

        Assert.Same(pages.Workspace, shell.CurrentPage);
        Assert.Equal(1, clipSync.StartCalls);
        Assert.Equal("stored-token", tokenStore.Token);
        Assert.Equal(0, clipSync.StopCalls);

        var notification = Assert.Single(notifications.Notifications);
        Assert.Contains("Offline", notification.Message);
        Assert.True(notification.CanRetry);
    }

    [Fact]
    public async Task Start_TransportFailureAndSyncFailure_KeepsOneOfflineNotice()
    {
        var notifications = new FakeNotificationService();
        var pages = new FakePageFactory();
        var tokenStore = new FakeTokenStore { Token = "stored-token" };
        var clipSync = new FakeClipSyncService { ThrowOnStart = new ApiException("connection refused") };
        var api = new FakeApiClient { ThrowOnGetMe = new ApiException("server unreachable") };
        var shell = CreateShell(
            pages, tokenStore, clipSync, new SessionExpiryState(), api: api, notifications: notifications);

        await shell.StartAsync(CancellationToken.None);

        Assert.Same(pages.Workspace, shell.CurrentPage);
        Assert.Equal("stored-token", tokenStore.Token);
        Assert.Single(notifications.Notifications);
    }

    [Fact]
    public async Task Start_InvalidToken_ClearsTokenAndShowsLogin()
    {
        var (shell, pages, tokenStore, clipSync, api) = Create();
        tokenStore.Token = "stale-token";
        api.MeResult = null;

        await shell.StartAsync(CancellationToken.None);

        Assert.Same(pages.Login, shell.CurrentPage);
        Assert.Null(tokenStore.Token);
        Assert.Equal(0, clipSync.StartCalls);
    }

    [Fact]
    public async Task SessionExpired_StopsSyncClearsTokenAndShowsLoginWithNotice()
    {
        var expiry = new SessionExpiryState();
        var (shell, pages, tokenStore, clipSync, _) = Create(sessionExpiry: expiry);
        tokenStore.Token = "stored-token";
        await shell.ShowWorkspaceAsync(CancellationToken.None);

        clipSync.RaiseSessionExpired();
        await WaitForAsync(() => shell.CurrentPage == pages.Login);

        Assert.Null(tokenStore.Token);
        Assert.Equal(1, clipSync.StopCalls);
        Assert.Same(pages.Login, shell.CurrentPage);

        var login = new LoginViewModel(
            new FakeApiClient(),
            tokenStore,
            new FakeNavigationService(),
            expiry,
            new FakeNotificationService(),
            NullLogger<LoginViewModel>.Instance);
        Assert.Contains("Session expired", login.ErrorMessage);
    }

    [Fact]
    public async Task ShowWorkspaceAsync_WithToken_StartsSync()
    {
        var (shell, pages, tokenStore, clipSync, _) = Create();
        tokenStore.Token = "stored-token";

        await shell.ShowWorkspaceAsync(CancellationToken.None);

        Assert.Same(pages.Workspace, shell.CurrentPage);
        Assert.Equal(1, clipSync.StartCalls);
    }

    [Fact]
    public async Task ShowWorkspaceAsync_SyncStartFails_StillShowsWorkspace()
    {
        var (shell, pages, tokenStore, clipSync, _) = Create();
        tokenStore.Token = "stored-token";
        clipSync.ThrowOnStart = new ApiException("connection refused");

        await shell.ShowWorkspaceAsync(CancellationToken.None);

        Assert.Same(pages.Workspace, shell.CurrentPage);
        Assert.Equal(1, clipSync.StartCalls);
    }

    [Fact]
    public async Task ShowWorkspaceAsync_SyncStartFails_StillStartsAutoSync()
    {
        var monitor = new FakeClipboardMonitor();
        var (shell, _, tokenStore, clipSync, _) = Create(monitor, ClipboardCapability.Supported);
        tokenStore.Token = "stored-token";
        clipSync.ThrowOnStart = new HttpRequestException("offline");

        await shell.ShowWorkspaceAsync(CancellationToken.None);

        Assert.Equal(1, monitor.StartCalls);
    }

    [Fact]
    public async Task ShowWorkspaceAsync_NoToken_ShowsWorkspaceWithoutStartingSync()
    {
        var (shell, pages, _, clipSync, _) = Create();

        await shell.ShowWorkspaceAsync(CancellationToken.None);

        Assert.Same(pages.Workspace, shell.CurrentPage);
        Assert.Equal(0, clipSync.StartCalls);
    }

    [Fact]
    public void ShowAccount_ShowsAccountPage()
    {
        var (shell, pages, _, clipSync, _) = Create();

        shell.ShowAccount();

        Assert.Same(pages.Account, shell.CurrentPage);
    }

    [Fact]
    public void ShowLogin_ShowsLoginPage()
    {
        var (shell, pages, _, clipSync, _) = Create();

        shell.ShowLogin();

        Assert.Same(pages.Login, shell.CurrentPage);
    }

    [Fact]
    public void Navigate_RaisesCurrentPageChanged()
    {
        var (shell, _, _, _, _) = Create();
        var raised = 0;
        shell.CurrentPageChanged += (_, _) => raised++;

        shell.ShowLogin();

        Assert.Equal(1, raised);
    }

    [Fact]
    public async Task ShowWorkspace_SupportedHead_StartsAutoSyncMonitor()
    {
        var monitor = new FakeClipboardMonitor();
        var (shell, _, tokenStore, _, api) = Create(monitor, ClipboardCapability.Supported);
        tokenStore.Token = "stored-token";
        api.MeResult = new UserDto(Guid.NewGuid(), "user@example.com");

        await shell.StartAsync(CancellationToken.None);

        Assert.Equal(1, monitor.StartCalls);
    }

    [Fact]
    public async Task ShowWorkspace_ManualHead_DoesNotStartAutoSyncMonitor()
    {
        var monitor = new FakeClipboardMonitor();
        var (shell, _, tokenStore, _, api) = Create(monitor, ClipboardCapability.Manual);
        tokenStore.Token = "stored-token";
        api.MeResult = new UserDto(Guid.NewGuid(), "user@example.com");

        await shell.StartAsync(CancellationToken.None);

        Assert.Equal(0, monitor.StartCalls);
    }

    [Fact]
    public async Task ShowLogin_StopsAutoSyncMonitor()
    {
        var monitor = new FakeClipboardMonitor();
        var (shell, _, tokenStore, _, _) = Create(monitor, ClipboardCapability.Supported);
        tokenStore.Token = "stored-token";
        await shell.ShowWorkspaceAsync(CancellationToken.None);

        shell.ShowLogin();

        Assert.Equal(1, monitor.DisposeCalls);
    }

    [Fact]
    public async Task Start_ShowsInitializingStateUntilSessionRestoreCompletes()
    {
        var (shell, pages, tokenStore, _, api) = Create();
        tokenStore.Token = "stored-token";
        var gate = new TaskCompletionSource<UserDto?>();
        api.GetMeGate = gate;
        api.MeResult = new UserDto(Guid.NewGuid(), "user@example.com");

        var start = shell.StartAsync(CancellationToken.None);

        Assert.True(shell.IsInitializing);

        gate.SetResult(api.MeResult);
        await start;

        Assert.False(shell.IsInitializing);
        Assert.Same(pages.Workspace, shell.CurrentPage);
    }

    [Fact]
    public async Task Start_NoToken_ClearsInitializingStateAfterShowingLogin()
    {
        var (shell, pages, _, _, _) = Create();

        await shell.StartAsync(CancellationToken.None);

        Assert.False(shell.IsInitializing);
        Assert.Same(pages.Login, shell.CurrentPage);
    }

    [Fact]
    public async Task SessionExpired_PublishesAShellNotification()
    {
        var notifications = new FakeNotificationService();
        var pages = new FakePageFactory();
        var tokenStore = new FakeTokenStore { Token = "stored-token" };
        var clipSync = new FakeClipSyncService();
        var shell = CreateShell(pages, tokenStore, clipSync, new SessionExpiryState(), notifications: notifications);

        await shell.ShowWorkspaceAsync(CancellationToken.None);
        clipSync.RaiseSessionExpired();
        await WaitForAsync(() => shell.CurrentPage == pages.Login);

        var notification = Assert.Single(notifications.Notifications);
        Assert.False(notification.IsError);
        Assert.Contains("Session expired", notification.Message);
        Assert.Same(notifications.Notifications, shell.Notifications);
    }

    [Fact]
    public async Task ShowWorkspaceAsync_SyncStartFails_PublishesErrorNotificationWithRetry()
    {
        var notifications = new FakeNotificationService();
        var clipSync = new FakeClipSyncService { ThrowOnStart = new HttpRequestException("offline") };
        var shell = CreateShell(
            new FakePageFactory(),
            new FakeTokenStore { Token = "stored-token" },
            clipSync,
            new SessionExpiryState(),
            notifications: notifications);

        await shell.ShowWorkspaceAsync(CancellationToken.None);

        var notification = Assert.Single(notifications.Notifications);
        Assert.True(notification.IsError);
        Assert.True(notification.CanRetry);
    }

    [Fact]
    public async Task ShowWorkspaceAsync_HubTimeout_StillOpensTheWorkspace()
    {
        var notifications = new FakeNotificationService();
        var clipSync = new FakeClipSyncService { ThrowOnStart = new TaskCanceledException("hub timeout") };
        var shell = CreateShell(
            new FakePageFactory(),
            new FakeTokenStore { Token = "stored-token" },
            clipSync,
            new SessionExpiryState(),
            notifications: notifications);

        await shell.ShowWorkspaceAsync(CancellationToken.None);

        Assert.Single(notifications.Notifications);
        Assert.NotNull(shell.CurrentPage);
    }

    [Fact]
    public async Task Start_CachedClips_NavigatesBeforeSessionValidationCompletes()
    {
        var notifications = new FakeNotificationService();
        var pages = new FakePageFactory();
        var tokenStore = new FakeTokenStore { Token = "stored-token" };
        var clipSync = new FakeClipSyncService { CachedClips = [Clip("cached")] };
        var api = new FakeApiClient();
        var gate = new TaskCompletionSource<UserDto?>();
        api.GetMeGate = gate;
        api.MeResult = new UserDto(Guid.NewGuid(), "user@example.com");
        var shell = CreateShell(
            pages, tokenStore, clipSync, new SessionExpiryState(), api: api, notifications: notifications);

        await shell.StartAsync(CancellationToken.None);

        // Navigation happened from the local cache; validation is still in flight.
        Assert.Same(pages.Workspace, shell.CurrentPage);
        Assert.False(shell.IsInitializing);
        Assert.Equal(1, clipSync.LoadCacheCalls);
        Assert.Equal(1, api.GetMeCalls);
        Assert.False(gate.Task.IsCompleted);
        Assert.Equal(0, clipSync.StartCalls);

        gate.SetResult(api.MeResult);
        await shell.PendingBackgroundWork;

        Assert.Equal(1, clipSync.StartCalls);
        Assert.Empty(notifications.Notifications);
    }

    [Fact]
    public async Task Start_CachedClips_BackgroundRevocation_ExpiresTheSession()
    {
        var notifications = new FakeNotificationService();
        var pages = new FakePageFactory();
        var tokenStore = new FakeTokenStore { Token = "stored-token" };
        var clipSync = new FakeClipSyncService { CachedClips = [Clip("cached")] };
        var api = new FakeApiClient { MeResult = null };
        var shell = CreateShell(
            pages, tokenStore, clipSync, new SessionExpiryState(), api: api, notifications: notifications);

        await shell.StartAsync(CancellationToken.None);

        // With synchronous fakes the validation may finish before StartAsync returns; what matters
        // is that the session is expired once the background work completes.
        await shell.PendingBackgroundWork;

        Assert.Same(pages.Login, shell.CurrentPage);
        Assert.Null(tokenStore.Token);
        Assert.Equal(1, clipSync.StopCalls);
        Assert.Equal(0, clipSync.StartCalls);
        var notification = Assert.Single(notifications.Notifications);
        Assert.Contains("Session expired", notification.Message);
    }

    [Fact]
    public async Task Start_CachedClips_BackgroundTransportFailure_KeepsTheWorkspaceAndOneNotice()
    {
        var notifications = new FakeNotificationService();
        var pages = new FakePageFactory();
        var tokenStore = new FakeTokenStore { Token = "stored-token" };
        var clipSync = new FakeClipSyncService
        {
            CachedClips = [Clip("cached")],
            ThrowOnStart = new ApiException("connection refused")
        };
        var api = new FakeApiClient { ThrowOnGetMe = new ApiException("server unreachable") };
        var shell = CreateShell(
            pages, tokenStore, clipSync, new SessionExpiryState(), api: api, notifications: notifications);

        await shell.StartAsync(CancellationToken.None);
        await shell.PendingBackgroundWork;

        Assert.Same(pages.Workspace, shell.CurrentPage);
        Assert.Equal("stored-token", tokenStore.Token);
        Assert.Equal(0, clipSync.StopCalls);

        // The offline notice already reports the failure; sync must not add a second one.
        Assert.Equal(0, clipSync.StartCalls);
        var notification = Assert.Single(notifications.Notifications);
        Assert.Contains("Offline", notification.Message);
        Assert.True(notification.CanRetry);
    }

    [Fact]
    public async Task Start_CachedClips_SyncFailureAfterValidation_ShowsOneOfflineNotice()
    {
        var notifications = new FakeNotificationService();
        var pages = new FakePageFactory();
        var tokenStore = new FakeTokenStore { Token = "stored-token" };
        var clipSync = new FakeClipSyncService
        {
            CachedClips = [Clip("cached")],
            ThrowOnStart = new ApiException("hub unreachable")
        };
        var api = new FakeApiClient { MeResult = new UserDto(Guid.NewGuid(), "user@example.com") };
        var shell = CreateShell(
            pages, tokenStore, clipSync, new SessionExpiryState(), api: api, notifications: notifications);

        await shell.StartAsync(CancellationToken.None);
        await shell.PendingBackgroundWork;

        Assert.Same(pages.Workspace, shell.CurrentPage);
        var notification = Assert.Single(notifications.Notifications);
        Assert.Contains("Offline", notification.Message);
    }

    [Fact]
    public async Task Start_NoCache_ValidatesTheSessionBeforeNavigating()
    {
        var (shell, pages, tokenStore, clipSync, api) = Create();
        tokenStore.Token = "stored-token";
        var gate = new TaskCompletionSource<UserDto?>();
        api.GetMeGate = gate;
        api.MeResult = new UserDto(Guid.NewGuid(), "user@example.com");

        var start = shell.StartAsync(CancellationToken.None);

        Assert.Equal(1, clipSync.LoadCacheCalls);
        Assert.Equal(1, api.GetMeCalls);
        Assert.True(shell.IsInitializing);
        Assert.Null(shell.CurrentPage);

        gate.SetResult(api.MeResult);
        await start;

        Assert.False(shell.IsInitializing);
        Assert.Same(pages.Workspace, shell.CurrentPage);
        Assert.Equal(1, clipSync.StartCalls);
    }

    [Fact]
    public async Task SessionExpired_ReportedTwice_NotifiesOnceAndSignsOutOnce()
    {
        var notifications = new FakeNotificationService();
        var pages = new FakePageFactory();
        var tokenStore = new FakeTokenStore { Token = "stored-token" };
        var clipSync = new FakeClipSyncService();
        var shell = CreateShell(
            pages, tokenStore, clipSync, new SessionExpiryState(), notifications: notifications);

        await shell.ShowWorkspaceAsync(CancellationToken.None);

        // A 401 reaches the shell both as the request result and as the client event.
        clipSync.RaiseSessionExpired();
        clipSync.RaiseSessionExpired();

        Assert.Same(pages.Login, shell.CurrentPage);
        Assert.Single(notifications.Notifications);
        Assert.Equal(1, clipSync.StopCalls);
    }

    private static (ShellViewModel Shell, FakePageFactory Pages, FakeTokenStore TokenStore, FakeClipSyncService ClipSync, FakeApiClient Api) Create(
        FakeClipboardMonitor? monitor = null,
        ClipboardCapability capability = ClipboardCapability.Supported,
        SessionExpiryState? sessionExpiry = null)
    {
        var pages = new FakePageFactory();
        var tokenStore = new FakeTokenStore();
        var clipSync = new FakeClipSyncService();
        var api = new FakeApiClient();
        var shell = CreateShell(pages, tokenStore, clipSync, sessionExpiry ?? new SessionExpiryState(), monitor, capability, api);
        return (shell, pages, tokenStore, clipSync, api);
    }

    private static ShellViewModel CreateShell(
        FakePageFactory pages,
        FakeTokenStore tokenStore,
        FakeClipSyncService clipSync,
        SessionExpiryState sessionExpiry,
        FakeClipboardMonitor? monitor = null,
        ClipboardCapability capability = ClipboardCapability.Supported,
        FakeApiClient? api = null,
        FakeNotificationService? notifications = null)
    {
        var coordinator = new ClipboardSyncCoordinator(
            monitor ?? new FakeClipboardMonitor(),
            new FakeAutoSyncSettings(),
            tokenStore,
            new FakeRealtimeClient(),
            api ?? new FakeApiClient(),
            new FakeClipboardDebounceDelay().WaitAsync,
            NullLogger<ClipboardSyncCoordinator>.Instance);

        return new ShellViewModel(
            pages,
            tokenStore,
            api ?? new FakeApiClient(),
            clipSync,
            coordinator,
            capability,
            sessionExpiry,
            notifications ?? new FakeNotificationService(),
            new FakeUiDispatcher(),
            NullLogger<ShellViewModel>.Instance);
    }

    private static ClipDto Clip(string content) => new(Guid.NewGuid(), content, null, DateTimeOffset.UtcNow);

    private static async Task WaitForAsync(Func<bool> condition)
    {
        for (var attempt = 0; attempt < 100 && !condition(); attempt++)
        {
            await Task.Delay(10);
        }
    }
}
