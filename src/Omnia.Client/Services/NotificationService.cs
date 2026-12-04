using System.Collections.ObjectModel;
using Microsoft.Extensions.Logging;
using Omnia.Client.ViewModels;

namespace Omnia.Client.Services;

/// <summary>
/// Owns the shell's notification list. Callers may publish from any thread: mutations are
/// marshalled to the UI thread, and every notification auto-dismisses unless dismissed first.
/// </summary>
public sealed class NotificationService : INotificationService
{
    private static readonly TimeSpan InfoDuration = TimeSpan.FromSeconds(4);
    private static readonly TimeSpan ErrorDuration = TimeSpan.FromSeconds(8);

    private readonly IUiDispatcher dispatcher;
    private readonly NotificationDelay delay;
    private readonly ILogger<NotificationService> logger;
    private readonly ObservableCollection<NotificationItem> notifications = [];

    public NotificationService(
        IUiDispatcher dispatcher,
        NotificationDelay delay,
        ILogger<NotificationService> logger)
    {
        this.dispatcher = dispatcher;
        this.delay = delay;
        this.logger = logger;
    }

    public ObservableCollection<NotificationItem> Notifications => notifications;

    public NotificationItem ShowInfo(string message) => Publish(message, NotificationKind.Info, retry: null);

    public NotificationItem ShowError(string message, Func<Task>? retry = null) =>
        Publish(message, NotificationKind.Error, retry);

    public void Dismiss(NotificationItem notification) =>
        dispatcher.Post(() => notifications.Remove(notification));

    private NotificationItem Publish(string message, NotificationKind kind, Func<Task>? retry)
    {
        var notification = new NotificationItem(message, kind, Dismiss, retry);
        dispatcher.Post(() => notifications.Add(notification));

        var duration = kind == NotificationKind.Error ? ErrorDuration : InfoDuration;
        _ = DismissAfterAsync(notification, duration);

        return notification;
    }

    private async Task DismissAfterAsync(NotificationItem notification, TimeSpan duration)
    {
        try
        {
            await delay(duration, CancellationToken.None);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception exception)
        {
            // A broken timer must not keep a notification on screen forever.
            logger.LogDebug(exception, "Waiting to dismiss a notification failed.");
        }

        Dismiss(notification);
    }
}
