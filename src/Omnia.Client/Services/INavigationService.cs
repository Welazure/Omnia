using Omnia.Client.ViewModels;

namespace Omnia.Client.Services;

public interface INavigationService
{
    ViewModelBase? CurrentPage { get; }

    event EventHandler? CurrentPageChanged;

    Task StartAsync(CancellationToken cancellationToken = default);

    Task ShowWorkspaceAsync(CancellationToken cancellationToken = default);

    void ShowWorkspace();

    void ShowLogin();

    void ShowAccount();

    void Lock();

    void Unlock();

    Task RefreshVaultLockStateAsync(CancellationToken cancellationToken = default);
}
