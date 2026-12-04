using System.IO;
using System.Text;
using Omnia.Client.Services;
using Omnia.Shared.Contracts;

namespace Omnia.Client.Tests;

public sealed class FileClipCacheTests : IDisposable
{
    private readonly string directory = Path.Combine(
        Path.GetTempPath(),
        "omnia-client-cache-tests",
        Guid.NewGuid().ToString("N"));

    private string CachePath => Path.Combine(directory, "clip-cache.dat");

    [Fact]
    public async Task Load_NoFile_ReturnsEmpty()
    {
        Assert.Empty(await new FileClipCache(directory).LoadAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Save_ThenNewInstance_ReadsBackClips()
    {
        var clip = new ClipDto(Guid.NewGuid(), "persisted content", "device-1", DateTimeOffset.UtcNow);

        await new FileClipCache(directory).SaveAsync([clip], CancellationToken.None);
        var reloaded = await new FileClipCache(directory).LoadAsync(CancellationToken.None);

        var stored = Assert.Single(reloaded);
        Assert.Equal(clip.Id, stored.Id);
        Assert.Equal(clip.Content, stored.Content);
        Assert.Equal(clip.DeviceId, stored.DeviceId);
        Assert.Equal(clip.CreatedAt, stored.CreatedAt);
    }

    [Fact]
    public async Task Save_DoesNotWritePlaintextContentToDisk()
    {
        await new FileClipCache(directory).SaveAsync(
            [new ClipDto(Guid.NewGuid(), "top-secret-clip-content", null, DateTimeOffset.UtcNow)],
            CancellationToken.None);

        var bytes = await File.ReadAllBytesAsync(CachePath, CancellationToken.None);
        var text = Encoding.UTF8.GetString(bytes);

        Assert.DoesNotContain("top-secret-clip-content", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Save_OnUnix_RestrictsKeyFileToOwner()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        await new FileClipCache(directory).SaveAsync([Clip("one")], CancellationToken.None);

        var mode = File.GetUnixFileMode(Path.Combine(directory, "clip-cache.key"));
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, mode);
    }

    [Fact]
    public async Task Save_TrimsToNewestClips()
    {
        var clips = Enumerable.Range(0, FileClipCache.MaxClips + 25)
            .Select(index => Clip($"clip-{index}"))
            .ToList();

        await new FileClipCache(directory).SaveAsync(clips, CancellationToken.None);
        var stored = await new FileClipCache(directory).LoadAsync(CancellationToken.None);

        Assert.Equal(FileClipCache.MaxClips, stored.Count);
        Assert.Equal(clips[0].Id, stored[0].Id);
        Assert.Equal(clips[FileClipCache.MaxClips - 1].Id, stored[^1].Id);
    }

    [Fact]
    public async Task Save_ClipLargerThanByteBudget_IsSkippedNotTruncated()
    {
        var oversized = Clip(new string('x', FileClipCache.MaxBytes + 1024));
        var small = Clip("small");

        await new FileClipCache(directory).SaveAsync([oversized, small], CancellationToken.None);
        var stored = await new FileClipCache(directory).LoadAsync(CancellationToken.None);

        Assert.Equal(small.Id, Assert.Single(stored).Id);
    }

    [Fact]
    public async Task Save_TotalOverByteBudget_DropsOldestClips()
    {
        var clips = Enumerable.Range(0, 10)
            .Select(index => Clip(new string((char)('a' + index), 50_000)))
            .ToList();

        await new FileClipCache(directory).SaveAsync(clips, CancellationToken.None);
        var stored = await new FileClipCache(directory).LoadAsync(CancellationToken.None);

        Assert.InRange(stored.Count, 1, 5);
        Assert.Equal(clips[0].Id, stored[0].Id);
    }

    [Fact]
    public async Task Save_Empty_ClearsExistingCache()
    {
        var cache = new FileClipCache(directory);
        await cache.SaveAsync([Clip("one")], CancellationToken.None);

        await cache.SaveAsync([], CancellationToken.None);

        Assert.Empty(await cache.LoadAsync(CancellationToken.None));
        Assert.False(File.Exists(CachePath));
    }

    [Fact]
    public async Task Clear_RemovesCacheFile()
    {
        var cache = new FileClipCache(directory);
        await cache.SaveAsync([Clip("one")], CancellationToken.None);

        await cache.ClearAsync(CancellationToken.None);

        Assert.Empty(await cache.LoadAsync(CancellationToken.None));
        Assert.False(File.Exists(CachePath));
    }

    [Fact]
    public async Task Load_CorruptFile_ReturnsEmptyAndDeletesIt()
    {
        Directory.CreateDirectory(directory);
        await File.WriteAllBytesAsync(CachePath, [1, 2, 3, 4], CancellationToken.None);

        var stored = await new FileClipCache(directory).LoadAsync(CancellationToken.None);

        Assert.Empty(stored);
        Assert.False(File.Exists(CachePath));
    }

    [Fact]
    public async Task Load_OldSchema_ReturnsEmptyAndDeletesIt()
    {
        var cache = new FileClipCache(directory);
        await cache.WriteEnvelopeAsync(
            new FileClipCache.StoredClips
            {
                Version = FileClipCache.SchemaVersion - 1,
                SavedAt = DateTimeOffset.UtcNow,
                Clips = [Clip("legacy")],
            },
            CancellationToken.None);

        var stored = await cache.LoadAsync(CancellationToken.None);

        Assert.Empty(stored);
        Assert.False(File.Exists(CachePath));
    }

    public void Dispose()
    {
        if (Directory.Exists(directory))
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static ClipDto Clip(string content) =>
        new(Guid.NewGuid(), content, null, DateTimeOffset.UtcNow);
}
