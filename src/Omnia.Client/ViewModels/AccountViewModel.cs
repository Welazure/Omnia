using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Omnia.Client.Services;

namespace Omnia.Client.ViewModels;

public partial class AccountViewModel : ViewModelBase
{
    private readonly IApiClient apiClient;
    private readonly ITokenStore tokenStore;
    private readonly IClipSyncService clipSyncService;
    private readonly INavigationService navigation;
    private readonly INotificationService notifications;

    public AccountViewModel(
        IApiClient apiClient,
        ITokenStore tokenStore,
        IClipSyncService clipSyncService,
        INavigationService navigation,
        INotificationService notifications)
    {
        this.apiClient = apiClient;
        this.tokenStore = tokenStore;
        this.clipSyncService = clipSyncService;
        this.navigation = navigation;
        this.notifications = notifications;
    }

    [ObservableProperty]
    public partial string? Email { get; set; }

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    public partial string? ErrorMessage { get; set; }

    public bool HasError => !string.IsNullOrEmpty(ErrorMessage);

    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        IsBusy = true;
        ErrorMessage = null;

        try
        {
            var user = await apiClient.GetMeAsync(cancellationToken);
            Email = user?.Email;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception)
        {
            ErrorMessage = "Could not load your account.";
            notifications.ShowError(ErrorMessage, retry: () => LoadAsync(CancellationToken.None));
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void Back() => navigation.ShowWorkspace();

    [RelayCommand]
    private async Task SignOutAsync()
    {
        try
        {
            // Revokes the refresh token server-side; local state is cleared even if the call fails.
            await apiClient.LogoutAsync();
        }
        catch (Exception)
        {
            // Signing out must always work offline; local state is cleared below.
        }

        try
        {
            await clipSyncService.StopAsync();
        }
        catch (Exception)
        {
            // The token is already gone, so the connection is unusable either way.
        }

        try
        {
            await tokenStore.ClearTokenAsync();
        }
        catch (Exception)
        {
            notifications.ShowError("Could not clear the saved session. Try again.");
        }

        navigation.ShowLogin();
    }

    partial void OnErrorMessageChanged(string? value) => OnPropertyChanged(nameof(HasError));
}
