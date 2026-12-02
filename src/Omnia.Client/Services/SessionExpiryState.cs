namespace Omnia.Client.Services;

/// <summary>Hands a one-shot "session expired" notice from the shell to the next login page.</summary>
public sealed class SessionExpiryState
{
    private int expired;

    public void MarkExpired() => Interlocked.Exchange(ref expired, 1);

    public bool ConsumeExpired() => Interlocked.Exchange(ref expired, 0) == 1;
}
