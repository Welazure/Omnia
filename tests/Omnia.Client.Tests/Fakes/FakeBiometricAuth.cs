using Omnia.Client.Services;

namespace Omnia.Client.Tests.Fakes;

public sealed class FakeBiometricAuth : IBiometricAuth
{
    public BiometricAvailability Availability { get; set; } = BiometricAvailability.Available;

    public bool Result { get; set; } = true;

    public Exception? ThrowOnAuthenticate { get; set; }

    public int Calls { get; private set; }

    public Task<BiometricAvailability> GetAvailabilityAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(Availability);

    public Task<bool> AuthenticateAsync(string reason, CancellationToken cancellationToken = default)
    {
        Calls++;
        return ThrowOnAuthenticate is null
            ? Task.FromResult(Result)
            : Task.FromException<bool>(ThrowOnAuthenticate);
    }
}
