using System.Text;
using System.Text.RegularExpressions;

namespace IrCapture.Core.Model;

/// <summary>ESPHome ids must look like identifiers: letters, digits and underscores, not starting with a digit.</summary>
public static class DeviceIdRules
{
    /// <summary>Lower-cases, replaces anything else with an underscore, and returns null when nothing usable is left.</summary>
    public static string? Clean(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var sb = new StringBuilder();
        foreach (var c in text.Trim().ToLowerInvariant())
        {
            sb.Append(c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '_' ? c : '_');
        }

        var cleaned = Regex.Replace(sb.ToString(), "_+", "_").Trim('_');
        if (cleaned.Length == 0)
        {
            return null;
        }

        return char.IsDigit(cleaned[0]) ? "d_" + cleaned : cleaned;
    }
}
