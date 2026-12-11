using System;
using Avalonia;
using Microsoft.Extensions.DependencyInjection;
using Omnia.Client.Services;

namespace Omnia.Client.Desktop;

sealed class Program
{
    // Initialization code. Don't use any Avalonia, third-party APIs or any
    // SynchronizationContext-reliant code before AppMain is called: things aren't initialized
    // yet and stuff might break.
    [STAThread]
    public static void Main(string[] args)
    {
        // Desktop polls the OS clipboard continuously, so it is the fully supported head.
        App.ClipboardCapability = ClipboardCapability.Supported;
#if WINDOWS
        App.ConfigurePlatformServices = services =>
            services.AddSingleton<IBiometricAuth, WindowsHelloBiometricAuth>();
#endif
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    // Avalonia configuration, don't remove; also used by visual designer.
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
