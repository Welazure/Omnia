using System.Diagnostics;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Omnia.Shared.Http;

namespace Omnia.Api.Tests;

[Collection(DatabaseCollection.Name)]
public class ObservabilityTests(PostgresContainerFixture fixture)
{
    [Fact]
    public async Task RequestLog_DoesNotContainQueryStringOrToken()
    {
        var connectionString = await fixture.CreateDatabaseAsync();
        var loggerProvider = new CapturingLoggerProvider();
        using var factory = ApiFactory.Create(connectionString, loggerProvider);
        using var client = factory.CreateClient();

        await client.GetAsync($"{ApiRoutes.Clips}?access_token=super-secret-jwt-value");

        Assert.NotEmpty(loggerProvider.Messages);
        Assert.DoesNotContain(
            loggerProvider.Messages,
            message => message.Contains("super-secret-jwt-value", StringComparison.Ordinal));
    }

    [Fact]
    public async Task CreateClip_EmitsBroadcastActivity()
    {
        var connectionString = await fixture.CreateDatabaseAsync();
        using var factory = ApiFactory.Create(connectionString);
        using var client = factory.CreateClient();
        await ApiTestAuth.RegisterAndAuthorizeAsync(client, "trace@example.com");

        var activities = new System.Collections.Concurrent.ConcurrentBag<Activity>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == "omnia-api",
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = activity => activities.Add(activity)
        };
        ActivitySource.AddActivityListener(listener);

        var response = await client.PostAsJsonAsync(ApiRoutes.Clips, new Omnia.Shared.Contracts.CreateClipRequest("trace", null));

        response.EnsureSuccessStatusCode();
        Assert.Contains(activities, activity => activity.OperationName == "clips.broadcast");
    }
}
