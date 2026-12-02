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

    Task StartAsync(CancellationToken cancellationToken = default);

    Task StopAsync(CancellationToken cancellationToken = default);

    Task RefreshAsync(CancellationToken cancellationToken = default);

    Task LoadMoreAsync(CancellationToken cancellationToken = default);
}
