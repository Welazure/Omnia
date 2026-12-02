using Microsoft.AspNetCore.Http;
using Npgsql;
using Omnia.Api.Infrastructure;

namespace Omnia.Api.Tests;

public class DatabaseExceptionHandlerTests
{
    [Fact]
    public async Task NpgsqlFailure_MapsTo503WithRetryAfter()
    {
        var handler = new DatabaseExceptionHandler();
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();

        var handled = await handler.TryHandleAsync(
            context, new NpgsqlException("connection lost"), CancellationToken.None);

        Assert.True(handled);
        Assert.Equal(StatusCodes.Status503ServiceUnavailable, context.Response.StatusCode);
        Assert.Equal("5", context.Response.Headers.RetryAfter);
    }

    [Fact]
    public async Task UnrelatedFailure_IsNotHandled()
    {
        var handler = new DatabaseExceptionHandler();
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();

        Assert.False(await handler.TryHandleAsync(
            context, new InvalidOperationException("boom"), CancellationToken.None));
    }
}
