using System.IdentityModel.Tokens.Jwt;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Omnia.Api.Data;
using Omnia.Api.Services;
using Omnia.Shared.Realtime;

namespace Omnia.Api.Auth;

public static class AuthServiceCollectionExtensions
{
    public static IServiceCollection AddOmniaAuth(this IServiceCollection services, JwtOptions jwtOptions)
    {
        services.AddSingleton(jwtOptions);
        services.AddSingleton<IJwtTokenService, JwtTokenService>();
        services.AddSingleton<IPasswordHasher<User>, PasswordHasher<User>>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddMemoryCache();
        services.AddSingleton<LoginThrottle>();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options => ConfigureBearer(options, jwtOptions));
        services.AddAuthorization();

        return services;
    }

    private static void ConfigureBearer(JwtBearerOptions bearer, JwtOptions jwtOptions)
    {
        bearer.MapInboundClaims = false;
        bearer.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwtOptions.Issuer,
            ValidateAudience = true,
            ValidAudiences = [jwtOptions.Audience, jwtOptions.HubAudience],
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtOptions.Secret)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.Zero,
            NameClaimType = JwtRegisteredClaimNames.Email
        };
        bearer.Events = new JwtBearerEvents
        {
            OnMessageReceived = ReadAccessTokenFromQuery,
            OnTokenValidated = ValidateSessionAsync
        };
    }

    private static Task ReadAccessTokenFromQuery(MessageReceivedContext context)
    {
        var accessToken = context.Request.Query["access_token"];
        if (!string.IsNullOrEmpty(accessToken) && context.HttpContext.Request.Path.StartsWithSegments(HubRoutes.Clips))
        {
            context.Token = accessToken;
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// A token is only as good as the session behind it. Every request checks that the session
    /// exists, has not been revoked, and that the user's token version still matches. This is what
    /// makes sign-out, "sign out everywhere", and password changes effective immediately.
    /// </summary>
    private static async Task ValidateSessionAsync(TokenValidatedContext context)
    {
        var principal = context.Principal;
        if (principal?.GetUserId() is not { } userId ||
            principal.GetSessionId() is not { } sessionId ||
            principal.GetTokenVersion() is not { } tokenVersion)
        {
            context.Fail("Token is missing session claims.");
            return;
        }

        var isHubRequest = context.HttpContext.Request.Path.StartsWithSegments(HubRoutes.Clips);
        var tokenType = principal.FindFirst(JwtTokenService.TokenTypeClaim)?.Value;
        var expectedType = isHubRequest ? JwtTokenService.HubTokenType : JwtTokenService.AccessTokenType;
        if (!string.Equals(tokenType, expectedType, StringComparison.Ordinal))
        {
            context.Fail("Token is not valid for this endpoint.");
            return;
        }

        var database = context.HttpContext.RequestServices.GetRequiredService<OmniaDbContext>();
        var now = DateTimeOffset.UtcNow;
        var session = await database.RefreshTokens
            .AsNoTracking()
            .Where(token => token.Id == sessionId)
            .Select(token => new
            {
                token.UserId,
                token.RevokedAt,
                token.ExpiresAt,
                token.User.TokenVersion
            })
            .SingleOrDefaultAsync(context.HttpContext.RequestAborted);

        if (session is null ||
            session.RevokedAt is not null ||
            session.ExpiresAt <= now ||
            session.UserId != userId ||
            session.TokenVersion != tokenVersion)
        {
            context.Fail("Session expired or revoked.");
        }
    }
}
