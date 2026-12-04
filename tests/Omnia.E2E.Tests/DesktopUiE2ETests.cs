using Avalonia.Controls;
using Avalonia.VisualTree;
using Omnia.Client.Services;
using Omnia.Client.Views;
using Omnia.E2E.Tests.Infrastructure;
using Omnia.Shared.Contracts;

namespace Omnia.E2E.Tests;

/// <summary>
/// End-to-end desktop UI flows. Each test launches the real App on Avalonia's headless platform,
/// talks to a real Omnia.Api process backed by a PostgreSQL 17 container, and asserts visible state
/// reached through real controls (pointer clicks, key presses, text boxes).
/// </summary>
[Collection(E2EEnvironmentCollection.Name)]
public sealed class DesktopUiE2ETests
{
    private const string OfflineNotice =
        "Offline — showing cached clips. Reconnecting when the server is available.";

    private readonly E2EEnvironmentFixture environment;

    public DesktopUiE2ETests(E2EEnvironmentFixture environment)
    {
        this.environment = environment;
    }

    [Fact]
    public async Task Register_ShowsWorkspaceWithAutoSyncToggle()
    {
        await using var api = await environment.StartApiAsync();
        using var session = new DesktopSession(api.BaseUrl);
        var window = session.Host.Window;

        await session.Host.InvokeAsync(async () =>
        {
            await WaitForLoginAsync(window);
            await RegisterAsync(window, NewEmail());

            await UiDriver.WaitForAsync(
                window,
                () => UiDriver.Descendants<ClipboardView>(window).Any(),
                "the clipboard workspace");

            Assert.True(UiDriver.ToggleSwitch(window).IsChecked);
            Assert.NotNull(UiDriver.TryButton(window, "Account"));
        });
    }

    [Fact]
    public async Task CreateClip_AppearsInTheList()
    {
        await using var api = await environment.StartApiAsync();
        using var session = new DesktopSession(api.BaseUrl);
        var window = session.Host.Window;
        var content = $"hello-e2e-{Guid.NewGuid():N}";

        await session.Host.InvokeAsync(async () =>
        {
            await RegisterAsync(window, NewEmail());
            await CreateClipAsync(window, content);

            await UiDriver.WaitForAsync(
                window,
                () => HasVisibleText(window, content),
                $"clip '{content}' in the list");
        });
    }

    [Fact]
    public async Task DeleteClip_SwipeRemovesItFromTheList()
    {
        await using var api = await environment.StartApiAsync();
        using var session = new DesktopSession(api.BaseUrl);
        var window = session.Host.Window;
        var content = $"delete-me-{Guid.NewGuid():N}";

        await session.Host.InvokeAsync(async () =>
        {
            await RegisterAsync(window, NewEmail());
            await CreateClipAsync(window, content);

            var item = ClipItem(window, content);
            UiDriver.SwipeLeft(window, item);

            await UiDriver.WaitForAsync(
                window,
                () => !HasVisibleText(window, content),
                $"clip '{content}' to disappear after the swipe");
        });
    }

    [Fact]
    public async Task SignOut_ReturnsToTheLoginPage()
    {
        await using var api = await environment.StartApiAsync();
        using var session = new DesktopSession(api.BaseUrl);
        var window = session.Host.Window;

        await session.Host.InvokeAsync(async () =>
        {
            await RegisterAsync(window, NewEmail());

            UiDriver.Click(window, UiDriver.Button(window, "Account"));
            await UiDriver.WaitForAsync(
                window,
                () => UiDriver.Descendants<AccountView>(window).Any(),
                "the account page");

            // AccountViewModel.LoadAsync disables the button while it fetches /auth/me.
            await UiDriver.WaitForAsync(
                window,
                () => UiDriver.TryButton(window, "Sign out") is { IsEnabled: true },
                "the sign-out button to become enabled");

            UiDriver.Click(window, UiDriver.Button(window, "Sign out"));
            await WaitForLoginAsync(window);
        });
    }

    [Fact]
    public async Task AutoSyncToggle_PersistsAcrossAnApplicationRestart()
    {
        await using var api = await environment.StartApiAsync();
        using var session = new DesktopSession(api.BaseUrl);
        var window = session.Host.Window;

        await session.Host.InvokeAsync(async () =>
        {
            await RegisterAsync(window, NewEmail());

            var toggle = UiDriver.ToggleSwitch(window);
            await UiDriver.WaitForAsync(window, () => toggle.IsChecked == true, "auto-sync enabled by default");

            UiDriver.Click(window, toggle);
            await UiDriver.WaitForAsync(window, () => toggle.IsChecked == false, "auto-sync to turn off");
        });

        var settingsPath = Path.Combine(session.DataDirectory, "auto-sync.dat");
        await WaitForFileContentAsync(settingsPath, "false");

        session.Restart();
        var restartedWindow = session.Host.Window;

        await session.Host.InvokeAsync(async () =>
        {
            // The persisted token restores the session, so the workspace is shown again.
            await WaitForWorkspaceAsync(restartedWindow);

            var toggle = UiDriver.ToggleSwitch(restartedWindow);
            await UiDriver.WaitForAsync(
                restartedWindow,
                () => toggle.IsChecked == false,
                "auto-sync to remain off after the restart");
        });
    }

    [Fact]
    public async Task EmptyOrWhitespaceInput_DoesNotCreateAClip()
    {
        await using var api = await environment.StartApiAsync();
        using var session = new DesktopSession(api.BaseUrl);
        var window = session.Host.Window;

        await session.Host.InvokeAsync(async () =>
        {
            await RegisterAsync(window, NewEmail());

            var view = UiDriver.Descendants<ClipboardView>(window).Single();
            var input = view.FindControl<TextBox>("ClipInput")
                ?? throw new InvalidOperationException("ClipInput was not found.");

            // Empty submit. The relay command rejects it synchronously, so the visible validation
            // message is observable without a fixed wait.
            UiDriver.SetText(window, input, string.Empty);
            UiDriver.PressEnter(window, input);
            Assert.True(HasVisibleText(window, "Type a clip before sending."));

            // Whitespace-only submit.
            UiDriver.SetText(window, input, "   ");
            UiDriver.PressEnter(window, input);

            // With no clips the workspace shows the empty state instead of an empty list, and the
            // whitespace text never becomes a clip.
            await UiDriver.WaitForAsync(
                window,
                () => HasVisibleText(window, "No clips yet"),
                "the empty workspace state");
            Assert.DoesNotContain(UiDriver.Descendants<TextBlock>(window), text => text.Text == "   ");
        });
    }

    [Fact]
    public async Task Register_ServerDown_ShowsNotificationAndKeepsTheFormUsable()
    {
        // Port 1 is closed, which is the same failure the client sees when the API is stopped.
        using var session = new DesktopSession("http://127.0.0.1:1");
        var window = session.Host.Window;

        await session.Host.InvokeAsync(async () =>
        {
            await WaitForLoginAsync(window);

            if (UiDriver.TryButton(window, "No account? Sign up") is { } toggle)
            {
                UiDriver.Click(window, toggle);
                await UiDriver.WaitForAsync(
                    window,
                    () => UiDriver.TryButton(window, "Sign up") is not null,
                    "registration mode");
            }

            UiDriver.SetText(window, UiDriver.TextBox(window, "Email"), NewEmail());
            UiDriver.SetText(window, UiDriver.TextBox(window, "Password"), DesktopSession.Password);
            UiDriver.Click(window, UiDriver.Button(window, "Sign up"));

            await UiDriver.WaitForAsync(
                window,
                () => HasNotification(window, "Could not reach the server."),
                "the transport failure notification");

            // The app is alive, the login page is still shown, and the form can be submitted again.
            Assert.NotEmpty(UiDriver.Descendants<LoginView>(window));
            var submit = UiDriver.Button(window, "Sign up");
            Assert.True(submit.IsEnabled);
        });
    }

    [Fact]
    public async Task ColdStart_Offline_ShowsCachedWorkspaceInsteadOfLogin()
    {
        var dataDirectory = Path.Combine(Path.GetTempPath(), "omnia-e2e", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dataDirectory);

        var content = $"cached-{Guid.NewGuid():N}";
        await new FileTokenStore(dataDirectory).SaveTokenAsync("e2e-cached-session");
        await new FileClipCache(dataDirectory).SaveAsync(
            [new ClipDto(Guid.NewGuid(), content, null, DateTimeOffset.UtcNow)]);

        // Port 1 is closed, so the API is as unreachable as a stopped server. The cached session
        // must render the workspace before any network call can time out.
        using var session = new DesktopSession("http://127.0.0.1:1", dataDirectory);
        var window = session.Host.Window;

        await session.Host.InvokeAsync(async () =>
        {
            await UiDriver.WaitForAsync(
                window,
                () => HasVisibleText(window, content),
                $"the cached clip '{content}'");

            await UiDriver.WaitForAsync(
                window,
                () => HasNotification(window, OfflineNotice),
                "the offline notification");

            // A transport failure is not a revoked session: the user stays signed in offline.
            Assert.Empty(UiDriver.Descendants<LoginView>(window));
        });
    }

    private static bool HasNotification(Window window, string message) =>
        UiDriver.Descendants<NotificationHost>(window)
            .SelectMany(host => UiDriver.Descendants<TextBlock>(host))
            .Any(text => text.Text == message && text.IsEffectivelyVisible);

    private static async Task WaitForLoginAsync(Window window) =>
        await UiDriver.WaitForAsync(
            window,
            () => UiDriver.Descendants<LoginView>(window).Any(),
            "the login page");

    private static async Task WaitForWorkspaceAsync(Window window) =>
        await UiDriver.WaitForAsync(
            window,
            () => UiDriver.Descendants<ClipboardView>(window).Any(),
            "the clipboard workspace");

    private static async Task RegisterAsync(Window window, string email)
    {
        await WaitForLoginAsync(window);

        if (UiDriver.TryButton(window, "No account? Sign up") is { } toggle)
        {
            UiDriver.Click(window, toggle);
            await UiDriver.WaitForAsync(
                window,
                () => UiDriver.TryButton(window, "Sign up") is not null,
                "registration mode");
        }

        UiDriver.SetText(window, UiDriver.TextBox(window, "Email"), email);
        UiDriver.SetText(window, UiDriver.TextBox(window, "Password"), DesktopSession.Password);
        UiDriver.Click(window, UiDriver.Button(window, "Sign up"));

        await WaitForWorkspaceAsync(window);
    }

    private static async Task CreateClipAsync(Window window, string content)
    {
        var view = UiDriver.Descendants<ClipboardView>(window).Single();
        var input = view.FindControl<TextBox>("ClipInput")
            ?? throw new InvalidOperationException("ClipInput was not found.");

        UiDriver.SetText(window, input, content);
        UiDriver.PressEnter(window, input);

        await UiDriver.WaitForAsync(window, () => HasVisibleText(window, content), $"clip '{content}' in the list");
    }

    private static bool HasVisibleText(Window window, string content) =>
        UiDriver.Descendants<TextBlock>(window).Any(text => text.Text == content && text.IsEffectivelyVisible);

    private static Border ClipItem(Window window, string content)
    {
        var text = UiDriver.Descendants<TextBlock>(window)
            .First(block => block.Text == content && block.IsEffectivelyVisible);

        return text.FindAncestorOfType<Border>()
            ?? throw new InvalidOperationException($"The clip '{content}' is not hosted in a Border.");
    }

    private static async Task WaitForFileContentAsync(string path, string expected)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(15);

        while (DateTime.UtcNow < deadline)
        {
            if (File.Exists(path) && (await File.ReadAllTextAsync(path)).Trim() == expected)
            {
                return;
            }

            await Task.Delay(50);
        }

        throw new TimeoutException($"Timed out waiting for '{path}' to contain '{expected}'.");
    }

    private static string NewEmail() => $"e2e-{Guid.NewGuid():N}@example.com";
}
