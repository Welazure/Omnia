using Android.App;
using Android.Runtime;
using Avalonia;
using Avalonia.Android;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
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
            App.ConfigureClient = options =>
            {
                options.BaseUrl = BuildInfo.ApiBaseUrl;
                options.AllowInsecureTransport = BuildInfo.AllowInsecureHttp;
            };
            App.ConfigurePlatformServices = services =>
            {
                services.AddSingleton<IHapticFeedback, AndroidHapticFeedback>();
                // Registered after the shared FileTokenStore, so the Keystore-backed store wins.
                services.AddSingleton<ITokenStore, AndroidKeystoreTokenStore>();
                services.AddSingleton<IBiometricAuth, AndroidBiometricAuth>();
                services.AddLogging(builder => builder.AddProvider(new AndroidLoggerProvider()));
            };
            return base.CustomizeAppBuilder(builder)
            .WithInterFont();
        }

        public override void OnCreate()
        {
            // Recoverable managed exceptions are handled at the Avalonia dispatcher, which never
            // reaches this hook. What does reach it is fatal: record it for logcat and let the
            // process terminate rather than pretend the app is still healthy.
            AndroidEnvironment.UnhandledExceptionRaiser += (_, args) =>
                global::Android.Util.Log.Error("Omnia", $"Unhandled exception: {args.Exception}");

            base.OnCreate();
        }
    }
}
