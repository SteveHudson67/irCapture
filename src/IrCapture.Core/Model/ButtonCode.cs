using System.Text.Json.Serialization;
using IrCapture.Core.Parsing;

namespace IrCapture.Core.Model;

/// <summary>A named button and the IR code that sends it. Plain properties so it serializes to JSON as-is.</summary>
public sealed class ButtonCode
{
    /// <summary>The text printed on the remote. Home Assistant uses it as the entity name, so it is also the identity.</summary>
    public string Name { get; set; } = string.Empty;

    public string Protocol { get; set; } = string.Empty;

    public Dictionary<string, string> Parameters { get; set; } = new();

    /// <summary>When true, ESPHome creates the entity disabled in Home Assistant ("disabled_by_default").</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool DisabledByDefault { get; set; }

    /// <summary>Null for a normal control, or "config" / "diagnostic" (see <see cref="EntityCategories"/>).</summary>
    public string? Category { get; set; }

    public string? Notes { get; set; }

    /// <summary>True for buttons typed in by hand (hidden codes) rather than captured from a remote.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Manual { get; set; }

    public static ButtonCode FromFrame(string name, DecodedFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        return new ButtonCode
        {
            Name = name,
            Protocol = frame.Protocol,
            Parameters = frame.Parameters.ToDictionary(p => p.Key, p => p.Value),
        };
    }

    public DecodedFrame ToFrame() => new(Protocol, Parameters);

    public bool HasSameCode(DecodedFrame frame) => ToFrame().Equals(frame);

    public ButtonCode Clone() => new()
    {
        Name = Name,
        Protocol = Protocol,
        Parameters = new Dictionary<string, string>(Parameters),
        DisabledByDefault = DisabledByDefault,
        Category = Category,
        Notes = Notes,
        Manual = Manual,
    };
}
