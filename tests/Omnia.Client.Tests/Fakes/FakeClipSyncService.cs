using Omnia.Client.Services;
using Omnia.Shared.Contracts;

namespace Omnia.Client.Tests.Fakes;

public sealed class FakeClipSyncService : IClipSyncService
{
    private ConnectionStatus status = ConnectionStatus.Disconnected;

    public IReadOnlyList<ClipDto> Clips { get; set; } = [];

    public ConnectionStatus Status
    {
        get => status;
        set
        {
            status = value;
            StatusChanged?.Invoke(this, value);
        }
    }

    public bool HasMore { get; set; }

    public event EventHandler? ClipsChanged;

    public event EventHandler<ConnectionStatus>? StatusChanged;

    public event EventHandler? SessionExpired;

    public int StartCalls { get; private set; }

    public int StopCalls { get; private set; }

    public int LoadMoreCalls { get; private set; }

    public int RefreshCalls { get; private set; }

    public Exception? ThrowOnStart { get; set; }

    public Exception? ThrowOnRefresh { get; set; }

    public TaskCompletionSource? RefreshGate { get; set; }

    public Task StartAsync(CancellationToken cancellationToken = default)
    {
        StartCalls++;

        if (ThrowOnStart is not null)
        {
            return Task.FromException(ThrowOnStart);
        }

        Status = ConnectionStatus.Connected;
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken = default)
    {
        StopCalls++;
        return Task.CompletedTask;
    }

    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        RefreshCalls++;

        if (RefreshGate is not null)
        {
            await RefreshGate.Task;
        }

        if (ThrowOnRefresh is not null)
        {
            throw ThrowOnRefresh;
        }

        ClipsChanged?.Invoke(this, EventArgs.Empty);
    }

    public Task LoadMoreAsync(CancellationToken cancellationToken = default)
    {
        LoadMoreCalls++;
        ClipsChanged?.Invoke(this, EventArgs.Empty);
        return Task.CompletedTask;
    }

    public void RaiseClipsChanged() => ClipsChanged?.Invoke(this, EventArgs.Empty);

    public void RaiseSessionExpired() => SessionExpired?.Invoke(this, EventArgs.Empty);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
