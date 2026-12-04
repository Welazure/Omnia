using Omnia.Client.Services;

namespace Omnia.Client.Tests.Fakes;

public sealed class FakeHapticFeedback : IHapticFeedback
{
    public int PulseCalls { get; private set; }

    public void Pulse() => PulseCalls++;
}
