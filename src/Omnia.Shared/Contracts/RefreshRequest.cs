namespace Omnia.Shared.Contracts;

public sealed record RefreshRequest(string RefreshToken, string? DeviceId);
