namespace IrCapture.ViewModels;

/// <summary>The "Name this button" prompt shown after a button has been pressed enough times.</summary>
public sealed class NamePromptViewModel : ObservableObject
{
    private string _name;
    private bool _disabledByDefault;

    /// <param name="codeText">The captured code, already formatted for display.</param>
    /// <param name="suggestedName">The name already stored for this code, or null for a new one.</param>
    /// <param name="disabledByDefault">The starting state of the "Disabled by default" box.</param>
    public NamePromptViewModel(string codeText, string? suggestedName, int pressCount, bool disabledByDefault = false)
    {
        InfoText = $"Captured after {pressCount} identical presses:{Environment.NewLine}{codeText}";
        PromptText = suggestedName is null
            ? "Button name:"
            : "This code already has a name. Keep it to redo the capture, or type a new name to rename it:";
        _name = suggestedName ?? string.Empty;
        _disabledByDefault = disabledByDefault;
    }

    public string Title => "Name this button";

    public string InfoText { get; }

    public string PromptText { get; }

    public string Name
    {
        get => _name;
        set
        {
            if (SetProperty(ref _name, value ?? string.Empty))
            {
                OnPropertyChanged(nameof(CanAccept));
            }
        }
    }

    public bool DisabledByDefault
    {
        get => _disabledByDefault;
        set => SetProperty(ref _disabledByDefault, value);
    }

    public bool CanAccept => !string.IsNullOrWhiteSpace(_name);

    /// <summary>The name with surrounding spaces removed.</summary>
    public string ButtonName => _name.Trim();
}
