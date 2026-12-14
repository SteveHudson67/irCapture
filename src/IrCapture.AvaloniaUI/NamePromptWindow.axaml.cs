using Avalonia.Controls;
using Avalonia.Interactivity;

namespace IrCapture.AvaloniaUI;

public partial class NamePromptWindow : Window
{
    public NamePromptWindow()
    {
        InitializeComponent();
        Opened += (_, _) =>
        {
            NameBox.Focus();
            NameBox.SelectAll();
        };
    }

    private void OnOk(object? sender, RoutedEventArgs e) => Close(true);

    private void OnDiscard(object? sender, RoutedEventArgs e) => Close(false);
}
