using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;
using Omnia.Client.Services;

namespace Omnia.Client.ViewModels;

public partial class ShellViewModel : ViewModelBase, INavigationService
{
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

                await ShowWorkspaceAsync(cancellationToken);
            }
            catch (ApiException exception)
            {
                logger.LogWarning(exception, "Restoring the session failed; showing login.");
                ShowLogin();
            }
        }
        finally
        {
            IsInitializing = false;
        }
    }

    public async Task ShowWorkspaceAsync(CancellationToken cancellationToken = default)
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
                notifications.ShowError(
                    "Can't reach the server. Clips will sync when the connection returns.",
                    RetrySyncAsync);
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
