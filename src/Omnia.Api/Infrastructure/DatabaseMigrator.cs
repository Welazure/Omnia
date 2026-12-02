using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Omnia.Api.Infrastructure;

internal static class DatabaseMigrator
{
    // Arbitrary but stable application-wide key for the schema migration advisory lock.
    private const long AdvisoryLockKey = 0x4F6D6E69614D6967;

    public static async Task ApplyAsync(
        IServiceProvider services,
        bool migrateOnStartup,
        CancellationToken cancellationToken)
    {
        using var scope = services.CreateScope();
        var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
        var database = scope.ServiceProvider.GetRequiredService<Data.OmniaDbContext>();

        if (migrateOnStartup)
        {
            await using var connection = new NpgsqlConnection(database.Database.GetConnectionString());
            await connection.OpenAsync(cancellationToken);

            // Serializes concurrent API/migration containers. The loser waits here, then finds the
            // schema already applied instead of racing the same DDL statements.
            await ExecuteAsync(connection, "SELECT pg_advisory_lock(@key)", cancellationToken);
            try
            {
                logger.LogInformation("Applying database migrations.");
                await database.Database.MigrateAsync(cancellationToken);
            }
            finally
            {
                await ExecuteAsync(connection, "SELECT pg_advisory_unlock(@key)", cancellationToken);
            }
        }

        var pending = (await database.Database.GetPendingMigrationsAsync(cancellationToken)).ToList();
        if (pending.Count > 0)
        {
            throw new InvalidOperationException(
                "Database schema is out of date and this instance is not allowed to migrate. " +
                $"Run the migration job first. Pending: {string.Join(", ", pending)}");
        }
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Parameters.AddWithValue("key", AdvisoryLockKey);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
