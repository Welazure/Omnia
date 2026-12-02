using System.Net;
using Microsoft.EntityFrameworkCore;

namespace Omnia.Api.Tests;

[Collection(DatabaseCollection.Name)]
public class StartupMigrationTests(PostgresContainerFixture fixture)
{
    [Fact]
    public async Task Api_Startup_AppliesMigrations()
    {
        var connectionString = await fixture.CreateDatabaseAsync();

        using var factory = ApiFactory.Create(connectionString);

        using var client = factory.CreateClient();
        var response = await client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        await using var context = TestDatabase.CreateContext(connectionString);
        var applied = await context.Database.GetAppliedMigrationsAsync();
        Assert.Contains(applied, name => name.EndsWith("InitialCreate"));

        Assert.Equal(0, await context.Clips.CountAsync());
    }

    [Fact]
    public async Task Api_LiveAndReady_AreBothHealthyAfterMigration()
    {
        var connectionString = await fixture.CreateDatabaseAsync();
        using var factory = ApiFactory.Create(connectionString);
        using var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/live")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/ready")).StatusCode);
    }

    [Fact]
    public void Api_Startup_UnreachableDatabase_Fails()
    {
        using var factory = ApiFactory.Create(
            "Host=127.0.0.1;Port=1;Database=omnia;Username=omnia;Password=omnia;Timeout=1;Pooling=false");

        Assert.ThrowsAny<Exception>(() =>
        {
            using var client = factory.CreateClient();
        });
    }

    [Fact]
    public async Task Api_Startup_WithMigrationsDisabledAndPending_Fails()
    {
        var connectionString = await fixture.CreateDatabaseAsync();
        using var factory = ApiFactory.Create(
            connectionString,
            settings: new Dictionary<string, string?> { ["Database:MigrateOnStartup"] = "false" });

        Assert.ThrowsAny<Exception>(() =>
        {
            using var client = factory.CreateClient();
        });
    }

    [Fact]
    public async Task TwoApis_StartSimultaneously_AgainstOneDatabase_BothBecomeReady()
    {
        var connectionString = await fixture.CreateDatabaseAsync();
        using var first = ApiFactory.Create(connectionString);
        using var second = ApiFactory.Create(connectionString);

        var firstReady = Task.Run(async () =>
        {
            using var client = first.CreateClient();
            return await client.GetAsync("/ready");
        });
        var secondReady = Task.Run(async () =>
        {
            using var client = second.CreateClient();
            return await client.GetAsync("/ready");
        });

        var responses = await Task.WhenAll(firstReady, secondReady);

        Assert.All(responses, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
    }
}
