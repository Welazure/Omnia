namespace Omnia.Client.Services;

public interface IBiometricLockSettings
{
    Task<bool> GetEnabledAsync(CancellationToken cancellationToken = default);

    Task SetEnabledAsync(bool enabled, CancellationToken cancellationToken = default);
}
