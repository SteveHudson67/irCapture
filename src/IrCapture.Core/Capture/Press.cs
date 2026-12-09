using IrCapture.Core.Parsing;

namespace IrCapture.Core.Capture;

/// <summary>
/// One physical button press: a burst of log lines that ended after a short silence.
/// A held button, or one press decoded by several protocols, is still a single press.
/// </summary>
public sealed class Press
{
    public Press(DateTime startedUtc, DateTime endedUtc, IReadOnlyList<DecodedFrame> frames, int frameCount)
    {
        StartedUtc = startedUtc;
        EndedUtc = endedUtc;
        Frames = frames;
        FrameCount = frameCount;
    }

    public DateTime StartedUtc { get; }

    public DateTime EndedUtc { get; }

    /// <summary>Distinct decodes seen during the press, in arrival order.</summary>
    public IReadOnlyList<DecodedFrame> Frames { get; }

    /// <summary>Total log lines seen, including repeats of the same decode.</summary>
    public int FrameCount { get; }

    public IEnumerable<string> Protocols =>
        Frames.Select(f => f.Protocol).Distinct(StringComparer.OrdinalIgnoreCase);
}
