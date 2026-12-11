using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Omnia.Client.Services;

/// <summary>
/// Optional SPKI certificate pinning for a fixed production host. The pin is the SHA-256 of the
/// certificate's SubjectPublicKeyInfo, encoded as hex or base64. An empty pin disables pinning.
/// </summary>
public static class CertificatePinValidator
{
    public static bool Matches(X509Certificate2 certificate, string? pin)
    {
        if (string.IsNullOrWhiteSpace(pin))
        {
            return true;
        }

        var actual = SHA256.HashData(certificate.GetPublicKey());
        var normalized = pin.Replace(":", string.Empty).Replace("-", string.Empty).Trim();

        if (normalized.Length == actual.Length * 2 && normalized.All(Uri.IsHexDigit))
        {
            return CryptographicOperations.FixedTimeEquals(actual, Convert.FromHexString(normalized));
        }

        try
        {
            var expected = Convert.FromBase64String(pin.Trim());
            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
