using Omnia.Client.Tests.Fakes;
using Omnia.Client.ViewModels;

namespace Omnia.Client.Tests;

public sealed class LockViewModelTests
{
    [Fact]
    public async Task Unlock_Authenticated_NavigatesToWorkspace()
    {
        var navigation = new FakeNavigationService();
        var biometric = new FakeBiometricAuth { Result = true };
        var viewModel = new LockViewModel(biometric, navigation);

        await viewModel.UnlockCommand.ExecuteAsync(null);

        Assert.Equal(1, biometric.Calls);
        Assert.Equal(1, navigation.UnlockCalls);
        Assert.Null(viewModel.ErrorMessage);
        Assert.False(viewModel.IsBusy);
    }

    [Fact]
    public async Task Unlock_NotAuthenticated_ShowsError()
    {
        var navigation = new FakeNavigationService();
        var biometric = new FakeBiometricAuth { Result = false };
        var viewModel = new LockViewModel(biometric, navigation);

        await viewModel.UnlockCommand.ExecuteAsync(null);

        Assert.Equal(0, navigation.UnlockCalls);
        Assert.NotNull(viewModel.ErrorMessage);
    }

    [Fact]
    public async Task Unlock_PromptFailure_ShowsError()
    {
        var navigation = new FakeNavigationService();
        var biometric = new FakeBiometricAuth { ThrowOnAuthenticate = new InvalidOperationException("no prompt") };
        var viewModel = new LockViewModel(biometric, navigation);

        await viewModel.UnlockCommand.ExecuteAsync(null);

        Assert.Equal(0, navigation.UnlockCalls);
        Assert.NotNull(viewModel.ErrorMessage);
    }
}
