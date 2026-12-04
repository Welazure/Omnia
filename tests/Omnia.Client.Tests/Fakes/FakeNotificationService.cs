using System.Collections.ObjectModel;
using Microsoft.Extensions.Logging.Abstractions;
using Omnia.Client.Services;
using Omnia.Client.ViewModels;

namespace Omnia.Client.Tests.Fakes;

/// <summary>
/// Wraps the real service with a synchronous dispatcher and a delay that never completes, so a
/// test can assert on the notifications a view model published without racing auto-dismissal.
/// </summary>
public sealed class FakeNotificationService : INotificationService
{
    private readonly NotificationService inner = new(
        new FakeUiDispatcher(),
        static (_, _) => new TaskCompletionSource().Task,
        NullLogger<NotificationService>.Instance);

    public ObservableCollection<NotificationItem> Notifications => inner.Notifications;

    public NotificationItem ShowInfo(string message) => inner.ShowInfo(message);

    public NotificationItem ShowError(string message, Func<Task>? retry = null) =>
        inner.ShowError(message, retry);

    public void Dismiss(NotificationItem notification) => inner.Dismiss(notification);
}
