using IrCapture.Core.Capture;
using IrCapture.Core.Export;

namespace IrCapture.Core.Settings;

/// <summary>
/// Per-user options that rarely change. Kept out of the project files so those stay shareable.
/// A front end edits these in a settings dialog (or the console app's settings file).
/// </summary>
public sealed class AppSettings
{
    /// <summary>Silence that ends a press. A held button keeps sending repeat frames closer together than this.</summary>
    public int PressGapMs { get; set; } = 200;

    /// <summary>Identical presses needed before asking for a name.</summary>
    public int RequiredPresses { get; set; } = 3;

    public int BaudRate { get; set; } = 115200;

    public int YamlBaseIndent { get; set; } = 2;

    public int YamlIndentSize { get; set; } = 2;

    public bool YamlIncludeComments { get; set; } = true;

    /// <summary>Order in which protocols are listed when several decode on every press.</summary>
    public List<string> ProtocolPreference { get; set; } = new(SessionOptions.Default.ProtocolPreference);

    /// <summary>Last project file a front end opened. Stored per user, so it never lands in shared project files.</summary>
    public string? LastProjectPath { get; set; }

    /// <summary>Last serial port a front end connected to.</summary>
    public string? LastPortName { get; set; }

    /// <summary>Clamps every value into a sane range. Call after loading or editing.</summary>
    public AppSettings Normalize()
    {
        PressGapMs = Math.Clamp(PressGapMs, 20, 2000);
        RequiredPresses = Math.Clamp(RequiredPresses, 1, 10);
        BaudRate = BaudRate <= 0 ? 115200 : BaudRate;
        YamlBaseIndent = Math.Clamp(YamlBaseIndent, 0, 16);
        YamlIndentSize = Math.Clamp(YamlIndentSize, 1, 8);
        ProtocolPreference ??= new List<string>();
        return this;
    }

    public SessionOptions ToSessionOptions() =>
        new(TimeSpan.FromMilliseconds(PressGapMs), RequiredPresses, ProtocolPreference.ToArray());

    public YamlExportOptions ToYamlOptions() => new()
    {
        BaseIndent = YamlBaseIndent,
        IndentSize = YamlIndentSize,
        IncludeComments = YamlIncludeComments,
    };
}
