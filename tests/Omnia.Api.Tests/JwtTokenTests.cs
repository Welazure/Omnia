using System.IdentityModel.Tokens.Jwt;
using System.Text;
using Microsoft.IdentityModel.Tokens;
using Omnia.Api.Auth;
using Omnia.Api.Data;

namespace Omnia.Api.Tests;

public class JwtTokenTests
{
    private static readonly Guid SessionId = Guid.NewGuid();

    private static readonly JwtOptions Options = new()
    {
        Secret = ApiFactory.JwtSecret,
        Issuer = ApiFactory.JwtIssuer,
        Audience = ApiFactory.JwtAudience
    };

    [Fact]
    public void CreateAccessToken_IncludesSubEmailSessionAndVersionClaims()
    {
        var user = NewUser();
        var token = new JwtTokenService(Options).CreateAccessToken(user, SessionId);

        var parsed = new JwtSecurityTokenHandler().ReadJwtToken(token);

        Assert.Equal(user.Id.ToString(), parsed.Claims.Single(claim => claim.Type == "sub").Value);
        Assert.Equal(user.Email, parsed.Claims.Single(claim => claim.Type == "email").Value);
        Assert.Equal(SessionId.ToString(), parsed.Claims.Single(claim => claim.Type == JwtTokenService.SessionIdClaim).Value);
        Assert.Equal(user.TokenVersion.ToString(), parsed.Claims.Single(claim => claim.Type == JwtTokenService.TokenVersionClaim).Value);
        Assert.Equal(JwtTokenService.AccessTokenType, parsed.Claims.Single(claim => claim.Type == JwtTokenService.TokenTypeClaim).Value);
    }

    [Fact]
    public void CreateHubToken_UsesHubAudienceAndShortLifetime()
    {
        var user = NewUser();
        var token = new JwtTokenService(Options).CreateHubToken(user.Id, user.Email, user.TokenVersion, SessionId);

        var parsed = new JwtSecurityTokenHandler().ReadJwtToken(token);

        Assert.Contains(Options.HubAudience, parsed.Audiences);
        Assert.Equal(JwtTokenService.HubTokenType, parsed.Claims.Single(claim => claim.Type == JwtTokenService.TokenTypeClaim).Value);
        Assert.True(parsed.ValidTo - DateTime.UtcNow < TimeSpan.FromMinutes(2));
    }

    [Fact]
    public void CreateAccessToken_UsesConfiguredIssuerAndAudience()
    {
        var token = new JwtTokenService(Options).CreateAccessToken(NewUser(), SessionId);

        var parsed = new JwtSecurityTokenHandler().ReadJwtToken(token);

        Assert.Equal(Options.Issuer, parsed.Issuer);
        Assert.Contains(Options.Audience, parsed.Audiences);
    }

    [Fact]
    public void CreateAccessToken_IsSignedWithConfiguredSecret()
    {
        var token = new JwtTokenService(Options).CreateAccessToken(NewUser(), SessionId);
        var validationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = Options.Issuer,
            ValidateAudience = true,
            ValidAudience = Options.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(Options.Secret)),
            ValidateLifetime = true
        };

        var principal = new JwtSecurityTokenHandler().ValidateToken(token, validationParameters, out _);

        Assert.NotNull(principal);
    }

    [Fact]
    public void CreateAccessToken_WrongSecret_FailsValidation()
    {
        var token = new JwtTokenService(Options).CreateAccessToken(NewUser(), SessionId);
        var validationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = Options.Issuer,
            ValidateAudience = true,
            ValidAudience = Options.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes("a-totally-different-secret-0123456789ab")),
            ValidateLifetime = true
        };

        Assert.ThrowsAny<SecurityTokenException>(
            () => new JwtSecurityTokenHandler().ValidateToken(token, validationParameters, out _));
    }

    [Fact]
    public void Validate_ExamplePlaceholderSecret_Throws()
    {
        var options = new JwtOptions
        {
            Secret = "replace-with-a-long-random-secret-at-least-32-bytes"
        };

        Assert.Throws<InvalidOperationException>(options.Validate);
    }

    [Theory]
    [InlineData("")]
    [InlineData("short")]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    public void Validate_WeakSecrets_Throw(string secret)
    {
        var options = new JwtOptions { Secret = secret };

        Assert.Throws<InvalidOperationException>(options.Validate);
    }

    [Fact]
    public void Validate_GeneratedSecret_Passes()
    {
        var options = new JwtOptions { Secret = ApiFactory.JwtSecret };

        options.Validate();
    }

    [Fact]
    public void CreateAccessToken_Expired_FailsLifetimeValidation()
    {
        var options = new JwtOptions
        {
            Secret = ApiFactory.JwtSecret,
            Issuer = ApiFactory.JwtIssuer,
            Audience = ApiFactory.JwtAudience,
            Lifetime = TimeSpan.FromMilliseconds(1)
        };
        var token = new JwtTokenService(options).CreateAccessToken(NewUser(), SessionId);
        Thread.Sleep(50);
        var validationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = options.Issuer,
            ValidateAudience = true,
            ValidAudience = options.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(options.Secret)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.Zero
        };

        Assert.Throws<SecurityTokenExpiredException>(
            () => new JwtSecurityTokenHandler().ValidateToken(token, validationParameters, out _));
    }

    private static User NewUser() => new()
    {
        Id = Guid.NewGuid(),
        Email = "claims@example.com",
        PasswordHash = "hash",
        CreatedAt = DateTimeOffset.UtcNow,
        TokenVersion = 3
    };
}
