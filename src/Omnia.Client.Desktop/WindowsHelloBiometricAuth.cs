#if WINDOWS
using System;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading;
using System.Threading.Tasks;
using Omnia.Client.Services;
using Windows.Security.Credentials.UI;

namespace Omnia.Client.Desktop;

public sealed class WindowsHelloBiometricAuth : IBiometricAuth
{
    public async Task<BiometricAvailability> GetAvailabilityAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var availability = await UserConsentVerifier.CheckAvailabilityAsync();
            return availability switch
            {
                UserConsentVerifierAvailability.Available => BiometricAvailability.Available,
                UserConsentVerifierAvailability.NotConfiguredForUser => BiometricAvailability.NotEnrolled,
                _ => BiometricAvailability.NotAvailable
            };
        }
        catch (Exception)
        {
            return BiometricAvailability.NotAvailable;
        }
    }

    public async Task<bool> AuthenticateAsync(string reason, CancellationToken cancellationToken = default)
    {
        try
        {
            var result = await UserConsentVerifier.RequestVerificationAsync(reason);
            return result == UserConsentVerificationResult.Verified;
        }
        catch (Exception)
        {
            return false;
        }
    }
}
#endif
