namespace IrCapture.Core.Model;

/// <summary>The ESPHome entity categories a button can be put in. Null means a normal control.</summary>
public static class EntityCategories
{
    public const string Config = "config";
    public const string Diagnostic = "diagnostic";

    /// <summary>
    /// Accepts "config", "configuration", "diagnostic" (any case) or blank/"none".
    /// Returns false for anything else.
    /// </summary>
    public static bool TryParse(string? text, out string? category)
    {
        category = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            return true;
        }

        switch (text.Trim().ToLowerInvariant())
        {
            case "none":
                return true;
            case "config":
            case "configuration":
                category = Config;
                return true;
            case "diagnostic":
                category = Diagnostic;
                return true;
            default:
                return false;
        }
    }

    /// <summary>Like <see cref="TryParse"/>, but unknown text becomes null.</summary>
    public static string? Normalize(string? text) => TryParse(text, out var category) ? category : null;
}
