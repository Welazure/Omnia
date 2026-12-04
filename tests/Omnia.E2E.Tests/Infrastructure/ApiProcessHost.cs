using System.Diagnostics;

namespace Omnia.E2E.Tests.Infrastructure;

/// <summary>
/// Resolves repository artifacts from the test output directory so the E2E suite can launch the
/// real API host without duplicating MSBuild output.
/// </summary>
internal static class RepoPaths
{
    public static string Root { get; } = LocateRoot();

    public static string ApiAssemblyPath { get; } = LocateApiAssembly();

    private static string LocateRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Omnia.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName
            ?? throw new InvalidOperationException("Could not locate the repository root (Omnia.slnx).");
    }

    private static string LocateApiAssembly()
    {
        // tests/Omnia.E2E.Tests/bin/<Configuration>/<TargetFramework>/
        var segments = AppContext.BaseDirectory
            .Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries);

        var configuration = "Debug";
        var binIndex = Array.FindIndex(segments, segment => string.Equals(segment, "bin", StringComparison.OrdinalIgnoreCase));
        if (binIndex >= 0 && binIndex + 1 < segments.Length)
        {
            configuration = segments[binIndex + 1];
        }

        var candidate = Path.Combine(
            Root,
            "src",
            "Omnia.Api",
            "bin",
            configuration,
            "net10.0",
            "Omnia.Api.dll");

        if (!File.Exists(candidate))
        {
            throw new FileNotFoundException(
                $"The API assembly was not found at '{candidate}'. Build tests/Omnia.E2E.Tests " +
                "(which builds src/Omnia.Api as a project reference) before running the E2E suite.",
                candidate);
        }

        return candidate;
    }
}

/// <summary>
/// Starts the real Omnia.Api process on a free loopback port and waits for <c>/ready</c>.
/// A real process (rather than WebApplicationFactory/TestServer) is used so SignalR negotiates
/// and upgrades WebSockets over a real Kestrel endpoint, exactly like the shipped client.
/// </summary>
public sealed class ApiProcessHost : IAsyncDisposable
{
    // Fixed, high-entropy test secret: 32+ bytes, no known placeholder substring, > 12 distinct chars.
    public const string JwtSecret = "omnia-e2e-9f3c1a7b4d2e8f6c0a5b9d3e7f1c4a8b2d6e0f";

    private readonly Process process;
    private readonly HttpClient probe;
    private readonly System.Text.StringBuilder log = new();

    private ApiProcessHost(Process process, HttpClient probe, string baseUrl)
    {
        this.process = process;
        this.probe = probe;
        BaseUrl = baseUrl;
    }

    public string BaseUrl { get; }

    public string Log
    {
        get
        {
            lock (log)
            {
                return log.ToString();
            }
        }
    }

    public static async Task<ApiProcessHost> StartAsync(
        string connectionString,
        CancellationToken cancellationToken = default)
    {
        var port = GetFreeLoopbackPort();
        var baseUrl = $"http://127.0.0.1:{port}";
        var startInfo = CreateStartInfo(connectionString, baseUrl);

        var process = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
        var probe = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
        var host = new ApiProcessHost(process, probe, baseUrl);

        process.OutputDataReceived += (_, args) => host.AppendLog(args.Data);
        process.ErrorDataReceived += (_, args) => host.AppendLog(args.Data);

        if (!process.Start())
        {
            throw new InvalidOperationException("Could not start the Omnia.Api process.");
        }

        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        await host.WaitForReadyAsync(cancellationToken);
        return host;
    }

    public async ValueTask DisposeAsync()
    {
        probe.Dispose();

        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
            }
        }
        catch (InvalidOperationException)
        {
            // Already exited.
        }
        catch (TimeoutException)
        {
            // The process tree did not exit in time; the OS will reap it when the test host exits.
        }
        finally
        {
            process.Dispose();
        }
    }

    private static ProcessStartInfo CreateStartInfo(string connectionString, string baseUrl)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") is { Length: > 0 } dotnet
                ? dotnet
                : "dotnet",
            WorkingDirectory = Path.GetDirectoryName(RepoPaths.ApiAssemblyPath)!,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        startInfo.ArgumentList.Add(RepoPaths.ApiAssemblyPath);

        startInfo.Environment["ASPNETCORE_URLS"] = baseUrl;
        startInfo.Environment["ASPNETCORE_ENVIRONMENT"] = "Production";
        startInfo.Environment["DOTNET_ENVIRONMENT"] = "Production";
        startInfo.Environment["ConnectionStrings__Default"] = connectionString;
        startInfo.Environment["Jwt__Secret"] = JwtSecret;
        startInfo.Environment["Jwt__Issuer"] = "omnia-e2e";
        startInfo.Environment["Jwt__Audience"] = "omnia-e2e-clients";
        startInfo.Environment["Database__MigrateOnStartup"] = "true";
        startInfo.Environment["OpenTelemetry__Endpoint"] = string.Empty;

        return startInfo;
    }

    private async Task WaitForReadyAsync(CancellationToken cancellationToken)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(90);

        while (DateTime.UtcNow < deadline)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (process.HasExited)
            {
                throw new InvalidOperationException(
                    $"Omnia.Api exited with code {process.ExitCode} before becoming ready.{Environment.NewLine}{Log}");
            }

            try
            {
                using var response = await probe.GetAsync($"{BaseUrl}/ready", cancellationToken);
                if (response.IsSuccessStatusCode)
                {
                    return;
                }
            }
            catch (HttpRequestException)
            {
                // Kestrel is still binding.
            }
            catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                // Per-probe timeout; keep polling.
            }

            await Task.Delay(200, cancellationToken);
        }

        throw new TimeoutException(
            $"Omnia.Api did not report ready on {BaseUrl}/ready within 90 seconds.{Environment.NewLine}{Log}");
    }

    private void AppendLog(string? line)
    {
        if (line is null)
        {
            return;
        }

        lock (log)
        {
            log.AppendLine(line);
        }
    }

    private static int GetFreeLoopbackPort()
    {
        using var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        listener.Start();
        return ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
    }
}
