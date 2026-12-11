namespace Omnia.Shared.Http;

public static class ApiRoutes
{
    public const string Register = "auth/register";
    public const string Login = "auth/login";
    public const string Refresh = "auth/refresh";
    public const string Logout = "auth/logout";
    public const string LogoutAll = "auth/logout-all";
    public const string Password = "auth/password";
    public const string Me = "auth/me";
    public const string DeleteAccount = "auth/delete";
    public const string HubToken = "auth/hub-token";
    public const string Clips = "clips";

    public static string Clip(Guid id) => $"clips/{id}";

    public static string ClipsPage(int limit, string? before) =>
        before is null ? $"{Clips}?limit={limit}" : $"{Clips}?limit={limit}&before={Uri.EscapeDataString(before)}";
}
