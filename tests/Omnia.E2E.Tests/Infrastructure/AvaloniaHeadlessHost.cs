using System.Reflection;
using System.Runtime.ExceptionServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Omnia.Client;
using Omnia.Client.Services;

namespace Omnia.E2E.Tests.Infrastructure;

/// <summary>
/// Runs the real <see cref="App"/> on a dedicated headless Avalonia UI thread with the classic
/// desktop lifetime, mirroring Omnia.Client.Desktop's entry point. The production startup path is
/// therefore exercised: service registration, <see cref="App.OnFrameworkInitializationCompleted"/>,
/// the real <c>MainWindow</c>, and the shell's startup navigation.
/// </summary>
public sealed class AvaloniaHeadlessHost : IDisposable
{
    private static readonly TimeSpan StartupTimeout = TimeSpan.FromSeconds(60);

    private readonly Thread thread;
    private readonly ManualResetEventSlim ready = new(false);
    private readonly ManualResetEventSlim stopped = new(false);
    private Exception? startupError;
    private ClassicDesktopStyleApplicationLifetime? lifetime;
    private bool disposed;

    private AvaloniaHeadlessHost()
    {
        thread = new Thread(Run)
        {
            IsBackground = true,
            Name = "Omnia E2E headless UI"
        };
    }

    public Window Window =>
        lifetime?.MainWindow ?? throw new InvalidOperationException("The headless application has no main window.");

    public static AvaloniaHeadlessHost Start(string apiBaseUrl, string dataDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(apiBaseUrl);
        ArgumentException.ThrowIfNullOrWhiteSpace(dataDirectory);

        Directory.CreateDirectory(dataDirectory);

        // Multiple Application instances live in this process; see App.Initialize.
        Environment.SetEnvironmentVariable("OMNIA_DISABLE_DEVTOOLS", "1");

        // Production seams only: the base URL and the per-user data directory. The clipboard
        // capability matches the desktop head so auto-sync behaves as shipped.
        App.ConfigureClient = options => options.BaseUrl = apiBaseUrl;
        App.ConfigurePlatformServices = services =>
        {
            services.AddSingleton<ITokenStore>(new FileTokenStore(dataDirectory));
            services.AddSingleton<IAutoSyncSettings>(new FileAutoSyncSettings(dataDirectory));
            services.AddSingleton<IDeviceIdStore>(new FileDeviceIdStore(dataDirectory));
            services.AddSingleton<IClipCache>(new FileClipCache(dataDirectory));
        };
        App.ClipboardCapability = ClipboardCapability.Supported;

        var host = new AvaloniaHeadlessHost();
        host.thread.Start();

        if (!host.ready.Wait(StartupTimeout))
        {
            host.Dispose();
            throw new TimeoutException(
                $"The headless Avalonia application did not start within {StartupTimeout.TotalSeconds} seconds.");
        }

        if (host.startupError is { } error)
        {
            host.Dispose();
            ExceptionDispatchInfo.Throw(error);
        }

        return host;
    }

    /// <summary>
    /// Runs <paramref name="action"/> on the Avalonia UI thread. Awaiting inside the action keeps
    /// continuations on the UI thread because the headless dispatcher pumps its own main loop.
    /// </summary>
    public Task InvokeAsync(Func<Task> action)
    {
        ArgumentNullException.ThrowIfNull(action);

        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        Dispatcher.UIThread.Post(async () =>
        {
            try
            {
                await action().ConfigureAwait(true);
                completion.TrySetResult();
            }
            catch (Exception exception)
            {
                completion.TrySetException(exception);
            }
        });

        return completion.Task;
    }

    public Task<T> InvokeAsync<T>(Func<Task<T>> action)
    {
        ArgumentNullException.ThrowIfNull(action);

        var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);

        Dispatcher.UIThread.Post(async () =>
        {
            try
            {
                completion.TrySetResult(await action().ConfigureAwait(true));
            }
            catch (Exception exception)
            {
                completion.TrySetException(exception);
            }
        });

        return completion.Task;
    }

    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;

        if (thread.IsAlive && lifetime is not null)
        {
            try
            {
                // Stop client services (SignalR, clipboard monitor, timers) before the dispatcher
                // stops, so nothing from this application can post into the next test's UI thread.
                InvokeAsync(DisposeAppServicesAsync).Wait(TimeSpan.FromSeconds(10));
            }
            catch (Exception)
            {
                // Teardown is best effort; the dispatcher shutdown below still runs.
            }

            try
            {
                // Shutdown closes windows and cancels the dispatcher main loop.
                Dispatcher.UIThread.Post(() => lifetime.Shutdown());
            }
            catch (Exception)
            {
                // The UI thread may already be gone; the join below reports it.
            }
        }

        stopped.Wait(TimeSpan.FromSeconds(20));
        thread.Join(TimeSpan.FromSeconds(5));

        App.ConfigureClient = null;
        App.ConfigurePlatformServices = null;

        ready.Dispose();
        stopped.Dispose();
    }

    private static async Task DisposeAppServicesAsync()
    {
        if (Application.Current is not { } application)
        {
            return;
        }

        // App keeps its provider private; E2E teardown needs it to stop SignalR, the clipboard
        // monitor, and timers between in-process application instances.
        var field = typeof(App).GetField("services", BindingFlags.NonPublic | BindingFlags.Instance);
        var provider = field?.GetValue(application);
        field?.SetValue(application, null);

        switch (provider)
        {
            case IAsyncDisposable asyncDisposable:
                await asyncDisposable.DisposeAsync();
                break;
            case IDisposable disposable:
                disposable.Dispose();
                break;
        }
    }

    private void Run()
    {
        IDisposable? locatorScope = null;

        try
        {
            // Per-test application isolation, matching HeadlessUnitTestSession's PerTest mode.
            locatorScope = AvaloniaTestHooks.EnterLocatorScope();
            AvaloniaTestHooks.ResetDispatcherBeforeUnitTests();

            AvaloniaTestHooks.ResetAppBuilderSetup();
            lifetime = new ClassicDesktopStyleApplicationLifetime();

            AppBuilder.Configure<App>()
                .UseHeadless(new AvaloniaHeadlessPlatformOptions())
                .SetupWithLifetime(lifetime);

            ready.Set();

            // Shows MainWindow and pumps the dispatcher until Shutdown cancels the loop.
            lifetime.Start([]);
        }
        catch (Exception exception)
        {
            startupError = exception;
            ready.Set();
        }
        finally
        {
            try
            {
                AvaloniaTestHooks.ResetDispatcherForUnitTests();
            }
            catch (Exception)
            {
                // Best-effort teardown of Avalonia's global test state.
            }

            locatorScope?.Dispose();

            try
            {
                AvaloniaTestHooks.ResetDispatcherBeforeUnitTests();
            }
            catch (Exception)
            {
            }

            stopped.Set();
        }
    }
}
