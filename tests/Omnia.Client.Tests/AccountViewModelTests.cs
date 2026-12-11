using Omnia.Client.Services;
using Omnia.Client.Tests.Fakes;
using Omnia.Client.ViewModels;
using Omnia.Shared.Contracts;

namespace Omnia.Client.Tests;

public sealed class AccountViewModelTests
{
    [Fact]
    public async Task Load_SetsEmailFromApi()
    {
        var (viewModel, api, _, _, _) = Create();
        api.MeResult = new UserDto(Guid.NewGuid(), "user@example.com");

        await viewModel.LoadAsync();

        Assert.Equal("user@example.com", viewModel.Email);
        Assert.Null(viewModel.ErrorMessage);
        Assert.False(viewModel.IsBusy);
    }

    [Fact]
    public async Task Load_ApiFailure_ShowsError()
    {
        var (viewModel, api, _, _, _) = Create();
        api.ThrowOnGetMe = new ApiException("server down");

        await viewModel.LoadAsync();

        Assert.Null(viewModel.Email);
        Assert.NotNull(viewModel.ErrorMessage);
        Assert.False(viewModel.IsBusy);
    }

    [Fact]
    public void Back_NavigatesToWorkspace()
    {
        var (viewModel, _, _, _, navigation) = Create();

        viewModel.BackCommand.Execute(null);

        Assert.Equal(1, navigation.ShowWorkspaceCalls);
    }

    [Fact]
    public async Task SignOut_ClearsTokenStopsSyncAndNavigatesToLogin()
    {
        var (viewModel, api, tokenStore, clipSync, navigation) = Create();
        tokenStore.Token = "stored-token";

        await viewModel.SignOutCommand.ExecuteAsync(null);

        Assert.Null(tokenStore.Token);
        Assert.Equal(1, clipSync.StopCalls);
        Assert.Equal(1, navigation.ShowLoginCalls);
        Assert.Equal(1, api.LogoutCalls);
    }

    [Fact]
    public async Task DeleteAccount_RequiresPassword()
    {
        var (viewModel, api, _, _, _) = Create();

        await viewModel.DeleteAccountCommand.ExecuteAsync(null);

        Assert.Equal("Enter your password to delete the account.", viewModel.ErrorMessage);
        Assert.Equal(0, api.DeleteAccountCalls);
    }

    [Fact]
    public async Task DeleteAccount_WrongPassword_ShowsErrorAndKeepsSession()
    {
        var (viewModel, api, tokenStore, _, navigation) = Create();
        api.DeleteAccountResult = false;
        tokenStore.Token = "stored-token";
        viewModel.DeletePassword = "wrong";

        await viewModel.DeleteAccountCommand.ExecuteAsync(null);

        Assert.Equal("Password is incorrect.", viewModel.ErrorMessage);
        Assert.Equal(1, api.DeleteAccountCalls);
        Assert.Equal("stored-token", tokenStore.Token);
        Assert.Equal(0, navigation.ShowLoginCalls);
    }

    [Fact]
    public async Task DeleteAccount_Success_ClearsSessionAndNavigates()
    {
        var (viewModel, api, tokenStore, clipSync, navigation) = Create();
        tokenStore.Token = "stored-token";
        viewModel.DeletePassword = "correct";

        await viewModel.DeleteAccountCommand.ExecuteAsync(null);

        Assert.Equal("correct", api.LastDeletePassword);
        Assert.Null(tokenStore.Token);
        Assert.Equal(1, clipSync.StopCalls);
        Assert.Equal(1, navigation.ShowLoginCalls);
        Assert.Null(viewModel.ErrorMessage);
    }

    [Fact]
    public async Task DeleteAccount_ApiFailure_ShowsError()
    {
        var (viewModel, api, _, _, navigation) = Create();
        api.ThrowOnDeleteAccount = new ApiException("server down");
        viewModel.DeletePassword = "correct";

        await viewModel.DeleteAccountCommand.ExecuteAsync(null);

        Assert.NotNull(viewModel.ErrorMessage);
        Assert.Equal(0, navigation.ShowLoginCalls);
    }

    private static (AccountViewModel ViewModel, FakeApiClient Api, FakeTokenStore TokenStore, FakeClipSyncService ClipSync, FakeNavigationService Navigation) Create()
    {
        var api = new FakeApiClient();
        var tokenStore = new FakeTokenStore();
        var clipSync = new FakeClipSyncService();
        var navigation = new FakeNavigationService();
        var viewModel = new AccountViewModel(api, tokenStore, clipSync, navigation, new FakeNotificationService());
        return (viewModel, api, tokenStore, clipSync, navigation);
    }
}
