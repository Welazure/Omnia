using Omnia.Shared.Contracts;

namespace Omnia.Client.Services;

/// <summary>
/// Reports clips that another device created and that were applied to this device's clipboard.
/// The workspace subscribes to surface an in-app toast without depending on OS notifications.
/// </summary>
public interface IRemoteClipNotifier
{
    event EventHandler<ClipDto>? RemoteClipApplied;
}
