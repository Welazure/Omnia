namespace Omnia.Shared.Contracts;

public sealed record AuthResponse(
    string Token,
    string RefreshToken,
    DateTimeOffset ExpiresAt,
    UserDto User);
