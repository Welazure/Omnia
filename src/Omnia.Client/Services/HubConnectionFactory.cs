using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Http.Connections.Client;
using Microsoft.AspNetCore.SignalR.Client;
using Omnia.Shared.Realtime;

namespace Omnia.Client.Services;

public sealed class HubConnectionFactory(ApiOptions options) : IHubConnectionFactory
{
    public IHubConnectionAdapter Create(Func<CancellationToken, Task<string?>> accessTokenProvider)
    {
        ArgumentNullException.ThrowIfNull(accessTokenProvider);

        var hubUri = new Uri(options.BaseUri, HubRoutes.Clips.TrimStart('/'));

        var connection = new HubConnectionBuilder()
            .WithUrl(hubUri, connectionOptions => ConfigureOptions(connectionOptions, accessTokenProvider))
            .WithAutomaticReconnect()
            .Build();

        return new HubConnectionAdapter(connection);
    }

    internal void ConfigureOptions(
        HttpConnectionOptions connectionOptions,
        Func<CancellationToken, Task<string?>> accessTokenProvider)
    {
        // Called again for every reconnect, so the hub receives a fresh short-lived token instead
        // of the long-lived access token (which never belongs in a query string).
        connectionOptions.AccessTokenProvider = () => accessTokenProvider(CancellationToken.None);

        if (options.ForceWebSockets)
        {
            connectionOptions.Transports = HttpTransportType.WebSockets;
            connectionOptions.SkipNegotiation = true;
        }
    }
}
