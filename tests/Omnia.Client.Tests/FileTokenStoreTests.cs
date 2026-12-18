using System.IO;
using System.Security.Cryptography;
using Omnia.Client.Services;

namespace Omnia.Client.Tests;

public sealed class FileTokenStoreTests : IDisposable
{
    private readonly string directory = Path.Combine(
        Path.GetTempPath(),
        "omnia-client-token-tests",
        Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task GetToken_NoFile_ReturnsNull()
    {
        var store = new FileTokenStore(directory);

        Assert.Null(await store.GetTokenAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Save_ThenNewInstance_ReadsBackToken()
    {
        await new FileTokenStore(directory).SaveTokenAsync("token-123", CancellationToken.None);

        var reloaded = await new FileTokenStore(directory).GetTokenAsync(CancellationToken.None);

        Assert.Equal("token-123", reloaded);
    }

    [Fact]
    public async Task Save_CalledTwice_OverwritesToken()
    {
        var store = new FileTokenStore(directory);
        await store.SaveTokenAsync("first", CancellationToken.None);
        await store.SaveTokenAsync("second", CancellationToken.None);

        Assert.Equal("second", await store.GetTokenAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Clear_ExistingToken_RemovesIt()
    {
        var store = new FileTokenStore(directory);
        await store.SaveTokenAsync("token-123", CancellationToken.None);

        await store.ClearTokenAsync(CancellationToken.None);

        Assert.Null(await store.GetTokenAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Clear_NoToken_DoesNotThrow()
    {
        await new FileTokenStore(directory).ClearTokenAsync(CancellationToken.None);

        Assert.Null(await new FileTokenStore(directory).GetTokenAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Save_BlankToken_Throws()
    {
        var store = new FileTokenStore(directory);

        await Assert.ThrowsAsync<ArgumentException>(() => store.SaveTokenAsync("   ", CancellationToken.None));
    }

    [Fact]
    public async Task Save_DoesNotWritePlaintextTokenToDisk()
    {
        var store = new FileTokenStore(directory);
        await store.SaveTokenAsync("super-secret-access-token", CancellationToken.None);

        var bytes = await File.ReadAllBytesAsync(Path.Combine(directory, "token.dat"));
        var text = System.Text.Encoding.UTF8.GetString(bytes);

        Assert.DoesNotContain("super-secret-access-token", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SaveRefreshToken_ThenNewInstance_ReadsBackRefreshToken()
    {
        var store = new FileTokenStore(directory);
        await store.SaveTokenAsync("access-token", CancellationToken.None);
        await store.SaveRefreshTokenAsync("refresh-token", CancellationToken.None);

        var reloaded = new FileTokenStore(directory);

        Assert.Equal("access-token", await reloaded.GetTokenAsync(CancellationToken.None));
        Assert.Equal("refresh-token", await reloaded.GetRefreshTokenAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Clear_RemovesBothTokens()
    {
        var store = new FileTokenStore(directory);
        await store.SaveTokenAsync("access-token", CancellationToken.None);
        await store.SaveRefreshTokenAsync("refresh-token", CancellationToken.None);

        await store.ClearTokenAsync(CancellationToken.None);

        Assert.Null(await store.GetTokenAsync(CancellationToken.None));
        Assert.Null(await store.GetRefreshTokenAsync(CancellationToken.None));
    }

    [Theory]
    [InlineData(4)]
    [InlineData(64)]
    public async Task CorruptTokenFile_IsIgnoredAndCanBeSaved(int length)
    {
        Directory.CreateDirectory(directory);
        await File.WriteAllBytesAsync(
            Path.Combine(directory, "token.dat"),
            RandomNumberGenerator.GetBytes(length));

        var store = new FileTokenStore(directory);

        Assert.Null(await store.GetTokenAsync(CancellationToken.None));

        await store.SaveTokenAsync("fresh-token", CancellationToken.None);
        Assert.Equal("fresh-token", await store.GetTokenAsync(CancellationToken.None));
    }

    [Fact]
    public async Task CorruptKeyFile_IsRegenerated()
    {
        if (OperatingSystem.IsWindows())
        {
            return; // DPAPI does not use token.key on Windows.
        }

        Directory.CreateDirectory(directory);
        await File.WriteAllBytesAsync(Path.Combine(directory, "token.key"), [1, 2, 3]);

        var store = new FileTokenStore(directory);
        await store.SaveTokenAsync("fresh-token", CancellationToken.None);

        Assert.Equal("fresh-token", await store.GetTokenAsync(CancellationToken.None));
    }

    public void Dispose()
    {
        if (Directory.Exists(directory))
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
