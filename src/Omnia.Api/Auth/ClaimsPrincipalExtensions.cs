using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;

namespace Omnia.Api.Auth;

internal static class ClaimsPrincipalExtensions
{
    internal static Guid? GetUserId(this ClaimsPrincipal principal) =>
        Guid.TryParse(principal.FindFirst(JwtRegisteredClaimNames.Sub)?.Value, out var userId) ? userId : null;

    internal static Guid? GetSessionId(this ClaimsPrincipal principal) =>
        Guid.TryParse(principal.FindFirst(JwtTokenService.SessionIdClaim)?.Value, out var sessionId)
            ? sessionId
            : null;

    internal static int? GetTokenVersion(this ClaimsPrincipal principal) =>
        int.TryParse(principal.FindFirst(JwtTokenService.TokenVersionClaim)?.Value, out var version)
            ? version
            : null;
}
