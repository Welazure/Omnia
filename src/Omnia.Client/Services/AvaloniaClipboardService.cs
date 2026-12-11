using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Threading;

namespace Omnia.Client.Services;

public sealed class AvaloniaClipboardService : IClipboardService
{
    private Control? target;

    public void Attach(Control control) => target = control;

    public async Task SetTextAsync(string text, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (target is null)
        {
            return;
        }

        // Avalonia's clipboard is UI-thread affine; the remote applier runs on a hub callback
        // thread, so an unmarshaled write silently fails to reach the OS clipboard.
        await Dispatcher.UIThread.InvokeAsync(async () =>
        {
            var clipboard = ResolveClipboard();
            if (clipboard is not null)
            {
                await clipboard.SetTextAsync(text);
            }
        });
    }

    public async Task<string?> TryGetTextAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (target is null)
        {
            return null;
        }

        return await Dispatcher.UIThread.InvokeAsync(async () =>
        {
            var clipboard = ResolveClipboard();
            return clipboard is null ? null : await clipboard.TryGetTextAsync();
        });
    }

    private IClipboard? ResolveClipboard() => target is null ? null : TopLevel.GetTopLevel(target)?.Clipboard;
}
