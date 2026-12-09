using IrCapture.Core.Parsing;

namespace IrCapture.Core.Model;

/// <summary>A named button and the IR code that sends it. Plain properties so it serializes to JSON as-is.</summary>
public sealed class ButtonCode
{
    public string Name { get; set; } = string.Empty;

    public string Protocol { get; set; } = string.Empty;

    public Dictionary<string, string> Parameters { get; set; } = new();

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
    };
}
