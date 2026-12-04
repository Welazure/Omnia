using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Omnia.E2E.Tests.Infrastructure;

/// <summary>
/// Drives the real visual tree with pointer and keyboard input, and polls visible state instead of
/// sleeping for fixed durations.
/// </summary>
internal static class UiDriver
{
    public static IEnumerable<T> Descendants<T>(Visual root) where T : Visual =>
        root.GetVisualDescendants().OfType<T>();

    public static T? Find<T>(Visual root, Func<T, bool> predicate) where T : Visual =>
        root.GetVisualDescendants().OfType<T>().FirstOrDefault(predicate);

    public static Button Button(Window window, string content) =>
        Find<Button>(window, button => button.Content as string == content)
        ?? throw new InvalidOperationException($"No button with content '{content}' is visible.");

    public static Button? TryButton(Window window, string content) =>
        Find<Button>(window, button => button.Content as string == content);

    public static TextBox TextBox(Window window, string placeholder) =>
        Find<TextBox>(window, box => box.PlaceholderText == placeholder)
        ?? throw new InvalidOperationException($"No text box with placeholder '{placeholder}' is visible.");

    public static ToggleSwitch ToggleSwitch(Window window) =>
        Find<ToggleSwitch>(window, _ => true)
        ?? throw new InvalidOperationException("No toggle switch is visible.");

    public static void Pump(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
    }

    public static async Task WaitForAsync(
        Window window,
        Func<bool> condition,
        string description,
        TimeSpan? timeout = null)
    {
        var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(20));

        while (DateTime.UtcNow < deadline)
        {
            Pump(window);

            if (condition())
            {
                return;
            }

            await Task.Delay(50);
        }

        Pump(window);
        throw new TimeoutException($"Timed out waiting for {description}.");
    }

    public static void SetText(Window window, TextBox box, string value)
    {
        box.Text = value;
        Pump(window);
    }

    public static void Click(Window window, Control control)
    {
        Pump(window);

        if (!control.IsEffectivelyEnabled)
        {
            throw new InvalidOperationException($"Control '{control}' is disabled and cannot be clicked.");
        }

        var center = control.TranslatePoint(
            new Point(control.Bounds.Width / 2, control.Bounds.Height / 2),
            window) ?? throw new InvalidOperationException($"Control '{control}' is not attached to the window.");

        window.MouseDown(center, MouseButton.Left);
        window.MouseUp(center, MouseButton.Left);
        Pump(window);
    }

    public static void PressEnter(Window window, Control focusTarget)
    {
        focusTarget.Focus();
        Pump(window);

        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
        window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
        Pump(window);
    }

    /// <summary>
    /// Performs the ClipboardView's swipe-to-delete gesture: press, drag past the 60px threshold,
    /// release. This exercises the pointer handlers in the view rather than the view model command.
    /// </summary>
    public static void SwipeLeft(Window window, Control control, double distance = 120)
    {
        Pump(window);

        var start = control.TranslatePoint(
            new Point(control.Bounds.Width / 2, control.Bounds.Height / 2),
            window) ?? throw new InvalidOperationException($"Control '{control}' is not attached to the window.");

        var middle = start + new Vector(distance / 2, 0);
        var end = start + new Vector(distance, 0);

        window.MouseDown(start, MouseButton.Left);
        window.MouseMove(middle, RawInputModifiers.LeftMouseButton);
        window.MouseMove(end, RawInputModifiers.LeftMouseButton);
        window.MouseUp(end, MouseButton.Left);
        Pump(window);
    }
}
