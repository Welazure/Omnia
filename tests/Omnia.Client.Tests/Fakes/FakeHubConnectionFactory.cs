using Omnia.Client.Services;

namespace Omnia.Client.Tests.Fakes;

public sealed class FakeHubConnectionFactory : IHubConnectionFactory
{
    public FakeHubConnectionAdapter Adapter { get; } = new();

    public int CreateCalls { get; private set; }

    public Func<CancellationToken, Task<string?>>? AccessTokenProvider { get; private set; }

    public IHubConnectionAdapter Create(Func<CancellationToken, Task<string?>> accessTokenProvider)
    {
        CreateCalls++;
        AccessTokenProvider = accessTokenProvider;
        return Adapter;
    }
}
