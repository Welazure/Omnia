using Npgsql;
using Omnia.Api.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Omnia.Api.Tests;

[Collection(DatabaseCollection.Name)]
public class MigrationTests(PostgresContainerFixture fixture)
{
    [Fact]
    public async Task InitialCreate_Migrate_CreatesSchemaAndHistory()
    {
        var connectionString = await fixture.CreateDatabaseAsync();
        await using var context = TestDatabase.CreateContext(connectionString);

        await context.Database.MigrateAsync();

        var applied = await context.Database.GetAppliedMigrationsAsync();
        Assert.Contains(applied, name => name.EndsWith("InitialCreate"));

        var tables = await TestDatabase.QueryTablesAsync(connectionString);
        Assert.Contains("Users", tables);
        Assert.Contains("Clips", tables);
    }

    [Fact]
    public async Task InitialCreate_RollbackToZero_DropsSchema()
    {
        var connectionString = await fixture.CreateDatabaseAsync();
        await using var context = TestDatabase.CreateContext(connectionString);
        await context.Database.MigrateAsync();

        var migrator = context.GetService<IMigrator>();
        await migrator.MigrateAsync("0");

        var tables = await TestDatabase.QueryTablesAsync(connectionString);
        Assert.DoesNotContain("Users", tables);
        Assert.DoesNotContain("Clips", tables);
    }

    [Fact]
    public async Task SequenceBackfill_PreservesCreatedAtTimeline()
    {
        var connectionString = await fixture.CreateDatabaseAsync();
        await using var context = TestDatabase.CreateContext(connectionString);
        await context.Database.MigrateAsync("20261002074236_InitialCreate");

        var userId = Guid.NewGuid();
        await context.Database.ExecuteSqlRawAsync(
            """INSERT INTO "Users" ("Id", "Email", "PasswordHash", "CreatedAt") VALUES (@id, @email, @hash, now());""",
            new NpgsqlParameter("id", userId),
            new NpgsqlParameter("email", "backfill@example.com"),
            new NpgsqlParameter("hash", "hash"));

        // Insert newest first so physical order and CreatedAt order disagree.
        await InsertClipRawAsync(context, userId, "newest", DateTimeOffset.UtcNow);
        await InsertClipRawAsync(context, userId, "oldest", DateTimeOffset.UtcNow.AddHours(-2));

        await context.Database.MigrateAsync();

        var ordered = await context.Clips
            .OrderBy(clip => clip.Sequence)
            .Select(clip => clip.Content)
            .ToListAsync();
        Assert.Equal(new[] { "oldest", "newest" }, ordered);
    }

    private static Task InsertClipRawAsync(
        OmniaDbContext context,
        Guid userId,
        string content,
        DateTimeOffset createdAt) =>
        context.Database.ExecuteSqlRawAsync(
            """INSERT INTO "Clips" ("Id", "UserId", "Content", "CreatedAt") VALUES (@id, @userId, @content, @createdAt);""",
            new NpgsqlParameter("id", Guid.NewGuid()),
            new NpgsqlParameter("userId", userId),
            new NpgsqlParameter("content", content),
            new NpgsqlParameter("createdAt", createdAt));

    [Fact]
    public async Task MigratedSchema_TableColumns_MatchArchitecture()
    {
        var connectionString = await fixture.CreateDatabaseAsync();
        await using var context = TestDatabase.CreateContext(connectionString);
        await context.Database.MigrateAsync();

        var columns = await TestDatabase.QueryColumnTypesAsync(connectionString);

        Assert.Equal("uuid", columns[("Users", "Id")]);
        Assert.Equal("text", columns[("Users", "Email")]);
        Assert.Equal("text", columns[("Users", "PasswordHash")]);
        Assert.Equal("timestamp with time zone", columns[("Users", "CreatedAt")]);

        Assert.Equal("uuid", columns[("Clips", "Id")]);
        Assert.Equal("uuid", columns[("Clips", "UserId")]);
        Assert.Equal("text", columns[("Clips", "Content")]);
        Assert.Equal("text", columns[("Clips", "DeviceId")]);
        Assert.Equal("timestamp with time zone", columns[("Clips", "CreatedAt")]);

        Assert.Equal("bigint", columns[("Clips", "Sequence")]);
        Assert.Equal("integer", columns[("Users", "TokenVersion")]);
        Assert.Equal("text", columns[("RefreshTokens", "TokenHash")]);
        Assert.Equal("timestamp with time zone", columns[("RefreshTokens", "ExpiresAt")]);

        var index = await TestDatabase.QueryIndexDefinitionAsync(connectionString, "IX_Clips_UserId_Sequence");
        Assert.NotNull(index);
        Assert.Contains("UserId", index);
        Assert.Contains("\"Sequence\" DESC", index);
    }
}
