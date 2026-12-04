namespace Omnia.Client.Services;

/// <summary>
/// Desktop and browser heads have no vibration motor, so device feedback is intentionally a no-op.
/// </summary>
public sealed class NoopHapticFeedback : IHapticFeedback
{
    public void Pulse()
    {
    }
}
