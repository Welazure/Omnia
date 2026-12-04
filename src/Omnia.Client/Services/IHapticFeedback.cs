namespace Omnia.Client.Services;

/// <summary>
/// Short device feedback for actions that succeed without a visible response (copy, incoming
/// remote clip). This is an actuator, not a sensor: heads without a vibrator use
/// <see cref="NoopHapticFeedback"/>.
/// </summary>
public interface IHapticFeedback
{
    void Pulse();
}
