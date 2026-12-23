using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Threading;
using IrCapture.Core;
using IrCapture.ViewModels;

namespace IrCapture.AvaloniaUI;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;

    public MainWindow()
    {
        InitializeComponent();
        Title = AppInfo.Title;

        _vm = new MainViewModel(new AvaloniaUserInterface(this), new SerialSourceFactory());
        DataContext = _vm;

        _vm.PropertyChanged += OnViewModelPropertyChanged;
        ButtonGrid.SelectionChanged += OnGridSelectionChanged;

        // Tunnelling, so these keys are seen before the grid's own handling. While a cell is being edited the
        // key comes from its text box, which copies and pastes text on its own, so we leave it alone then.
        ButtonGrid.AddHandler(KeyDownEvent, OnGridKeyDown, RoutingStrategies.Tunnel);

        // Enter in the protocol box does what "Use protocol" does.
        ProtocolBox.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && _vm.UseProtocolCommand.CanExecute(null))
            {
                e.Handled = true;
                _vm.UseProtocolCommand.Execute(null);
            }
        };

        Opened += (_, _) => _vm.Initialize();
        Closing += (_, _) => _vm.Shutdown();
    }

    private void OnExit(object? sender, RoutedEventArgs e) => Close();

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.LogText))
        {
            // Keep the newest log line in view.
            Dispatcher.UIThread.Post(() => LogScroll.ScrollToEnd(), DispatcherPriority.Background);
        }
    }

    private void OnGridSelectionChanged(object? sender, SelectionChangedEventArgs e) =>
        _vm.SetSelection(ButtonGrid.SelectedItems.OfType<ButtonRow>().ToList());

    private async void OnGridKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Source is TextBox)
        {
            return;
        }

        var shortcut = (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0
            && (e.KeyModifiers & (KeyModifiers.Shift | KeyModifiers.Alt)) == 0;

        if (e.Key == Key.Delete && e.KeyModifiers == KeyModifiers.None)
        {
            e.Handled = true;
            if (_vm.DeleteSelectedCommand.CanExecute(null))
            {
                _vm.DeleteSelectedCommand.Execute(null);
            }
        }
        else if (shortcut && e.Key == Key.V)
        {
            // The text goes into the Notes of every selected row.
            e.Handled = true;
            if (_vm.PasteNotesCommand.CanExecute(null))
            {
                _vm.PasteNotesCommand.Execute(null);
            }
        }
        else if (shortcut && e.Key == Key.C)
        {
            // The current cell's text, never the whole row.
            e.Handled = true;
            var text = CurrentCellText();
            if (!string.IsNullOrEmpty(text) && Clipboard is { } clipboard)
            {
                await clipboard.SetTextAsync(text);
            }
        }
    }

    private string? CurrentCellText()
    {
        if (ButtonGrid.SelectedItem is not ButtonRow row)
        {
            return null;
        }

        return ButtonGrid.CurrentColumn?.Header?.ToString() switch
        {
            "Name" => row.Name,
            "Disabled by default" => row.DisabledByDefault.ToString(),
            "Category" => row.Category,
            "Protocol" => row.Protocol,
            "Code" => row.CodeText,
            "Notes" => row.Notes,
            "Source" => row.Source,
            _ => row.Name,
        };
    }
}
