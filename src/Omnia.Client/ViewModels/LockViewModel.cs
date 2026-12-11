using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Omnia.Client.Services;

namespace Omnia.Client.ViewModels;

public partial class LockViewModel(IBiometricAuth biometricAuth, INavigationService navigation) : ViewModelBase
{
    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    public partial string? ErrorMessage { get; set; }

    public bool HasError => !string.IsNullOrEmpty(ErrorMessage);

    partial void OnErrorMessageChanged(string? value) => OnPropertyChanged(nameof(HasError));

    [RelayCommand]
    private async Task UnlockAsync()
    {
        IsBusy = true;
        ErrorMessage = null;

        try
        {
            if (await biometricAuth.AuthenticateAsync("Unlock Omnia to view your clips."))
            {
                navigation.Unlock();
            }
            else
            {
                ErrorMessage = "Authentication was not confirmed.";
            }
        }
        catch (Exception)
        {
            ErrorMessage = "Could not start biometric authentication.";
        }
        finally
        {
            IsBusy = false;
        }
    }
}
