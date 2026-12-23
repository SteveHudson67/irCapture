using System.Reflection;

namespace IrCapture.Core;

/// <summary>The program's name and version, as shown in window titles and by <c>ircapture --version</c>.</summary>
public static class AppInfo
{
    private const int RevisionLength = 7;

    private static readonly (string Version, string Revision) Parts = Split(
        typeof(AppInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion);

    public const string Name = "IrCapture";

    public static string Version => Parts.Version;

    /// <summary>Short source commit, or empty when the build did not record one.</summary>
    public static string Revision => Parts.Revision;

    public static string Title => $"{Name} {Version}";

    public static string VersionWithRevision => Revision.Length == 0 ? Version : $"{Version} ({Revision})";

    /// <summary>Splits "1.2.3-beta.1+0123abc..." into the version and the short commit.</summary>
    public static (string Version, string Revision) Split(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return ("0.0.0-dev", "");
        }

        var plus = raw.IndexOf('+');
        if (plus < 0)
        {
            return (raw.Trim(), "");
        }

        var revision = raw[(plus + 1)..].Trim();
        return (raw[..plus].Trim(), revision.Length > RevisionLength ? revision[..RevisionLength] : revision);
    }
}
