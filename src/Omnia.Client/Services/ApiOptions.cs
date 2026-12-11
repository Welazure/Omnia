namespace Omnia.Client.Services;

public sealed class ApiOptions
{
    public const string DefaultBaseUrl = "http://localhost:8080";

    public string BaseUrl { get; set; } = DefaultBaseUrl;

    public bool ForceWebSockets { get; set; }

    /// <summary>
    /// Opt-in escape hatch for a private deployment reached over an encrypted tunnel (for example
    /// Tailscale) where the browser cannot terminate TLS. Off by default; desktop and Android builds
    /// never set it.
    /// </summary>
    public bool AllowInsecureTransport { get; set; }

    /// <summary>
    /// Optional SHA-256 SPKI pin (hex or base64) for a fixed production host. Empty disables pinning.
    /// </summary>
    public string? CertificatePin { get; set; }

    public Uri BaseUri
    {
        get
        {
            Validate();
            return new Uri(BaseUrl.TrimEnd('/') + "/");
        }
    }

    /// <summary>
    /// Fails fast on a base URL that would send bearer tokens in cleartext. Loopback is exempt so
    /// local development stays frictionless; every other host must use HTTPS.
    /// </summary>
    public void Validate()
    {
        if (!Uri.TryCreate(BaseUrl, UriKind.Absolute, out var uri))
        {
            throw new InvalidOperationException(
                $"OMNIA_API_BASE_URL ('{BaseUrl}') is not an absolute URL.");
        }

        if (uri.Scheme is not ("http" or "https"))
        {
            throw new InvalidOperationException(
                $"OMNIA_API_BASE_URL ('{BaseUrl}') must use http or https.");
        }

        if (!string.IsNullOrEmpty(uri.UserInfo) ||
            !string.IsNullOrEmpty(uri.Query) ||
            !string.IsNullOrEmpty(uri.Fragment))
        {
            throw new InvalidOperationException(
                $"OMNIA_API_BASE_URL ('{BaseUrl}') must not contain credentials, a query, or a fragment.");
        }

        if (uri.Scheme == Uri.UriSchemeHttp && !uri.IsLoopback && !AllowInsecureTransport)
        {
            throw new InvalidOperationException(
                $"OMNIA_API_BASE_URL ('{BaseUrl}') is plaintext HTTP to a remote host. " +
                "Use HTTPS (or a loopback address for local development) so credentials and clips are not sent in the clear.");
        }
    }
}
