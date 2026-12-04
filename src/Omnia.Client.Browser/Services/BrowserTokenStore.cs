using System.Runtime.InteropServices.JavaScript;
using System;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Omnia.Client.Services;

namespace Omnia.Client.Browser.Services;

/// <summary>
/// Browser session storage. Deliberately not localStorage: a bearer token there survives tab close
/// and is readable by any script on the origin. sessionStorage is still plaintext and script-readable
/// (not encrypted), so the mitigations are the short access-token lifetime and refresh rotation; a
/// strict CSP is a recommended hardening step and is not currently configured.
/// </summary>
public sealed partial class BrowserTokenStore : ITokenStore
{
    private const string StorageKey = "omnia.session";

    public Task<string?> GetTokenAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(Read().AccessToken);

    public Task<string?> GetRefreshTokenAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(Read().RefreshToken);

    public Task SaveTokenAsync(string token, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(token);
        var session = Read();
        session.AccessToken = token;
        Write(session);
        return Task.CompletedTask;
    }

    public Task SaveRefreshTokenAsync(string refreshToken, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(refreshToken);
        var session = Read();
        session.RefreshToken = refreshToken;
        Write(session);
        return Task.CompletedTask;
    }

    public Task ClearTokenAsync(CancellationToken cancellationToken = default)
    {
        RemoveItem(StorageKey);
        return Task.CompletedTask;
    }

    private static StoredSession Read()
    {
        var raw = GetItem(StorageKey);
        if (string.IsNullOrWhiteSpace(raw))
        {
            return new StoredSession();
        }

        try
        {
            return JsonSerializer.Deserialize<StoredSession>(raw) ?? new StoredSession();
        }
        catch (JsonException)
        {
            return new StoredSession();
        }
    }

    private static void Write(StoredSession session) =>
        SetItem(StorageKey, JsonSerializer.Serialize(session));

    [JSImport("globalThis.sessionStorage.getItem")]
    private static partial string? GetItem(string key);

    [JSImport("globalThis.sessionStorage.setItem")]
    private static partial void SetItem(string key, string value);

    [JSImport("globalThis.sessionStorage.removeItem")]
    private static partial void RemoveItem(string key);

    private sealed class StoredSession
    {
        public string? AccessToken { get; set; }

        public string? RefreshToken { get; set; }
    }
}
