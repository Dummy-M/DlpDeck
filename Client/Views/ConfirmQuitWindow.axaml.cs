using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Client.Views;

// ShowDialog<bool>: true = quit. Closing it with the X returns false, so the download keeps going.
public partial class ConfirmQuitWindow : Window
{
    public ConfirmQuitWindow()
    {
        InitializeComponent();
    }

    private void OnQuit(object? sender, RoutedEventArgs e) => Close(true);

    private void OnKeep(object? sender, RoutedEventArgs e) => Close(false);
}
