using Npgsql;
using Testcontainers.PostgreSql;

namespace Omnia.E2E.Tests.Infrastructure;

/// <summary>
/// Owns the shared PostgreSQL 17 container. Each test starts its own API process against the
/// container so rate limits and hosted services cannot leak between scenarios.
/// </summary>
public sealed class E2EEnvironmentFixture : IAsyncLifetime
{
    private PostgreSqlContainer? container;
    private string? connectionString;

    public async Task InitializeAsync()
    {
        container = new PostgreSqlBuilder("postgres:17")
            .WithCommand("-c", "max_connections=500")
            .Build();

        await container.StartAsync();
        connectionString = await CreateDatabaseAsync(container);
    }

    public Task<ApiProcessHost> StartApiAsync(CancellationToken cancellationToken = default) =>
        ApiProcessHost.StartAsync(
            connectionString ?? throw new InvalidOperationException("The E2E database is not ready."),
            cancellationToken);

    public async Task DisposeAsync()
    {
        if (container is not null)
        {
            await container.DisposeAsync();
        }
    }

    private static async Task<string> CreateDatabaseAsync(PostgreSqlContainer postgres)
    {
        var databaseName = $"omnia_e2e_{Guid.NewGuid():N}";

        await using (var connection = new NpgsqlConnection(postgres.GetConnectionString()))
        {
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = $"CREATE DATABASE \"{databaseName}\"";
            await command.ExecuteNonQueryAsync();
        }

        return new NpgsqlConnectionStringBuilder(postgres.GetConnectionString())
        {
            Database = databaseName
        }.ConnectionString;
    }
}

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class E2EEnvironmentCollection : ICollectionFixture<E2EEnvironmentFixture>
{
    public const string Name = "e2e-environment";
}
