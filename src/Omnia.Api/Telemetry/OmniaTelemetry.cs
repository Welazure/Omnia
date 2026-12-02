using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace Omnia.Api.Telemetry;

public static class OmniaTelemetry
{
    public const string ServiceName = "omnia-api";

    public static readonly ActivitySource ActivitySource = new(ServiceName);

    public static readonly Meter Meter = new(ServiceName);

    public static readonly Counter<long> ClipsCreated = Meter.CreateCounter<long>("omnia.clips.created");

    public static readonly Counter<long> AuthFailures = Meter.CreateCounter<long>("omnia.auth.failures");

    public static readonly Counter<long> HubConnections = Meter.CreateCounter<long>("omnia.hub.connections");

    public static readonly Counter<long> RateLimitRejections = Meter.CreateCounter<long>("omnia.rate_limits.rejected");
}
