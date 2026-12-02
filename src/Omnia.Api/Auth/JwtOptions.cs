using System.Text;

namespace Omnia.Api.Auth;

public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    private const int MinimumSecretBytes = 32;
    private const int MinimumDistinctCharacters = 12;

    // Values that have shipped in examples, templates, or this repository's docs. Any of them is
    // public knowledge and must never sign real tokens.
    private static readonly string[] KnownPlaceholders =
    [
        "replace-with",
        "change-me",
        "changeme",
        "placeholder",
        "example",
        "your-secret",
        "your_jwt_secret",
        "secret-at-least",
        "local_dev_only",
        "insecure",
        "default-secret"
    ];

    public string Secret { get; set; } = string.Empty;

    public string Issuer { get; set; } = "omnia";

    public string Audience { get; set; } = "omnia-clients";

    /// <summary>Access-token lifetime. Deliberately short so a leaked token dies quickly.</summary>
    public TimeSpan Lifetime { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>Lifetime of a refresh token (sliding, rotated on every use).</summary>
    public TimeSpan RefreshTokenLifetime { get; set; } = TimeSpan.FromDays(30);

    /// <summary>Lifetime of a hub-scoped token handed to browser SignalR connections.</summary>
    public TimeSpan HubTokenLifetime { get; set; } = TimeSpan.FromSeconds(60);

    public string HubAudience => Audience + ":hub";

    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(Secret))
        {
            throw new InvalidOperationException(
                $"Configuration '{SectionName}:Secret' is required. Generate one with " +
                "'openssl rand -base64 48' and store it in a secret manager.");
        }

        if (Encoding.UTF8.GetByteCount(Secret) < MinimumSecretBytes)
        {
            throw new InvalidOperationException(
                $"Configuration '{SectionName}:Secret' must be at least {MinimumSecretBytes} bytes. " +
                "Generate one with 'openssl rand -base64 48'.");
        }

        var lowered = Secret.ToLowerInvariant();
        if (KnownPlaceholders.Any(placeholder => lowered.Contains(placeholder, StringComparison.Ordinal)))
        {
            throw new InvalidOperationException(
                $"Configuration '{SectionName}:Secret' is a known example or placeholder value. " +
                "Generate a unique secret with 'openssl rand -base64 48'.");
        }

        if (Secret.Distinct().Count() < MinimumDistinctCharacters)
        {
            throw new InvalidOperationException(
                $"Configuration '{SectionName}:Secret' does not have enough entropy. " +
                "Generate one with 'openssl rand -base64 48'.");
        }

        if (Lifetime <= TimeSpan.Zero || RefreshTokenLifetime <= TimeSpan.Zero || HubTokenLifetime <= TimeSpan.Zero)
        {
            throw new InvalidOperationException($"Configuration '{SectionName}' lifetimes must be positive.");
        }

        if (HubTokenLifetime > Lifetime)
        {
            throw new InvalidOperationException(
                $"Configuration '{SectionName}:HubTokenLifetime' must not exceed '{SectionName}:Lifetime'.");
        }
    }
}
