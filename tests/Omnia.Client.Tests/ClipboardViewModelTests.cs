using Omnia.Client.Services;
using Omnia.Client.Tests.Fakes;
using Omnia.Client.ViewModels;
using Omnia.Shared.Contracts;

namespace Omnia.Client.Tests;

public sealed class ClipboardViewModelTests
{
    [Fact]
    public async Task Submit_NonEmptyInput_CreatesClipAndClearsInput()
    {
        var (viewModel, api, _, _, _) = Create();
        viewModel.Input = "hello";

        await viewModel.SubmitCommand.ExecuteAsync(null);

        Assert.Equal(1, api.CreateCalls);
        Assert.Equal("hello", api.LastCreateContent);
        Assert.Equal(string.Empty, viewModel.Input);
        Assert.Null(viewModel.ErrorMessage);
        Assert.False(viewModel.IsBusy);
    }

    [Fact]
    public async Task Submit_EmptyInput_DoesNothing()
    {
        var (viewModel, api, _, _, _) = Create();
        viewModel.Input = "   ";

        await viewModel.SubmitCommand.ExecuteAsync(null);

        Assert.Equal(0, api.CreateCalls);
    }

    [Fact]
    public async Task Submit_CreateFails_RestoresInputAndShowsError()
    {
        var (viewModel, api, _, _, _) = Create();
        api.ThrowOnCreate = new ApiException("server down");
        viewModel.Input = "hello";

        await viewModel.SubmitCommand.ExecuteAsync(null);

        Assert.Equal("hello", viewModel.Input);
        Assert.NotNull(viewModel.ErrorMessage);
        Assert.False(viewModel.IsBusy);
    }

    [Fact]
    public async Task Submit_CreateFails_PublishesAShellNotification()
    {
        var notifications = new FakeNotificationService();
        var api = new FakeApiClient { ThrowOnCreate = new HttpRequestException("offline") };
        var viewModel = new ClipboardViewModel(
            api,
            new FakeClipSyncService(),
            new FakeClipboardService(),
            new FakeNavigationService(),
            _ => Task.CompletedTask,
            new FakeUiDispatcher(),
            new FakeAutoSyncSettings(),
            new FakeRemoteClipNotifier(),
            new FakeHapticFeedback(),
            notifications)
        {
            Input = "hello"
        };

        await viewModel.SubmitCommand.ExecuteAsync(null);

        var notification = Assert.Single(notifications.Notifications);
        Assert.True(notification.IsError);
        Assert.Equal("hello", viewModel.Input);
    }

    [Fact]
    public async Task Submit_OversizedInput_RejectsWithoutUploadAndKeepsInput()
    {
        var (viewModel, api, _, _, _) = Create();
        viewModel.Input = new string('a', ClipLimits.MaxContentBytes + 1);

        await viewModel.SubmitCommand.ExecuteAsync(null);

        Assert.Equal(0, api.CreateCalls);
        Assert.Equal(ClipLimits.MaxContentBytes + 1, viewModel.Input.Length);
        Assert.NotNull(viewModel.ErrorMessage);
        Assert.False(viewModel.IsBusy);
    }

    [Fact]
    public void Constructor_LoadsExistingClips()
    {
        var (viewModel, _, _, _, _) = Create(clips: [Clip("a"), Clip("b")]);

        Assert.Equal(2, viewModel.Clips.Count);
        Assert.Equal("a", viewModel.Clips[0].Content);
        Assert.Equal("b", viewModel.Clips[1].Content);
    }

    [Fact]
    public void ClipsChanged_RebuildsListWithoutManualRefresh()
    {
        var (viewModel, _, clipSync, _, _) = Create(clips: [Clip("a")]);
        Assert.Single(viewModel.Clips);

        clipSync.Clips = [Clip("new"), Clip("a")];
        clipSync.RaiseClipsChanged();

        Assert.Equal(2, viewModel.Clips.Count);
        Assert.Equal("new", viewModel.Clips[0].Content);
    }

    [Fact]
    public async Task CopyClip_SetsClipboardTextAndShowsToast()
    {
        var gate = new TaskCompletionSource();
        var (viewModel, _, _, clipboard, _) = Create(delay: _ => gate.Task, clips: [Clip("hello")]);

        var copy = viewModel.CopyClipCommand.ExecuteAsync(viewModel.Clips[0]);

        Assert.Equal(1, clipboard.SetTextCalls);
        Assert.Equal("hello", clipboard.LastText);
        Assert.True(viewModel.IsToastVisible);
        Assert.Equal("Copied", viewModel.ToastMessage);

        gate.SetResult();
        await copy;

        Assert.False(viewModel.IsToastVisible);
        Assert.Null(viewModel.ToastMessage);
    }

    [Fact]
    public async Task CopyClip_SecondCopy_KeepsToastVisibleUntilLatestDelayCompletes()
    {
        var first = new TaskCompletionSource();
        var second = new TaskCompletionSource();
        var pending = new Queue<TaskCompletionSource>([first, second]);
        var (viewModel, _, _, _, _) = Create(delay: _ => pending.Dequeue().Task, clips: [Clip("a"), Clip("b")]);

        var firstCopy = viewModel.CopyClipCommand.ExecuteAsync(viewModel.Clips[0]);
        var secondCopy = viewModel.CopyClipCommand.ExecuteAsync(viewModel.Clips[1]);

        first.SetResult();
        await firstCopy;

        Assert.True(viewModel.IsToastVisible);

        second.SetResult();
        await secondCopy;

        Assert.False(viewModel.IsToastVisible);
    }

    [Fact]
    public async Task DeleteClip_CallsApiAndRemovesLocally()
    {
        var first = Clip("first");
        var second = Clip("second");
        var (viewModel, api, _, _, _) = Create(clips: [first, second]);

        await viewModel.DeleteClipCommand.ExecuteAsync(viewModel.Clips.First(item => item.Id == first.Id));

        Assert.Equal(1, api.DeleteCalls);
        Assert.Equal(first.Id, api.LastDeleteId);
        Assert.DoesNotContain(viewModel.Clips, item => item.Id == first.Id);
        Assert.Contains(viewModel.Clips, item => item.Id == second.Id);
    }

    [Fact]
    public async Task DeleteClip_ServerFailure_ReconcilesFromServer()
    {
        var first = Clip("first");
        var second = Clip("second");
        var (viewModel, api, _, _, _) = Create(clips: [first, second]);
        api.ThrowOnDelete = new ApiException("server down");

        await viewModel.DeleteClipCommand.ExecuteAsync(viewModel.Clips.First(item => item.Id == first.Id));

        Assert.Equal(2, viewModel.Clips.Count);
    }

    [Fact]
    public void Status_Connected_SetsConnectedIndicator()
    {
        var (viewModel, _, clipSync, _, _) = Create();

        clipSync.Status = ConnectionStatus.Connected;

        Assert.True(viewModel.IsConnected);
        Assert.False(viewModel.IsReconnecting);
        Assert.Equal(ConnectionStatus.Connected, viewModel.Status);
    }

    [Fact]
    public void Status_Reconnecting_SetsReconnectingIndicator()
    {
        var (viewModel, _, clipSync, _, _) = Create();

        clipSync.Status = ConnectionStatus.Reconnecting;

        Assert.True(viewModel.IsReconnecting);
        Assert.False(viewModel.IsConnected);
    }

    [Fact]
    public void Status_OtherStatuses_ShowNeitherIndicator()
    {
        var (viewModel, _, clipSync, _, _) = Create();

        clipSync.Status = ConnectionStatus.Disconnected;

        Assert.False(viewModel.IsConnected);
        Assert.False(viewModel.IsReconnecting);
    }

    [Fact]
    public void OpenAccount_NavigatesToAccount()
    {
        var (viewModel, _, _, _, navigation) = Create();

        viewModel.OpenAccountCommand.Execute(null);

        Assert.Equal(1, navigation.ShowAccountCalls);
    }

    [Fact]
    public void AutoSync_DefaultsToEnabled()
    {
        var (viewModel, _, _, _, _) = Create();

        Assert.True(viewModel.IsAutoSyncEnabled);
    }

    [Fact]
    public void AutoSync_StoredDisabledState_IsLoaded()
    {
        var settings = new FakeAutoSyncSettings { IsEnabled = false };

        var (viewModel, _, _, _, _) = Create(settings: settings);

        Assert.False(viewModel.IsAutoSyncEnabled);
    }

    [Fact]
    public void AutoSync_LoadingStoredState_DoesNotRewriteSettings()
    {
        var settings = new FakeAutoSyncSettings { IsEnabled = false };

        Create(settings: settings);

        Assert.Equal(0, settings.SetCalls);
    }

    [Fact]
    public void AutoSync_Toggle_PersistsThroughSettings()
    {
        var settings = new FakeAutoSyncSettings();
        var (viewModel, _, _, _, _) = Create(settings: settings);

        viewModel.IsAutoSyncEnabled = false;

        Assert.Equal(1, settings.SetCalls);
        Assert.False(settings.IsEnabled);
    }

    [Fact]
    public void AutoSyncStatus_Disabled_ShowsPaused()
    {
        var (viewModel, _, _, _, _) = Create(settings: new FakeAutoSyncSettings { IsEnabled = false });

        Assert.Equal("Auto-sync paused", viewModel.AutoSyncStatusText);
    }

    [Fact]
    public void AutoSyncStatus_EnabledConnected_ShowsOn()
    {
        var (viewModel, _, clipSync, _, _) = Create();

        clipSync.Status = ConnectionStatus.Connected;

        Assert.Equal("Auto-sync on", viewModel.AutoSyncStatusText);
    }

    [Fact]
    public void AutoSyncStatus_EnabledOffline_ShowsOffline()
    {
        var (viewModel, _, _, _, _) = Create();

        Assert.Equal("Auto-sync on - offline", viewModel.AutoSyncStatusText);
    }

    [Fact]
    public async Task Paused_SubmitStillCreatesClip()
    {
        var (viewModel, api, _, _, _) = Create(settings: new FakeAutoSyncSettings { IsEnabled = false });
        viewModel.Input = "hello";

        await viewModel.SubmitCommand.ExecuteAsync(null);

        Assert.Equal(1, api.CreateCalls);
        Assert.Equal("hello", api.LastCreateContent);
    }

    [Fact]
    public async Task Paused_CopyStillWritesClipboard()
    {
        var (viewModel, _, _, clipboard, _) = Create(
            settings: new FakeAutoSyncSettings { IsEnabled = false },
            clips: [Clip("hello")]);

        await viewModel.CopyClipCommand.ExecuteAsync(viewModel.Clips[0]);

        Assert.Equal(1, clipboard.SetTextCalls);
        Assert.Equal("hello", clipboard.LastText);
    }

    [Fact]
    public async Task Paused_DeleteStillRemovesClip()
    {
        var first = Clip("first");
        var (viewModel, api, _, _, _) = Create(
            settings: new FakeAutoSyncSettings { IsEnabled = false },
            clips: [first]);

        await viewModel.DeleteClipCommand.ExecuteAsync(viewModel.Clips[0]);

        Assert.Equal(1, api.DeleteCalls);
        Assert.Empty(viewModel.Clips);
    }

    [Fact]
    public async Task Load_ShowsLoadingStateUntilRefreshCompletes()
    {
        var gate = new TaskCompletionSource();
        var (viewModel, _, clipSync, _, _) = Create();
        clipSync.RefreshGate = gate;

        Assert.True(viewModel.IsLoading);
        Assert.False(viewModel.IsEmpty);

        var load = viewModel.LoadCommand.ExecuteAsync(null);

        Assert.True(viewModel.IsLoading);
        Assert.False(viewModel.IsEmpty);

        gate.SetResult();
        await load;

        Assert.False(viewModel.IsLoading);
        Assert.True(viewModel.IsEmpty);
    }

    [Fact]
    public async Task Load_Failure_ShowsRetryStateAndRetryReloads()
    {
        var (viewModel, _, clipSync, _, _) = Create();
        clipSync.ThrowOnRefresh = new ApiException("server down");

        await viewModel.LoadCommand.ExecuteAsync(null);

        Assert.False(viewModel.IsLoading);
        Assert.True(viewModel.HasLoadError);
        Assert.False(viewModel.IsEmpty);

        clipSync.ThrowOnRefresh = null;
        await viewModel.RetryCommand.ExecuteAsync(null);

        Assert.False(viewModel.HasLoadError);
        Assert.True(viewModel.IsEmpty);
        Assert.Equal(2, clipSync.RefreshCalls);
    }

    [Fact]
    public async Task EmptyState_IsHiddenWhenClipsExist()
    {
        var (viewModel, _, _, _, _) = Create(clips: [Clip("a")]);

        await viewModel.LoadCommand.ExecuteAsync(null);

        Assert.True(viewModel.HasClips);
        Assert.False(viewModel.IsEmpty);
    }

    [Fact]
    public async Task Submit_WhitespaceInput_ShowsInputErrorAndDoesNotCreate()
    {
        var (viewModel, api, _, _, _) = Create();
        viewModel.Input = "   ";

        await viewModel.SubmitCommand.ExecuteAsync(null);

        Assert.True(viewModel.HasInputError);
        Assert.Equal(0, api.CreateCalls);

        viewModel.Input = "hello";

        Assert.False(viewModel.HasInputError);
    }

    [Fact]
    public async Task Submit_WhileInFlight_ShowsLoadingStateAndPreventsDoubleSubmit()
    {
        var gate = new TaskCompletionSource<ClipDto?>();
        var (viewModel, api, _, _, _) = Create();
        api.CreateGate = gate;
        viewModel.Input = "hello";

        var first = viewModel.SubmitCommand.ExecuteAsync(null);

        Assert.True(viewModel.IsBusy);
        Assert.False(viewModel.IsSubmitEnabled);
        Assert.Equal("Sending…", viewModel.SubmitLabel);

        viewModel.SubmitCommand.Execute(null);

        Assert.Equal(1, api.CreateCalls);

        gate.SetResult(null);
        await first;

        Assert.False(viewModel.IsBusy);
        Assert.True(viewModel.IsSubmitEnabled);
        Assert.Equal("Send", viewModel.SubmitLabel);
    }

    [Fact]
    public async Task RemoteClip_ShowsInAppToast()
    {
        var gate = new TaskCompletionSource();
        var notifier = new FakeRemoteClipNotifier();
        var (viewModel, _, _, _, _) = Create(delay: _ => gate.Task, notifier: notifier);

        notifier.RaiseRemoteClipApplied(Clip("from-phone"));

        Assert.True(viewModel.IsToastVisible);
        Assert.Equal("Clip received from another device", viewModel.ToastMessage);

        gate.SetResult();
        await WaitUntilAsync(() => !viewModel.IsToastVisible);

        Assert.Null(viewModel.ToastMessage);
    }

    [Fact]
    public async Task CopyClip_PulsesDeviceFeedback()
    {
        var haptic = new FakeHapticFeedback();
        var (viewModel, _, _, _, _) = Create(haptic: haptic, clips: [Clip("hello")]);

        await viewModel.CopyClipCommand.ExecuteAsync(viewModel.Clips[0]);

        Assert.Equal(1, haptic.PulseCalls);
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var attempt = 0; attempt < 100 && !condition(); attempt++)
        {
            await Task.Delay(10);
        }
    }

    private static (ClipboardViewModel ViewModel, FakeApiClient Api, FakeClipSyncService ClipSync, FakeClipboardService Clipboard, FakeNavigationService Navigation) Create(
        ToastDelay? delay = null,
        FakeAutoSyncSettings? settings = null,
        FakeRemoteClipNotifier? notifier = null,
        FakeHapticFeedback? haptic = null,
        params ClipDto[] clips)
    {
        var api = new FakeApiClient();
        var clipSync = new FakeClipSyncService { Clips = clips };
        var clipboard = new FakeClipboardService();
        var navigation = new FakeNavigationService();
        var viewModel = new ClipboardViewModel(
            api,
            clipSync,
            clipboard,
            navigation,
            delay ?? (_ => Task.CompletedTask),
            new FakeUiDispatcher(),
            settings ?? new FakeAutoSyncSettings(),
            notifier ?? new FakeRemoteClipNotifier(),
            haptic ?? new FakeHapticFeedback(),
            new FakeNotificationService());
        return (viewModel, api, clipSync, clipboard, navigation);
    }

    private static ClipDto Clip(string content) => new(Guid.NewGuid(), content, null, DateTimeOffset.UtcNow);
}
