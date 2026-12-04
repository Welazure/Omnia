using Omnia.Client.Services;
using Omnia.Shared.Contracts;

namespace Omnia.Client.Tests.Fakes;

public sealed class FakeClipCache : IClipCache
{
    public IReadOnlyList<ClipDto> Stored { get; set; } = [];

    public int LoadCalls { get; private set; }

    public int SaveCalls { get; private set; }

    public int ClearCalls { get; private set; }

    public List<IReadOnlyList<ClipDto>> SavedSnapshots { get; } = [];

    public Exception? ThrowOnLoad { get; set; }

    public Exception? ThrowOnSave { get; set; }

    public Task<IReadOnlyList<ClipDto>> LoadAsync(CancellationToken cancellationToken = default)
    {
        LoadCalls++;
        return ThrowOnLoad is null
            ? Task.FromResult(Stored)
            : Task.FromException<IReadOnlyList<ClipDto>>(ThrowOnLoad);
    }

    public Task SaveAsync(IReadOnlyList<ClipDto> clips, CancellationToken cancellationToken = default)
    {
        SaveCalls++;

        if (ThrowOnSave is not null)
        {
            return Task.FromException(ThrowOnSave);
        }

        Stored = clips.ToArray();
        SavedSnapshots.Add(Stored);
        return Task.CompletedTask;
    }

    public Task ClearAsync(CancellationToken cancellationToken = default)
    {
        ClearCalls++;
        Stored = [];
        return Task.CompletedTask;
    }
}
