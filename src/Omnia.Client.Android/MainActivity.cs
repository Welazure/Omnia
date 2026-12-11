#pragma warning disable CA1416, CA1422
using Android.App;
using Android.Content.PM;
using Android.OS;
using Android.Views;
using Avalonia;
using Avalonia.Android;
using Omnia.Client.ViewModels;

namespace Omnia.Client.Android;

[Activity(
    Label = "Omnia.Client.Android",
    Theme = "@style/MyTheme.NoActionBar",
    Icon = "@drawable/icon",
    MainLauncher = true,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.UiMode)]
public class MainActivity : AvaloniaMainActivity
{
    public static MainActivity? Current { get; private set; }

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        Current = this;

        // Clips are sensitive; keep them out of screenshots and the recents preview.
        Window?.SetFlags(WindowManagerFlags.Secure, WindowManagerFlags.Secure);
    }

    protected override void OnStop()
    {
        base.OnStop();

        // Backgrounding the app hides the clips until biometrics unlock them again.
        App.Shell?.Lock();
    }

    protected override void OnDestroy()
    {
        if (ReferenceEquals(Current, this))
        {
            Current = null;
        }

        base.OnDestroy();
    }

    public override void OnBackPressed()
    {
        if (App.Shell?.CurrentPage is AccountViewModel)
        {
            App.Shell.ShowWorkspace();
            return;
        }

        base.OnBackPressed();
    }
}
