using System.Text.RegularExpressions;

namespace IrCapture.Core.Capture;

internal static class NameRules
{
    private const int MaxLength = 100;

    /// <summary>Trims, replaces control characters with spaces, collapses runs of whitespace. Null if nothing is left.</summary>
    public static string? Clean(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        var noControls = new string(name.Select(c => char.IsControl(c) ? ' ' : c).ToArray());
        var cleaned = Regex.Replace(noControls, @"\s+", " ").Trim();
        if (cleaned.Length == 0)
        {
            return null;
        }

        return cleaned.Length > MaxLength ? cleaned[..MaxLength].TrimEnd() : cleaned;
    }
}
