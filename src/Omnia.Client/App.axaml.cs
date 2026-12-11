using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Omnia.Client.Services;
using Omnia.Client.ViewModels;
using Omnia.Client.Views;

namespace Omnia.Client;

public partial class App : Application
{
    public static Action<ApiOptions>? ConfigureClient { get; set; }

    /// <summary>The live shell, for platform back handling on Android.</summary>
    public static ShellViewModel? Shell { get; private set; }

    public static Action<IServiceCollection>? ConfigurePlatformServices { get; set; }

    public static ClipboardCapability ClipboardCapability { get; set; } = ClipboardCapability.Supported;

    private ServiceProvider? services;

    private static ILogger? unhandledLogger;
    private static INotificationService? unhandledNotifications;
    private static bool globalHandlersRegistered;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
#if DEBUG
        // Developer tools support a single attachment per process. Automated UI hosts (headless
        // E2E runs) create several Application instances, so they opt out with this variable.
        if (Environment.GetEnvironmentVariable("OMNIA_DISABLE_DEVTOOLS") != "1")
        {
            this.AttachDeveloperTools();
        }
#endif
    }

    public override void OnFrameworkInitializationCompleted()
    {
        var collection = new ServiceCollection();
        collection.AddOmniaClient(ConfigureClient, ClipboardCapability);
        ConfigurePlatformServices?.Invoke(collection);
        services = collection.BuildServiceProvider();

        var shell = services.GetRequiredService<ShellViewModel>();
        Shell = shell;
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger<App>();
        var clipboard = services.GetRequiredService<AvaloniaClipboardService>();

        RegisterGlobalExceptionHandlers(services);

        // Subscribe to incoming clips now; the applier then writes any clip another device creates.
        services.GetRequiredService<RemoteClipApplier>();
        _ = StartShellAsync(shell, logger);

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = new MainWindow
            {
                DataContext = shell
            };
            desktop.MainWindow = window;
            clipboard.Attach(window);
        }
        else if (ApplicationLifetime is IActivityApplicationLifetime singleViewFactoryApplicationLifetime)
        {
            singleViewFactoryApplicationLifetime.MainViewFactory = () =>
            {
                var view = new MainView { DataContext = shell };
                clipboard.Attach(view);
                return view;
            };
        }
        else if (ApplicationLifetime is ISingleViewApplicationLifetime singleViewPlatform)
        {
            var view = new MainView
            {
                DataContext = shell
            };
            singleViewPlatform.MainView = view;
            clipboard.Attach(view);
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static async Task StartShellAsync(ShellViewModel shell, ILogger logger)
    {
        try
        {
            await shell.StartAsync();
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Client startup failed.");
            shell.ShowLogin();
        }
    }

    /// <summary>
    /// Last-resort safety net. Recoverable exceptions that escape a command (an async void posted
    /// to the UI thread, for example) are logged and shown as a shell notification instead of
    /// terminating the process, which on Android means a FATAL EXCEPTION and a crash dialog.
    /// Fatal exceptions are never swallowed.
    /// </summary>
    /// <remarks>
    /// Registered once per process because the events live on static types; a later Application
    /// instance (the headless E2E host creates several) only rebinds the logger and notification
    /// service the handlers use.
    /// </remarks>
    private static void RegisterGlobalExceptionHandlers(IServiceProvider provider)
    {
        unhandledLogger = provider.GetRequiredService<ILoggerFactory>().CreateLogger("Omnia.Unhandled");
        unhandledNotifications = provider.GetRequiredService<INotificationService>();

        if (globalHandlersRegistered)
        {
            return;
        }

        globalHandlersRegistered = true;

        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            unhandledLogger?.LogCritical(args.ExceptionObject as Exception, "Unhandled application exception.");

        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            unhandledLogger?.LogError(args.Exception, "Unobserved task exception.");
            unhandledNotifications?.ShowError("Something went wrong. Please try again.");
            args.SetObserved();
        };

        Dispatcher.UIThread.UnhandledException += (_, args) =>
        {
            if (IsFatal(args.Exception))
            {
                return;
            }

            unhandledLogger?.LogError(
                args.Exception,
                "Unhandled UI exception; showing a notification instead of terminating.");
            unhandledNotifications?.ShowError("Something went wrong. Please try again.");
            args.Handled = true;
        };
    }

    private static bool IsFatal(Exception exception) =>
        exception is OutOfMemoryException or StackOverflowException or AccessViolationException;
}
