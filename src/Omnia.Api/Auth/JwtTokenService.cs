using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.Tokens;
using Omnia.Api.Data;

namespace Omnia.Api.Auth;

public sealed class JwtTokenService(JwtOptions options) : IJwtTokenService
{
    public const string SessionIdClaim = "sid";
    public const string TokenVersionClaim = "ver";
    public const string TokenTypeClaim = "token_type";
    public const string AccessTokenType = "access";
    public const string HubTokenType = "hub";

    public string CreateAccessToken(User user, Guid sessionId) =>
        CreateToken(user.Id, user.Email, user.TokenVersion, sessionId, options.Audience, AccessTokenType, options.Lifetime);

    public string CreateHubToken(Guid userId, string email, int tokenVersion, Guid sessionId) =>
        CreateToken(userId, email, tokenVersion, sessionId, options.HubAudience, HubTokenType, options.HubTokenLifetime);

    private string CreateToken(
        Guid userId,
        string email,
        int tokenVersion,
        Guid sessionId,
        string audience,
        string tokenType,
        TimeSpan lifetime)
    {
        var signingKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(options.Secret));
        var credentials = new SigningCredentials(signingKey, SecurityAlgorithms.HmacSha256);

        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, userId.ToString()),
            new Claim(JwtRegisteredClaimNames.Email, email),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new Claim(SessionIdClaim, sessionId.ToString()),
            new Claim(TokenVersionClaim, tokenVersion.ToString()),
            new Claim(TokenTypeClaim, tokenType)
        };

        var token = new JwtSecurityToken(
            issuer: options.Issuer,
            audience: audience,
            claims: claims,
            expires: DateTimeOffset.UtcNow.Add(lifetime).UtcDateTime,
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
