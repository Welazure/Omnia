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
        // Demo builds can opt out with -p:OmniaAllowScreenshots=true.
        if (!BuildInfo.AllowScreenshots)
        {
            Window?.SetFlags(WindowManagerFlags.Secure, WindowManagerFlags.Secure);
        }
    }

    protected override void OnStop()
    {
        base.OnStop();

        // Backgrounding hides the clips; the lock page is applied on resume so the UI is active.
        App.Shell?.RequestLock();
    }

    protected override void OnResume()
    {
        base.OnResume();
        App.Shell?.ApplyPendingLock();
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
