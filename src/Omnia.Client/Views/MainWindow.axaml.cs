using Avalonia.Controls;

namespace Omnia.Client.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();

        // Focus loss is the desktop equivalent of backgrounding: hide clips until Hello/fingerprint.
        Deactivated += (_, _) => Omnia.Client.App.Shell?.Lock();
    }
}