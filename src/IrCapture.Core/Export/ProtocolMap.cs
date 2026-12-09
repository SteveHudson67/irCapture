using System.Text.RegularExpressions;

namespace IrCapture.Core.Export;

/// <summary>
/// Maps a captured protocol to the matching ESPHome remote_transmitter action.
/// The default rule (transmit_ + lower-case protocol name, same parameter names as the log) covers
/// most protocols. Exceptions go in <see cref="ParameterOverrides"/>.
/// TODO: verify each protocol against the ESPHome documentation (listed in ROADMAP.md).
/// </summary>
public static partial class ProtocolMap
{
    // (protocol lower-case, parameter as logged) -> parameter name the transmit action expects.
    private static readonly Dictionary<(string Protocol, string Parameter), string> ParameterOverrides = new()
    {
        // The Pioneer log line prints "rc_code_X"; the transmit action takes rc_code_1 (unverified).
        [("pioneer", "rc_code_x")] = "rc_code_1",
    };

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NonAlphanumeric();

    public static string ActionName(string protocol)
    {
        var id = NonAlphanumeric().Replace(protocol.ToLowerInvariant(), "_").Trim('_');
        return "remote_transmitter.transmit_" + id;
    }

    public static string MapParameter(string protocol, string parameter)
    {
        var key = (protocol.ToLowerInvariant(), parameter.ToLowerInvariant());
        return ParameterOverrides.TryGetValue(key, out var mapped) ? mapped : parameter;
    }
}
