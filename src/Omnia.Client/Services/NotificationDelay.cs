namespace Omnia.Client.Services;

public delegate Task NotificationDelay(TimeSpan duration, CancellationToken cancellationToken);
