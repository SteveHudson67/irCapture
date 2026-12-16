using System.Text;
using IrCapture.Core.Model;

namespace IrCapture.Core.Export;

public sealed class YamlExportOptions
{
    /// <summary>Spaces before each "- platform: template". 2 pastes correctly under a top-level "button:" key.</summary>
    public int BaseIndent { get; set; } = 2;

    /// <summary>Spaces per nesting level below the list item.</summary>
    public int IndentSize { get; set; } = 2;

    public bool IncludeComments { get; set; } = true;
}

/// <summary>
/// Builds the paste-ready YAML: list entries only, to go under an existing "button:" section.
/// Output is deterministic (sorted by name, no timestamps, "\n" line endings) so it diffs cleanly.
/// </summary>
public static class YamlExporter
{
    private static readonly string[] PreferredParameterOrder = { "address", "command", "data", "nbits" };

    public static string Export(RemoteProject project, YamlExportOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(project);
        options ??= new YamlExportOptions();

        var baseIndent = Math.Max(0, options.BaseIndent);
        var step = Math.Max(1, options.IndentSize);

        var itemPad = new string(' ', baseIndent);                       // "- platform: template"
        var keyPad = new string(' ', baseIndent + 2);                     // aligned under "platform"
        var actionDashPad = new string(' ', baseIndent + 2 + step);       // "- remote_transmitter...."
        var parameterPad = new string(' ', baseIndent + 2 + step + 2 + step);
        var repeatPad = new string(' ', baseIndent + 2 + step + 2 + step + step);

        var deviceId = DeviceIdRules.Clean(project.DeviceId);
        var sb = new StringBuilder();

        if (options.IncludeComments)
        {
            sb.Append(itemPad).Append("# IrCapture - remote: ").Append(OneLine(project.Name)).Append('\n');
            sb.Append(itemPad).Append("# Paste these entries under the existing \"button:\" section.\n");
            if (deviceId is not null)
            {
                sb.Append(itemPad).Append("# Buttons below use device_id: ").Append(deviceId)
                    .Append(" - declare it under esphome: devices: in your device config.\n");
            }
        }

        var buttons = project.Buttons
            .OrderBy(b => b.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(b => b.Name, StringComparer.Ordinal);

        foreach (var button in buttons)
        {
            sb.Append(itemPad).Append("- platform: template\n");
            sb.Append(keyPad).Append("name: ").Append(Quote(button.Name)).Append('\n');
            if (deviceId is not null)
            {
                sb.Append(keyPad).Append("device_id: ").Append(deviceId).Append('\n');
            }

            if (button.DisabledByDefault)
            {
                sb.Append(keyPad).Append("disabled_by_default: true\n");
            }

            var category = EntityCategories.Normalize(button.Category);
            if (category is not null)
            {
                sb.Append(keyPad).Append("entity_category: ").Append(category).Append('\n');
            }

            sb.Append(keyPad).Append("on_press:\n");
            sb.Append(actionDashPad).Append("- ").Append(ProtocolMap.ActionName(button.Protocol)).Append(":\n");

            foreach (var (name, value) in OrderedParameters(button))
            {
                sb.Append(parameterPad).Append(name).Append(": ").Append(NeedsQuotes(value) ? Quote(value) : value).Append('\n');
            }

            if (project.RepeatTimes > 1)
            {
                sb.Append(parameterPad).Append("repeat:\n");
                sb.Append(repeatPad).Append("times: ").Append(project.RepeatTimes).Append('\n');
                sb.Append(repeatPad).Append("wait_time: ").Append(Math.Max(0, project.RepeatWaitMs)).Append("ms\n");
            }
        }

        return sb.ToString();
    }

    private static IEnumerable<(string Name, string Value)> OrderedParameters(ButtonCode button) =>
        button.Parameters
            .Select(p => (Name: ProtocolMap.MapParameter(button.Protocol, p.Key), Value: p.Value))
            .OrderBy(p =>
            {
                var index = Array.IndexOf(PreferredParameterOrder, p.Name);
                return index < 0 ? int.MaxValue : index;
            })
            .ThenBy(p => p.Name, StringComparer.Ordinal);

    // Numbers and words go in as they are; anything with a space (such as a Pronto code) must be quoted.
    private static bool NeedsQuotes(string value) =>
        value.Any(char.IsWhiteSpace) || value.Contains('#') || value.Contains(": ", StringComparison.Ordinal);

    private static string OneLine(string text) =>
        new string(text.Select(c => char.IsControl(c) ? ' ' : c).ToArray());

    private static string Quote(string text)
    {
        var sb = new StringBuilder("\"");
        foreach (var c in text)
        {
            if (c == '\\')
            {
                sb.Append("\\\\");
            }
            else if (c == '"')
            {
                sb.Append("\\\"");
            }
            else if (char.IsControl(c))
            {
                sb.Append(' ');
            }
            else
            {
                sb.Append(c);
            }
        }

        return sb.Append('"').ToString();
    }
}
