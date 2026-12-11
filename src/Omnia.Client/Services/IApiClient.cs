using Omnia.Shared.Contracts;

namespace Omnia.Client.Services;

public interface IApiClient
{
    event EventHandler? SessionExpired;

    Task<AuthResponse?> RegisterAsync(string email, string password, CancellationToken cancellationToken = default);

    Task<AuthResponse?> LoginAsync(string email, string password, CancellationToken cancellationToken = default);

    Task<UserDto?> GetMeAsync(CancellationToken cancellationToken = default);

    Task<ClipPage> GetClipsPageAsync(int limit, string? before, CancellationToken cancellationToken = default);

    Task<ClipDto?> CreateClipAsync(string content, CancellationToken cancellationToken = default);

    Task<bool> DeleteClipAsync(Guid id, CancellationToken cancellationToken = default);

    Task<HubTokenResponse?> CreateHubTokenAsync(CancellationToken cancellationToken = default);

    Task LogoutAsync(CancellationToken cancellationToken = default);

    Task<bool> DeleteAccountAsync(string password, CancellationToken cancellationToken = default);
}
