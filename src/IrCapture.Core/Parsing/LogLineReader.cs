using System.Text.RegularExpressions;

namespace IrCapture.Core.Parsing;

/// <summary>
/// Reads the ESPHome serial log one line at a time and returns a frame when one is complete.
/// Most frames are a single line (handled by <see cref="LogLineParser"/>). A Pronto dump is several lines: a
/// "Received Pronto: data=" line, then the code in chunks of words. This reader collects the chunks, checks the
/// code is complete and well formed, normalizes it and returns it as a frame with the protocol "Pronto".
/// </summary>
public sealed partial class LogLineReader
{
    [GeneratedRegex(@"Received\s+Pronto:\s*data=(?<hex>.*)$", RegexOptions.IgnoreCase)]
    private static partial Regex ProntoHeader();

    [GeneratedRegex(@"\[remote\.pronto:\d+\]:\s*(?<hex>[0-9A-Fa-f]{1,4}(?:\s+[0-9A-Fa-f]{1,4})*)\s*$")]
    private static partial Regex ProntoChunk();

    // A dump with only a few pulse pairs is not a button. The usual case is the short repeat code (9 ms + 2 ms)
    // that NEC-style remotes send after the real frame, which is identical for every button.
    private const int MinimumButtonPairs = 8;

    private readonly List<string> _words = new();
    private bool _collecting;

    /// <summary>Forgets any half-read Pronto dump.</summary>
    public void Reset()
    {
        _words.Clear();
        _collecting = false;
    }

    /// <returns>True when this line completed a frame.</returns>
    public bool TryRead(string? line, out DecodedFrame? frame)
    {
        frame = null;
        if (string.IsNullOrWhiteSpace(line))
        {
            return false;
        }

        var clean = LogLineParser.StripEscapes(line);

        var header = ProntoHeader().Match(clean);
        if (header.Success)
        {
            Reset();
            _collecting = true;
            return Add(header.Groups["hex"].Value, out frame);
        }

        if (_collecting)
        {
            var chunk = ProntoChunk().Match(clean);
            if (chunk.Success)
            {
                return Add(chunk.Groups["hex"].Value, out frame);
            }

            Reset();   // some other line arrived first: the dump was cut short, so drop it
        }

        return LogLineParser.TryParse(clean, out frame);
    }

    private bool Add(string text, out DecodedFrame? frame)
    {
        frame = null;
        _words.AddRange(text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (_words.Count < ProntoCode.HeaderWords)
        {
            return false;
        }

        // The header says how many words to expect, so the code is finished on its last chunk.
        if (!ushort.TryParse(_words[2], System.Globalization.NumberStyles.AllowHexSpecifier, null, out var once) ||
            !ushort.TryParse(_words[3], System.Globalization.NumberStyles.AllowHexSpecifier, null, out var repeat))
        {
            Reset();
            return false;
        }

        var expected = ProntoCode.HeaderWords + 2 * (once + repeat);
        if (_words.Count < expected)
        {
            return false;
        }

        var joined = string.Join(" ", _words);
        Reset();

        if (_words.Count > expected || !ProntoCode.TryParse(joined, out var code) || code is null || code.OncePairs + code.RepeatPairs < MinimumButtonPairs)
        {
            return false;
        }

        frame = new DecodedFrame("Pronto", new[] { new KeyValuePair<string, string>("data", code.Normalize().ToString()) });
        return true;
    }
}
