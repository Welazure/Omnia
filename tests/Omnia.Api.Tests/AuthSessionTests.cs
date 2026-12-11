using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Omnia.Shared.Contracts;
using Omnia.Shared.Http;

namespace Omnia.Api.Tests;

[Collection(DatabaseCollection.Name)]
public class AuthSessionTests(PostgresContainerFixture fixture)
{
    private const string Password = "correct-horse-battery-staple";

    [Fact]
    public async Task Register_ReturnsRefreshTokenAndShortLivedAccessToken()
    {
        var (factory, client) = await StartAsync();
        using var _factory = factory;

        var auth = await ApiTestAuth.RegisterAsync(client, "lifetime@example.com");

        Assert.False(string.IsNullOrWhiteSpace(auth.RefreshToken));
        var parsed = new JwtSecurityTokenHandler().ReadJwtToken(auth.Token);
        Assert.True(parsed.ValidTo - DateTime.UtcNow <= TimeSpan.FromMinutes(20));
        Assert.True(parsed.ValidTo - DateTime.UtcNow > TimeSpan.Zero);
    }

    [Fact]
    public async Task Refresh_RotatesRefreshTokenAndKeepsAccessWorking()
    {
        var (factory, client) = await StartAsync();
        using var _factory = factory;
        var auth = await ApiTestAuth.RegisterAsync(client, "rotate@example.com");

        var refreshed = await RefreshAsync(client, auth.RefreshToken);
        Assert.Equal(HttpStatusCode.OK, refreshed.StatusCode);
        var next = (await refreshed.Content.ReadFromJsonAsync<AuthResponse>())!;
        Assert.NotEqual(auth.RefreshToken, next.RefreshToken);
        Assert.False(string.IsNullOrWhiteSpace(next.Token));

        var reused = await client.PostAsJsonAsync(
            ApiRoutes.Refresh, new RefreshRequest(auth.RefreshToken, null));
        Assert.Equal(HttpStatusCode.Unauthorized, reused.StatusCode);

        using var authorized = new HttpRequestMessage(HttpMethod.Get, ApiRoutes.Me);
        authorized.Headers.Authorization = new AuthenticationHeaderValue("Bearer", next.Token);
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(authorized)).StatusCode);
    }

    [Fact]
    public async Task Logout_RevokesAccessTokenAndRefreshTokenImmediately()
    {
        var (factory, client) = await StartAsync();
        using var _factory = factory;
        var auth = await ApiTestAuth.RegisterAsync(client, "logout@example.com");

        var logout = await client.PostAsJsonAsync(ApiRoutes.Logout, new LogoutRequest(auth.RefreshToken));
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, await GetMeAsync(client, auth.Token));
        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await client.PostAsJsonAsync(ApiRoutes.Refresh, new RefreshRequest(auth.RefreshToken, null))).StatusCode);

        using var hubTokenRequest = new HttpRequestMessage(HttpMethod.Get, ApiRoutes.HubToken);
        hubTokenRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", auth.Token);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(hubTokenRequest)).StatusCode);
    }

    [Fact]
    public async Task LogoutAll_RevokesEveryDeviceForTheUser()
    {
        var (factory, client) = await StartAsync();
        using var _factory = factory;
        var first = await ApiTestAuth.RegisterAsync(client, "devices@example.com");
        var second = await LoginAsync(client, "devices@example.com");

        using var request = new HttpRequestMessage(HttpMethod.Post, ApiRoutes.LogoutAll);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", first.Token);
        var logoutAll = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.NoContent, logoutAll.StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, await GetMeAsync(client, first.Token));
        Assert.Equal(HttpStatusCode.Unauthorized, await GetMeAsync(client, second.Token));
        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await client.PostAsJsonAsync(ApiRoutes.Refresh, new RefreshRequest(second.RefreshToken, null))).StatusCode);
    }

    [Fact]
    public async Task ChangePassword_RevokesSessionsAndSwitchesCredentials()
    {
        var (factory, client) = await StartAsync();
        using var _factory = factory;
        var auth = await ApiTestAuth.RegisterAsync(client, "password@example.com");
        const string newPassword = "an-entirely-new-password";

        using var request = new HttpRequestMessage(HttpMethod.Post, ApiRoutes.Password)
        {
            Content = JsonContent.Create(new ChangePasswordRequest(Password, newPassword))
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", auth.Token);
        var changed = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.NoContent, changed.StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, await GetMeAsync(client, auth.Token));

        var oldLogin = await client.PostAsJsonAsync(ApiRoutes.Login, new LoginRequest("password@example.com", Password));
        Assert.Equal(HttpStatusCode.Unauthorized, oldLogin.StatusCode);

        var newLogin = await client.PostAsJsonAsync(ApiRoutes.Login, new LoginRequest("password@example.com", newPassword));
        Assert.Equal(HttpStatusCode.OK, newLogin.StatusCode);
    }

    [Fact]
    public async Task ChangePassword_WrongCurrentPassword_Returns400AndKeepsSession()
    {
        var (factory, client) = await StartAsync();
        using var _factory = factory;
        var auth = await ApiTestAuth.RegisterAsync(client, "wrong-current@example.com");

        using var request = new HttpRequestMessage(HttpMethod.Post, ApiRoutes.Password)
        {
            Content = JsonContent.Create(new ChangePasswordRequest("not-the-password", "another-password"))
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", auth.Token);
        var changed = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, changed.StatusCode);
        Assert.Equal(HttpStatusCode.OK, await GetMeAsync(client, auth.Token));
    }

    [Fact]
    public async Task DeleteAccount_WithoutToken_Returns401()
    {
        var (factory, client) = await StartAsync();
        using var _factory = factory;

        var response = await client.PostAsJsonAsync(ApiRoutes.DeleteAccount, new DeleteAccountRequest(Password));
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task DeleteAccount_WrongPassword_Returns401AndKeepsAccount()
    {
        var (factory, client) = await StartAsync();
        using var _factory = factory;
        var auth = await ApiTestAuth.RegisterAsync(client, "delete-wrong@example.com");

        using var request = new HttpRequestMessage(HttpMethod.Post, ApiRoutes.DeleteAccount)
        {
            Content = JsonContent.Create(new DeleteAccountRequest("wrong-password"))
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", auth.Token);

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(request)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, await GetMeAsync(client, auth.Token));
    }

    [Fact]
    public async Task DeleteAccount_CorrectPassword_RemovesUserClipsAndSessions()
    {
        var (factory, client) = await StartAsync();
        using var _factory = factory;
        var auth = await ApiTestAuth.RegisterAsync(client, "delete@example.com");

        using var create = new HttpRequestMessage(HttpMethod.Post, ApiRoutes.Clips)
        {
            Content = JsonContent.Create(new CreateClipRequest("secret", null))
        };
        create.Headers.Authorization = new AuthenticationHeaderValue("Bearer", auth.Token);
        (await client.SendAsync(create)).EnsureSuccessStatusCode();

        using var delete = new HttpRequestMessage(HttpMethod.Post, ApiRoutes.DeleteAccount)
        {
            Content = JsonContent.Create(new DeleteAccountRequest(Password))
        };
        delete.Headers.Authorization = new AuthenticationHeaderValue("Bearer", auth.Token);

        Assert.Equal(HttpStatusCode.NoContent, (await client.SendAsync(delete)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, await GetMeAsync(client, auth.Token));
        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await client.PostAsJsonAsync(ApiRoutes.Refresh, new RefreshRequest(auth.RefreshToken, null))).StatusCode);
        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await client.PostAsJsonAsync(ApiRoutes.Login, new LoginRequest("delete@example.com", Password))).StatusCode);
    }

    private async Task<(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> Factory, HttpClient Client)> StartAsync()
    {
        var connectionString = await fixture.CreateDatabaseAsync();
        var factory = ApiFactory.Create(connectionString);
        return (factory, factory.CreateClient());
    }

    private static Task<HttpResponseMessage> RefreshAsync(HttpClient client, string refreshToken) =>
        client.PostAsJsonAsync(ApiRoutes.Refresh, new RefreshRequest(refreshToken, "test-device"));

    private static async Task<AuthResponse> LoginAsync(HttpClient client, string email)
    {
        var response = await client.PostAsJsonAsync(ApiRoutes.Login, new LoginRequest(email, Password));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<AuthResponse>())!;
    }

    private static async Task<HttpStatusCode> GetMeAsync(HttpClient client, string accessToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, ApiRoutes.Me);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return (await client.SendAsync(request)).StatusCode;
    }
}
