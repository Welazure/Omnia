namespace Omnia.Shared.Contracts;

public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);
