using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Omnia.Api.Auth;
using Omnia.Api.Data;
using Omnia.Api.Telemetry;
using Omnia.Shared.Contracts;

namespace Omnia.Api.Services;

public sealed class AuthService(
    OmniaDbContext database,
    IPasswordHasher<User> passwordHasher,
    IJwtTokenService tokenService,
    LoginThrottle loginThrottle,
    JwtOptions jwtOptions,
    ILogger<AuthService> logger) : IAuthService
{
    public async Task<AuthResponse?> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken)
    {
        var email = NormalizeEmail(request.Email);

        if (await database.Users.AnyAsync(user => user.Email == email, cancellationToken))
        {
            return null;
        }

        var user = new User
        {
            Id = Guid.NewGuid(),
            Email = email,
            PasswordHash = string.Empty,
            CreatedAt = DateTimeOffset.UtcNow
        };
        user.PasswordHash = passwordHasher.HashPassword(user, request.Password);

        database.Users.Add(user);

        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (PostgresErrors.IsUniqueViolation(exception))
        {
            logger.LogWarning(exception, "Registration conflict for email {Email}", email);
            return null;
        }

        return await CreateSessionAsync(user, deviceId: null, cancellationToken);
    }

    public async Task<AuthResponse?> LoginAsync(LoginRequest request, CancellationToken cancellationToken)
    {
        var email = NormalizeEmail(request.Email);

        if (loginThrottle.IsLockedOut(email))
        {
            logger.LogWarning("Login throttled for {EmailHash}", TokenHashing.Hash(email)[..16]);
            throw new TooManyRequestsException(loginThrottle.RetryAfter(email));
        }

        var user = await database.Users.SingleOrDefaultAsync(candidate => candidate.Email == email, cancellationToken);
        if (user is null)
        {
            loginThrottle.RecordFailure(email);
            OmniaTelemetry.AuthFailures.Add(1);
            logger.LogWarning("Authentication failed for {EmailHash}", TokenHashing.Hash(email)[..16]);
            return null;
        }

        var verification = passwordHasher.VerifyHashedPassword(user, user.PasswordHash, request.Password);
        if (verification == PasswordVerificationResult.Failed)
        {
            loginThrottle.RecordFailure(email);
            OmniaTelemetry.AuthFailures.Add(1);
            logger.LogWarning("Authentication failed for {EmailHash}", TokenHashing.Hash(email)[..16]);
            return null;
        }

        loginThrottle.Reset(email);
        return await CreateSessionAsync(user, deviceId: null, cancellationToken);
    }

    public async Task<AuthResponse?> RefreshAsync(RefreshRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.RefreshToken))
        {
            return null;
        }

        var hash = TokenHashing.Hash(request.RefreshToken);
        var session = await database.RefreshTokens
            .Include(token => token.User)
            .SingleOrDefaultAsync(token => token.TokenHash == hash, cancellationToken);

        var now = DateTimeOffset.UtcNow;
        if (session is null || session.RevokedAt is not null || session.ExpiresAt <= now)
        {
            return null;
        }

        // Rotate in place: the session id stays stable so already-issued access tokens remain valid
        // until their own (short) expiry, while a stolen refresh token stops working immediately.
        var refreshToken = TokenHashing.CreateRefreshToken();
        session.TokenHash = TokenHashing.Hash(refreshToken);
        session.ExpiresAt = now.Add(jwtOptions.RefreshTokenLifetime);
        if (!string.IsNullOrWhiteSpace(request.DeviceId))
        {
            session.DeviceId = request.DeviceId;
        }

        await database.SaveChangesAsync(cancellationToken);

        return BuildResponse(session.User, session, refreshToken);
    }

    public async Task LogoutAsync(string refreshToken, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            return;
        }

        var hash = TokenHashing.Hash(refreshToken);
        var session = await database.RefreshTokens
            .SingleOrDefaultAsync(token => token.TokenHash == hash, cancellationToken);
        if (session is null || session.RevokedAt is not null)
        {
            return;
        }

        session.RevokedAt = DateTimeOffset.UtcNow;
        await database.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> LogoutAllAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await database.Users.FindAsync([userId], cancellationToken);
        if (user is null)
        {
            return false;
        }

        user.TokenVersion++;
        var now = DateTimeOffset.UtcNow;
        await database.RefreshTokens
            .Where(token => token.UserId == userId && token.RevokedAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(token => token.RevokedAt, now), cancellationToken);

        await database.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<bool> ChangePasswordAsync(
        Guid userId,
        ChangePasswordRequest request,
        CancellationToken cancellationToken)
    {
        var user = await database.Users.FindAsync([userId], cancellationToken);
        if (user is null)
        {
            return false;
        }

        var verification = passwordHasher.VerifyHashedPassword(user, user.PasswordHash, request.CurrentPassword);
        if (verification == PasswordVerificationResult.Failed)
        {
            return false;
        }

        user.PasswordHash = passwordHasher.HashPassword(user, request.NewPassword);
        user.TokenVersion++;

        var now = DateTimeOffset.UtcNow;
        await database.RefreshTokens
            .Where(token => token.UserId == userId && token.RevokedAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(token => token.RevokedAt, now), cancellationToken);

        await database.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<UserDto?> GetUserAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await database.Users.FindAsync([userId], cancellationToken);
        return user is null ? null : new UserDto(user.Id, user.Email);
    }

    public async Task<bool> DeleteAccountAsync(
        Guid userId,
        DeleteAccountRequest request,
        CancellationToken cancellationToken)
    {
        var user = await database.Users.FindAsync([userId], cancellationToken);
        if (user is null)
        {
            return false;
        }

        var verification = passwordHasher.VerifyHashedPassword(user, user.PasswordHash, request.Password);
        if (verification == PasswordVerificationResult.Failed)
        {
            OmniaTelemetry.AuthFailures.Add(1);
            logger.LogWarning("Account deletion rejected for user {UserId}", userId);
            return false;
        }

        // Clips and refresh tokens cascade from the user row, so one delete revokes every session.
        database.Users.Remove(user);
        await database.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Account deleted for user {UserId}", userId);
        return true;
    }

    private async Task<AuthResponse> CreateSessionAsync(User user, string? deviceId, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var refreshToken = TokenHashing.CreateRefreshToken();
        var session = new RefreshToken
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            TokenHash = TokenHashing.Hash(refreshToken),
            DeviceId = deviceId,
            CreatedAt = now,
            ExpiresAt = now.Add(jwtOptions.RefreshTokenLifetime)
        };

        database.RefreshTokens.Add(session);
        await database.SaveChangesAsync(cancellationToken);

        return BuildResponse(user, session, refreshToken);
    }

    private AuthResponse BuildResponse(User user, RefreshToken session, string refreshToken) =>
        new(
            tokenService.CreateAccessToken(user, session.Id),
            refreshToken,
            DateTimeOffset.UtcNow.Add(jwtOptions.Lifetime),
            new UserDto(user.Id, user.Email));

    private static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();
}
