using Omnia.Shared.Contracts;

namespace Omnia.Client.Services;

/// <summary>
/// Read-only snapshot of the newest clips, kept so the workspace can render before the API answers.
/// The server stays authoritative: the cache never accepts writes that are not already persisted.
/// </summary>
public interface IClipCache
{
    Task<IReadOnlyList<ClipDto>> LoadAsync(CancellationToken cancellationToken = default);

    Task SaveAsync(IReadOnlyList<ClipDto> clips, CancellationToken cancellationToken = default);

    Task ClearAsync(CancellationToken cancellationToken = default);
}
