using Omnia.Shared.Contracts;

namespace Omnia.Client.Services;

public interface IClipSyncService : IAsyncDisposable
{
    IReadOnlyList<ClipDto> Clips { get; }

    ConnectionStatus Status { get; }

    bool HasMore { get; }

    event EventHandler? ClipsChanged;

    event EventHandler<ConnectionStatus>? StatusChanged;

    event EventHandler? SessionExpired;

    /// <summary>
    /// Restores the cached clips without connecting the realtime hub or calling the API.
    /// Returns true when the workspace already has clips to render.
    /// </summary>
    Task<bool> LoadCacheAsync(CancellationToken cancellationToken = default);

    Task StartAsync(CancellationToken cancellationToken = default);

    Task StopAsync(CancellationToken cancellationToken = default);

    Task RefreshAsync(CancellationToken cancellationToken = default);

    Task LoadMoreAsync(CancellationToken cancellationToken = default);
}
