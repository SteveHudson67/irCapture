using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using IrCapture.ViewModels;

namespace IrCapture.AvaloniaUI;

/// <summary>The view models' window needs, done with Avalonia: dialogs, file pickers, the clipboard.</summary>
internal sealed class AvaloniaUserInterface : IUserInterface
{
    private static readonly FilePickerFileType ProjectFiles = new("Remote project (*.json)") { Patterns = new[] { "*.json" } };
    private static readonly FilePickerFileType TextFiles = new("Text files (*.txt)") { Patterns = new[] { "*.txt" } };
    private static readonly FilePickerFileType AllFiles = new("All files") { Patterns = new[] { "*" } };

    private readonly Window _owner;

    public AvaloniaUserInterface(Window owner)
    {
        _owner = owner;
    }

    /// <summary>Always queued, never run in place, so a refresh never lands in the middle of a grid edit.</summary>
    public void Post(Action action) => Dispatcher.UIThread.Post(action);

    public Task<bool> ShowNamePromptAsync(NamePromptViewModel dialog) =>
        new NamePromptWindow { DataContext = dialog }.ShowDialog<bool>(_owner);

    public Task<bool> ShowAddButtonAsync(AddButtonViewModel dialog) =>
        new AddButtonWindow { DataContext = dialog }.ShowDialog<bool>(_owner);

    public Task<bool> ShowSettingsAsync(SettingsViewModel dialog) =>
        new SettingsWindow { DataContext = dialog }.ShowDialog<bool>(_owner);

    public async Task<string?> PickProjectToOpenAsync(string? startFolder)
    {
        var files = await _owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Open a remote project",
            AllowMultiple = false,
            FileTypeFilter = new[] { ProjectFiles },
        });

        return files.Count == 0 ? null : files[0].TryGetLocalPath();
    }

    public async Task<string?> PickNewProjectAsync(string? startFolder, string suggestedFileName)
    {
        var file = await _owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Create a remote project",
            SuggestedFileName = suggestedFileName,
            DefaultExtension = "json",
            FileTypeChoices = new[] { ProjectFiles },
        });

        return file?.TryGetLocalPath();
    }

    public async Task<string?> PickReplayFileAsync()
    {
        var files = await _owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Choose a replay file",
            AllowMultiple = false,
            FileTypeFilter = new[] { TextFiles, AllFiles },
        });

        return files.Count == 0 ? null : files[0].TryGetLocalPath();
    }

    public Task<bool> ConfirmAsync(string message) =>
        new MessageWindow(message, askYesNo: true).ShowDialog<bool>(_owner);

    public Task ShowMessageAsync(string message) =>
        new MessageWindow(message, askYesNo: false).ShowDialog<bool>(_owner);

    public async Task SetClipboardTextAsync(string text)
    {
        var clipboard = TopLevel.GetTopLevel(_owner)?.Clipboard;
        if (clipboard is not null)
        {
            await clipboard.SetTextAsync(text);
        }
    }

    public async Task<string?> GetClipboardTextAsync()
    {
        var clipboard = TopLevel.GetTopLevel(_owner)?.Clipboard;
        return clipboard is null ? null : await clipboard.TryGetTextAsync();
    }
}
