using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Omnia.Shared.Contracts;
using Omnia.Shared.Http;

namespace Omnia.Api.Tests;

[Collection(DatabaseCollection.Name)]
public class AuthRateLimitTests(PostgresContainerFixture fixture)
{
    private const string Password = "correct-horse-battery-staple";

    [Fact]
    public async Task RepeatedLogins_FromOneAddress_Return429WithRetryAfter()
    {
        var (factory, client) = await StartAsync();
        using var _factory = factory;
        await ApiTestAuth.RegisterAsync(client, "rate@example.com");

        HttpResponseMessage? limited = null;
        for (var attempt = 0; attempt < 30 && limited is null; attempt++)
        {
            var response = await client.PostAsJsonAsync(
                ApiRoutes.Login, new LoginRequest("rate@example.com", Password));
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                limited = response;
            }
        }

        Assert.NotNull(limited);
        Assert.True(limited.Headers.RetryAfter is not null);
    }

    [Fact]
    public async Task RepeatedWrongPasswords_LockTheAccountEvenForCorrectPassword()
    {
        var (factory, client) = await StartAsync();
        using var _factory = factory;
        await ApiTestAuth.RegisterAsync(client, "lockout@example.com");

        for (var attempt = 0; attempt < 5; attempt++)
        {
            var wrong = await client.PostAsJsonAsync(
                ApiRoutes.Login, new LoginRequest("lockout@example.com", "wrong-password"));
            Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        }

        var locked = await client.PostAsJsonAsync(
            ApiRoutes.Login, new LoginRequest("lockout@example.com", Password));

        Assert.Equal(HttpStatusCode.TooManyRequests, locked.StatusCode);
        Assert.NotNull(locked.Headers.RetryAfter);
    }

    [Theory]
    [InlineData(255, 20)]
    [InlineData(20, 129)]
    public async Task OversizedCredentials_AreRejectedBeforeHashing(int emailLength, int passwordLength)
    {
        var (factory, client) = await StartAsync();
        using var _factory = factory;
        var email = new string('a', Math.Max(0, emailLength - "@example.com".Length)) + "@example.com";
        var password = new string('p', passwordLength);

        var response = await client.PostAsJsonAsync(ApiRoutes.Register, new RegisterRequest(email, password));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("not-an-email", "long-enough-password")]
    [InlineData("short@example.com", "short")]
    public async Task InvalidRegistrationInput_Returns400(string email, string password)
    {
        var (factory, client) = await StartAsync();
        using var _factory = factory;

        var response = await client.PostAsJsonAsync(ApiRoutes.Register, new RegisterRequest(email, password));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private async Task<(WebApplicationFactory<Program> Factory, HttpClient Client)> StartAsync()
    {
        var connectionString = await fixture.CreateDatabaseAsync();
        var factory = ApiFactory.Create(connectionString);
        return (factory, factory.CreateClient());
    }
}
