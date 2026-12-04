using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;
using Omnia.Client.Services;

namespace Omnia.Client.ViewModels;

public partial class ShellViewModel : ViewModelBase, INavigationService
{
    private const string OfflineNotice =
        "Offline — showing cached clips. Reconnecting when the server is available.";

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
        ILogger<ShellViewModel> logger)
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

            try
            {
                var user = await apiClient.GetMeAsync(cancellationToken);
                if (user is null)
                {
                    await ExpireSessionAsync(cancellationToken);
                    return;
                }
            }
            catch (ApiException exception)
            {
                // An unreachable server is not a revoked session. The token may still be valid, so
                // keep it and the cached clips and open the workspace offline instead of dropping
                // the user on the login page with nothing to show. Only a 401/revoked session
                // (GetMeAsync returning null) expires the session.
                logger.LogWarning(exception, "Could not verify the session; opening the workspace offline.");
                notifications.ShowError(OfflineNotice, RetrySyncAsync);

                // The notice above already reports the offline state; the sync attempt below is
                // expected to fail against the same unreachable server.
                await OpenWorkspaceAsync(cancellationToken, notifyOnSyncFailure: false);
                return;
            }

            await ShowWorkspaceAsync(cancellationToken);
        }
        finally
        {
            IsInitializing = false;
        }
    }

    public Task ShowWorkspaceAsync(CancellationToken cancellationToken = default) =>
        OpenWorkspaceAsync(cancellationToken, notifyOnSyncFailure: true);

    private async Task OpenWorkspaceAsync(CancellationToken cancellationToken, bool notifyOnSyncFailure)
    {
        var token = await tokenStore.GetTokenAsync(cancellationToken);
        if (!string.IsNullOrWhiteSpace(token))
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

            StartAutoSync();
        }

        Navigate(pageFactory.CreateWorkspace());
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

    public void ShowLogin()
    {
        StopAutoSync();
        Navigate(pageFactory.CreateLogin());
    }

    public void ShowAccount() => Navigate(pageFactory.CreateAccount());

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
