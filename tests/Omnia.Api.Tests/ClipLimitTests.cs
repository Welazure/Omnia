using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Omnia.Api.Services;
using Omnia.Shared.Contracts;
using Omnia.Shared.Http;

namespace Omnia.Api.Tests;

[Collection(DatabaseCollection.Name)]
public class ClipLimitTests(PostgresContainerFixture fixture)
{
    [Fact]
    public async Task ClipAtLimit_IsAccepted()
    {
        var (factory, client, _) = await StartAsync();
        using var _factory = factory;
        await ApiTestAuth.RegisterAndAuthorizeAsync(client, "limit@example.com");
        var content = new string('a', ClipLimits.MaxContentBytes);

        var response = await client.PostAsJsonAsync(ApiRoutes.Clips, new CreateClipRequest(content, null));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task ClipOverLimit_IsRejectedAndNotPersisted()
    {
        var (factory, client, connectionString) = await StartAsync();
        using var _factory = factory;
        var auth = await ApiTestAuth.RegisterAndAuthorizeAsync(client, "over@example.com");
        var content = new string('a', ClipLimits.MaxContentBytes + 1);

        var response = await client.PostAsJsonAsync(ApiRoutes.Clips, new CreateClipRequest(content, null));

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        await using var context = TestDatabase.CreateContext(connectionString);
        Assert.Equal(0, await context.Clips.CountAsync(clip => clip.UserId == auth.User.Id));
    }

    [Fact]
    public async Task ClipThatEscapesBeyondTheBroadcastBudget_IsRejected()
    {
        var (factory, client, _) = await StartAsync();
        using var _factory = factory;
        await ApiTestAuth.RegisterAndAuthorizeAsync(client, "escape@example.com");
        var content = new string('\u0001', ClipLimits.MaxContentBytes);

        var response = await client.PostAsJsonAsync(ApiRoutes.Clips, new CreateClipRequest(content, null));

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
    }

    [Fact]
    public async Task GetClips_DefaultPageIsBoundedAndCursorReturnsTheRest()
    {
        var (factory, client, _) = await StartAsync();
        using var _factory = factory;
        await ApiTestAuth.RegisterAndAuthorizeAsync(client, "page@example.com");
        await CreateClipAsync(client, "one");
        await CreateClipAsync(client, "two");
        await CreateClipAsync(client, "three");

        var first = await client.GetFromJsonAsync<ClipPage>($"{ApiRoutes.Clips}?limit=2");
        Assert.NotNull(first);
        Assert.Equal(2, first.Clips.Count);
        Assert.NotNull(first.NextCursor);

        var second = await client.GetFromJsonAsync<ClipPage>(
            $"{ApiRoutes.Clips}?limit=2&before={Uri.EscapeDataString(first.NextCursor)}");
        Assert.NotNull(second);
        var remaining = Assert.Single(second.Clips);
        Assert.Equal("one", remaining.Content);
        Assert.Null(second.NextCursor);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("201")]
    [InlineData("-1")]
    public async Task GetClips_InvalidLimit_Returns400(string limit)
    {
        var (factory, client, _) = await StartAsync();
        using var _factory = factory;
        await ApiTestAuth.RegisterAndAuthorizeAsync(client, $"limit-{limit}@example.com");

        var response = await client.GetAsync($"{ApiRoutes.Clips}?limit={limit}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Quota_RejectsNewClipsWhenReached()
    {
        var connectionString = await fixture.CreateDatabaseAsync();
        using var factory = ApiFactory.Create(
            connectionString,
            settings: new Dictionary<string, string?> { ["Clips:MaxPerUser"] = "2" });
        using var client = factory.CreateClient();
        await ApiTestAuth.RegisterAndAuthorizeAsync(client, "quota@example.com");
        await CreateClipAsync(client, "one");
        await CreateClipAsync(client, "two");

        var response = await client.PostAsJsonAsync(ApiRoutes.Clips, new CreateClipRequest("three", null));

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
    }

    [Fact]
    public async Task Retention_DeletesOnlyClipsOlderThanTheWindow()
    {
        var connectionString = await fixture.CreateDatabaseAsync();
        using var factory = ApiFactory.Create(connectionString);
        using var client = factory.CreateClient();
        var auth = await ApiTestAuth.RegisterAndAuthorizeAsync(client, "retention@example.com");
        await ClipSeeder.AddClipAsync(connectionString, auth.User.Id, "ancient", DateTimeOffset.UtcNow.AddDays(-40));
        await ClipSeeder.AddClipAsync(connectionString, auth.User.Id, "fresh", DateTimeOffset.UtcNow);

        await using var context = TestDatabase.CreateContext(connectionString);
        var removed = await ClipRetentionService.PurgeAsync(context, 30, CancellationToken.None);

        Assert.Equal(1, removed);
        Assert.Equal(
            new[] { "fresh" },
            await context.Clips.Select(clip => clip.Content).ToListAsync());
    }

    [Fact]
    public async Task TenThousandClipAccount_FirstPageStaysWithinBudget()
    {
        var connectionString = await fixture.CreateDatabaseAsync();
        using var factory = ApiFactory.Create(connectionString);
        using var client = factory.CreateClient();
        var auth = await ApiTestAuth.RegisterAndAuthorizeAsync(client, "large@example.com");

        await using (var context = TestDatabase.CreateContext(connectionString))
        {
            await context.Database.ExecuteSqlRawAsync(
                """
                INSERT INTO "Clips" ("Id", "UserId", "Content", "DeviceId", "CreatedAt")
                SELECT gen_random_uuid(), @userId, 'clip-' || g, NULL, now() - (g || ' seconds')::interval
                FROM generate_series(1, 10000) AS g;
                """,
                new Npgsql.NpgsqlParameter("userId", auth.User.Id));
        }

        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        var page = await client.GetFromJsonAsync<ClipPage>($"{ApiRoutes.Clips}?limit=50");
        stopwatch.Stop();

        Assert.NotNull(page);
        Assert.Equal(50, page.Clips.Count);
        Assert.NotNull(page.NextCursor);
        Assert.True(
            stopwatch.Elapsed < TimeSpan.FromSeconds(2),
            $"first page took {stopwatch.ElapsedMilliseconds} ms");
    }

    private async Task<(WebApplicationFactory<Program> Factory, HttpClient Client, string ConnectionString)> StartAsync()
    {
        var connectionString = await fixture.CreateDatabaseAsync();
        var factory = ApiFactory.Create(connectionString);
        return (factory, factory.CreateClient(), connectionString);
    }

    private static async Task CreateClipAsync(HttpClient client, string content)
    {
        var response = await client.PostAsJsonAsync(ApiRoutes.Clips, new CreateClipRequest(content, null));
        response.EnsureSuccessStatusCode();
    }
}
