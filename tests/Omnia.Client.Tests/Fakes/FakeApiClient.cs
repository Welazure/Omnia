using Omnia.Client.Services;
using Omnia.Shared.Contracts;

namespace Omnia.Client.Tests.Fakes;

public sealed class FakeApiClient : IApiClient
{
    public event EventHandler? SessionExpired;

    public AuthResponse? RegisterResult { get; set; }

    public AuthResponse? LoginResult { get; set; }

    public UserDto? MeResult { get; set; }

    public IReadOnlyList<ClipDto> ClipsResult { get; set; } = [];

    public string? NextCursor { get; set; }

    public Func<int, string?, ClipPage>? ClipsPageFactory { get; set; }

    public ClipDto? CreateResult { get; set; }

    public bool DeleteResult { get; set; } = true;

    public HubTokenResponse? HubTokenResult { get; set; } = new("hub-token", DateTimeOffset.UtcNow.AddMinutes(1));

    public Exception? ThrowOnLogin { get; set; }

    public Exception? ThrowOnRegister { get; set; }

    public Exception? ThrowOnCreate { get; set; }

    public Exception? ThrowOnDelete { get; set; }

    public Exception? ThrowOnGetMe { get; set; }

    public Exception? ThrowOnGetClips { get; set; }

    public Exception? ThrowOnDeleteAccount { get; set; }

    public bool DeleteAccountResult { get; set; } = true;

    public TaskCompletionSource<AuthResponse?>? LoginGate { get; set; }

    public TaskCompletionSource<UserDto?>? GetMeGate { get; set; }

    public TaskCompletionSource<ClipDto?>? CreateGate { get; set; }

    public int RegisterCalls { get; private set; }

    public int LoginCalls { get; private set; }

    public int GetMeCalls { get; private set; }

    public int GetClipsCalls { get; private set; }

    public int CreateCalls { get; private set; }

    public int DeleteCalls { get; private set; }

    public int HubTokenCalls { get; private set; }

    public int LogoutCalls { get; private set; }

    public int DeleteAccountCalls { get; private set; }

    public string? LastDeletePassword { get; private set; }

    public string? LastCreateContent { get; private set; }

    public Guid? LastDeleteId { get; private set; }

    public int? LastRequestedLimit { get; private set; }

    public string? LastRequestedCursor { get; private set; }

    private readonly TaskCompletionSource createSignal =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Task WaitForCreateAsync() => createSignal.Task;

    public void RaiseSessionExpired() => SessionExpired?.Invoke(this, EventArgs.Empty);

    public Task<AuthResponse?> RegisterAsync(string email, string password, CancellationToken cancellationToken = default)
    {
        RegisterCalls++;

        return ThrowOnRegister is null
            ? Task.FromResult(RegisterResult)
            : Task.FromException<AuthResponse?>(ThrowOnRegister);
    }

    public async Task<AuthResponse?> LoginAsync(string email, string password, CancellationToken cancellationToken = default)
    {
        LoginCalls++;

        if (LoginGate is not null)
        {
            await LoginGate.Task;
        }

        if (ThrowOnLogin is not null)
        {
            throw ThrowOnLogin;
        }

        return LoginResult;
    }

    public async Task<UserDto?> GetMeAsync(CancellationToken cancellationToken = default)
    {
        GetMeCalls++;

        if (GetMeGate is not null)
        {
            await GetMeGate.Task;
        }

        if (ThrowOnGetMe is not null)
        {
            throw ThrowOnGetMe;
        }

        return MeResult;
    }

    public Task<ClipPage> GetClipsPageAsync(int limit, string? before, CancellationToken cancellationToken = default)
    {
        GetClipsCalls++;
        LastRequestedLimit = limit;
        LastRequestedCursor = before;

        if (ThrowOnGetClips is not null)
        {
            return Task.FromException<ClipPage>(ThrowOnGetClips);
        }

        return Task.FromResult(ClipsPageFactory?.Invoke(limit, before) ?? new ClipPage(ClipsResult, NextCursor));
    }

    public async Task<ClipDto?> CreateClipAsync(string content, CancellationToken cancellationToken = default)
    {
        CreateCalls++;
        LastCreateContent = content;
        createSignal.TrySetResult();

        if (CreateGate is not null)
        {
            await CreateGate.Task;
        }

        if (ThrowOnCreate is not null)
        {
            throw ThrowOnCreate;
        }

        return CreateResult;
    }

    public Task<bool> DeleteClipAsync(Guid id, CancellationToken cancellationToken = default)
    {
        DeleteCalls++;
        LastDeleteId = id;
        return ThrowOnDelete is null ? Task.FromResult(DeleteResult) : Task.FromException<bool>(ThrowOnDelete);
    }

    public Task<HubTokenResponse?> CreateHubTokenAsync(CancellationToken cancellationToken = default)
    {
        HubTokenCalls++;
        return Task.FromResult(HubTokenResult);
    }

    public Task LogoutAsync(CancellationToken cancellationToken = default)
    {
        LogoutCalls++;
        return Task.CompletedTask;
    }

    public Task<bool> DeleteAccountAsync(string password, CancellationToken cancellationToken = default)
    {
        DeleteAccountCalls++;
        LastDeletePassword = password;
        return ThrowOnDeleteAccount is null
            ? Task.FromResult(DeleteAccountResult)
            : Task.FromException<bool>(ThrowOnDeleteAccount);
    }
}
