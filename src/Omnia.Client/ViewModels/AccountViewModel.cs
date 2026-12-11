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
    private readonly IBiometricAuth biometricAuth;
    private readonly IBiometricLockSettings lockSettings;

    public AccountViewModel(
        IApiClient apiClient,
        ITokenStore tokenStore,
        IClipSyncService clipSyncService,
        INavigationService navigation,
        INotificationService notifications,
        IBiometricAuth? biometricAuth = null,
        IBiometricLockSettings? lockSettings = null)
    {
        this.apiClient = apiClient;
        this.tokenStore = tokenStore;
        this.clipSyncService = clipSyncService;
        this.navigation = navigation;
        this.notifications = notifications;
        this.biometricAuth = biometricAuth ?? new NoopBiometricAuth();
        this.lockSettings = lockSettings ?? DisabledBiometricLockSettings.Instance;
    }

    [ObservableProperty]
    public partial string? Email { get; set; }

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    public partial string? ErrorMessage { get; set; }

    [ObservableProperty]
    public partial string? DeletePassword { get; set; }

    [ObservableProperty]
    public partial bool IsConfirmingDelete { get; set; }

    [ObservableProperty]
    public partial bool BiometricLockEnabled { get; set; }

    [ObservableProperty]
    public partial bool BiometricAvailable { get; set; }

    [ObservableProperty]
    public partial string? BiometricStatus { get; set; }

    public bool HasError => !string.IsNullOrEmpty(ErrorMessage);

    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        await LoadBiometricStateAsync(cancellationToken);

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
    private async Task ToggleBiometricLockAsync()
    {
        if (!BiometricAvailable && !BiometricLockEnabled)
        {
            ErrorMessage = BiometricStatus ?? "Biometric unlock is not available on this device.";
            return;
        }

        try
        {
            var next = !BiometricLockEnabled;
            await lockSettings.SetEnabledAsync(next);
            BiometricLockEnabled = next;
            await navigation.RefreshVaultLockStateAsync();
            ErrorMessage = null;
        }
        catch (Exception)
        {
            ErrorMessage = "Could not save the vault lock setting.";
        }
    }

    [RelayCommand]
    private void LockNow() => navigation.Lock();

    private async Task LoadBiometricStateAsync(CancellationToken cancellationToken)
    {
        try
        {
            BiometricLockEnabled = await lockSettings.GetEnabledAsync(cancellationToken);
            var availability = await biometricAuth.GetAvailabilityAsync(cancellationToken);
            BiometricAvailable = availability == BiometricAvailability.Available;
            BiometricStatus = availability switch
            {
                BiometricAvailability.Available => "Windows Hello / fingerprint is available.",
                BiometricAvailability.NotEnrolled => "Set up a fingerprint or Windows Hello first.",
                _ => "Biometric unlock is not available on this device."
            };
        }
        catch (Exception)
        {
            BiometricAvailable = false;
            BiometricStatus = "Could not read the vault lock setting.";
        }
    }

    [RelayCommand]
    private void ShowDeleteConfirmation()
    {
        IsConfirmingDelete = true;
        ErrorMessage = null;
    }

    [RelayCommand]
    private void CancelDelete()
    {
        IsConfirmingDelete = false;
        DeletePassword = null;
        ErrorMessage = null;
    }

    [RelayCommand]
    private async Task DeleteAccountAsync()
    {
        if (string.IsNullOrWhiteSpace(DeletePassword))
        {
            ErrorMessage = "Enter your password to delete the account.";
            return;
        }

        IsBusy = true;
        ErrorMessage = null;

        try
        {
            if (!await apiClient.DeleteAccountAsync(DeletePassword))
            {
                ErrorMessage = "Password is incorrect.";
                return;
            }

            await StopSyncAndClearTokenAsync();
            navigation.ShowLogin();
        }
        catch (Exception)
        {
            ErrorMessage = "Could not delete the account. Try again.";
            notifications.ShowError(ErrorMessage, retry: () => DeleteAccountAsync());
        }
        finally
        {
            IsBusy = false;
        }
    }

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

        await StopSyncAndClearTokenAsync();
        navigation.ShowLogin();
    }

    private async Task StopSyncAndClearTokenAsync()
    {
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
    }

    partial void OnErrorMessageChanged(string? value) => OnPropertyChanged(nameof(HasError));
}
