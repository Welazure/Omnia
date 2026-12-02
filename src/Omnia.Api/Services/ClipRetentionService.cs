using Microsoft.EntityFrameworkCore;
using Omnia.Api.Data;

namespace Omnia.Api.Services;

/// <summary>Deletes clips older than the configured retention window. Disabled when the window is 0.</summary>
public sealed class ClipRetentionService(
    IServiceScopeFactory scopeFactory,
    IConfiguration configuration,
    ILogger<ClipRetentionService> logger) : BackgroundService
{
    private static readonly TimeSpan SweepInterval = TimeSpan.FromHours(6);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var retentionDays = configuration.GetValue("Clips:RetentionDays", 90);
        if (retentionDays <= 0)
        {
            logger.LogInformation("Clip retention is disabled.");
            return;
        }

        using var timer = new PeriodicTimer(SweepInterval);
        do
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var database = scope.ServiceProvider.GetRequiredService<OmniaDbContext>();
                var removed = await PurgeAsync(database, retentionDays, stoppingToken);
                if (removed > 0)
                {
                    logger.LogInformation("Retention removed {Count} clips older than {Days} days.", removed, retentionDays);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Clip retention sweep failed.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    internal static async Task<int> PurgeAsync(OmniaDbContext database, int retentionDays, CancellationToken cancellationToken)
    {
        var cutoff = DateTimeOffset.UtcNow.AddDays(-retentionDays);
        return await database.Clips
            .Where(clip => clip.CreatedAt < cutoff)
            .ExecuteDeleteAsync(cancellationToken);
    }
}
