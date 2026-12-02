namespace Omnia.Shared.Contracts;

public sealed record ClipPage(IReadOnlyList<ClipDto> Clips, string? NextCursor);
