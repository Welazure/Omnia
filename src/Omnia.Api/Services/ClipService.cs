using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Omnia.Api.Data;
using Omnia.Api.Hubs;
using Omnia.Api.Telemetry;
using Omnia.Shared.Contracts;
using Omnia.Shared.Realtime;

namespace Omnia.Api.Services;

public sealed class ClipService(
    OmniaDbContext database,
    IHubContext<ClipHub, IClipClient> hubContext,
    IConfiguration configuration) : IClipService
{
    public async Task<ClipPage> GetClipsAsync(
        Guid userId,
        int limit,
        long? before,
        CancellationToken cancellationToken)
    {
        var query = database.Clips
            .AsNoTracking()
            .Where(clip => clip.UserId == userId);

        if (before is not null)
        {
            query = query.Where(clip => clip.Sequence < before);
        }

        var rows = await query
            .OrderByDescending(clip => clip.Sequence)
            .Take(limit + 1)
            .Select(clip => new
            {
                clip.Id,
                clip.Content,
                clip.DeviceId,
                clip.CreatedAt,
                clip.Sequence
            })
            .ToListAsync(cancellationToken);

        string? nextCursor = null;
        if (rows.Count > limit)
        {
            rows.RemoveAt(rows.Count - 1);
            nextCursor = rows[^1].Sequence.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        var clips = rows
            .Select(row => new ClipDto(row.Id, row.Content, row.DeviceId, row.CreatedAt))
            .ToList();

        return new ClipPage(clips, nextCursor);
    }

    public async Task<ClipDto> CreateAsync(Guid userId, CreateClipRequest request, CancellationToken cancellationToken)
    {
        // Deduplicate only against the user's newest clip: the list is a timeline, so identical
        // content may legitimately reappear later and must not be treated as a global duplicate.
        var newest = await database.Clips
            .AsNoTracking()
            .Where(clip => clip.UserId == userId)
            .OrderByDescending(clip => clip.Sequence)
            .FirstOrDefaultAsync(cancellationToken);

        if (newest is not null && newest.Content == request.Content)
        {
            return new ClipDto(newest.Id, newest.Content, newest.DeviceId, newest.CreatedAt);
        }

        var maxPerUser = configuration.GetValue("Clips:MaxPerUser", 10_000);
        if (maxPerUser > 0 &&
            await database.Clips.CountAsync(clip => clip.UserId == userId, cancellationToken) >= maxPerUser)
        {
            throw new QuotaExceededException(maxPerUser);
        }

        var clip = new Clip
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            Content = request.Content,
            DeviceId = request.DeviceId,
            CreatedAt = DateTimeOffset.UtcNow
        };

        database.Clips.Add(clip);
        await database.SaveChangesAsync(cancellationToken);

        var dto = new ClipDto(clip.Id, clip.Content, clip.DeviceId, clip.CreatedAt);

        using var activity = OmniaTelemetry.ActivitySource.StartActivity("clips.broadcast");
        activity?.SetTag("clip.id", clip.Id);
        OmniaTelemetry.ClipsCreated.Add(1);
        await hubContext.Clients.Group(ClipHub.GroupName(userId)).OnClipCreated(dto);
        return dto;
    }

    public async Task<bool> DeleteAsync(Guid userId, Guid clipId, CancellationToken cancellationToken)
    {
        var clip = await database.Clips.SingleOrDefaultAsync(
            candidate => candidate.Id == clipId && candidate.UserId == userId, cancellationToken);
        if (clip is null)
        {
            return false;
        }

        database.Clips.Remove(clip);
        await database.SaveChangesAsync(cancellationToken);
        await hubContext.Clients.Group(ClipHub.GroupName(userId)).OnClipDeleted(clipId);
        return true;
    }
}
