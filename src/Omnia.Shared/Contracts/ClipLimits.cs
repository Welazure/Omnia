using System.Text;

namespace Omnia.Shared.Contracts;

public static class ClipLimits
{
    /// <summary>Maximum UTF-8 byte length of one clip. Shared by the API and every client.</summary>
    public const int MaxContentBytes = 8 * 1024;

    /// <summary>
    /// Upper bound on the serialized clip frame. The SignalR .NET client accepts at most 32 KB per
    /// message and does not expose a knob, so the server refuses anything that could exceed it.
    /// </summary>
    public const int MaxBroadcastBytes = 30 * 1024;

    /// <summary>Server-side inbound hub frame limit. Clients only receive broadcasts.</summary>
    public const int MaxSignalRMessageBytes = 128 * 1024;

    public static bool IsWithinLimit(string content) =>
        ByteCount(content) <= MaxContentBytes;

    public static int ByteCount(string content) => Encoding.UTF8.GetByteCount(content);
}
