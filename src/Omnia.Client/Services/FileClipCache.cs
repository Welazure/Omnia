using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using Omnia.Shared.Contracts;

namespace Omnia.Client.Services;

/// <summary>
/// Bounded, encrypted snapshot of the newest clips. It exists so the workspace can render the last
/// known list before the API answers (or while it is unreachable). The server stays authoritative:
/// nothing here is ever replayed as a write.
/// </summary>
/// <remarks>
/// At rest the cache is protected exactly like <see cref="FileTokenStore"/>: DPAPI (per-user) on
/// Windows, AES-GCM with a random per-user key file (mode 0600) elsewhere. Only the fields the UI
/// needs are stored; no tokens and no plaintext are written.
/// </remarks>
public sealed class FileClipCache : IClipCache
{
    internal const int SchemaVersion = 1;
    internal const int MaxClips = 200;
    internal const int MaxBytes = 256 * 1024;

    // Room for the envelope fields (version, timestamp, JSON punctuation) inside the byte budget.
    private const int EnvelopeBudget = 512;

    private const string CacheFileName = "clip-cache.dat";
    private const string KeyFileName = "clip-cache.key";

    private readonly string directory;
    private readonly SemaphoreSlim gate = new(1, 1);

    public FileClipCache(string? directory = null)
    {
        this.directory = directory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Omnia");
    }

    private string CachePath => Path.Combine(directory, CacheFileName);

    private string KeyPath => Path.Combine(directory, KeyFileName);

    public async Task<IReadOnlyList<ClipDto>> LoadAsync(CancellationToken cancellationToken = default)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            return await LoadUnlockedAsync(cancellationToken);
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task SaveAsync(IReadOnlyList<ClipDto> clips, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(clips);

        await gate.WaitAsync(cancellationToken);
        try
        {
            var bounded = Bound(clips);
            if (bounded.Count == 0)
            {
                DeleteCache();
                return;
            }

            var envelope = new StoredClips
            {
                Version = SchemaVersion,
                SavedAt = DateTimeOffset.UtcNow,
                Clips = bounded,
            };

            await WriteUnlockedAsync(envelope, cancellationToken);
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task ClearAsync(CancellationToken cancellationToken = default)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            DeleteCache();
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>Writes an arbitrary envelope; test hook for old-schema and corruption coverage.</summary>
    internal async Task WriteEnvelopeAsync(StoredClips envelope, CancellationToken cancellationToken = default)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            await WriteUnlockedAsync(envelope, cancellationToken);
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<IReadOnlyList<ClipDto>> LoadUnlockedAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(CachePath))
        {
            return [];
        }

        try
        {
            var protectedBytes = await File.ReadAllBytesAsync(CachePath, cancellationToken);
            var plaintext = Unprotect(protectedBytes);
            var envelope = JsonSerializer.Deserialize<StoredClips>(plaintext);

            if (envelope is null || envelope.Version != SchemaVersion || envelope.Clips is null)
            {
                DeleteCache();
                return [];
            }

            return envelope.Clips
                .Where(clip => clip is not null)
                .Take(MaxClips)
                .ToArray();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // A truncated, re-keyed, or otherwise unreadable cache is disposable data, never fatal.
            DeleteCache();
            return [];
        }
    }

    private async Task WriteUnlockedAsync(StoredClips envelope, CancellationToken cancellationToken)
    {
        var plaintext = JsonSerializer.SerializeToUtf8Bytes(envelope);

        // The per-clip budget is conservative; this guard catches a large envelope header or a
        // serialization expansion and drops the oldest entries until the file fits.
        while (plaintext.Length > MaxBytes && envelope.Clips is { Count: > 0 })
        {
            envelope.Clips.RemoveAt(envelope.Clips.Count - 1);
            plaintext = JsonSerializer.SerializeToUtf8Bytes(envelope);
        }

        if (envelope.Clips is null or { Count: 0 })
        {
            DeleteCache();
            return;
        }

        Directory.CreateDirectory(directory);

        var protectedBytes = Protect(plaintext);
        var temporaryPath = CachePath + ".tmp";
        await File.WriteAllBytesAsync(temporaryPath, protectedBytes, cancellationToken);
        RestrictFile(temporaryPath);
        File.Move(temporaryPath, CachePath, overwrite: true);
    }

    /// <summary>
    /// Keeps the newest clips up to both bounds. A single clip whose serialized form alone would
    /// exceed the byte budget is skipped rather than truncated, so content is never altered.
    /// </summary>
    private static List<ClipDto> Bound(IReadOnlyList<ClipDto> clips)
    {
        var bounded = new List<ClipDto>(Math.Min(clips.Count, MaxClips));
        var budget = MaxBytes - EnvelopeBudget;
        var used = 0;

        foreach (var clip in clips)
        {
            if (clip is null || bounded.Count == MaxClips)
            {
                continue;
            }

            var size = JsonSerializer.SerializeToUtf8Bytes(clip).Length + 1;
            if (used + size > budget)
            {
                continue;
            }

            bounded.Add(clip);
            used += size;
        }

        return bounded;
    }

    private void DeleteCache()
    {
        try
        {
            if (File.Exists(CachePath))
            {
                File.Delete(CachePath);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Best effort: the next read will treat the file as unreadable and try again.
        }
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
            return File.ReadAllBytes(KeyPath);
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

    internal sealed class StoredClips
    {
        public int Version { get; set; }

        public DateTimeOffset SavedAt { get; set; }

        public List<ClipDto>? Clips { get; set; }
    }
}
