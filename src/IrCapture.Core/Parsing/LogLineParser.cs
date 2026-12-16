using System.Text.RegularExpressions;

namespace IrCapture.Core.Parsing;

/// <summary>
/// Turns one line of ESPHome serial log output into a <see cref="DecodedFrame"/>.
/// Strips the colour escape codes ESP-IDF adds, and accepts comma- or space-separated parameters.
/// Single-line frames only. Multi-line Pronto dumps are put together by <see cref="LogLineReader"/>; Raw dumps are still ignored.
/// </summary>
public static partial class LogLineParser
{
    // Parameters that describe how long the button was held, not which button it is.
    // ESPHome's NEC decoder logs command_repeats, which differs between a quick tap and a longer press.
    private static readonly HashSet<string> IgnoredParameters = new(StringComparer.OrdinalIgnoreCase)
    {
        "command_repeats",
    };

    [GeneratedRegex(@"\x1B\[[0-9;]*[A-Za-z]")]
    private static partial Regex AnsiEscapes();

    [GeneratedRegex(@"Received\s+(?<proto>[A-Za-z0-9_+\-]+):\s*(?<rest>.*)$")]
    private static partial Regex ReceivedLine();

    [GeneratedRegex(@"(?<key>[A-Za-z_][A-Za-z0-9_]*)=(?<val>'[^']*'|[^\s,]+)")]
    private static partial Regex Parameter();

    /// <summary>The line without the colour codes ESP-IDF adds, so the log can be shown or parsed as plain text.</summary>
    public static string StripEscapes(string? line) => line is null ? string.Empty : AnsiEscapes().Replace(line, string.Empty);

    /// <summary>True for parameters that describe how long a button was held, not which button it is.</summary>
    public static bool IsIgnoredParameter(string name) => IgnoredParameters.Contains(name);

    /// <returns>True when the line holds a decoded frame; false for anything else (noise, raw, other log lines).</returns>
    public static bool TryParse(string? line, out DecodedFrame? frame)
    {
        frame = null;
        if (string.IsNullOrWhiteSpace(line))
        {
            return false;
        }

        var clean = AnsiEscapes().Replace(line, string.Empty);
        var match = ReceivedLine().Match(clean);
        if (!match.Success)
        {
            return false;
        }

        var protocol = match.Groups["proto"].Value;
        if (protocol.Equals("Raw", StringComparison.OrdinalIgnoreCase) ||
            protocol.Equals("Pronto", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var parameters = new List<KeyValuePair<string, string>>();
        foreach (Match p in Parameter().Matches(match.Groups["rest"].Value))
        {
            var key = p.Groups["key"].Value;
            if (IgnoredParameters.Contains(key))
            {
                continue;
            }

            parameters.Add(new KeyValuePair<string, string>(key, p.Groups["val"].Value));
        }

        if (parameters.Count == 0)
        {
            return false;
        }

        frame = new DecodedFrame(protocol, parameters);
        return true;
    }
}
