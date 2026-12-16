using System.Collections.ObjectModel;

namespace IrCapture.Core.Parsing;

/// <summary>
/// One protocol decode of one IR frame, as reported by ESPHome's remote_receiver.
/// Two frames are equal when the protocol and every parameter are equal (a Pronto code compares by its shape).
/// </summary>
public sealed class DecodedFrame : IEquatable<DecodedFrame>
{
    public DecodedFrame(string protocol, IEnumerable<KeyValuePair<string, string>> parameters)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(protocol);
        ArgumentNullException.ThrowIfNull(parameters);

        Protocol = protocol.Trim();

        var sorted = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var pair in parameters)
        {
            sorted[pair.Key.Trim().ToLowerInvariant()] = NormalizeValue(pair.Value);
        }

        Parameters = new ReadOnlyDictionary<string, string>(sorted);
        Key = BuildKey(Protocol, sorted);
    }

    /// <summary>Protocol name as ESPHome printed it, e.g. "NEC".</summary>
    public string Protocol { get; }

    /// <summary>Lower-case parameter names mapped to values, e.g. address -> 0xD26C.</summary>
    public IReadOnlyDictionary<string, string> Parameters { get; }

    /// <summary>Canonical text used for equality: protocol plus sorted parameters.</summary>
    public string Key { get; }

    public bool Equals(DecodedFrame? other) => other is not null && Key == other.Key;

    public override bool Equals(object? obj) => Equals(obj as DecodedFrame);

    public override int GetHashCode() => Key.GetHashCode();

    public override string ToString() =>
        Protocol + " " + string.Join(", ", Parameters.Select(p => p.Key + "=" + p.Value));

    private static string BuildKey(string protocol, SortedDictionary<string, string> sorted)
    {
        // A Pronto code is raw timing, which differs by a cycle or two from press to press. Its identity is its
        // shape (see ProntoCode.Signature), so two presses of one button are the same code.
        if (protocol.Equals("Pronto", StringComparison.OrdinalIgnoreCase) &&
            sorted.Count == 1 && sorted.TryGetValue("data", out var data) &&
            ProntoCode.TryParse(data, out var code) && code is not null)
        {
            return "PRONTO|" + code.Signature();
        }

        return protocol.ToUpperInvariant() + "|" + string.Join("|", sorted.Select(p => p.Key + "=" + p.Value));
    }

    private static string NormalizeValue(string value)
    {
        var v = value.Trim();
        return v.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            ? "0x" + v[2..].ToUpperInvariant()
            : v;
    }
}
