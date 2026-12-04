using System.Collections.ObjectModel;
using Omnia.Client.ViewModels;

namespace Omnia.Client.Services;

/// <summary>
/// Shell-level notifications shown above every page. Failures anywhere in the client surface
/// here so a recoverable error is visible even when the current page has no inline error slot.
/// </summary>
public interface INotificationService
{
    ObservableCollection<NotificationItem> Notifications { get; }

    NotificationItem ShowInfo(string message);

    /// <param name="retry">Optional action behind the notification's "Try again" button.</param>
    NotificationItem ShowError(string message, Func<Task>? retry = null);

    void Dismiss(NotificationItem notification);
}
