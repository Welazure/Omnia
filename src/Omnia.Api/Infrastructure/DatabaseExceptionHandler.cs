using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Omnia.Api.Infrastructure;

/// <summary>Maps database outages to 503 + Retry-After instead of an opaque 500.</summary>
internal sealed class DatabaseExceptionHandler : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        if (!IsDatabaseFailure(exception))
        {
            return false;
        }

        httpContext.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        httpContext.Response.Headers.RetryAfter = "5";
        await httpContext.Response.WriteAsJsonAsync(
            new ProblemDetails
            {
                Title = "The database is temporarily unavailable. Try again shortly.",
                Status = StatusCodes.Status503ServiceUnavailable
            },
            cancellationToken);

        return true;
    }

    private static bool IsDatabaseFailure(Exception exception) =>
        exception is NpgsqlException or DbUpdateException or TimeoutException ||
        (exception.InnerException is not null && IsDatabaseFailure(exception.InnerException));
}
