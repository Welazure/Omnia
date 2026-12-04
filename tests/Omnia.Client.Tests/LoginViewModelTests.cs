using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging.Abstractions;
using Omnia.Client.Services;
using Omnia.Client.Tests.Fakes;
using Omnia.Client.ViewModels;
using Omnia.Shared.Contracts;

namespace Omnia.Client.Tests;

public sealed class LoginViewModelTests
{
    private static readonly UserDto User = new(Guid.NewGuid(), "user@example.com");

    [Fact]
    public async Task Submit_Register_SavesTokenAndNavigatesToWorkspace()
    {
        var (viewModel, api, tokenStore, navigation, _) = Create();
        api.RegisterResult = new AuthResponse("register-token", "register-refresh", DateTimeOffset.UtcNow.AddMinutes(15), User);
        viewModel.IsRegisterMode = true;
        viewModel.Email = "user@example.com";
        viewModel.Password = "password";

        await viewModel.SubmitCommand.ExecuteAsync(null);

        Assert.Equal(1, api.RegisterCalls);
        Assert.Equal(0, api.LoginCalls);
        Assert.Equal("register-token", tokenStore.Token);
        Assert.Equal("register-refresh", tokenStore.RefreshToken);
        Assert.Equal(1, navigation.ShowWorkspaceCalls);
        Assert.Null(viewModel.ErrorMessage);
    }

    [Fact]
    public async Task Submit_Login_SavesTokenAndNavigatesToWorkspace()
    {
        var (viewModel, api, tokenStore, navigation, _) = Create();
        api.LoginResult = new AuthResponse("login-token", "login-refresh", DateTimeOffset.UtcNow.AddMinutes(15), User);
        viewModel.Email = "user@example.com";
        viewModel.Password = "password";

        await viewModel.SubmitCommand.ExecuteAsync(null);

        Assert.Equal(1, api.LoginCalls);
        Assert.Equal(0, api.RegisterCalls);
        Assert.Equal("login-token", tokenStore.Token);
        Assert.Equal("login-refresh", tokenStore.RefreshToken);
        Assert.Equal(1, navigation.ShowWorkspaceCalls);
    }

    [Fact]
    public async Task Submit_Login_InvalidCredentials_ShowsErrorAndDoesNotStoreOrNavigate()
    {
        var (viewModel, api, tokenStore, navigation, _) = Create();
        api.LoginResult = null;
        viewModel.Email = "user@example.com";
        viewModel.Password = "wrong";

        await viewModel.SubmitCommand.ExecuteAsync(null);

        Assert.NotNull(viewModel.ErrorMessage);
        Assert.Null(tokenStore.Token);
        Assert.Equal(0, navigation.ShowWorkspaceCalls);
        Assert.False(viewModel.IsBusy);
    }

    [Fact]
    public async Task Submit_Register_DuplicateEmail_ShowsErrorAndDoesNotStore()
    {
        var (viewModel, api, tokenStore, _, _) = Create();
        api.RegisterResult = null;
        viewModel.IsRegisterMode = true;
        viewModel.Email = "user@example.com";
        viewModel.Password = "password";

        await viewModel.SubmitCommand.ExecuteAsync(null);

        Assert.NotNull(viewModel.ErrorMessage);
        Assert.Contains("already registered", viewModel.ErrorMessage);
        Assert.Null(tokenStore.Token);
    }

    [Fact]
    public async Task Submit_TransportFailure_ShowsReachabilityError()
    {
        var (viewModel, api, _, navigation, _) = Create();
        api.ThrowOnLogin = new ApiException("connection refused");
        viewModel.Email = "user@example.com";
        viewModel.Password = "password";

        await viewModel.SubmitCommand.ExecuteAsync(null);

        Assert.False(string.IsNullOrEmpty(viewModel.ErrorMessage));
        Assert.Equal(0, navigation.ShowWorkspaceCalls);
        Assert.False(viewModel.IsBusy);
    }

    [Fact]
    public async Task Submit_WorkspaceNavigationThrows_ShowsErrorInsteadOfCrashing()
    {
        var api = new FakeApiClient
        {
            LoginResult = new AuthResponse("login-token", "login-refresh", DateTimeOffset.UtcNow.AddMinutes(15), User)
        };
        var tokenStore = new FakeTokenStore();
        var navigation = new FakeNavigationService
        {
            // Stands in for anything the workspace path can throw on a device, e.g. a hub
            // handshake that fails outside the ApiException contract.
            ThrowOnShowWorkspace = new HttpRequestException("Connection failure")
        };
        var viewModel = new LoginViewModel(
            api,
            tokenStore,
            navigation,
            new SessionExpiryState(),
            new FakeNotificationService(),
            NullLogger<LoginViewModel>.Instance)
        {
            Email = "user@example.com",
            Password = "password"
        };

        await viewModel.SubmitCommand.ExecuteAsync(null);

        Assert.False(string.IsNullOrEmpty(viewModel.ErrorMessage));
        Assert.False(viewModel.IsBusy);
        Assert.Equal(1, navigation.ShowWorkspaceCalls);
    }

    [Fact]
    public void ToggleMode_FlipsRegisterModeAndLabels()
    {
        var (viewModel, _, _, _, _) = Create();

        Assert.Equal("Sign in", viewModel.SubmitLabel);

        viewModel.ToggleModeCommand.Execute(null);

        Assert.True(viewModel.IsRegisterMode);
        Assert.Equal("Sign up", viewModel.SubmitLabel);
    }

    [Fact]
    public void ErrorMessage_Set_RaisesHasError()
    {
        var (viewModel, _, _, _, _) = Create();

        Assert.False(viewModel.HasError);

        viewModel.ErrorMessage = "boom";

        Assert.True(viewModel.HasError);
    }

    [Fact]
    public void InitialState_IsAnEmptyReadyForm()
    {
        var (viewModel, _, _, _, _) = Create();

        Assert.Equal(string.Empty, viewModel.Email);
        Assert.Equal(string.Empty, viewModel.Password);
        Assert.False(viewModel.HasError);
        Assert.False(viewModel.HasEmailError);
        Assert.False(viewModel.HasPasswordError);
        Assert.True(viewModel.IsSubmitEnabled);
        Assert.Equal("Sign in", viewModel.SubmitLabel);
    }

    [Fact]
    public async Task Submit_WhitespaceEmail_ShowsFieldErrorAndSkipsApi()
    {
        var (viewModel, api, _, navigation, _) = Create();
        viewModel.Email = "   ";
        viewModel.Password = "password";

        await viewModel.SubmitCommand.ExecuteAsync(null);

        Assert.True(viewModel.HasEmailError);
        Assert.False(viewModel.HasPasswordError);
        Assert.Equal(0, api.LoginCalls);
        Assert.Equal(0, navigation.ShowWorkspaceCalls);
        Assert.False(viewModel.IsBusy);
    }

    [Fact]
    public async Task Submit_WhitespacePassword_ShowsFieldErrorAndSkipsApi()
    {
        var (viewModel, api, _, _, _) = Create();
        viewModel.Email = "user@example.com";
        viewModel.Password = " ";

        await viewModel.SubmitCommand.ExecuteAsync(null);

        Assert.False(viewModel.HasEmailError);
        Assert.True(viewModel.HasPasswordError);
        Assert.Equal(0, api.LoginCalls);
    }

    [Fact]
    public async Task EditingField_ClearsItsValidationError()
    {
        var (viewModel, _, _, _, _) = Create();

        await viewModel.SubmitCommand.ExecuteAsync(null);

        Assert.True(viewModel.HasEmailError);
        Assert.True(viewModel.HasPasswordError);

        viewModel.Email = "user@example.com";

        Assert.False(viewModel.HasEmailError);
        Assert.True(viewModel.HasPasswordError);
    }

    [Fact]
    public async Task Submit_WhileInFlight_ShowsLoadingStateAndPreventsDoubleSubmit()
    {
        var (viewModel, api, _, _, _) = Create();
        var gate = new TaskCompletionSource<AuthResponse?>();
        api.LoginGate = gate;
        api.LoginResult = new AuthResponse("login-token", "login-refresh", DateTimeOffset.UtcNow.AddMinutes(15), User);
        viewModel.Email = "user@example.com";
        viewModel.Password = "password";

        var first = viewModel.SubmitCommand.ExecuteAsync(null);

        Assert.True(viewModel.IsBusy);
        Assert.False(viewModel.IsSubmitEnabled);
        Assert.Equal("Signing in…", viewModel.SubmitLabel);

        viewModel.SubmitCommand.Execute(null);

        Assert.Equal(1, api.LoginCalls);

        gate.SetResult(api.LoginResult);
        await first;

        Assert.False(viewModel.IsBusy);
        Assert.True(viewModel.IsSubmitEnabled);
        Assert.Equal("Sign in", viewModel.SubmitLabel);
    }

    [Fact]
    public async Task Submit_Register_HttpRequestException_ShowsNotificationAndKeepsFormUsable() =>
        await AssertRegistrationFailureAsync(new HttpRequestException("Connection refused"));

    [Fact]
    public async Task Submit_Register_Timeout_ShowsNotificationAndKeepsFormUsable() =>
        // A timeout arrives as an OperationCanceledException the caller never requested; it used
        // to escape the command and crash the Android process.
        await AssertRegistrationFailureAsync(new TaskCanceledException("The request timed out."));

    [Fact]
    public async Task Submit_Register_MalformedResponse_ShowsNotificationAndKeepsFormUsable() =>
        await AssertRegistrationFailureAsync(new System.Text.Json.JsonException("Unexpected token."));

    [Fact]
    public async Task Submit_Register_UnexpectedException_ShowsNotificationAndKeepsFormUsable() =>
        await AssertRegistrationFailureAsync(new InvalidOperationException("boom"));

    [Fact]
    public async Task Submit_Register_HubTimeoutDuringWorkspaceNavigation_ShowsNotificationInsteadOfCrashing()
    {
        var api = new FakeApiClient
        {
            RegisterResult = new AuthResponse("token", "refresh", DateTimeOffset.UtcNow.AddMinutes(15), User)
        };
        var navigation = new FakeNavigationService
        {
            // SignalR reports its own handshake timeout as a cancellation even though the user
            // cancelled nothing.
            ThrowOnShowWorkspace = new TaskCanceledException("The hub handshake timed out.")
        };
        var notifications = new FakeNotificationService();
        var viewModel = new LoginViewModel(
            api,
            new FakeTokenStore(),
            navigation,
            new SessionExpiryState(),
            notifications,
            NullLogger<LoginViewModel>.Instance)
        {
            IsRegisterMode = true,
            Email = "user@example.com",
            Password = "password"
        };

        await viewModel.SubmitCommand.ExecuteAsync(null);

        Assert.Single(notifications.Notifications);
        Assert.False(viewModel.IsBusy);
        Assert.True(viewModel.IsSubmitEnabled);
        Assert.Equal(1, navigation.ShowWorkspaceCalls);
    }

    [Fact]
    public async Task Submit_RegisterFailure_NotificationRetrySubmitsAgain()
    {
        var (viewModel, api, _, navigation, notifications) = Create();
        api.ThrowOnRegister = new ApiException("Could not reach the server.");
        viewModel.IsRegisterMode = true;
        viewModel.Email = "user@example.com";
        viewModel.Password = "password";

        await viewModel.SubmitCommand.ExecuteAsync(null);

        var notification = Assert.Single(notifications.Notifications);
        Assert.True(notification.CanRetry);

        api.ThrowOnRegister = null;
        api.RegisterResult = new AuthResponse("token", "refresh", DateTimeOffset.UtcNow.AddMinutes(15), User);

        await notification.RetryCommand.ExecuteAsync(null);

        Assert.Equal(2, api.RegisterCalls);
        Assert.Equal(1, navigation.ShowWorkspaceCalls);
    }

    private static async Task AssertRegistrationFailureAsync(Exception failure)
    {
        var (viewModel, api, tokenStore, navigation, notifications) = Create();
        api.ThrowOnRegister = failure;
        viewModel.IsRegisterMode = true;
        viewModel.Email = "user@example.com";
        viewModel.Password = "password";

        // No exception may escape: AsyncRelayCommand rethrows into the UI thread, which on
        // Android becomes a FATAL EXCEPTION.
        await viewModel.SubmitCommand.ExecuteAsync(null);

        var notification = Assert.Single(notifications.Notifications);
        Assert.True(notification.IsError);
        Assert.False(string.IsNullOrWhiteSpace(notification.Message));
        Assert.True(viewModel.HasError);
        Assert.False(viewModel.IsBusy);
        Assert.True(viewModel.IsSubmitEnabled);
        Assert.Null(tokenStore.Token);
        Assert.Equal(0, navigation.ShowWorkspaceCalls);
    }

    [Fact]
    public async Task Retry_AfterTransportFailure_SubmitsAgain()
    {
        var (viewModel, api, _, navigation, _) = Create();
        api.ThrowOnLogin = new ApiException("server down");
        viewModel.Email = "user@example.com";
        viewModel.Password = "password";

        await viewModel.SubmitCommand.ExecuteAsync(null);

        Assert.True(viewModel.HasError);

        api.ThrowOnLogin = null;
        api.LoginResult = new AuthResponse("login-token", "login-refresh", DateTimeOffset.UtcNow.AddMinutes(15), User);

        await viewModel.RetryCommand.ExecuteAsync(null);

        Assert.Equal(2, api.LoginCalls);
        Assert.Equal(1, navigation.ShowWorkspaceCalls);
        Assert.False(viewModel.HasError);
    }

    private static (LoginViewModel ViewModel, FakeApiClient Api, FakeTokenStore TokenStore, FakeNavigationService Navigation, FakeNotificationService Notifications) Create()
    {
        var api = new FakeApiClient();
        var tokenStore = new FakeTokenStore();
        var navigation = new FakeNavigationService();
        var notifications = new FakeNotificationService();
        return (
            new LoginViewModel(
                api,
                tokenStore,
                navigation,
                new SessionExpiryState(),
                notifications,
                NullLogger<LoginViewModel>.Instance),
            api,
            tokenStore,
            navigation,
            notifications);
    }
}
