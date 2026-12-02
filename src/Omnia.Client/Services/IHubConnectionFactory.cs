namespace Omnia.Client.Services;

public interface IHubConnectionFactory
{
    IHubConnectionAdapter Create(Func<CancellationToken, Task<string?>> accessTokenProvider);
}
