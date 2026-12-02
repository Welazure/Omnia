using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Omnia.Shared.Contracts;
using Omnia.Shared.Http;

namespace Omnia.Client.Services;

public sealed class ApiClient(
    HttpClient httpClient,
    ITokenStore tokenStore,
    IDeviceIdStore deviceIdStore) : IApiClient
{
    private readonly SemaphoreSlim refreshGate = new(1, 1);

    public event EventHandler? SessionExpired;

    public Task<AuthResponse?> RegisterAsync(string email, string password, CancellationToken cancellationToken = default) =>
        ExecuteAsync(async () =>
        {
            using var response = await httpClient.PostAsJsonAsync(
                ApiRoutes.Register,
                new RegisterRequest(email, password),
                cancellationToken);

            if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Conflict)
            {
                return null;
            }

            EnsureSuccess(response);
            return await response.Content.ReadFromJsonAsync<AuthResponse>(cancellationToken);
        }, cancellationToken);

    public Task<AuthResponse?> LoginAsync(string email, string password, CancellationToken cancellationToken = default) =>
        ExecuteAsync(async () =>
        {
            using var response = await httpClient.PostAsJsonAsync(
                ApiRoutes.Login,
                new LoginRequest(email, password),
                cancellationToken);

            if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized)
            {
                return null;
            }

            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                throw new ApiException("Too many sign-in attempts. Try again in a few minutes.");
            }

            EnsureSuccess(response);
            return await response.Content.ReadFromJsonAsync<AuthResponse>(cancellationToken);
        }, cancellationToken);

    public Task<UserDto?> GetMeAsync(CancellationToken cancellationToken = default) =>
        ExecuteAsync(async () =>
        {
            using var response = await SendAuthorizedAsync(HttpMethod.Get, ApiRoutes.Me, null, cancellationToken);
            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                return null;
            }

            EnsureSuccess(response);
            return await response.Content.ReadFromJsonAsync<UserDto>(cancellationToken);
        }, cancellationToken);

    public Task<ClipPage> GetClipsPageAsync(int limit, string? before, CancellationToken cancellationToken = default) =>
        ExecuteAsync(async () =>
        {
            using var response = await SendAuthorizedAsync(
                HttpMethod.Get,
                ApiRoutes.ClipsPage(limit, before),
                null,
                cancellationToken);

            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                return new ClipPage([], null);
            }

            EnsureSuccess(response);
            return await response.Content.ReadFromJsonAsync<ClipPage>(cancellationToken)
                ?? new ClipPage([], null);
        }, cancellationToken);

    public Task<ClipDto?> CreateClipAsync(string content, CancellationToken cancellationToken = default) =>
        ExecuteAsync(async () =>
        {
            var deviceId = await deviceIdStore.GetDeviceIdAsync(cancellationToken);
            using var response = await SendAuthorizedAsync(
                HttpMethod.Post,
                ApiRoutes.Clips,
                () => JsonContent.Create(new CreateClipRequest(content, deviceId)),
                cancellationToken);

            if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized or
                HttpStatusCode.RequestEntityTooLarge)
            {
                return null;
            }

            EnsureSuccess(response);
            return await response.Content.ReadFromJsonAsync<ClipDto>(cancellationToken);
        }, cancellationToken);

    public Task<bool> DeleteClipAsync(Guid id, CancellationToken cancellationToken = default) =>
        ExecuteAsync(async () =>
        {
            using var response = await SendAuthorizedAsync(
                HttpMethod.Delete,
                ApiRoutes.Clip(id),
                null,
                cancellationToken);

            if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Unauthorized)
            {
                return false;
            }

            EnsureSuccess(response);
            return true;
        }, cancellationToken);

    public Task<HubTokenResponse?> CreateHubTokenAsync(CancellationToken cancellationToken = default) =>
        ExecuteAsync(async () =>
        {
            using var response = await SendAuthorizedAsync(
                HttpMethod.Get,
                ApiRoutes.HubToken,
                null,
                cancellationToken);

            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                return null;
            }

            EnsureSuccess(response);
            return await response.Content.ReadFromJsonAsync<HubTokenResponse>(cancellationToken);
        }, cancellationToken);

    public async Task LogoutAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var refreshToken = await tokenStore.GetRefreshTokenAsync(cancellationToken);
            if (!string.IsNullOrWhiteSpace(refreshToken))
            {
                using var response = await httpClient.PostAsJsonAsync(
                    ApiRoutes.Logout,
                    new LogoutRequest(refreshToken),
                    cancellationToken);
            }
        }
        finally
        {
            await tokenStore.ClearTokenAsync(cancellationToken);
        }
    }

    private async Task<HttpResponseMessage> SendAuthorizedAsync(
        HttpMethod method,
        string route,
        Func<HttpContent?>? contentFactory,
        CancellationToken cancellationToken)
    {
        var response = await SendOnceAsync(method, route, contentFactory, cancellationToken);
        if (response.StatusCode != HttpStatusCode.Unauthorized)
        {
            return response;
        }

        response.Dispose();

        if (!await TryRefreshAsync(cancellationToken))
        {
            SessionExpired?.Invoke(this, EventArgs.Empty);
            return new HttpResponseMessage(HttpStatusCode.Unauthorized);
        }

        return await SendOnceAsync(method, route, contentFactory, cancellationToken);
    }

    private async Task<HttpResponseMessage> SendOnceAsync(
        HttpMethod method,
        string route,
        Func<HttpContent?>? contentFactory,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, route);

        var token = await tokenStore.GetTokenAsync(cancellationToken);
        if (!string.IsNullOrEmpty(token))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        request.Content = contentFactory?.Invoke();
        return await httpClient.SendAsync(request, cancellationToken);
    }

    private async Task<bool> TryRefreshAsync(CancellationToken cancellationToken)
    {
        await refreshGate.WaitAsync(cancellationToken);
        try
        {
            var refreshToken = await tokenStore.GetRefreshTokenAsync(cancellationToken);
            if (string.IsNullOrWhiteSpace(refreshToken))
            {
                return false;
            }

            var deviceId = await deviceIdStore.GetDeviceIdAsync(cancellationToken);
            using var response = await httpClient.PostAsJsonAsync(
                ApiRoutes.Refresh,
                new RefreshRequest(refreshToken, deviceId),
                cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                await tokenStore.ClearTokenAsync(cancellationToken);
                return false;
            }

            var auth = await response.Content.ReadFromJsonAsync<AuthResponse>(cancellationToken);
            if (auth is null)
            {
                return false;
            }

            await tokenStore.SaveTokenAsync(auth.Token, cancellationToken);
            await tokenStore.SaveRefreshTokenAsync(auth.RefreshToken, cancellationToken);
            return true;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            return false;
        }
        finally
        {
            refreshGate.Release();
        }
    }

    private static async Task<T> ExecuteAsync<T>(Func<Task<T>> operation, CancellationToken cancellationToken)
    {
        try
        {
            return await operation();
        }
        catch (HttpRequestException exception)
        {
            throw new ApiException("Could not reach the server.", exception);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new ApiException("The server did not respond in time.", exception);
        }
    }

    private static void EnsureSuccess(HttpResponseMessage response)
    {
        if (!response.IsSuccessStatusCode)
        {
            throw new ApiException($"The server responded with status {(int)response.StatusCode}.");
        }
    }
}
