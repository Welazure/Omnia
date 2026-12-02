using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

namespace Omnia.Api.Infrastructure;

/// <summary>
/// One structured line per request. Logs the route (never the query string, headers, body, or clip
/// content) and a hashed user id, so logs stay useful without leaking credentials.
/// </summary>
internal sealed class RequestLoggingMiddleware(RequestDelegate next, ILogger<RequestLoggingMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var stopwatch = Stopwatch.StartNew();
        try
        {
            await next(context);
        }
        finally
        {
            stopwatch.Stop();
            logger.LogInformation(
                "HTTP {Method} {Path} responded {StatusCode} in {ElapsedMs} ms for user {UserId}",
                context.Request.Method,
                context.Request.Path.Value,
                context.Response.StatusCode,
                stopwatch.ElapsedMilliseconds,
                HashUser(context.User.FindFirst("sub")?.Value));
        }
    }

    private static string HashUser(string? userId) =>
        userId is null
            ? "anonymous"
            : Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(userId)))[..16];
}
