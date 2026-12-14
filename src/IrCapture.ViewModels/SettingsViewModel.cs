using IrCapture.Core.Settings;

namespace IrCapture.ViewModels;

/// <summary>The settings dialog. Values are edited freely and clamped into range by <see cref="Build"/>.</summary>
public sealed class SettingsViewModel : ObservableObject
{
    private int _pressGapMs;
    private int _requiredPresses;
    private int _baudRate;
    private int _yamlBaseIndent;
    private int _yamlIndentSize;
    private bool _yamlIncludeComments;
    private string _protocolPreference = string.Empty;

    public SettingsViewModel(AppSettings current)
    {
        ArgumentNullException.ThrowIfNull(current);
        Load(current);
    }

    public int PressGapMs { get => _pressGapMs; set => SetProperty(ref _pressGapMs, value); }

    public int RequiredPresses { get => _requiredPresses; set => SetProperty(ref _requiredPresses, value); }

    public int BaudRate { get => _baudRate; set => SetProperty(ref _baudRate, value); }

    public int YamlBaseIndent { get => _yamlBaseIndent; set => SetProperty(ref _yamlBaseIndent, value); }

    public int YamlIndentSize { get => _yamlIndentSize; set => SetProperty(ref _yamlIndentSize, value); }

    public bool YamlIncludeComments { get => _yamlIncludeComments; set => SetProperty(ref _yamlIncludeComments, value); }

    /// <summary>Protocols in preferred order, separated by commas.</summary>
    public string ProtocolPreference { get => _protocolPreference; set => SetProperty(ref _protocolPreference, value ?? string.Empty); }

    public void ResetToDefaults() => Load(new AppSettings());

    /// <summary>The edited settings, clamped. The per-user "last project" and "last port" are carried over from <paramref name="current"/>.</summary>
    public AppSettings Build(AppSettings current) => new AppSettings
    {
        PressGapMs = PressGapMs,
        RequiredPresses = RequiredPresses,
        BaudRate = Math.Clamp(BaudRate, 300, 3_000_000),
        YamlBaseIndent = YamlBaseIndent,
        YamlIndentSize = YamlIndentSize,
        YamlIncludeComments = YamlIncludeComments,
        ProtocolPreference = ProtocolPreference
            .Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList(),
        LastProjectPath = current.LastProjectPath,
        LastPortName = current.LastPortName,
    }.Normalize();

    private void Load(AppSettings s)
    {
        PressGapMs = Math.Clamp(s.PressGapMs, 20, 2000);
        RequiredPresses = Math.Clamp(s.RequiredPresses, 1, 10);
        BaudRate = Math.Clamp(s.BaudRate, 300, 3_000_000);
        YamlBaseIndent = Math.Clamp(s.YamlBaseIndent, 0, 16);
        YamlIndentSize = Math.Clamp(s.YamlIndentSize, 1, 8);
        YamlIncludeComments = s.YamlIncludeComments;
        ProtocolPreference = string.Join(", ", s.ProtocolPreference);
    }
}
