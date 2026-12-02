namespace Omnia.Shared.Contracts;

public sealed record HubTokenResponse(string Token, DateTimeOffset ExpiresAt);
