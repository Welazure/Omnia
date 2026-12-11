using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Omnia.Api.Auth;
using Omnia.Api.Services;
using Omnia.Shared.Contracts;

namespace Omnia.Api.Controllers;

[ApiController]
[Route("auth")]
[Authorize]
[EnableRateLimiting("auth")]
public sealed class AuthController(
    IAuthService authService,
    IJwtTokenService tokenService,
    JwtOptions jwtOptions) : ControllerBase
{
    private const int MaxEmailLength = 254;
    private const int MaxPasswordLength = 128;
    private const int MinPasswordLength = 8;

    [HttpPost("register")]
    [AllowAnonymous]
    public async Task<ActionResult<AuthResponse>> Register(RegisterRequest request, CancellationToken cancellationToken)
    {
        if (!ValidateCredentials(request.Email, request.Password, enforcePasswordPolicy: true))
        {
            return ValidationProblem(ModelState);
        }

        var response = await authService.RegisterAsync(request, cancellationToken);
        return response is null
            ? Conflict(EmailConflict())
            : StatusCode(StatusCodes.Status201Created, response);
    }

    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<ActionResult<AuthResponse>> Login(LoginRequest request, CancellationToken cancellationToken)
    {
        if (!ValidateCredentials(request.Email, request.Password, enforcePasswordPolicy: false))
        {
            return ValidationProblem(ModelState);
        }

        try
        {
            var response = await authService.LoginAsync(request, cancellationToken);
            return response is null ? Unauthorized(InvalidCredentials()) : Ok(response);
        }
        catch (TooManyRequestsException exception)
        {
            return TooManyAttempts(exception.RetryAfter);
        }
    }

    [HttpPost("refresh")]
    [AllowAnonymous]
    public async Task<ActionResult<AuthResponse>> Refresh(RefreshRequest request, CancellationToken cancellationToken)
    {
        var response = await authService.RefreshAsync(request, cancellationToken);
        return response is null ? Unauthorized(InvalidCredentials()) : Ok(response);
    }

    [HttpPost("logout")]
    [AllowAnonymous]
    public async Task<IActionResult> Logout(LogoutRequest request, CancellationToken cancellationToken)
    {
        await authService.LogoutAsync(request.RefreshToken, cancellationToken);
        return NoContent();
    }

    [HttpPost("logout-all")]
    public async Task<IActionResult> LogoutAll(CancellationToken cancellationToken)
    {
        if (User.GetUserId() is not { } userId)
        {
            return Unauthorized();
        }

        return await authService.LogoutAllAsync(userId, cancellationToken) ? NoContent() : Unauthorized();
    }

    [HttpPost("password")]
    public async Task<IActionResult> ChangePassword(
        ChangePasswordRequest request,
        CancellationToken cancellationToken)
    {
        if (User.GetUserId() is not { } userId)
        {
            return Unauthorized();
        }

        if (string.IsNullOrWhiteSpace(request.CurrentPassword) ||
            request.CurrentPassword.Length > MaxPasswordLength ||
            !ValidatePasswordPolicy(request.NewPassword, "newPassword"))
        {
            return ValidationProblem(ModelState);
        }

        var changed = await authService.ChangePasswordAsync(userId, request, cancellationToken);
        if (!changed)
        {
            return BadRequest(new ProblemDetails
            {
                Title = "Current password is incorrect.",
                Status = StatusCodes.Status400BadRequest
            });
        }

        return NoContent();
    }

    [HttpPost("delete")]
    public async Task<IActionResult> DeleteAccount(DeleteAccountRequest request, CancellationToken cancellationToken)
    {
        if (User.GetUserId() is not { } userId)
        {
            return Unauthorized();
        }

        if (string.IsNullOrWhiteSpace(request.Password) || request.Password.Length > MaxPasswordLength)
        {
            ModelState.AddModelError(nameof(request.Password), "Password is required.");
            return ValidationProblem(ModelState);
        }

        return await authService.DeleteAccountAsync(userId, request, cancellationToken)
            ? NoContent()
            : Unauthorized(InvalidCredentials());
    }

    [HttpGet("me")]
    public async Task<ActionResult<UserDto>> Me(CancellationToken cancellationToken)
    {
        if (User.GetUserId() is not { } userId)
        {
            return Unauthorized();
        }

        var user = await authService.GetUserAsync(userId, cancellationToken);
        return user is null ? Unauthorized() : Ok(user);
    }

    [HttpGet("hub-token")]
    public ActionResult<HubTokenResponse> HubToken()
    {
        if (User.GetUserId() is not { } userId ||
            User.GetSessionId() is not { } sessionId ||
            User.GetTokenVersion() is not { } tokenVersion)
        {
            return Unauthorized();
        }

        var email = User.FindFirst(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Email)?.Value ?? string.Empty;
        return Ok(new HubTokenResponse(
            tokenService.CreateHubToken(userId, email, tokenVersion, sessionId),
            DateTimeOffset.UtcNow.Add(jwtOptions.HubTokenLifetime)));
    }

    private bool ValidateCredentials(string email, string password, bool enforcePasswordPolicy)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            ModelState.AddModelError("email", "Email is required.");
        }
        else
        {
            email = email.Trim();
            if (email.Length > MaxEmailLength)
            {
                ModelState.AddModelError("email", $"Email must be at most {MaxEmailLength} characters.");
            }
            else if (!new EmailAddressAttribute().IsValid(email))
            {
                ModelState.AddModelError("email", "Email is not a valid address.");
            }
        }

        if (string.IsNullOrWhiteSpace(password))
        {
            ModelState.AddModelError("password", "Password is required.");
        }
        else if (password.Length > MaxPasswordLength)
        {
            ModelState.AddModelError("password", $"Password must be at most {MaxPasswordLength} characters.");
        }
        else if (enforcePasswordPolicy && password.Length < MinPasswordLength)
        {
            ModelState.AddModelError("password", $"Password must be at least {MinPasswordLength} characters.");
        }

        return ModelState.IsValid;
    }

    private bool ValidatePasswordPolicy(string password, string field)
    {
        if (string.IsNullOrWhiteSpace(password))
        {
            ModelState.AddModelError(field, "Password is required.");
        }
        else if (password.Length < MinPasswordLength)
        {
            ModelState.AddModelError(field, $"Password must be at least {MinPasswordLength} characters.");
        }
        else if (password.Length > MaxPasswordLength)
        {
            ModelState.AddModelError(field, $"Password must be at most {MaxPasswordLength} characters.");
        }

        return ModelState.IsValid;
    }

    private ObjectResult TooManyAttempts(TimeSpan retryAfter)
    {
        var seconds = Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds));
        Response.Headers.RetryAfter = seconds.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return StatusCode(StatusCodes.Status429TooManyRequests, new ProblemDetails
        {
            Title = "Too many sign-in attempts. Try again later.",
            Status = StatusCodes.Status429TooManyRequests
        });
    }

    private static ProblemDetails EmailConflict() => new()
    {
        Title = "Email already registered.",
        Status = StatusCodes.Status409Conflict
    };

    private static ProblemDetails InvalidCredentials() => new()
    {
        Title = "Invalid email or password.",
        Status = StatusCodes.Status401Unauthorized
    };
}
