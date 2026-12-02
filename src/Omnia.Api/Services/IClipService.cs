using Omnia.Shared.Contracts;

namespace Omnia.Api.Services;

public interface IClipService
{
    Task<ClipPage> GetClipsAsync(Guid userId, int limit, long? before, CancellationToken cancellationToken);

    Task<ClipDto> CreateAsync(Guid userId, CreateClipRequest request, CancellationToken cancellationToken);

    Task<bool> DeleteAsync(Guid userId, Guid clipId, CancellationToken cancellationToken);
}
