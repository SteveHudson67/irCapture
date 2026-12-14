using Avalonia.Controls;
using Avalonia.Interactivity;
using IrCapture.ViewModels;

namespace IrCapture.AvaloniaUI;

public partial class SettingsWindow : Window
{
    public SettingsWindow()
    {
        InitializeComponent();
    }

    private void OnDefaults(object? sender, RoutedEventArgs e) => (DataContext as SettingsViewModel)?.ResetToDefaults();

    private void OnOk(object? sender, RoutedEventArgs e) => Close(true);

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(false);
}
