using System;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Android.Security.Keystore;
using Java.Security;
using Javax.Crypto;
using Javax.Crypto.Spec;
using Omnia.Client.Services;

namespace Omnia.Client.Android;

/// <summary>
/// Android token store backed by the Android Keystore. The AES-GCM key is generated and kept by
/// the platform keystore (non-exportable); only the ciphertext is written to app-private storage.
/// </summary>
public sealed class AndroidKeystoreTokenStore : ITokenStore
{
    private const string Alias = "omnia.session";
    private const string FileName = "token.keystore.dat";

    private readonly string directory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "Omnia");

    private readonly SemaphoreSlim gate = new(1, 1);

    private string TokenPath => Path.Combine(directory, FileName);

    public async Task<string?> GetTokenAsync(CancellationToken cancellationToken = default) =>
        (await ReadAsync(cancellationToken))?.AccessToken;

    public async Task<string?> GetRefreshTokenAsync(CancellationToken cancellationToken = default) =>
        (await ReadAsync(cancellationToken))?.RefreshToken;

    public Task SaveTokenAsync(string token, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(token);
        return UpdateAsync(session => session.AccessToken = token, cancellationToken);
    }

    public Task SaveRefreshTokenAsync(string refreshToken, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(refreshToken);
        return UpdateAsync(session => session.RefreshToken = refreshToken, cancellationToken);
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
        var plaintext = Decrypt(protectedBytes);
        return JsonSerializer.Deserialize<StoredSession>(plaintext) ?? new StoredSession();
    }

    private async Task WriteUnlockedAsync(StoredSession session, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(directory);

        var plaintext = JsonSerializer.SerializeToUtf8Bytes(session);
        var protectedBytes = Encrypt(plaintext);

        var temporaryPath = TokenPath + ".tmp";
        await File.WriteAllBytesAsync(temporaryPath, protectedBytes, cancellationToken);
        RestrictFile(temporaryPath);
        File.Move(temporaryPath, TokenPath, overwrite: true);
    }

    private static byte[] Encrypt(byte[] plaintext)
    {
        var cipher = Cipher.GetInstance("AES/GCM/NoPadding");
        cipher.Init(CipherMode.EncryptMode, GetOrCreateKey());

        var iv = cipher.GetIV() ?? throw new InvalidOperationException("The cipher did not produce an IV.");
        var ciphertext = cipher.DoFinal(plaintext);

        var result = new byte[1 + iv.Length + ciphertext.Length];
        result[0] = (byte)iv.Length;
        iv.CopyTo(result, 1);
        ciphertext.CopyTo(result, 1 + iv.Length);
        return result;
    }

    private static byte[] Decrypt(byte[] protectedBytes)
    {
        var ivLength = protectedBytes[0];
        var iv = protectedBytes.AsSpan(1, ivLength).ToArray();
        var ciphertext = protectedBytes.AsSpan(1 + ivLength).ToArray();

        var cipher = Cipher.GetInstance("AES/GCM/NoPadding");
        cipher.Init(CipherMode.DecryptMode, GetOrCreateKey(), new GCMParameterSpec(128, iv));
        return cipher.DoFinal(ciphertext);
    }

    private static ISecretKey GetOrCreateKey()
    {
        var keyStore = KeyStore.GetInstance("AndroidKeyStore");
        keyStore.Load(null);

        if (!keyStore.ContainsAlias(Alias))
        {
            var generator = KeyGenerator.GetInstance(KeyProperties.KeyAlgorithmAes, "AndroidKeyStore");
            var spec = new KeyGenParameterSpec.Builder(Alias, KeyStorePurpose.Encrypt | KeyStorePurpose.Decrypt)
                .SetBlockModes(KeyProperties.BlockModeGcm)
                .SetEncryptionPaddings(KeyProperties.EncryptionPaddingNone)
                .SetRandomizedEncryptionRequired(true)
                .Build();

            generator.Init(spec);
            generator.GenerateKey();
        }

        var key = keyStore.GetKey(Alias, null);
        if (key is null)
        {
            throw new InvalidOperationException("The Android Keystore did not return the session key.");
        }

        // GetKey returns a Java.Security.IKey proxy; the underlying object is a SecretKey.
        return Java.Lang.Object.GetObject<ISecretKey>(
                   ((Java.Lang.Object)key).Handle,
                   global::Android.Runtime.JniHandleOwnership.DoNotTransfer)
               ?? throw new InvalidOperationException("The Android Keystore key is not a secret key.");
    }

    private static void RestrictFile(string path)
    {
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }

    private sealed class StoredSession
    {
        public string? AccessToken { get; set; }

        public string? RefreshToken { get; set; }
    }
}
