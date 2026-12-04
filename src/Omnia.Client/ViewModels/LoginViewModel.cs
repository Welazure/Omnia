using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Omnia.Client.Services;

namespace Omnia.Client.ViewModels;

public partial class LoginViewModel : ViewModelBase
{
    private readonly IApiClient apiClient;
    private readonly ITokenStore tokenStore;
    private readonly INavigationService navigation;

    public LoginViewModel(
        IApiClient apiClient,
        ITokenStore tokenStore,
        INavigationService navigation,
        SessionExpiryState sessionExpiry)
    {
        this.apiClient = apiClient;
        this.tokenStore = tokenStore;
        this.navigation = navigation;

        if (sessionExpiry.ConsumeExpired())
        {
            ErrorMessage = "Session expired. Please sign in again.";
        }
    }

    [ObservableProperty]
    public partial string Email { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Password { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsRegisterMode { get; set; }

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    public partial string? ErrorMessage { get; set; }

    [ObservableProperty]
    public partial string? EmailError { get; set; }

    [ObservableProperty]
    public partial string? PasswordError { get; set; }

    public string SubmitLabel => IsBusy
        ? IsRegisterMode ? "Signing up…" : "Signing in…"
        : IsRegisterMode ? "Sign up" : "Sign in";

    public string ToggleLabel => IsRegisterMode ? "Have an account? Sign in" : "No account? Sign up";

    public bool HasError => !string.IsNullOrEmpty(ErrorMessage);

    public bool HasEmailError => !string.IsNullOrEmpty(EmailError);

    public bool HasPasswordError => !string.IsNullOrEmpty(PasswordError);

    public bool IsSubmitEnabled => !IsBusy;

    [RelayCommand]
    private async Task SubmitAsync(CancellationToken cancellationToken)
    {
        if (IsBusy)
        {
            return;
        }

        if (!Validate())
        {
            return;
        }

        IsBusy = true;
        ErrorMessage = null;

        try
        {
            var response = IsRegisterMode
                ? await apiClient.RegisterAsync(Email, Password, cancellationToken)
                : await apiClient.LoginAsync(Email, Password, cancellationToken);

            if (response is null)
            {
                ErrorMessage = IsRegisterMode
                    ? "That email is already registered."
                    : "Invalid email or password.";
                return;
            }

            await tokenStore.SaveTokenAsync(response.Token, cancellationToken);
            await tokenStore.SaveRefreshTokenAsync(response.RefreshToken, cancellationToken);
            await navigation.ShowWorkspaceAsync(cancellationToken);
        }
        catch (ApiException exception)
        {
            ErrorMessage = exception.Message;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // The command runs on the UI thread: an escaping exception kills the process on
            // Android. Anything unexpected becomes a visible error instead.
            ErrorMessage = "Could not reach the server. Check your connection and try again.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private Task RetryAsync(CancellationToken cancellationToken) => SubmitAsync(cancellationToken);

    [RelayCommand]
    private void ToggleMode() => IsRegisterMode = !IsRegisterMode;

    private bool Validate()
    {
        EmailError = string.IsNullOrWhiteSpace(Email) ? "Enter your email address." : null;
        PasswordError = string.IsNullOrWhiteSpace(Password) ? "Enter your password." : null;

        return !HasEmailError && !HasPasswordError;
    }

    partial void OnIsRegisterModeChanged(bool value)
    {
        OnPropertyChanged(nameof(SubmitLabel));
        OnPropertyChanged(nameof(ToggleLabel));
    }

    partial void OnIsBusyChanged(bool value)
    {
        OnPropertyChanged(nameof(SubmitLabel));
        OnPropertyChanged(nameof(IsSubmitEnabled));
    }

    partial void OnEmailChanged(string value) => EmailError = null;

    partial void OnPasswordChanged(string value) => PasswordError = null;

    partial void OnEmailErrorChanged(string? value) => OnPropertyChanged(nameof(HasEmailError));

    partial void OnPasswordErrorChanged(string? value) => OnPropertyChanged(nameof(HasPasswordError));

    partial void OnErrorMessageChanged(string? value) => OnPropertyChanged(nameof(HasError));
}
