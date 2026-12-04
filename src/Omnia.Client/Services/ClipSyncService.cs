using Microsoft.Extensions.Logging;
using Omnia.Shared.Contracts;

namespace Omnia.Client.Services;

public sealed class ClipSyncService : IClipSyncService
{
    private const int PageSize = 50;

    private readonly IApiClient apiClient;
    private readonly IRealtimeClient realtimeClient;
    private readonly IClipCache clipCache;
    private readonly ILogger<ClipSyncService> logger;

    // Serializes list mutation: refreshes run on the caller's thread while clip events fire on SignalR threads.
    // Readers take an immutable snapshot under the same gate, so a subscriber never observes a torn list.
    private readonly object gate = new();
    private readonly List<ClipDto> clips = [];

    // Serializes cache writes and snapshots the list inside the gate, so the last write always
    // reflects the newest state and a slow write can never overwrite a newer one.
    private readonly SemaphoreSlim persistGate = new(1, 1);

    private string? nextCursor;
    private Task pendingCacheWrite = Task.CompletedTask;
    private volatile bool signedOut;

    public ClipSyncService(
        IApiClient apiClient,
        IRealtimeClient realtimeClient,
        IClipCache clipCache,
        ILogger<ClipSyncService> logger)
    {
        this.apiClient = apiClient;
        this.realtimeClient = realtimeClient;
        this.clipCache = clipCache;
        this.logger = logger;

        realtimeClient.ClipCreated += HandleClipCreated;
        realtimeClient.ClipDeleted += HandleClipDeleted;
        realtimeClient.Reconnected += HandleReconnected;
        realtimeClient.StatusChanged += HandleStatusChanged;
        realtimeClient.SessionExpired += HandleSessionExpired;
        apiClient.SessionExpired += HandleSessionExpired;
    }

    public IReadOnlyList<ClipDto> Clips
    {
        get
        {
            lock (gate)
            {
                return clips.ToArray();
            }
        }
    }

    public ConnectionStatus Status { get; private set; } = ConnectionStatus.Disconnected;

    public bool HasMore
    {
        get
        {
            lock (gate)
            {
                return nextCursor is not null;
            }
        }
    }

    public event EventHandler? ClipsChanged;

    public event EventHandler<ConnectionStatus>? StatusChanged;

    public event EventHandler? SessionExpired;

    /// <summary>The most recent cache write or clear, exposed so tests can await the fire-and-forget path.</summary>
    internal Task PendingCacheWrite => Volatile.Read(ref pendingCacheWrite);

    public async Task<bool> LoadCacheAsync(CancellationToken cancellationToken = default)
    {
        await LoadCachedClipsAsync(cancellationToken);
        return Clips.Count > 0;
    }

    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        signedOut = false;
        await LoadCachedClipsAsync(cancellationToken);
        await realtimeClient.ConnectAsync(cancellationToken);
        await RefreshAsync(cancellationToken);
    }

    public async Task StopAsync(CancellationToken cancellationToken = default)
    {
        await realtimeClient.DisconnectAsync(cancellationToken);
        await ClearCacheAsync(cancellationToken);
    }

    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        var page = await apiClient.GetClipsPageAsync(PageSize, before: null, cancellationToken);

        lock (gate)
        {
            clips.Clear();
            clips.AddRange(page.Clips);
            nextCursor = page.NextCursor;
        }

        ClipsChanged?.Invoke(this, EventArgs.Empty);
        await SaveCacheAsync(cancellationToken);
    }

    public async Task LoadMoreAsync(CancellationToken cancellationToken = default)
    {
        string? cursor;
        lock (gate)
        {
            cursor = nextCursor;
        }

        if (cursor is null)
        {
            return;
        }

        var page = await apiClient.GetClipsPageAsync(PageSize, cursor, cancellationToken);

        lock (gate)
        {
            var existing = clips.Select(clip => clip.Id).ToHashSet();
            clips.AddRange(page.Clips.Where(clip => existing.Add(clip.Id)));
            nextCursor = page.NextCursor;
        }

        ClipsChanged?.Invoke(this, EventArgs.Empty);
        await SaveCacheAsync(cancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        realtimeClient.ClipCreated -= HandleClipCreated;
        realtimeClient.ClipDeleted -= HandleClipDeleted;
        realtimeClient.Reconnected -= HandleReconnected;
        realtimeClient.StatusChanged -= HandleStatusChanged;
        realtimeClient.SessionExpired -= HandleSessionExpired;
        apiClient.SessionExpired -= HandleSessionExpired;

        await realtimeClient.DisposeAsync();
    }

    private async Task LoadCachedClipsAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<ClipDto> cached;
        try
        {
            cached = await clipCache.LoadAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "Loading the clip cache failed; continuing without it.");
            return;
        }

        if (cached.Count == 0)
        {
            return;
        }

        lock (gate)
        {
            // A re-entered workspace already holds the live list; the cache only seeds an empty one.
            if (clips.Count > 0)
            {
                return;
            }

            clips.AddRange(cached);
        }

        ClipsChanged?.Invoke(this, EventArgs.Empty);
    }

    private Task SaveCacheAsync(CancellationToken cancellationToken)
    {
        var task = SaveCacheCoreAsync(cancellationToken);
        Volatile.Write(ref pendingCacheWrite, task);
        return task;
    }

    private async Task SaveCacheCoreAsync(CancellationToken cancellationToken)
    {
        if (signedOut)
        {
            return;
        }

        try
        {
            await persistGate.WaitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        try
        {
            if (signedOut)
            {
                return;
            }

            // Snapshot under the persist gate: whatever was queued last writes the newest list.
            var snapshot = Clips;
            if (snapshot.Count == 0)
            {
                await clipCache.ClearAsync(cancellationToken);
                return;
            }

            await clipCache.SaveAsync(snapshot, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            // A canceled caller must not fail a refresh that already succeeded.
        }
        catch (Exception exception)
        {
            // The cache is an optimization; an unwritable disk must not fail a refresh or event.
            logger.LogWarning(exception, "Saving the clip cache failed.");
        }
        finally
        {
            persistGate.Release();
        }
    }

    private Task ClearCacheAsync(CancellationToken cancellationToken)
    {
        var task = ClearCacheCoreAsync(cancellationToken);
        Volatile.Write(ref pendingCacheWrite, task);
        return task;
    }

    private async Task ClearCacheCoreAsync(CancellationToken cancellationToken)
    {
        signedOut = true;

        lock (gate)
        {
            clips.Clear();
            nextCursor = null;
        }

        ClipsChanged?.Invoke(this, EventArgs.Empty);

        try
        {
            await persistGate.WaitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        try
        {
            await clipCache.ClearAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "Clearing the clip cache failed.");
        }
        finally
        {
            persistGate.Release();
        }
    }

    private void HandleClipCreated(object? sender, ClipDto clip)
    {
        lock (gate)
        {
            clips.Insert(0, clip);
        }

        ClipsChanged?.Invoke(this, EventArgs.Empty);
        _ = SaveCacheAsync(CancellationToken.None);
    }

    private void HandleClipDeleted(object? sender, Guid id)
    {
        lock (gate)
        {
            clips.RemoveAll(clip => clip.Id == id);
        }

        ClipsChanged?.Invoke(this, EventArgs.Empty);
        _ = SaveCacheAsync(CancellationToken.None);
    }

    private void HandleReconnected(object? sender, EventArgs e) => _ = ReconcileAsync();

    private async Task ReconcileAsync()
    {
        try
        {
            await RefreshAsync();
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Reconciling clips after reconnect failed.");
        }
    }

    private void HandleStatusChanged(object? sender, ConnectionStatus status)
    {
        Status = status;
        StatusChanged?.Invoke(this, status);
    }

    private void HandleSessionExpired(object? sender, EventArgs e)
    {
        // The shell also stops the service, but clearing here means a delayed navigation cannot
        // leave the previous account's clips on disk.
        _ = ClearCacheAsync(CancellationToken.None);
        SessionExpired?.Invoke(this, EventArgs.Empty);
    }
}
