using Avalonia.Controls;
using Avalonia.Interactivity;

namespace IrCapture.AvaloniaUI;

/// <summary>A plain message (OK) or a yes/no question. The dialog result is true for OK / Yes.</summary>
public partial class MessageWindow : Window
{
    public MessageWindow()
        : this(string.Empty, askYesNo: false)
    {
    }

    public MessageWindow(string message, bool askYesNo)
    {
        InitializeComponent();
        MessageText.Text = message;

        if (askYesNo)
        {
            YesButton.Content = "Yes";
            NoButton.Content = "No";
        }
        else
        {
            NoButton.IsVisible = false;
        }
    }

    private void OnYes(object? sender, RoutedEventArgs e) => Close(true);

    private void OnNo(object? sender, RoutedEventArgs e) => Close(false);
}
