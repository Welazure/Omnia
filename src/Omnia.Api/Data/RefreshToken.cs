namespace Omnia.Api.Data;

/// <summary>
/// One signed-in device. The row doubles as the session record: access and hub tokens carry its
/// id, so revoking the row invalidates every token minted for that device immediately.
/// </summary>
public sealed class RefreshToken
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }

    /// <summary>SHA-256 of the opaque refresh token. The plaintext value is never stored.</summary>
    public required string TokenHash { get; set; }

    public string? DeviceId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }

    public DateTimeOffset? RevokedAt { get; set; }

    public User User { get; set; } = null!;
}
