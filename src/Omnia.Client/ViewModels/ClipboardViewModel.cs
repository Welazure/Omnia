using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Omnia.Client.Services;
using Omnia.Shared.Contracts;

namespace Omnia.Client.ViewModels;

public partial class ClipboardViewModel : ViewModelBase
{
    private readonly IApiClient apiClient;
    private readonly IClipSyncService clipSyncService;
    private readonly IClipboardService clipboardService;
    private readonly INavigationService navigation;
    private readonly ToastDelay toastDelay;
    private readonly IUiDispatcher dispatcher;
    private readonly IAutoSyncSettings autoSyncSettings;
    private readonly IHapticFeedback hapticFeedback;
    private readonly INotificationService notifications;

    private int toastGeneration;
    private bool loadingAutoSync;
    private bool loadInFlight;

    public ClipboardViewModel(
        IApiClient apiClient,
        IClipSyncService clipSyncService,
        IClipboardService clipboardService,
        INavigationService navigation,
        ToastDelay toastDelay,
        IUiDispatcher dispatcher,
        IAutoSyncSettings autoSyncSettings,
        IRemoteClipNotifier remoteClipNotifier,
        IHapticFeedback hapticFeedback,
        INotificationService notifications)
    {
        this.apiClient = apiClient;
        this.clipSyncService = clipSyncService;
        this.clipboardService = clipboardService;
        this.navigation = navigation;
        this.toastDelay = toastDelay;
        this.dispatcher = dispatcher;
        this.autoSyncSettings = autoSyncSettings;
        this.hapticFeedback = hapticFeedback;
        this.notifications = notifications;

        clipSyncService.ClipsChanged += HandleClipsChanged;
        clipSyncService.StatusChanged += HandleStatusChanged;
        remoteClipNotifier.RemoteClipApplied += HandleRemoteClipApplied;
        Status = clipSyncService.Status;
        RefreshAutoSyncStatus();
        RebuildClips();
        _ = LoadAutoSyncAsync();
    }

    public ObservableCollection<ClipListItem> Clips { get; } = [];

    [ObservableProperty]
    public partial string Input { get; set; } = string.Empty;

    [ObservableProperty]
    public partial ConnectionStatus Status { get; set; }

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    public partial string? ErrorMessage { get; set; }

    [ObservableProperty]
    public partial string? InputError { get; set; }

    [ObservableProperty]
    public partial bool IsLoading { get; set; } = true;

    [ObservableProperty]
    public partial string? LoadErrorMessage { get; set; }

    [ObservableProperty]
    public partial bool IsToastVisible { get; set; }

    [ObservableProperty]
    public partial string? ToastMessage { get; set; }

    [ObservableProperty]
    public partial bool IsAutoSyncEnabled { get; set; } = true;

    [ObservableProperty]
    public partial bool HasMore { get; set; }

    [ObservableProperty]
    public partial string AutoSyncStatusText { get; set; } = "Auto-sync on";

    public bool HasError => !string.IsNullOrEmpty(ErrorMessage);

    public bool HasInputError => !string.IsNullOrEmpty(InputError);

    public bool HasLoadError => !string.IsNullOrEmpty(LoadErrorMessage);

    public bool IsConnected => Status == ConnectionStatus.Connected;

    public bool IsReconnecting => Status == ConnectionStatus.Reconnecting;

    public bool HasClips => Clips.Count > 0;

    public bool IsEmpty => !IsLoading && !HasLoadError && Clips.Count == 0;

    public bool IsSubmitEnabled => !IsBusy;

    public string SubmitLabel => IsBusy ? "Sending…" : "Send";

    /// <summary>
    /// Loads the first page of clips for the workspace. The view invokes it when the page is
    /// attached, which gives the initial loading state something real to show.
    /// </summary>
    [RelayCommand]
    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        if (loadInFlight)
        {
            return;
        }

        loadInFlight = true;
        IsLoading = true;
        LoadErrorMessage = null;

        try
        {
            await clipSyncService.RefreshAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The page is going away; there is nothing to report.
        }
        catch (Exception)
        {
            // A timeout also surfaces as OperationCanceledException without the page cancelling;
            // it must become a visible error rather than escape the command.
            LoadErrorMessage = "Could not load your clips. Check your connection and try again.";
            notifications.ShowError(LoadErrorMessage, retry: () => LoadAsync(CancellationToken.None));
        }
        finally
        {
            loadInFlight = false;
            IsLoading = false;
        }
    }

    [RelayCommand]
    private Task RetryAsync(CancellationToken cancellationToken) => LoadAsync(cancellationToken);

    [RelayCommand]
    private async Task SubmitAsync()
    {
        if (IsBusy)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(Input))
        {
            InputError = "Type a clip before sending.";
            return;
        }

        InputError = null;
        IsBusy = true;
        ErrorMessage = null;
        var content = Input;
        Input = string.Empty;

        if (!ClipLimits.IsWithinLimit(content))
        {
            Input = content;
            IsBusy = false;
            ErrorMessage = $"Clips are limited to {ClipLimits.MaxContentBytes} bytes.";
            return;
        }

        try
        {
            await apiClient.CreateClipAsync(content);
        }
        catch (Exception)
        {
            Input = content;
            ErrorMessage = "Could not send the clip.";
            notifications.ShowError("Could not send the clip. Check your connection and try again.");
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task CopyClipAsync(ClipListItem? item)
    {
        if (item is null)
        {
            return;
        }

        try
        {
            await clipboardService.SetTextAsync(item.Content);
        }
        catch (Exception)
        {
            notifications.ShowError("Could not copy the clip to the clipboard.");
            return;
        }

        hapticFeedback.Pulse();

        await ShowToastAsync("Copied");
    }

    [RelayCommand]
    private async Task DeleteClipAsync(ClipListItem? item)
    {
        if (item is null)
        {
            return;
        }

        Clips.Remove(item);
        RaiseClipStateChanged();

        try
        {
            var deleted = await apiClient.DeleteClipAsync(item.Id);
            if (!deleted)
            {
                await RefreshQuietlyAsync();
            }
        }
        catch (Exception)
        {
            notifications.ShowError("Could not delete the clip. Check your connection and try again.");
            await RefreshQuietlyAsync();
        }
    }

    [RelayCommand]
    private async Task LoadMoreAsync()
    {
        try
        {
            await clipSyncService.LoadMoreAsync();
        }
        catch (Exception)
        {
            ErrorMessage = "Could not load older clips.";
            notifications.ShowError(ErrorMessage);
        }
    }

    private async Task RefreshQuietlyAsync()
    {
        try
        {
            await clipSyncService.RefreshAsync();
        }
        catch (Exception)
        {
            // Restoring the list is best effort; the page already reports the offline status.
        }
    }

    [RelayCommand]
    private void OpenAccount() => navigation.ShowAccount();

    partial void OnStatusChanged(ConnectionStatus value)
    {
        OnPropertyChanged(nameof(IsConnected));
        OnPropertyChanged(nameof(IsReconnecting));
        RefreshAutoSyncStatus();
    }

    partial void OnIsBusyChanged(bool value)
    {
        OnPropertyChanged(nameof(IsSubmitEnabled));
        OnPropertyChanged(nameof(SubmitLabel));
    }

    partial void OnIsLoadingChanged(bool value) => OnPropertyChanged(nameof(IsEmpty));

    partial void OnLoadErrorMessageChanged(string? value)
    {
        OnPropertyChanged(nameof(HasLoadError));
        OnPropertyChanged(nameof(IsEmpty));
    }

    partial void OnInputChanged(string value) => InputError = null;

    partial void OnInputErrorChanged(string? value) => OnPropertyChanged(nameof(HasInputError));

    partial void OnIsAutoSyncEnabledChanged(bool value)
    {
        RefreshAutoSyncStatus();

        if (!loadingAutoSync)
        {
            _ = PersistAutoSyncAsync(value);
        }
    }

    partial void OnErrorMessageChanged(string? value) => OnPropertyChanged(nameof(HasError));

    private async Task LoadAutoSyncAsync()
    {
        bool enabled;
        try
        {
            enabled = await autoSyncSettings.GetEnabledAsync();
        }
        catch (Exception)
        {
            AutoSyncStatusText = "Couldn't load the auto-sync setting";
            notifications.ShowError("Couldn't load the auto-sync setting.");
            return;
        }

        loadingAutoSync = true;
        IsAutoSyncEnabled = enabled;
        loadingAutoSync = false;

        RefreshAutoSyncStatus();
    }

    private async Task PersistAutoSyncAsync(bool enabled)
    {
        try
        {
            await autoSyncSettings.SetEnabledAsync(enabled);
        }
        catch (Exception)
        {
            // A settings-file failure must not take the UI down; surface it instead.
            AutoSyncStatusText = "Couldn't save auto-sync setting";
        }
    }

    private void RefreshAutoSyncStatus()
    {
        AutoSyncStatusText = IsAutoSyncEnabled
            ? IsConnected ? "Auto-sync on" : "Auto-sync on - offline"
            : "Auto-sync paused";
    }

    private void HandleClipsChanged(object? sender, EventArgs e) => dispatcher.Post(RebuildClips);

    private void HandleStatusChanged(object? sender, ConnectionStatus status) => dispatcher.Post(() => Status = status);

    private void HandleRemoteClipApplied(object? sender, ClipDto clip) =>
        dispatcher.Post(() => _ = ShowToastAsync("Clip received from another device"));

    private async Task ShowToastAsync(string message)
    {
        ToastMessage = message;
        IsToastVisible = true;

        var generation = ++toastGeneration;
        await toastDelay(CancellationToken.None);

        if (generation == toastGeneration)
        {
            IsToastVisible = false;
            ToastMessage = null;
        }
    }

    private void RebuildClips()
    {
        Clips.Clear();
        foreach (var clip in clipSyncService.Clips)
        {
            Clips.Add(new ClipListItem(clip));
        }

        HasMore = clipSyncService.HasMore;
        RaiseClipStateChanged();
    }

    private void RaiseClipStateChanged()
    {
        OnPropertyChanged(nameof(HasClips));
        OnPropertyChanged(nameof(IsEmpty));
    }
}
