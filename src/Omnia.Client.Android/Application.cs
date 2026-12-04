using Android.App;
using Android.Runtime;
using Avalonia;
using Avalonia.Android;
using Microsoft.Extensions.DependencyInjection;
using Omnia.Client.Android.Services;
using Omnia.Client.Services;

namespace Omnia.Client.Android
{
    [Application]
    public class Application : AvaloniaAndroidApplication<App>
    {
        protected Application(nint javaReference, JniHandleOwnership transfer) : base(javaReference, transfer)
        {
        }

        protected override AppBuilder CustomizeAppBuilder(AppBuilder builder)
        {
            // Android clipboard reads are prompt-gated and may fail, so sync is best effort.
            App.ClipboardCapability = ClipboardCapability.BestEffort;
            App.ConfigurePlatformServices = services =>
                services.AddSingleton<IHapticFeedback, AndroidHapticFeedback>();
            return base.CustomizeAppBuilder(builder)
            .WithInterFont();
        }
    }
}
