using System.Net;
using System.Net.Http;
using Omnia.Client.Services;
using Omnia.Client.Tests.Fakes;
using Omnia.Shared.Contracts;
using Omnia.Shared.Realtime;

namespace Omnia.Client.Tests;

public sealed class RealtimeClientTests
{
    [Fact]
    public async Task ConnectAsync_CreatesConnectionAndStartsIt()
    {
        var factory = new FakeHubConnectionFactory();
        var client = new RealtimeClient(factory, new FakeApiClient());

        await client.ConnectAsync(CancellationToken.None);

        Assert.Equal(1, factory.CreateCalls);
        Assert.True(factory.Adapter.Started);
    }

    [Fact]
    public async Task ConnectAsync_AccessTokenProvider_ReturnsFreshHubToken()
    {
        var factory = new FakeHubConnectionFactory();
        var api = new FakeApiClient();
        var client = new RealtimeClient(factory, api);
        await client.ConnectAsync(CancellationToken.None);

        var token = await factory.AccessTokenProvider!(CancellationToken.None);

        Assert.Equal("hub-token", token);
        Assert.Equal(1, api.HubTokenCalls);
    }

    [Fact]
    public async Task ConnectAsync_StartSucceeds_ReportsConnected()
    {
        var client = new RealtimeClient(new FakeHubConnectionFactory(), new FakeApiClient());

        await client.ConnectAsync(CancellationToken.None);

        Assert.Equal(ConnectionStatus.Connected, client.Status);
    }

    [Fact]
    public async Task ConnectAsync_RegistersClipHandlers()
    {
        var factory = new FakeHubConnectionFactory();
        var client = new RealtimeClient(factory, new FakeApiClient());

        await client.ConnectAsync(CancellationToken.None);

        Assert.Contains(nameof(IClipClient.OnClipCreated), factory.Adapter.HandlerNames);
        Assert.Contains(nameof(IClipClient.OnClipDeleted), factory.Adapter.HandlerNames);
    }

    [Fact]
    public async Task ConnectAsync_Unauthorized_RaisesSessionExpired()
    {
        var factory = new FakeHubConnectionFactory();
        factory.Adapter.ThrowOnStart = new HttpRequestException("unauthorized", null, HttpStatusCode.Unauthorized);
        var client = new RealtimeClient(factory, new FakeApiClient());
        var expired = false;
        client.SessionExpired += (_, _) => expired = true;

        await Assert.ThrowsAsync<HttpRequestException>(() => client.ConnectAsync(CancellationToken.None));

        Assert.True(expired);
        Assert.Equal(ConnectionStatus.Disconnected, client.Status);
    }

    [Fact]
    public async Task ConnectAsync_HubUnreachable_StaysOfflineWithoutThrowing()
    {
        var factory = new FakeHubConnectionFactory();
        // What Android throws when the platform blocks the handshake, and what a desktop gets
        // when nothing is listening: the app must keep running either way.
        factory.Adapter.ThrowOnStart = new HttpRequestException(
            "Connection failure",
            new IOException("Cleartext HTTP traffic to localhost not permitted"));
        var client = new RealtimeClient(factory, new FakeApiClient());
        var expired = false;
        client.SessionExpired += (_, _) => expired = true;

        await client.ConnectAsync(CancellationToken.None);

        Assert.False(expired);
        Assert.Equal(ConnectionStatus.Disconnected, client.Status);
        Assert.False(factory.Adapter.Started);
    }

    [Fact]
    public async Task ConnectAsync_Cancelled_Propagates()
    {
        var factory = new FakeHubConnectionFactory();
        factory.Adapter.ThrowOnStart = new OperationCanceledException();
        var client = new RealtimeClient(factory, new FakeApiClient());

        await Assert.ThrowsAsync<OperationCanceledException>(() => client.ConnectAsync(CancellationToken.None));

        Assert.Equal(ConnectionStatus.Disconnected, client.Status);
    }

    [Fact]
    public async Task ConnectAsync_AfterFailure_CanRetryAndConnect()
    {
        var factory = new FakeHubConnectionFactory();
        factory.Adapter.ThrowOnStart = new HttpRequestException("offline");
        var client = new RealtimeClient(factory, new FakeApiClient());
        await client.ConnectAsync(CancellationToken.None);

        factory.Adapter.ThrowOnStart = null;
        await client.ConnectAsync(CancellationToken.None);

        Assert.Equal(ConnectionStatus.Connected, client.Status);
    }

    [Fact]
    public async Task Reconnecting_ReportsReconnecting()
    {
        var factory = new FakeHubConnectionFactory();
        var client = new RealtimeClient(factory, new FakeApiClient());
        await client.ConnectAsync(CancellationToken.None);

        await factory.Adapter.RaiseReconnectingAsync(new Exception("dropped"));

        Assert.Equal(ConnectionStatus.Reconnecting, client.Status);
    }

    [Fact]
    public async Task Reconnected_ReportsConnectedAndRaisesReconnectedEvent()
    {
        var factory = new FakeHubConnectionFactory();
        var client = new RealtimeClient(factory, new FakeApiClient());
        await client.ConnectAsync(CancellationToken.None);
        await factory.Adapter.RaiseReconnectingAsync(new Exception("dropped"));
        var reconnectedRaised = false;
        client.Reconnected += (_, _) => reconnectedRaised = true;

        await factory.Adapter.RaiseReconnectedAsync("connection-id");

        Assert.Equal(ConnectionStatus.Connected, client.Status);
        Assert.True(reconnectedRaised);
    }

    [Fact]
    public async Task Closed_ReportsDisconnected()
    {
        var factory = new FakeHubConnectionFactory();
        var client = new RealtimeClient(factory, new FakeApiClient());
        await client.ConnectAsync(CancellationToken.None);

        await factory.Adapter.RaiseClosedAsync(new Exception("closed"));

        Assert.Equal(ConnectionStatus.Disconnected, client.Status);
    }

    [Fact]
    public async Task Closed_Unauthorized_RaisesSessionExpired()
    {
        var factory = new FakeHubConnectionFactory();
        var client = new RealtimeClient(factory, new FakeApiClient());
        await client.ConnectAsync(CancellationToken.None);
        var expired = false;
        client.SessionExpired += (_, _) => expired = true;

        await factory.Adapter.RaiseClosedAsync(
            new HttpRequestException("unauthorized", null, HttpStatusCode.Unauthorized));

        Assert.True(expired);
    }

    [Fact]
    public async Task ClipCreatedFromHub_RaisesClipCreatedEvent()
    {
        var factory = new FakeHubConnectionFactory();
        var client = new RealtimeClient(factory, new FakeApiClient());
        await client.ConnectAsync(CancellationToken.None);
        var clip = new ClipDto(Guid.NewGuid(), "hello", null, DateTimeOffset.UtcNow);
        ClipDto? received = null;
        client.ClipCreated += (_, created) => received = created;

        await factory.Adapter.RaiseHubAsync(nameof(IClipClient.OnClipCreated), clip);

        Assert.Equal(clip.Id, received?.Id);
    }

    [Fact]
    public async Task DisconnectAsync_SetsDisconnectedAndDisposesConnection()
    {
        var factory = new FakeHubConnectionFactory();
        var client = new RealtimeClient(factory, new FakeApiClient());
        await client.ConnectAsync(CancellationToken.None);

        await client.DisconnectAsync(CancellationToken.None);

        Assert.Equal(ConnectionStatus.Disconnected, client.Status);
        Assert.True(factory.Adapter.Disposed);
    }
}
