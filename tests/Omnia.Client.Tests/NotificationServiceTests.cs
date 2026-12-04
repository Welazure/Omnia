using Microsoft.Extensions.Logging.Abstractions;
using Omnia.Client.Services;
using Omnia.Client.Tests.Fakes;

namespace Omnia.Client.Tests;

public sealed class NotificationServiceTests
{
    [Fact]
    public void ShowError_PublishesAnErrorNotification()
    {
        var service = Create(NeverCompletes);

        var notification = service.ShowError("Could not reach the server.");

        Assert.Contains(notification, service.Notifications);
        Assert.True(notification.IsError);
        Assert.Equal(NotificationKind.Error, notification.Kind);
        Assert.False(notification.CanRetry);
    }

    [Fact]
    public void ShowInfo_PublishesAnInfoNotification()
    {
        var service = Create(NeverCompletes);

        var notification = service.ShowInfo("Session expired.");

        Assert.Contains(notification, service.Notifications);
        Assert.False(notification.IsError);
        Assert.Equal(NotificationKind.Info, notification.Kind);
    }

    [Fact]
    public async Task Notification_AutoDismissesAfterItsDelay()
    {
        var gate = new TaskCompletionSource();
        var service = Create((_, _) => gate.Task);
        var notification = service.ShowInfo("Copied");

        Assert.Contains(notification, service.Notifications);

        gate.SetResult();

        await WaitUntilAsync(() => !service.Notifications.Contains(notification));
        Assert.DoesNotContain(notification, service.Notifications);
    }

    [Fact]
    public void DismissCommand_RemovesTheNotification()
    {
        var service = Create(NeverCompletes);
        var notification = service.ShowError("boom");

        notification.DismissCommand.Execute(null);

        Assert.DoesNotContain(notification, service.Notifications);
    }

    [Fact]
    public async Task RetryCommand_InvokesTheRetryAction()
    {
        var service = Create(NeverCompletes);
        var retries = 0;
        var notification = service.ShowError("boom", () =>
        {
            retries++;
            return Task.CompletedTask;
        });

        Assert.True(notification.CanRetry);

        await notification.RetryCommand.ExecuteAsync(null);

        Assert.Equal(1, retries);
    }

    private static Task NeverCompletes(TimeSpan duration, CancellationToken cancellationToken) =>
        new TaskCompletionSource().Task;

    private static NotificationService Create(NotificationDelay delay) =>
        new(new FakeUiDispatcher(), delay, NullLogger<NotificationService>.Instance);

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var attempt = 0; attempt < 200 && !condition(); attempt++)
        {
            await Task.Delay(10);
        }
    }
}
