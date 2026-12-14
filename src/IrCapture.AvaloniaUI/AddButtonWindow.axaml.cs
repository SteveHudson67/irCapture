using Avalonia.Controls;
using Avalonia.Interactivity;
using IrCapture.ViewModels;

namespace IrCapture.AvaloniaUI;

public partial class AddButtonWindow : Window
{
    public AddButtonWindow()
    {
        InitializeComponent();
        Opened += (_, _) => NameBox.Focus();
    }

    /// <summary>Stays open, with the reason shown in red, until the button can actually be added.</summary>
    private void OnAdd(object? sender, RoutedEventArgs e)
    {
        if ((DataContext as AddButtonViewModel)?.TryAccept() == true)
        {
            Close(true);
        }
    }

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(false);
}
