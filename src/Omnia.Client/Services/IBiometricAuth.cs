namespace Omnia.Client.Services;

public enum BiometricAvailability
{
    Available,
    NotEnrolled,
    NotAvailable
}

/// <summary>
/// Platform biometric prompt used by the vault lock: Android fingerprint/face and Windows Hello.
/// Heads without a biometric implementation register <see cref="NoopBiometricAuth"/>.
/// </summary>
public interface IBiometricAuth
{
    Task<BiometricAvailability> GetAvailabilityAsync(CancellationToken cancellationToken = default);

    Task<bool> AuthenticateAsync(string reason, CancellationToken cancellationToken = default);
}

public sealed class NoopBiometricAuth : IBiometricAuth
{
    public Task<BiometricAvailability> GetAvailabilityAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(BiometricAvailability.NotAvailable);

    public Task<bool> AuthenticateAsync(string reason, CancellationToken cancellationToken = default) =>
        Task.FromResult(false);
}
