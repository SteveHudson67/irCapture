using IrCapture.Core.Model;

namespace IrCapture.ViewModels;

/// <summary>
/// One row of the buttons table. Name, Disabled by default, Category and Notes can be edited; changes made by the
/// person raise <see cref="Edited"/>, changes loaded from the session do not.
/// </summary>
public sealed class ButtonRow : ObservableObject
{
    /// <summary>What the Category drop-down offers: blank, Config, Diagnostic.</summary>
    public static IReadOnlyList<string> CategoryChoices { get; } = new[] { string.Empty, "Config", "Diagnostic" };

    private string _name = string.Empty;
    private bool _disabledByDefault;
    private string _category = string.Empty;
    private string _protocol = string.Empty;
    private string _codeText = string.Empty;
    private string _codeTooltip = string.Empty;
    private string _notes = string.Empty;
    private string _source = string.Empty;
    private bool _loading;

    /// <summary>Raised when the person changes an editable cell. The argument is "Name", "DisabledByDefault", "Category" or "Notes".</summary>
    public event Action<ButtonRow, string>? Edited;

    /// <summary>The name the session knows this button by. <see cref="Name"/> differs while an edit is being applied.</summary>
    public string CommittedName { get; private set; } = string.Empty;

    public string Name
    {
        get => _name;
        set
        {
            if (SetProperty(ref _name, value ?? string.Empty))
            {
                RaiseEdited("Name");
            }
        }
    }

    public bool DisabledByDefault
    {
        get => _disabledByDefault;
        set
        {
            if (SetProperty(ref _disabledByDefault, value))
            {
                RaiseEdited("DisabledByDefault");
            }
        }
    }

    public string Category
    {
        get => _category;
        set
        {
            if (SetProperty(ref _category, value ?? string.Empty))
            {
                RaiseEdited("Category");
            }
        }
    }

    public string Notes
    {
        get => _notes;
        set
        {
            if (SetProperty(ref _notes, value ?? string.Empty))
            {
                RaiseEdited("Notes");
            }
        }
    }

    public string Protocol => _protocol;

    /// <summary>The decoded code, such as "Sony 12-bit, address 1, command 17".</summary>
    public string CodeText => _codeText;

    /// <summary>ESPHome's raw data plus the decoded numbers in hex. Shown as a tooltip.</summary>
    public string CodeTooltip => _codeTooltip;

    /// <summary>"Captured" or "Manual".</summary>
    public string Source => _source;

    public static string CategoryDisplay(string? category) => category switch
    {
        EntityCategories.Config => "Config",
        EntityCategories.Diagnostic => "Diagnostic",
        _ => string.Empty,
    };

    /// <summary>Records the name the session knows this row by. Set before a rename is applied, so the refresh that follows finds this row.</summary>
    internal void SetCommittedName(string name) => CommittedName = name;

    /// <summary>Puts the name back after the session refused a rename.</summary>
    public void RevertName()
    {
        _loading = true;
        try
        {
            Name = CommittedName;
        }
        finally
        {
            _loading = false;
        }
    }

    /// <summary>Fills the row from the session's button without raising <see cref="Edited"/>.</summary>
    public void Load(ButtonCode button)
    {
        _loading = true;
        try
        {
            CommittedName = button.Name;
            Name = button.Name;
            DisabledByDefault = button.DisabledByDefault;
            Category = CategoryDisplay(button.Category);
            Notes = button.Notes ?? string.Empty;

            var code = CodeDescriber.Describe(button);
            SetProperty(ref _protocol, button.Protocol, nameof(Protocol));
            SetProperty(ref _codeText, code.Text, nameof(CodeText));
            SetProperty(ref _codeTooltip, code.Tooltip, nameof(CodeTooltip));
            SetProperty(ref _source, button.Manual ? "Manual" : "Captured", nameof(Source));
        }
        finally
        {
            _loading = false;
        }
    }

    private void RaiseEdited(string property)
    {
        if (!_loading)
        {
            Edited?.Invoke(this, property);
        }
    }
}
