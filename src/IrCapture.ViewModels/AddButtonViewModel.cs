using IrCapture.Core.Model;
using IrCapture.Core.Parsing;

namespace IrCapture.ViewModels;

/// <summary>
/// The "Add a button by hand" dialog: choose a protocol, type the numbers, see the code that will be added.
/// The starting address (or NEC device) comes from the remote's own buttons. A code or name that is already used
/// is reported as you type and cannot be added.
/// </summary>
public sealed class AddButtonViewModel : ObservableObject
{
    public static IReadOnlyList<string> KindChoices { get; } = new[]
    {
        "Sony (command + address)",
        "NEC (irdb numbers: device, subdevice, function)",
        "Other (protocol name + parameters)",
    };

    public static IReadOnlyList<int> SonyBitChoices { get; } = new[] { 12, 15, 20 };

    public static IReadOnlyList<string> CategoryChoices { get; } = new[] { "(none)", "Config", "Diagnostic" };

    private readonly Func<string?, DecodedFrame, string?> _check;
    private readonly ManualDefaultsResult _defaults;

    private string _name = string.Empty;
    private string _notes = string.Empty;
    private bool _disabledByDefault;
    private int _categoryIndex;
    private int _kindIndex;
    private int _sonyCommand;
    private int _sonyAddress = 1;
    private int _sonyBits = 12;
    private int _sonyExtended;
    private int _necDevice;
    private int _necSubdevice;
    private int _necFunction;
    private string _otherProtocol = string.Empty;
    private string _otherParameters = string.Empty;
    private string _previewText = string.Empty;
    private string _previewDetail = string.Empty;
    private bool _previewHasProblem;
    private string _errorText = string.Empty;

    /// <param name="existingButtons">The remote's current buttons. Their address (or NEC device) becomes the starting value.</param>
    /// <param name="check">Says why a button with this name and code cannot be added (or null). Asked while typing and on Add.</param>
    public AddButtonViewModel(IReadOnlyList<ButtonCode> existingButtons, Func<string?, DecodedFrame, string?> check)
    {
        ArgumentNullException.ThrowIfNull(existingButtons);
        _check = check ?? throw new ArgumentNullException(nameof(check));
        _defaults = ManualDefaults.From(existingButtons);

        if (_defaults.SonyAddress is int address && _defaults.SonyBits is int bits)
        {
            _sonyBits = bits;
            _sonyAddress = Math.Min(address, SonyAddressMax);
            SonyHint = $"Address {address} is what this remote's other buttons use. Hidden codes are command numbers, often found by stepping through them.";
        }
        else
        {
            SonyHint = "A TV usually uses address 1. Hidden codes are command numbers, often found by stepping through them.";
        }

        if (_defaults.NecDevice is int device && _defaults.NecSubdevice is int subdevice)
        {
            _necDevice = device;
            _necSubdevice = subdevice;
        }

        if (string.Equals(_defaults.Protocol, "NEC", StringComparison.Ordinal))
        {
            _kindIndex = 1;
        }

        Recalculate();
    }

    // ---- Result (valid after TryAccept returns true) -----------------------------------------------

    public string ButtonName { get; private set; } = string.Empty;

    public DecodedFrame? Frame { get; private set; }

    public string? NotesValue { get; private set; }

    public string? CategoryValue { get; private set; }

    // ---- Inputs ------------------------------------------------------------------------------------

    public string Name { get => _name; set { if (SetProperty(ref _name, value ?? string.Empty)) { Recalculate(); } } }

    public string Notes { get => _notes; set => SetProperty(ref _notes, value ?? string.Empty); }

    public bool DisabledByDefault { get => _disabledByDefault; set => SetProperty(ref _disabledByDefault, value); }

    public int CategoryIndex { get => _categoryIndex; set => SetProperty(ref _categoryIndex, Math.Clamp(value, 0, 2)); }

    public int KindIndex
    {
        get => _kindIndex;
        set
        {
            if (SetProperty(ref _kindIndex, Math.Clamp(value, 0, 2)))
            {
                OnPropertyChanged(nameof(IsSony));
                OnPropertyChanged(nameof(IsNec));
                OnPropertyChanged(nameof(IsOther));
                Recalculate();
            }
        }
    }

    public bool IsSony => _kindIndex == 0;

    public bool IsNec => _kindIndex == 1;

    public bool IsOther => _kindIndex == 2;

    public int SonyCommand { get => _sonyCommand; set { if (SetProperty(ref _sonyCommand, Math.Clamp(value, 0, 127))) { Recalculate(); } } }

    public int SonyAddress { get => _sonyAddress; set { if (SetProperty(ref _sonyAddress, Math.Clamp(value, 0, SonyAddressMax))) { Recalculate(); } } }

    public int SonyBits
    {
        get => _sonyBits;
        set
        {
            var bits = SonyBitChoices.Contains(value) ? value : 12;
            if (SetProperty(ref _sonyBits, bits))
            {
                OnPropertyChanged(nameof(SonyAddressMax));
                OnPropertyChanged(nameof(IsTwentyBit));
                SonyAddress = Math.Min(_sonyAddress, SonyAddressMax);
                Recalculate();
            }
        }
    }

    public int SonyExtended { get => _sonyExtended; set { if (SetProperty(ref _sonyExtended, Math.Clamp(value, 0, 255))) { Recalculate(); } } }

    /// <summary>Addresses are 5 bits in a 12-bit code, 8 bits in a 15-bit code.</summary>
    public int SonyAddressMax => _sonyBits == 15 ? 255 : 31;

    /// <summary>The Extended field only applies to 20-bit codes.</summary>
    public bool IsTwentyBit => _sonyBits == 20;

    public string SonyHint { get; }

    public int NecDevice { get => _necDevice; set { if (SetProperty(ref _necDevice, Math.Clamp(value, 0, 255))) { Recalculate(); } } }

    public int NecSubdevice { get => _necSubdevice; set { if (SetProperty(ref _necSubdevice, Math.Clamp(value, 0, 255))) { Recalculate(); } } }

    public int NecFunction { get => _necFunction; set { if (SetProperty(ref _necFunction, Math.Clamp(value, 0, 255))) { Recalculate(); } } }

    public string OtherProtocol { get => _otherProtocol; set { if (SetProperty(ref _otherProtocol, value ?? string.Empty)) { Recalculate(); } } }

    /// <summary>One key=value per line, such as "data=0x1234".</summary>
    public string OtherParameters { get => _otherParameters; set { if (SetProperty(ref _otherParameters, value ?? string.Empty)) { Recalculate(); } } }

    // ---- Preview -----------------------------------------------------------------------------------

    /// <summary>The decoded code, or what is wrong with the numbers typed so far.</summary>
    public string PreviewText { get => _previewText; private set => SetProperty(ref _previewText, value); }

    /// <summary>ESPHome's raw data, or the reason this button cannot be added (a code or name already in use).</summary>
    public string PreviewDetail { get => _previewDetail; private set => SetProperty(ref _previewDetail, value); }

    /// <summary>True when <see cref="PreviewText"/> or <see cref="PreviewDetail"/> is an error to show in red.</summary>
    public bool PreviewHasProblem { get => _previewHasProblem; private set => SetProperty(ref _previewHasProblem, value); }

    /// <summary>The reason the last <see cref="TryAccept"/> refused.</summary>
    public string ErrorText { get => _errorText; private set => SetProperty(ref _errorText, value); }

    // ---- Actions -----------------------------------------------------------------------------------

    /// <summary>Checks everything and fills in the result. On false, <see cref="ErrorText"/> says why and the dialog stays open.</summary>
    public bool TryAccept()
    {
        ErrorText = string.Empty;

        if (string.IsNullOrWhiteSpace(_name))
        {
            ErrorText = "Enter a name for the button.";
            return false;
        }

        if (!TryBuildFrame(out var frame, out var error) || frame is null)
        {
            ErrorText = error ?? "The code is not valid.";
            return false;
        }

        var problem = _check(_name, frame);
        if (problem is not null)
        {
            ErrorText = problem;
            return false;
        }

        ButtonName = _name.Trim();
        Frame = frame;
        NotesValue = string.IsNullOrWhiteSpace(_notes) ? null : _notes.Trim();
        CategoryValue = _categoryIndex switch
        {
            1 => EntityCategories.Config,
            2 => EntityCategories.Diagnostic,
            _ => null,
        };
        return true;
    }

    public bool TryBuildFrame(out DecodedFrame? frame, out string? error)
    {
        frame = null;
        error = null;

        try
        {
            switch (_kindIndex)
            {
                case 0:
                    frame = ManualCodes.Sony(_sonyCommand, _sonyAddress, _sonyBits, _sonyExtended);
                    return true;

                case 1:
                    frame = ManualCodes.NecFromIrdb(_necDevice, _necSubdevice, _necFunction);
                    return true;

                default:
                    var parameters = new List<KeyValuePair<string, string>>();
                    foreach (var rawLine in _otherParameters.Split('\n'))
                    {
                        var line = rawLine.Trim();
                        if (line.Length == 0)
                        {
                            continue;
                        }

                        var equals = line.IndexOf('=');
                        if (equals <= 0 || equals == line.Length - 1)
                        {
                            error = $"\"{line}\" is not key=value.";
                            return false;
                        }

                        parameters.Add(new KeyValuePair<string, string>(line[..equals].Trim(), line[(equals + 1)..].Trim()));
                    }

                    if (string.IsNullOrWhiteSpace(_otherProtocol))
                    {
                        error = "Enter a protocol name.";
                        return false;
                    }

                    frame = ManualCodes.Generic(_otherProtocol, parameters);
                    return true;
            }
        }
        catch (ArgumentException ex)
        {
            error = ex.Message;
            return false;
        }
    }

    private void Recalculate()
    {
        if (TryBuildFrame(out var frame, out var error) && frame is not null)
        {
            var description = CodeDescriber.Describe(frame);
            PreviewText = description.IsDecoded ? description.Text : frame.Protocol + "   " + description.Text;

            // A blank name is not an error while typing, so a stand-in name is used for that check.
            var problem = _check(string.IsNullOrWhiteSpace(_name) ? "(new button)" : _name, frame);
            PreviewHasProblem = problem is not null;
            PreviewDetail = problem ?? (description.IsDecoded ? frame.Protocol + "   " + description.Raw : string.Empty);
        }
        else
        {
            PreviewText = error ?? string.Empty;
            PreviewDetail = string.Empty;
            PreviewHasProblem = true;
        }
    }
}
