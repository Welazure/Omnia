using Microsoft.Extensions.Logging;
using Omnia.Shared.Contracts;

namespace Omnia.Client.Services;

public sealed class ClipboardSyncCoordinator : IAsyncDisposable
{
    public static readonly TimeSpan DefaultDebounceInterval = TimeSpan.FromMilliseconds(500);

    private readonly IClipboardMonitor monitor;
    private readonly IAutoSyncSettings settings;
    private readonly ITokenStore tokenStore;
    private readonly IRealtimeClient realtimeClient;
    private readonly IApiClient apiClient;
    private readonly ClipboardDebounceDelay debounceDelay;
    private readonly ILogger<ClipboardSyncCoordinator> logger;

    // The monitor posts changes on the UI thread while the debounce resume runs on the thread pool,
    // so the change generation and last-sent record are guarded together.
    private readonly object gate = new();
    private string? lastSent;
    private long generation;

    public ClipboardSyncCoordinator(
        IClipboardMonitor monitor,
        IAutoSyncSettings settings,
        ITokenStore tokenStore,
        IRealtimeClient realtimeClient,
        IApiClient apiClient,
        ClipboardDebounceDelay debounceDelay,
        ILogger<ClipboardSyncCoordinator> logger)
    {
        this.monitor = monitor;
        this.settings = settings;
        this.tokenStore = tokenStore;
        this.realtimeClient = realtimeClient;
        this.apiClient = apiClient;
        this.debounceDelay = debounceDelay;
        this.logger = logger;

        monitor.ClipboardTextChanged += HandleClipboardTextChanged;
    }

    public void Start() => monitor.Start();

    // Stops polling until the next Start. The monitor recreates its loop on restart, so sign-out
    // followed by a later sign-in re-enables auto-sync.
    public Task StopAsync() => monitor.DisposeAsync().AsTask();

    public ValueTask DisposeAsync()
    {
        monitor.ClipboardTextChanged -= HandleClipboardTextChanged;
        return ValueTask.CompletedTask;
    }

    private void HandleClipboardTextChanged(object? sender, string text)
    {
        if (string.IsNullOrWhiteSpace(text) || realtimeClient.Status != ConnectionStatus.Connected)
        {
            return;
        }

        long expectedGeneration;
        lock (gate)
        {
            if (string.Equals(text, lastSent, StringComparison.Ordinal))
            {
                return;
            }

            expectedGeneration = ++generation;
        }

        _ = UploadAfterDebounceAsync(expectedGeneration, text);
    }

    private async Task UploadAfterDebounceAsync(long expectedGeneration, string value)
    {
        await debounceDelay(DefaultDebounceInterval, CancellationToken.None);

        lock (gate)
        {
            // A newer change arrived during the window; its own debounce owns the upload.
            if (generation != expectedGeneration)
            {
                return;
            }
        }

        await UploadAsync(value);
    }

    private async Task UploadAsync(string value)
    {
        try
        {
            if (!await settings.GetEnabledAsync())
            {
                return;
            }

            if (!ClipLimits.IsWithinLimit(value))
            {
                logger.LogWarning(
                    "Clipboard text is {Bytes} bytes, above the {Limit}-byte clip limit; not uploading.",
                    ClipLimits.ByteCount(value),
                    ClipLimits.MaxContentBytes);
                return;
            }

            var token = await tokenStore.GetTokenAsync();
            if (string.IsNullOrWhiteSpace(token))
            {
                return;
            }

            lock (gate)
            {
                if (string.Equals(value, lastSent, StringComparison.Ordinal))
                {
                    return;
                }

                lastSent = value;
            }

            await apiClient.CreateClipAsync(value);
        }
        catch (Exception exception)
        {
            // The upload never reached the server. Clear the marker only if no newer value has
            // been sent since, so re-copying the same text can retry instead of being suppressed.
            lock (gate)
            {
                if (string.Equals(value, lastSent, StringComparison.Ordinal))
                {
                    lastSent = null;
                }
            }

            // A local copy must never take the app down; the manual list still works.
            logger.LogWarning(exception, "Uploading the local clipboard change failed.");
        }
    }
}
