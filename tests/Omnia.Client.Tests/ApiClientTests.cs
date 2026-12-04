using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Omnia.Client.Services;
using Omnia.Client.Tests.Fakes;
using Omnia.Shared.Contracts;

namespace Omnia.Client.Tests;

// P6 contract matrix. Every row names the test that pins that behavior:
//   1. Model valid .... ClipLimitsTests.IsWithinLimit_AtByteBoundary_IsValid
//   2. Model invalid .. ClipLimitsTests.IsWithinLimit_OneByteOverLimit_IsInvalid,
//                       ApiOptionsTests.Validate_RejectedUrls_Throw
//   3. API success .... RegisterAsync_Success_ReturnsAuthResponse, GetClipsAsync_ReturnsDeserializedClips
//   4. Empty data ..... GetClipsPageAsync_EmptyPage_ReturnsEmptyCollection
//   5. HTTP failure ... GetClipsAsync_ServerError_ThrowsApiExceptionWithStatus,
//                       GetMeAsync_Forbidden_ThrowsApiException
//   6. Malformed JSON . GetMeAsync_MalformedJson_ThrowsApiException,
//                       RegisterAsync_MalformedJson_ThrowsApiException
public sealed class ApiClientTests
{
    private static readonly UserDto User = new(Guid.NewGuid(), "user@example.com");

    [Fact]
    public async Task RegisterAsync_Success_ReturnsAuthResponse()
    {
        var client = CreateClient(_ => new HttpResponseMessage(HttpStatusCode.Created)
        {
            Content = JsonContent.Create(new AuthResponse("token-abc", "refresh-abc", DateTimeOffset.UtcNow.AddMinutes(15), User))
        });

        var result = await client.RegisterAsync("user@example.com", "password", CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal("token-abc", result.Token);
        Assert.Equal(User.Id, result.User.Id);
    }

    [Fact]
    public async Task RegisterAsync_DuplicateEmail_ReturnsNull()
    {
        var client = CreateClient(_ => new HttpResponseMessage(HttpStatusCode.Conflict));

        Assert.Null(await client.RegisterAsync("user@example.com", "password", CancellationToken.None));
    }

    [Fact]
    public async Task LoginAsync_Success_ReturnsAuthResponse()
    {
        var client = CreateClient(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = JsonContent.Create(new AuthResponse("token-xyz", "refresh-xyz", DateTimeOffset.UtcNow.AddMinutes(15), User))
        });

        var result = await client.LoginAsync("user@example.com", "password", CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal("token-xyz", result.Token);
    }

    [Fact]
    public async Task LoginAsync_InvalidCredentials_ReturnsNull()
    {
        var client = CreateClient(_ => new HttpResponseMessage(HttpStatusCode.Unauthorized));

        Assert.Null(await client.LoginAsync("user@example.com", "wrong", CancellationToken.None));
    }

    [Fact]
    public async Task GetMeAsync_Success_ReturnsUser()
    {
        var client = CreateClient(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = JsonContent.Create(User)
        });

        var result = await client.GetMeAsync(CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal(User.Email, result.Email);
    }

    [Fact]
    public async Task GetMeAsync_Unauthorized_ReturnsNull()
    {
        var client = CreateClient(_ => new HttpResponseMessage(HttpStatusCode.Unauthorized));

        Assert.Null(await client.GetMeAsync(CancellationToken.None));
    }

    [Fact]
    public async Task GetMeAsync_Forbidden_ThrowsApiException()
    {
        var client = CreateClient(_ => new HttpResponseMessage(HttpStatusCode.Forbidden));

        var exception = await Assert.ThrowsAsync<ApiException>(() => client.GetMeAsync(CancellationToken.None));

        Assert.Contains("403", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetMeAsync_MalformedJson_ThrowsApiException()
    {
        var client = CreateClient(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("{not-json", Encoding.UTF8, "application/json")
        });

        var exception = await Assert.ThrowsAsync<ApiException>(() => client.GetMeAsync(CancellationToken.None));

        Assert.IsType<JsonException>(exception.InnerException);
    }

    [Fact]
    public async Task GetClipsAsync_SendsStoredBearerToken()
    {
        var tokenStore = new FakeTokenStore { Token = "stored-token" };
        HttpRequestMessage? captured = null;
        var client = CreateClient(request =>
        {
            captured = request;
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new ClipPage([], null)) };
        }, tokenStore);

        await client.GetClipsPageAsync(50, null, CancellationToken.None);

        Assert.NotNull(captured);
        Assert.Equal("Bearer", captured.Headers.Authorization?.Scheme);
        Assert.Equal("stored-token", captured.Headers.Authorization?.Parameter);
    }

    [Fact]
    public async Task GetClipsAsync_ReturnsDeserializedClips()
    {
        var clip = new ClipDto(Guid.NewGuid(), "hello", "device", DateTimeOffset.UtcNow);
        var client = CreateClient(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = JsonContent.Create(new ClipPage([clip], null))
        });

        var result = (await client.GetClipsPageAsync(50, null, CancellationToken.None)).Clips;

        Assert.Single(result);
        Assert.Equal(clip.Id, result[0].Id);
        Assert.Equal("hello", result[0].Content);
    }

    [Fact]
    public async Task GetClipsPageAsync_EmptyPage_ReturnsEmptyCollection()
    {
        var client = CreateClient(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = JsonContent.Create(new ClipPage([], null))
        });

        var page = await client.GetClipsPageAsync(50, null, CancellationToken.None);

        Assert.Empty(page.Clips);
        Assert.Null(page.NextCursor);
    }

    [Fact]
    public async Task CreateClipAsync_Created_ReturnsClip()
    {
        var clip = new ClipDto(Guid.NewGuid(), "hello", null, DateTimeOffset.UtcNow);
        var client = CreateClient(_ => new HttpResponseMessage(HttpStatusCode.Created)
        {
            Content = JsonContent.Create(clip)
        });

        var result = await client.CreateClipAsync("hello", CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal(clip.Id, result.Id);
    }

    [Fact]
    public async Task CreateClipAsync_RequestEntityTooLarge_ReturnsNull()
    {
        var client = CreateClient(_ => new HttpResponseMessage(HttpStatusCode.RequestEntityTooLarge));

        Assert.Null(await client.CreateClipAsync("too big", CancellationToken.None));
    }

    [Fact]
    public async Task CreateClipAsync_AttachesPersistedDeviceId()
    {
        CreateClipRequest? body = null;
        var deviceStore = new FakeDeviceIdStore { DeviceId = "device-xyz" };
        var clip = new ClipDto(Guid.NewGuid(), "hello", "device-xyz", DateTimeOffset.UtcNow);
        var client = CreateClient(
            request =>
            {
                body = request.Content!.ReadFromJsonAsync<CreateClipRequest>().GetAwaiter().GetResult();
                return new HttpResponseMessage(HttpStatusCode.Created) { Content = JsonContent.Create(clip) };
            },
            deviceStore: deviceStore);

        var result = await client.CreateClipAsync("hello", CancellationToken.None);

        Assert.NotNull(body);
        Assert.Equal("hello", body.Content);
        Assert.Equal("device-xyz", body.DeviceId);
        Assert.Equal(1, deviceStore.GetCalls);
        Assert.NotNull(result);
        Assert.Equal("device-xyz", result.DeviceId);
    }

    [Fact]
    public async Task DeleteClipAsync_NoContent_ReturnsTrue()
    {
        var client = CreateClient(_ => new HttpResponseMessage(HttpStatusCode.NoContent));

        Assert.True(await client.DeleteClipAsync(Guid.NewGuid(), CancellationToken.None));
    }

    [Fact]
    public async Task DeleteClipAsync_NotFound_ReturnsFalse()
    {
        var client = CreateClient(_ => new HttpResponseMessage(HttpStatusCode.NotFound));

        Assert.False(await client.DeleteClipAsync(Guid.NewGuid(), CancellationToken.None));
    }

    [Fact]
    public async Task RegisterAsync_ServerError_ThrowsApiException()
    {
        var client = CreateClient(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError));

        await Assert.ThrowsAsync<ApiException>(() => client.RegisterAsync("user@example.com", "password", CancellationToken.None));
    }

    [Fact]
    public async Task RegisterAsync_MalformedJson_ThrowsApiException()
    {
        var client = CreateClient(_ => new HttpResponseMessage(HttpStatusCode.Created)
        {
            Content = new StringContent("not-json", Encoding.UTF8, "application/json")
        });

        var exception = await Assert.ThrowsAsync<ApiException>(
            () => client.RegisterAsync("user@example.com", "password", CancellationToken.None));

        Assert.IsType<JsonException>(exception.InnerException);
    }

    [Fact]
    public async Task LoginAsync_ServerError_ThrowsApiException()
    {
        var client = CreateClient(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError));

        await Assert.ThrowsAsync<ApiException>(() => client.LoginAsync("user@example.com", "password", CancellationToken.None));
    }

    [Fact]
    public async Task GetClipsAsync_TransportFailure_ThrowsApiExceptionWithInner()
    {
        var failure = new HttpRequestException("connection refused");
        var client = CreateClient(_ => throw failure);

        var exception = await Assert.ThrowsAsync<ApiException>(() => client.GetClipsPageAsync(50, null, CancellationToken.None));

        Assert.Same(failure, exception.InnerException);
    }

    [Fact]
    public async Task GetClipsAsync_ServerError_ThrowsApiExceptionWithStatus()
    {
        var client = CreateClient(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError));

        var exception = await Assert.ThrowsAsync<ApiException>(
            () => client.GetClipsPageAsync(50, null, CancellationToken.None));

        Assert.Contains("500", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetClipsPage_Unauthorized_RefreshesAndRetriesWithNewToken()
    {
        var tokenStore = new FakeTokenStore { Token = "expired-token", RefreshToken = "refresh-1" };
        var refreshed = new AuthResponse(
            "new-token", "refresh-2", DateTimeOffset.UtcNow.AddMinutes(15), User);
        var authorizedCalls = 0;
        var client = CreateClient(request =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/auth/refresh", StringComparison.Ordinal))
            {
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(refreshed) };
            }

            authorizedCalls++;
            if (authorizedCalls == 1)
            {
                return new HttpResponseMessage(HttpStatusCode.Unauthorized);
            }

            Assert.Equal("new-token", request.Headers.Authorization?.Parameter);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new ClipPage([], null))
            };
        }, tokenStore);

        var page = await client.GetClipsPageAsync(50, null, CancellationToken.None);

        Assert.Empty(page.Clips);
        Assert.Equal(2, authorizedCalls);
        Assert.Equal("new-token", tokenStore.Token);
        Assert.Equal("refresh-2", tokenStore.RefreshToken);
    }

    [Fact]
    public async Task GetMe_UnauthorizedAndRefreshFails_RaisesSessionExpiredAndClearsSession()
    {
        var tokenStore = new FakeTokenStore { Token = "expired-token", RefreshToken = "bad-refresh" };
        var client = CreateClient(request =>
            request.RequestUri!.AbsolutePath.EndsWith("/auth/refresh", StringComparison.Ordinal)
                ? new HttpResponseMessage(HttpStatusCode.Unauthorized)
                : new HttpResponseMessage(HttpStatusCode.Unauthorized), tokenStore);
        var expired = false;
        client.SessionExpired += (_, _) => expired = true;

        var user = await client.GetMeAsync(CancellationToken.None);

        Assert.Null(user);
        Assert.True(expired);
        Assert.Null(tokenStore.Token);
        Assert.Null(tokenStore.RefreshToken);
    }

    [Fact]
    public async Task CreateHubTokenAsync_ReturnsShortLivedToken()
    {
        var hubToken = new HubTokenResponse("hub-token", DateTimeOffset.UtcNow.AddSeconds(60));
        var client = CreateClient(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = JsonContent.Create(hubToken)
        });

        var result = await client.CreateHubTokenAsync(CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal("hub-token", result.Token);
    }

    [Fact]
    public async Task LogoutAsync_RevokesAndClearsStoredSession()
    {
        var tokenStore = new FakeTokenStore { Token = "access", RefreshToken = "refresh" };
        var logoutCalls = 0;
        var client = CreateClient(request =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/auth/logout", StringComparison.Ordinal))
            {
                logoutCalls++;
            }

            return new HttpResponseMessage(HttpStatusCode.NoContent);
        }, tokenStore);

        await client.LogoutAsync(CancellationToken.None);

        Assert.Equal(1, logoutCalls);
        Assert.Null(tokenStore.Token);
        Assert.Null(tokenStore.RefreshToken);
    }

    private static ApiClient CreateClient(
        Func<HttpRequestMessage, HttpResponseMessage> responder,
        FakeTokenStore? tokenStore = null,
        FakeDeviceIdStore? deviceStore = null)
    {
        var handler = new FakeHttpMessageHandler(responder);
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("http://localhost/") };
        return new ApiClient(httpClient, tokenStore ?? new FakeTokenStore(), deviceStore ?? new FakeDeviceIdStore());
    }
}
