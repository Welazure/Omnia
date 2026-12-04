using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Omnia.Client.Services;
using Omnia.Client.ViewModels;
using Omnia.Client.Views;

namespace Omnia.Client;

public partial class App : Application
{
    public static Action<ApiOptions>? ConfigureClient { get; set; }

    public static Action<IServiceCollection>? ConfigurePlatformServices { get; set; }

    public static ClipboardCapability ClipboardCapability { get; set; } = ClipboardCapability.Supported;

    private ServiceProvider? services;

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
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger<App>();
        var clipboard = services.GetRequiredService<AvaloniaClipboardService>();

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
}
