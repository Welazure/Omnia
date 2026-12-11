using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;
using Omnia.Client.Services;
using Omnia.Shared.Contracts;

namespace Omnia.Client.ViewModels;

public partial class ShellViewModel : ViewModelBase, INavigationService
{
    private const string OfflineNotice =
        "Offline — showing cached clips. Reconnecting when the server is available.";

    // A black-holed host never answers, and HttpClient's own timeout is minutes long. Startup must
    // decide between login and the offline workspace long before that.
    private static readonly TimeSpan SessionValidationTimeout = TimeSpan.FromSeconds(10);

    private readonly IPageFactory pageFactory;
    private readonly ITokenStore tokenStore;
    private readonly IApiClient apiClient;
    private readonly IClipSyncService clipSyncService;
    private readonly ClipboardSyncCoordinator autoSyncCoordinator;
    private readonly ClipboardCapability clipboardCapability;
    private readonly SessionExpiryState sessionExpiry;
    private readonly INotificationService notifications;
    private readonly IUiDispatcher dispatcher;
    private readonly ILogger<ShellViewModel> logger;
    private readonly IBiometricAuth biometricAuth;
    private readonly IBiometricLockSettings lockSettings;

    private bool isLocked;
    private bool vaultLockActive;
    private bool pendingLock;

    // Cache-first startup finishes after the workspace is visible; tests await this instead of
    // the wall clock. Exceptions are caught inside, so the task never faults.
    private Task backgroundWork = Task.CompletedTask;

    // A 401 reaches the shell twice (the request result and the client's SessionExpired event);
    // only the first expiry may notify, stop sync, and navigate.
    private int expiryHandled;

    public ShellViewModel(
        IPageFactory pageFactory,
        ITokenStore tokenStore,
        IApiClient apiClient,
        IClipSyncService clipSyncService,
        ClipboardSyncCoordinator autoSyncCoordinator,
        ClipboardCapability clipboardCapability,
        SessionExpiryState sessionExpiry,
        INotificationService notifications,
        IUiDispatcher dispatcher,
        ILogger<ShellViewModel> logger,
        IBiometricAuth? biometricAuth = null,
        IBiometricLockSettings? lockSettings = null)
    {
        this.pageFactory = pageFactory;
        this.tokenStore = tokenStore;
        this.apiClient = apiClient;
        this.clipSyncService = clipSyncService;
        this.autoSyncCoordinator = autoSyncCoordinator;
        this.clipboardCapability = clipboardCapability;
        this.sessionExpiry = sessionExpiry;
        this.notifications = notifications;
        this.dispatcher = dispatcher;
        this.logger = logger;
        this.biometricAuth = biometricAuth ?? new NoopBiometricAuth();
        this.lockSettings = lockSettings ?? DisabledBiometricLockSettings.Instance;

        clipSyncService.SessionExpired += HandleSessionExpired;
    }

    [ObservableProperty]
    public partial ViewModelBase? CurrentPage { get; set; }

    /// <summary>
    /// True until the first session restore finishes. The shell renders a spinner for this state,
    /// so the app never shows a blank window while it decides between login and workspace.
    /// </summary>
    [ObservableProperty]
    public partial bool IsInitializing { get; set; } = true;

    public event EventHandler? CurrentPageChanged;

    /// <summary>
    /// Notifications rendered above every page, login included. A recoverable failure anywhere
    /// in the client is visible even when the current page has no inline error slot.
    /// </summary>
    public ObservableCollection<NotificationItem> Notifications => notifications.Notifications;

    /// <summary>The session validation and sync that continue after a cache-first navigation.</summary>
    internal Task PendingBackgroundWork => Volatile.Read(ref backgroundWork);

    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var token = await tokenStore.GetTokenAsync(cancellationToken);
            if (string.IsNullOrWhiteSpace(token))
            {
                ShowLogin();
                return;
            }

            vaultLockActive = await ShouldLockAsync(cancellationToken);
            isLocked = vaultLockActive;

            if (await TryLoadCacheAsync(cancellationToken))
            {
                // The cache is local: render it now, then verify the session and start syncing
                // without making the workspace wait for GetMe, the hub, or the first page.
                NavigateToWorkspace();
                backgroundWork = ContinueCachedSessionAsync(cancellationToken);
                return;
            }

            await RestoreSessionAsync(cancellationToken);
        }
        finally
        {
            IsInitializing = false;
        }
    }

    public Task ShowWorkspaceAsync(CancellationToken cancellationToken = default) =>
        OpenWorkspaceAsync(cancellationToken, notifyOnSyncFailure: true);

    private async Task<bool> TryLoadCacheAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await clipSyncService.LoadCacheAsync(cancellationToken);
        }
        catch (Exception exception) when (!IsCallerCancellation(exception, cancellationToken))
        {
            logger.LogWarning(exception, "Loading the clip cache failed; validating the session instead.");
            return false;
        }
    }

    /// <summary>
    /// Finishes a cache-first startup: a revoked session expires, an unreachable server keeps the
    /// cached workspace with one offline notice, and a valid session starts sync.
    /// </summary>
    private async Task ContinueCachedSessionAsync(CancellationToken cancellationToken)
    {
        UserDto? user;
        try
        {
            user = await apiClient.GetMeAsync(cancellationToken);
        }
        catch (Exception exception) when (!IsCallerCancellation(exception, cancellationToken))
        {
            // An unreachable server is not a revoked session: keep the token and the cached clips.
            logger.LogWarning(exception, "Could not verify the cached session; staying offline.");
            notifications.ShowError(OfflineNotice, RetrySyncAsync);
            return;
        }

        if (user is null)
        {
            // A 401 is proof of a revoked session, unlike an unreachable server.
            await ExpireSessionAsync(cancellationToken);
            return;
        }

        await StartSyncAsync(cancellationToken, notifyOnSyncFailure: true);
    }

    private async Task RestoreSessionAsync(CancellationToken cancellationToken)
    {
        UserDto? user = null;
        var verified = false;

        try
        {
            (verified, user) = await TryGetMeAsync(cancellationToken);
        }
        catch (Exception exception) when (!IsCallerCancellation(exception, cancellationToken))
        {
            logger.LogWarning(exception, "Could not verify the session; opening the workspace offline.");
        }

        if (!verified)
        {
            // The notice reports the offline state, so the sync attempt that follows must not
            // report it a second time.
            notifications.ShowError(OfflineNotice, RetrySyncAsync);
            NavigateToWorkspace();
            backgroundWork = StartSyncAsync(cancellationToken, notifyOnSyncFailure: false);
            return;
        }

        if (user is null)
        {
            await ExpireSessionAsync(cancellationToken);
            return;
        }

        await ShowWorkspaceAsync(cancellationToken);
    }

    /// <summary>
    /// Validates the session with a bound so a host that drops packets cannot hold the spinner for
    /// HttpClient's full timeout. Returns <c>Verified = false</c> when the server never answered.
    /// </summary>
    private async Task<(bool Verified, UserDto? User)> TryGetMeAsync(CancellationToken cancellationToken)
    {
        var request = apiClient.GetMeAsync(cancellationToken);
        var timeout = Task.Delay(SessionValidationTimeout, cancellationToken);

        if (await Task.WhenAny(request, timeout) != request)
        {
            cancellationToken.ThrowIfCancellationRequested();

            // The abandoned request may still fault; observe it so it is not unobserved.
            _ = request.ContinueWith(
                static task => _ = task.Exception,
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);

            return (false, null);
        }

        return (true, await request);
    }

    private async Task OpenWorkspaceAsync(CancellationToken cancellationToken, bool notifyOnSyncFailure)
    {
        vaultLockActive = await ShouldLockAsync(cancellationToken);

        var token = await tokenStore.GetTokenAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(token))
        {
            Navigate(pageFactory.CreateWorkspace());
            return;
        }

        await StartSyncAsync(cancellationToken, notifyOnSyncFailure);
        NavigateToWorkspace();
    }

    private async Task StartSyncAsync(CancellationToken cancellationToken, bool notifyOnSyncFailure)
    {
        try
        {
            await clipSyncService.StartAsync(cancellationToken);
        }
        catch (Exception exception) when (!IsCallerCancellation(exception, cancellationToken))
        {
            // Sign-in already succeeded; a hub or first-page failure must not block the
            // workspace. This includes the hub's own timeout cancellation, which is not a
            // user cancellation and used to escape the command and kill the Android process.
            logger.LogWarning(exception, "Starting clip sync failed; opening the workspace offline.");
            if (notifyOnSyncFailure)
            {
                notifications.ShowError(OfflineNotice, RetrySyncAsync);
            }
        }
    }

    private void NavigateToWorkspace()
    {
        if (isLocked)
        {
            // Do not construct the clip workspace or start clipboard polling while locked.
            Navigate(pageFactory.CreateLock());
            return;
        }

        // A new session may expire again later; the guard only suppresses duplicate expiries.
        Interlocked.Exchange(ref expiryHandled, 0);
        Navigate(pageFactory.CreateWorkspace());
        StartAutoSync();
    }

    private async Task RetrySyncAsync()
    {
        try
        {
            await clipSyncService.StartAsync(CancellationToken.None);
        }
        catch (Exception exception)
        {
            // The notification's retry button must never throw back into the UI thread.
            logger.LogWarning(exception, "Retrying clip sync failed.");
            notifications.ShowError("Still can't reach the server. Check your connection and try again.");
        }
    }

    /// <summary>
    /// True only when the exception is a cancellation requested by the caller. A timeout inside
    /// HTTP or SignalR also surfaces as <see cref="OperationCanceledException"/> but is recoverable.
    /// </summary>
    private static bool IsCallerCancellation(Exception exception, CancellationToken cancellationToken) =>
        exception is OperationCanceledException && cancellationToken.IsCancellationRequested;

    public void ShowWorkspace() => NavigateToWorkspace();

    public void ShowLogin()
    {
        isLocked = false;
        StopAutoSync();
        Navigate(pageFactory.CreateLogin());
    }

    public void ShowAccount() => Navigate(pageFactory.CreateAccount());

    public void RequestLock()
    {
        if (vaultLockActive && !isLocked)
        {
            pendingLock = true;
        }
    }

    public void ApplyPendingLock()
    {
        if (!pendingLock)
        {
            return;
        }

        pendingLock = false;
        Lock();
    }

    public void Lock()
    {
        if (!vaultLockActive || isLocked)
        {
            return;
        }

        isLocked = true;
        StopAutoSync();
        Navigate(pageFactory.CreateLock());
    }

    public void Unlock()
    {
        isLocked = false;
        NavigateToWorkspace();
    }

    public async Task RefreshVaultLockStateAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            vaultLockActive = await ShouldLockAsync(cancellationToken);
            if (!vaultLockActive)
            {
                isLocked = false;
            }
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Could not read the vault lock state.");
        }
    }

    private async Task<bool> ShouldLockAsync(CancellationToken cancellationToken)
    {
        if (!await lockSettings.GetEnabledAsync(cancellationToken))
        {
            return false;
        }

        return await biometricAuth.GetAvailabilityAsync(cancellationToken) == BiometricAvailability.Available;
    }

    private void StartAutoSync()
    {
        // A Manual head cannot read the clipboard continuously, so it never starts the monitor.
        if (clipboardCapability != ClipboardCapability.Manual)
        {
            autoSyncCoordinator.Start();
        }
    }

    private void StopAutoSync()
    {
        // Navigation is synchronous; the monitor teardown is best effort and the token/connection
        // gates already block uploads and applies once signed out.
        _ = autoSyncCoordinator.StopAsync();
    }

    private void HandleSessionExpired(object? sender, EventArgs e) =>
        dispatcher.Post(() => _ = ExpireSessionAsync(CancellationToken.None));

    private async Task ExpireSessionAsync(CancellationToken cancellationToken)
    {
        // The same 401 arrives both as GetMeAsync's null result and as the client's
        // SessionExpired event; only the first expiry may notify, stop sync, and navigate.
        if (Interlocked.Exchange(ref expiryHandled, 1) == 1)
        {
            return;
        }

        sessionExpiry.MarkExpired();
        notifications.ShowInfo("Session expired. Please sign in again.");

        try
        {
            await clipSyncService.StopAsync(cancellationToken);
        }
        catch (Exception exception)
        {
            logger.LogDebug(exception, "Stopping sync after session expiry failed.");
        }

        try
        {
            await tokenStore.ClearTokenAsync(cancellationToken);
        }
        catch (Exception exception) when (!IsCallerCancellation(exception, cancellationToken))
        {
            // Signing out locally is best effort; the login page is still the right destination.
            logger.LogWarning(exception, "Clearing the expired session token failed.");
        }

        ShowLogin();
    }

    private void Navigate(ViewModelBase page)
    {
        CurrentPage = page;
        CurrentPageChanged?.Invoke(this, EventArgs.Empty);
    }
}
