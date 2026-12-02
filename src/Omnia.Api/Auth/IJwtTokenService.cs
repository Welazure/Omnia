using Omnia.Api.Data;

namespace Omnia.Api.Auth;

public interface IJwtTokenService
{
    string CreateAccessToken(User user, Guid sessionId);

    string CreateHubToken(Guid userId, string email, int tokenVersion, Guid sessionId);
}
