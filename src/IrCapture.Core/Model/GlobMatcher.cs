using System.Text.RegularExpressions;

namespace IrCapture.Core.Model;

/// <summary>Case-insensitive name matching with * (any text) and ? (any one character).</summary>
public static class GlobMatcher
{
    public static Func<string, bool> Compile(string pattern)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        var expression = "^" + Regex.Escape(pattern).Replace("\\*", ".*").Replace("\\?", ".") + "$";
        var regex = new Regex(expression, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline);
        return regex.IsMatch;
    }
}
