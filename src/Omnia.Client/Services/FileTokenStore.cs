using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Omnia.Client.Services;

/// <summary>
/// Persists the session encrypted at rest: DPAPI (per-user) on Windows, AES-GCM with a per-user
/// 0600 key file elsewhere. The access token is short-lived; the refresh token can be revoked.
/// </summary>
public sealed class FileTokenStore : ITokenStore
{
    private const string TokenFileName = "token.dat";
    private const string KeyFileName = "token.key";

    private readonly string directory;
    private readonly SemaphoreSlim gate = new(1, 1);

    public FileTokenStore(string? directory = null)
    {
        this.directory = directory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Omnia");
    }

    private string TokenPath => Path.Combine(directory, TokenFileName);

    private string KeyPath => Path.Combine(directory, KeyFileName);

    public async Task<string?> GetTokenAsync(CancellationToken cancellationToken = default) =>
        (await ReadAsync(cancellationToken))?.AccessToken;

    public async Task<string?> GetRefreshTokenAsync(CancellationToken cancellationToken = default) =>
        (await ReadAsync(cancellationToken))?.RefreshToken;

    public async Task SaveTokenAsync(string token, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(token);
        await UpdateAsync(session => session.AccessToken = token, cancellationToken);
    }

    public async Task SaveRefreshTokenAsync(string refreshToken, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(refreshToken);
        await UpdateAsync(session => session.RefreshToken = refreshToken, cancellationToken);
    }

    public async Task ClearTokenAsync(CancellationToken cancellationToken = default)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            if (File.Exists(TokenPath))
            {
                File.Delete(TokenPath);
            }
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task UpdateAsync(Action<StoredSession> update, CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            var session = await ReadUnlockedAsync(cancellationToken) ?? new StoredSession();
            update(session);
            await WriteUnlockedAsync(session, cancellationToken);
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<StoredSession?> ReadAsync(CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            return await ReadUnlockedAsync(cancellationToken);
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<StoredSession?> ReadUnlockedAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(TokenPath))
        {
            return null;
        }

        var protectedBytes = await File.ReadAllBytesAsync(TokenPath, cancellationToken);

        byte[] plaintext;
        try
        {
            plaintext = Unprotect(protectedBytes);
        }
        catch (Exception exception) when (exception is CryptographicException or ArgumentException)
        {
            // A stale DPAPI blob (another user/machine), a re-keyed AES file, or a truncated
            // write is indistinguishable from being signed out. Drop it so sign-in can save.
            TryDelete(TokenPath);
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<StoredSession>(plaintext) ?? new StoredSession();
        }
        catch (JsonException)
        {
            TryDelete(TokenPath);
            return null;
        }
    }

    private async Task WriteUnlockedAsync(StoredSession session, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(directory);

        var plaintext = JsonSerializer.SerializeToUtf8Bytes(session);
        var protectedBytes = Protect(plaintext);

        var temporaryPath = TokenPath + ".tmp";
        await File.WriteAllBytesAsync(temporaryPath, protectedBytes, cancellationToken);
        RestrictFile(temporaryPath);
        File.Move(temporaryPath, TokenPath, overwrite: true);
    }

    private byte[] Protect(byte[] plaintext) =>
        OperatingSystem.IsWindows()
            ? ProtectedData.Protect(plaintext, optionalEntropy: null, DataProtectionScope.CurrentUser)
            : ProtectWithLocalKey(plaintext);

    private byte[] Unprotect(byte[] protectedBytes) =>
        OperatingSystem.IsWindows()
            ? ProtectedData.Unprotect(protectedBytes, optionalEntropy: null, DataProtectionScope.CurrentUser)
            : UnprotectWithLocalKey(protectedBytes);

    private byte[] ProtectWithLocalKey(byte[] plaintext)
    {
        var key = GetOrCreateLocalKey();
        var nonce = RandomNumberGenerator.GetBytes(AesGcm.NonceByteSizes.MaxSize);
        var ciphertext = new byte[plaintext.Length];
        var tag = new byte[AesGcm.TagByteSizes.MaxSize];

        using var aes = new AesGcm(key, tag.Length);
        aes.Encrypt(nonce, plaintext, ciphertext, tag);

        var result = new byte[nonce.Length + tag.Length + ciphertext.Length];
        nonce.CopyTo(result, 0);
        tag.CopyTo(result, nonce.Length);
        ciphertext.CopyTo(result, nonce.Length + tag.Length);
        return result;
    }

    private byte[] UnprotectWithLocalKey(byte[] protectedBytes)
    {
        var key = GetOrCreateLocalKey();
        var nonceLength = AesGcm.NonceByteSizes.MaxSize;
        var tagLength = AesGcm.TagByteSizes.MaxSize;
        var nonce = protectedBytes.AsSpan(0, nonceLength);
        var tag = protectedBytes.AsSpan(nonceLength, tagLength);
        var ciphertext = protectedBytes.AsSpan(nonceLength + tagLength);
        var plaintext = new byte[ciphertext.Length];

        using var aes = new AesGcm(key, tagLength);
        aes.Decrypt(nonce, ciphertext, tag, plaintext);
        return plaintext;
    }

    private byte[] GetOrCreateLocalKey()
    {
        if (File.Exists(KeyPath))
        {
            var existing = File.ReadAllBytes(KeyPath);
            if (existing.Length == 32)
            {
                return existing;
            }
        }

        var key = RandomNumberGenerator.GetBytes(32);
        File.WriteAllBytes(KeyPath, key);
        RestrictFile(KeyPath);
        return key;
    }

    private static void RestrictFile(string path)
    {
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private sealed class StoredSession
    {
        public string? AccessToken { get; set; }

        public string? RefreshToken { get; set; }
    }
}
