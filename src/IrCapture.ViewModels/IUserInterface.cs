using IrCapture.Core.Input;

namespace IrCapture.ViewModels;

/// <summary>
/// Everything the view models need from the windowing toolkit. The Avalonia project implements this with real
/// windows and pickers; the tests implement it with a script. Dialog methods get the dialog's view model and return
/// true when the person accepted it.
/// </summary>
public interface IUserInterface
{
    /// <summary>Runs the action on the UI thread (immediately if already there).</summary>
    void Post(Action action);

    Task<bool> ShowNamePromptAsync(NamePromptViewModel dialog);

    Task<bool> ShowAddButtonAsync(AddButtonViewModel dialog);

    Task<bool> ShowSettingsAsync(SettingsViewModel dialog);

    /// <summary>Choose an existing project file. Null when cancelled.</summary>
    Task<string?> PickProjectToOpenAsync(string? startFolder);

    /// <summary>Choose where a new project file goes. Null when cancelled.</summary>
    Task<string?> PickNewProjectAsync(string? startFolder, string suggestedFileName);

    Task<string?> PickReplayFileAsync();

    Task<bool> ConfirmAsync(string message);

    Task ShowMessageAsync(string message);

    Task SetClipboardTextAsync(string text);

    Task<string?> GetClipboardTextAsync();
}

/// <summary>Creates serial inputs. Kept separate so this project does not depend on the serial-port package.</summary>
public interface IInputSourceFactory
{
    IReadOnlyList<string> GetPortNames();

    IInputSource CreateSerial(string portName, int baudRate);
}
