using Omnia.E2E.Tests.Infrastructure;

namespace Omnia.E2E.Tests;

internal sealed class DesktopSession : IDisposable
{
    public const string Password = "E2e-Passw0rd!";

    private readonly string apiBaseUrl;

    public DesktopSession(string apiBaseUrl, string? dataDirectory = null)
    {
        this.apiBaseUrl = apiBaseUrl;
        DataDirectory = dataDirectory
            ?? Path.Combine(Path.GetTempPath(), "omnia-e2e", Guid.NewGuid().ToString("N"));
        Host = AvaloniaHeadlessHost.Start(apiBaseUrl, DataDirectory);
    }

    public string DataDirectory { get; }

    public AvaloniaHeadlessHost Host { get; private set; }

    /// <summary>Starts a fresh application instance that reuses the same per-user data directory.</summary>
    public void Restart()
    {
        Host.Dispose();
        Host = AvaloniaHeadlessHost.Start(apiBaseUrl, DataDirectory);
    }

    public void Dispose()
    {
        Host.Dispose();

        try
        {
            Directory.Delete(DataDirectory, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
