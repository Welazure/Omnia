namespace Omnia.Client.Services;

/// <summary>Test/headless default: the vault lock is off and cannot be enabled.</summary>
public sealed class DisabledBiometricLockSettings : IBiometricLockSettings
{
    public static readonly DisabledBiometricLockSettings Instance = new();

    public Task<bool> GetEnabledAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(false);

    public Task SetEnabledAsync(bool enabled, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;
}
