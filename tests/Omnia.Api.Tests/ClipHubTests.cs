using System.Net.Http.Json;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using Omnia.Api.Hubs;
using Omnia.Shared.Contracts;
using Omnia.Shared.Http;
using Omnia.Shared.Realtime;

namespace Omnia.Api.Tests;

[Collection(DatabaseCollection.Name)]
public class ClipHubTests(PostgresContainerFixture fixture)
{
    [Fact]
    public async Task ClipHub_WithAccessTokenQueryString_Connects()
    {
        var (factory, client, _) = await StartAsync();
        using var _factory = factory;
        var auth = await ApiTestAuth.RegisterAndAuthorizeAsync(client, "hub@example.com");
        var hubToken = await ApiTestAuth.GetHubTokenAsync(client);

        await using var connection = BuildConnection(factory, hubToken.Token);
        await connection.StartAsync();

        Assert.Equal(HubConnectionState.Connected, connection.State);
    }

    [Fact]
    public async Task ClipHub_WithAccessTokenInsteadOfHubToken_FailsToConnect()
    {
        var (factory, client, _) = await StartAsync();
        using var _factory = factory;
        var auth = await ApiTestAuth.RegisterAndAuthorizeAsync(client, "wrong-token@example.com");

        await using var connection = BuildConnection(factory, auth.Token);

        await Assert.ThrowsAnyAsync<Exception>(() => connection.StartAsync());
    }

    [Fact]
    public async Task ClipHub_WithoutToken_FailsToConnect()
    {
        var (factory, _, _) = await StartAsync();
        using var _factory = factory;

        await using var connection = BuildConnection(factory, null);

        await Assert.ThrowsAnyAsync<Exception>(() => connection.StartAsync());
    }

    [Fact]
    public async Task ClipHub_IsInGroupNamedByUserId()
    {
        var (factory, client, _) = await StartAsync();
        using var _factory = factory;
        var auth = await ApiTestAuth.RegisterAndAuthorizeAsync(client, "group@example.com");
        var hubToken = await ApiTestAuth.GetHubTokenAsync(client);

        var clipForUser = new ClipDto(Guid.NewGuid(), "mine", null, DateTimeOffset.UtcNow);
        var clipForOther = new ClipDto(Guid.NewGuid(), "not-mine", null, DateTimeOffset.UtcNow);
        var userGroupEvent = new TaskCompletionSource<ClipDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        var otherGroupEvent = new TaskCompletionSource<ClipDto>(TaskCreationOptions.RunContinuationsAsynchronously);

        await using var connection = BuildConnection(factory, hubToken.Token);
        connection.On<ClipDto>(nameof(IClipClient.OnClipCreated), clip =>
        {
            if (clip.Id == clipForUser.Id)
            {
                userGroupEvent.TrySetResult(clip);
            }

            if (clip.Id == clipForOther.Id)
            {
                otherGroupEvent.TrySetResult(clip);
            }
        });
        await StartAndJoinAsync(connection);

        var hub = factory.Services.GetRequiredService<IHubContext<ClipHub, IClipClient>>();
        await hub.Clients.Group(ClipHub.GroupName(Guid.NewGuid())).OnClipCreated(clipForOther);
        await hub.Clients.Group(ClipHub.GroupName(auth.User.Id)).OnClipCreated(clipForUser);

        var received = await userGroupEvent.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(clipForUser.Id, received.Id);

        await Task.Delay(200);
        Assert.False(otherGroupEvent.Task.IsCompleted);
    }

    [Fact]
    public async Task CreateClip_BroadcastsOnClipCreatedToCaller()
    {
        var (factory, client, _) = await StartAsync();
        using var _factory = factory;
        var auth = await ApiTestAuth.RegisterAndAuthorizeAsync(client, "broadcast@example.com");
        var hubToken = await ApiTestAuth.GetHubTokenAsync(client);

        var created = new TaskCompletionSource<ClipDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var connection = BuildConnection(factory, hubToken.Token);
        connection.On<ClipDto>(nameof(IClipClient.OnClipCreated), clip => created.TrySetResult(clip));
        await StartAndJoinAsync(connection);

        var response = await client.PostAsJsonAsync(ApiRoutes.Clips, new CreateClipRequest("live", "phone"));
        response.EnsureSuccessStatusCode();

        var clip = await created.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal("live", clip.Content);
        Assert.Equal("phone", clip.DeviceId);
    }

    [Fact]
    public async Task CreateClip_DoesNotBroadcastToOtherUser()
    {
        var (factory, client, _) = await StartAsync();
        using var _factory = factory;
        var author = await ApiTestAuth.RegisterAndAuthorizeAsync(client, "author@example.com");
        var authorHubToken = await ApiTestAuth.GetHubTokenAsync(client);

        using var bystanderClient = factory.CreateClient();
        var bystander = await ApiTestAuth.RegisterAndAuthorizeAsync(bystanderClient, "bystander@example.com");
        var bystanderHubToken = await ApiTestAuth.GetHubTokenAsync(bystanderClient);

        var authorReceived = new TaskCompletionSource<ClipDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        var bystanderReceived = new TaskCompletionSource<ClipDto>(TaskCreationOptions.RunContinuationsAsynchronously);

        await using var authorConnection = BuildConnection(factory, authorHubToken.Token);
        authorConnection.On<ClipDto>(nameof(IClipClient.OnClipCreated), clip => authorReceived.TrySetResult(clip));
        await StartAndJoinAsync(authorConnection);

        await using var bystanderConnection = BuildConnection(factory, bystanderHubToken.Token);
        bystanderConnection.On<ClipDto>(nameof(IClipClient.OnClipCreated), clip => bystanderReceived.TrySetResult(clip));
        await StartAndJoinAsync(bystanderConnection);

        var response = await client.PostAsJsonAsync(ApiRoutes.Clips, new CreateClipRequest("private", null));
        response.EnsureSuccessStatusCode();

        await authorReceived.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await Task.Delay(200);
        Assert.False(bystanderReceived.Task.IsCompleted);
    }

    [Fact]
    public async Task DeleteClip_BroadcastsOnClipDeletedToCaller()
    {
        var (factory, client, _) = await StartAsync();
        using var _factory = factory;
        var auth = await ApiTestAuth.RegisterAndAuthorizeAsync(client, "deleter@example.com");
        var hubToken = await ApiTestAuth.GetHubTokenAsync(client);

        var clipResponse = await client.PostAsJsonAsync(ApiRoutes.Clips, new CreateClipRequest("bye", null));
        clipResponse.EnsureSuccessStatusCode();
        var clip = (await clipResponse.Content.ReadFromJsonAsync<ClipDto>())!;

        var deleted = new TaskCompletionSource<Guid>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var connection = BuildConnection(factory, hubToken.Token);
        connection.On<Guid>(nameof(IClipClient.OnClipDeleted), id => deleted.TrySetResult(id));
        await StartAndJoinAsync(connection);

        var response = await client.DeleteAsync(ApiRoutes.Clip(clip.Id));
        response.EnsureSuccessStatusCode();

        var deletedId = await deleted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(clip.Id, deletedId);
    }

    [Fact]
    public async Task ClipAtLimit_IsBroadcastToARealHubClient()
    {
        var (factory, client, _) = await StartAsync();
        using var _factory = factory;
        await ApiTestAuth.RegisterAndAuthorizeAsync(client, "limit-hub@example.com");
        var hubToken = await ApiTestAuth.GetHubTokenAsync(client);

        var received = new TaskCompletionSource<ClipDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var connection = BuildConnection(factory, hubToken.Token);
        connection.On<ClipDto>(nameof(IClipClient.OnClipCreated), clip => received.TrySetResult(clip));
        await StartAndJoinAsync(connection);

        var content = new string('a', ClipLimits.MaxContentBytes);
        var response = await client.PostAsJsonAsync(ApiRoutes.Clips, new CreateClipRequest(content, null));
        response.EnsureSuccessStatusCode();

        var clip = await received.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(ClipLimits.MaxContentBytes, clip.Content.Length);
    }

    private async Task<(WebApplicationFactory<Program> Factory, HttpClient Client, string ConnectionString)> StartAsync()
    {
        var connectionString = await fixture.CreateDatabaseAsync();
        var factory = ApiFactory.Create(connectionString);
        return (factory, factory.CreateClient(), connectionString);
    }

    private static HubConnection BuildConnection(WebApplicationFactory<Program> factory, string? accessToken)
    {
        var url = $"{factory.Server.BaseAddress}{HubRoutes.Clips.TrimStart('/')}";
        if (accessToken is not null)
        {
            url += $"?access_token={Uri.EscapeDataString(accessToken)}";
        }

        return new HubConnectionBuilder()
            .WithUrl(url, options =>
            {
                options.HttpMessageHandlerFactory = _ => factory.Server.CreateHandler();
                options.Transports = HttpTransportType.LongPolling;
            })
            .Build();
    }

    private static async Task StartAndJoinAsync(HubConnection connection)
    {
        await connection.StartAsync();
        await Task.Delay(200);
    }
}
