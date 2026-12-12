using System.Text.RegularExpressions;

namespace IrCapture.Core.Model;

/// <summary>A repeat setting typed as text, such as "4x28" (4 sends, 28 ms apart), "4" or "off".</summary>
public sealed record RepeatSpec(int Times, int? WaitMs)
{
    private static readonly Regex Pattern = new(@"^\s*(\d{1,2})\s*(?:[x×]\s*(\d{1,4})\s*(?:ms)?)?\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static bool TryParse(string? text, out RepeatSpec? spec)
    {
        spec = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var trimmed = text.Trim();
        if (trimmed.Equals("off", StringComparison.OrdinalIgnoreCase) || trimmed.Equals("none", StringComparison.OrdinalIgnoreCase))
        {
            spec = new RepeatSpec(1, null);
            return true;
        }

        var match = Pattern.Match(trimmed);
        if (!match.Success)
        {
            return false;
        }

        var times = int.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        if (times < 1 || times > 20)
        {
            return false;
        }

        int? wait = null;
        if (match.Groups[2].Success)
        {
            wait = int.Parse(match.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture);
        }

        spec = new RepeatSpec(times, wait);
        return true;
    }
}
