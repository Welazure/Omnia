namespace Omnia.Client.Tests;

public sealed class ThemeTests
{
    [Fact]
    public void App_UsesDarkVariantAndDesignTokens()
    {
        var xaml = File.ReadAllText(TestPaths.ClientFile("App.axaml"));

        Assert.Contains("RequestedThemeVariant=\"Dark\"", xaml);
        Assert.Contains("OmniaBackgroundColor", xaml);
        Assert.Contains("#0B0B10", xaml);
        Assert.Contains("OmniaForegroundColor", xaml);
        Assert.Contains("#F5F5F7", xaml);
    }

    [Theory]
    [InlineData("Views/ClipboardView.axaml")]
    [InlineData("Views/AccountView.axaml")]
    public void View_HasNoAppBarFabOrBottomNav(string relativePath)
    {
        var xaml = File.ReadAllText(TestPaths.ClientFile(relativePath));

        foreach (var chrome in new[] { "NavigationView", "TabControl", "TabStrip", "BottomNavigation", "FloatingAction", "AppBar", "CommandBar" })
        {
            Assert.DoesNotContain(chrome, xaml);
        }
    }

    [Fact]
    public void ClipboardView_MapsConnectedToGreenAndReconnectingToOrange()
    {
        var xaml = File.ReadAllText(TestPaths.ClientFile("Views/ClipboardView.axaml"));

        Assert.Contains("OmniaSuccessBrush", xaml);
        Assert.Contains("IsConnected", xaml);
        Assert.Contains("OmniaWarningBrush", xaml);
        Assert.Contains("IsReconnecting", xaml);
    }

    [Fact]
    public void ClipboardView_UsesThemeBackground()
    {
        var xaml = File.ReadAllText(TestPaths.ClientFile("Views/ClipboardView.axaml"));

        Assert.Contains("OmniaBackgroundBrush", xaml);
    }

    [Fact]
    public void ClipboardView_BindsAutoSyncToggleAndStatus()
    {
        var xaml = File.ReadAllText(TestPaths.ClientFile("Views/ClipboardView.axaml"));

        Assert.Contains("ToggleSwitch", xaml);
        Assert.Contains("IsAutoSyncEnabled", xaml);
        Assert.Contains("AutoSyncStatusText", xaml);
    }
}
