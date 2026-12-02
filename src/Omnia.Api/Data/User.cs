namespace Omnia.Api.Data;

public sealed class User
{
    public Guid Id { get; set; }

    public required string Email { get; set; }

    public required string PasswordHash { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>
    /// Bumped when every existing session must die (password change, "sign out everywhere").
    /// Access tokens carry the version they were minted with; a mismatch fails validation.
    /// </summary>
    public int TokenVersion { get; set; }
}
