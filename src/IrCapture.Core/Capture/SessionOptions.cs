namespace IrCapture.Core.Capture;

/// <summary>The few settings the capture state machine needs.</summary>
public sealed record SessionOptions(
    TimeSpan PressGap,
    int RequiredPresses,
    IReadOnlyList<string> ProtocolPreference)
{
    public static SessionOptions Default { get; } = new(
        TimeSpan.FromMilliseconds(200),
        3,
        new[] { "NEC", "Onkyo", "Samsung", "Sony", "RC5", "RC6", "Panasonic", "LG", "JVC" });
}
