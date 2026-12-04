using CommunityToolkit.Mvvm.Input;
using Omnia.Client.Services;

namespace Omnia.Client.ViewModels;

/// <summary>
/// One shell notification. The dismiss action is owned by the service that created it so the
/// item never has to know about the collection it lives in.
/// </summary>
public sealed partial class NotificationItem : ViewModelBase
{
    private readonly Action<NotificationItem> dismiss;
    private readonly Func<Task>? retry;

    public NotificationItem(
        string message,
        NotificationKind kind,
        Action<NotificationItem> dismiss,
        Func<Task>? retry = null)
    {
        this.dismiss = dismiss;
        this.retry = retry;

        Message = message;
        Kind = kind;
    }

    public string Message { get; }

    public NotificationKind Kind { get; }

    public bool IsError => Kind == NotificationKind.Error;

    public bool CanRetry => retry is not null;

    [RelayCommand]
    private void Dismiss() => dismiss(this);

    [RelayCommand]
    private Task RetryAsync() => retry?.Invoke() ?? Task.CompletedTask;
}
