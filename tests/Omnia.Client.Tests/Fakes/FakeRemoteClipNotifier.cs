using Omnia.Client.Services;
using Omnia.Shared.Contracts;

namespace Omnia.Client.Tests.Fakes;

public sealed class FakeRemoteClipNotifier : IRemoteClipNotifier
{
    public event EventHandler<ClipDto>? RemoteClipApplied;

    public void RaiseRemoteClipApplied(ClipDto clip) => RemoteClipApplied?.Invoke(this, clip);
}
