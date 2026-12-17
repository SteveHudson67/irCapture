using IrCapture.Core.Parsing;

namespace IrCapture.Core.Capture;

public enum SessionMode
{
    /// <summary>Press buttons and see every protocol that decoded, to choose one for the remote.</summary>
    Discovery,

    /// <summary>Capture buttons using the remote's chosen protocol.</summary>
    Capture,
}

public enum CaptureState
{
    /// <summary>Waiting for the first press of a new button.</summary>
    Waiting,

    /// <summary>Counting repeated presses of the same button.</summary>
    Counting,

    /// <summary>The required number of identical presses arrived; waiting for a name.</summary>
    AwaitingName,
}

public enum NoticeLevel
{
    Info,
    Warning,
    Error,
}

public sealed record PressDetectedArgs(Press Press, SessionMode Mode);

public sealed record CountChangedArgs(int Count, int Required, DecodedFrame Frame);

/// <param name="SuggestedName">The name already stored for this code, if any. Pre-fill the prompt with it.</param>
public sealed record NameRequestedArgs(DecodedFrame Frame, string? SuggestedName);

/// <param name="PressesSeen">Presses seen since discovery started.</param>
/// <param name="Tally">For each protocol, the number of presses it decoded on.</param>
/// <param name="CommonProtocols">Protocols that decoded on every press, most preferred first.</param>
public sealed record DiscoveryChangedArgs(
    int PressesSeen,
    IReadOnlyDictionary<string, int> Tally,
    IReadOnlyList<string> CommonProtocols,
    IReadOnlyDictionary<string, int>? Distinct = null);

public sealed record NoticeArgs(NoticeLevel Level, string Message);
