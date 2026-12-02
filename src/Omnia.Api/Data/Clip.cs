namespace Omnia.Api.Data;

public sealed class Clip
{
    public Guid Id { get; set; }

    /// <summary>Insertion order, used as the pagination cursor (monotonic per table).</summary>
    public long Sequence { get; set; }

    public Guid UserId { get; set; }

    public required string Content { get; set; }

    public string? DeviceId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}
