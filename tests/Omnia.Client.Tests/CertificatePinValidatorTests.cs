using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Omnia.Client.Services;

namespace Omnia.Client.Tests;

public sealed class CertificatePinValidatorTests
{
    [Fact]
    public void EmptyPin_DisablesPinning()
    {
        using var certificate = CreateCertificate();

        Assert.True(CertificatePinValidator.Matches(certificate, null));
        Assert.True(CertificatePinValidator.Matches(certificate, " "));
    }

    [Fact]
    public void HexAndBase64Pins_MatchTheSameCertificate()
    {
        using var certificate = CreateCertificate();
        var hash = SHA256.HashData(certificate.GetPublicKey());

        Assert.True(CertificatePinValidator.Matches(certificate, Convert.ToHexString(hash)));
        Assert.True(CertificatePinValidator.Matches(certificate, Convert.ToBase64String(hash)));
        Assert.True(CertificatePinValidator.Matches(certificate, Convert.ToHexString(hash).ToLowerInvariant()));
    }

    [Fact]
    public void WrongOrMalformedPin_DoesNotMatch()
    {
        using var certificate = CreateCertificate();
        var wrong = SHA256.HashData([1, 2, 3]);

        Assert.False(CertificatePinValidator.Matches(certificate, Convert.ToHexString(wrong)));
        Assert.False(CertificatePinValidator.Matches(certificate, "not-a-pin"));
    }

    private static X509Certificate2 CreateCertificate()
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest(
            "CN=omnia.test",
            rsa,
            HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1);

        return request.CreateSelfSigned(
            DateTimeOffset.UtcNow.AddDays(-1),
            DateTimeOffset.UtcNow.AddDays(1));
    }
}
