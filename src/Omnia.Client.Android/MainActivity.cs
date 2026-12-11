using Android.App;
using Android.Content.PM;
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
