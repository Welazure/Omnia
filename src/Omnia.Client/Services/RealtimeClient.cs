using System.Net;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Omnia.Client.Services;
using Omnia.Shared.Contracts;
using Omnia.Shared.Realtime;

namespace Omnia.Client.Services;

public sealed class RealtimeClient(
    IHubConnectionFactory connectionFactory,
    IApiClient apiClient,
    ILogger<RealtimeClient>? logger = null) : IRealtimeClient
{
    private readonly ILogger<RealtimeClient> logger = logger ?? NullLogger<RealtimeClient>.Instance;

    private readonly List<IDisposable> hubSubscriptions = [];

    private IHubConnectionAdapter? connection;

    public ConnectionStatus Status { get; private set; } = ConnectionStatus.Disconnected;

    public event EventHandler<ConnectionStatus>? StatusChanged;

    public event EventHandler<ClipDto>? ClipCreated;

    public event EventHandler<Guid>? ClipDeleted;

    public event EventHandler? Reconnected;

    public event EventHandler? SessionExpired;

    public async Task ConnectAsync(CancellationToken cancellationToken = default)
    {
        await DisposeConnectionAsync();

        connection = connectionFactory.Create(async token => (await apiClient.CreateHubTokenAsync(token))?.Token);
        connection.Closed += HandleClosedAsync;
        connection.Reconnecting += HandleReconnectingAsync;
        connection.Reconnected += HandleReconnectedAsync;

        hubSubscriptions.Add(connection.On<ClipDto>(nameof(IClipClient.OnClipCreated), clip =>
        {
            ClipCreated?.Invoke(this, clip);
            return Task.CompletedTask;
        }));
        hubSubscriptions.Add(connection.On<Guid>(nameof(IClipClient.OnClipDeleted), id =>
        {
            ClipDeleted?.Invoke(this, id);
            return Task.CompletedTask;
        }));

        SetStatus(ConnectionStatus.Connecting);
        try
        {
            await connection.StartAsync(cancellationToken);
        }
        catch (Exception exception)
        {
            SetStatus(ConnectionStatus.Disconnected);

            if (IsUnauthorized(exception))
            {
                SessionExpired?.Invoke(this, EventArgs.Empty);
                throw;
            }

            if (exception is OperationCanceledException)
            {
                throw;
            }

            // The hub only carries live updates; clips still flow over REST. A failed handshake
            // (cleartext blocked by the platform, no route to the hub, a proxy in the way)
            // therefore leaves the client offline instead of failing sign-in or killing the app.
            logger.LogWarning(exception, "Connecting to the clips hub failed; continuing offline.");
            return;
        }

        SetStatus(ConnectionStatus.Connected);
    }

    public async Task DisconnectAsync(CancellationToken cancellationToken = default)
    {
        await DisposeConnectionAsync();
        SetStatus(ConnectionStatus.Disconnected);
    }

    public async ValueTask DisposeAsync() => await DisposeConnectionAsync();

    private Task HandleClosedAsync(Exception? exception)
    {
        SetStatus(ConnectionStatus.Disconnected);
        if (IsUnauthorized(exception))
        {
            SessionExpired?.Invoke(this, EventArgs.Empty);
        }

        return Task.CompletedTask;
    }

    private Task HandleReconnectingAsync(Exception? exception)
    {
        SetStatus(ConnectionStatus.Reconnecting);
        return Task.CompletedTask;
    }

    private Task HandleReconnectedAsync(string? connectionId)
    {
        SetStatus(ConnectionStatus.Connected);
        Reconnected?.Invoke(this, EventArgs.Empty);
        return Task.CompletedTask;
    }

    private void SetStatus(ConnectionStatus status)
    {
        if (Status == status)
        {
            return;
        }

        Status = status;
        StatusChanged?.Invoke(this, status);
    }

    private async Task DisposeConnectionAsync()
    {
        if (connection is null)
        {
            return;
        }

        foreach (var subscription in hubSubscriptions)
        {
            subscription.Dispose();
        }

        hubSubscriptions.Clear();

        var previous = connection;
        connection = null;
        await previous.DisposeAsync();
    }

    private static bool IsUnauthorized(Exception? exception) =>
        exception switch
        {
            null => false,
            HttpRequestException { StatusCode: HttpStatusCode.Unauthorized } => true,
            _ => IsUnauthorized(exception.InnerException)
        };
}
