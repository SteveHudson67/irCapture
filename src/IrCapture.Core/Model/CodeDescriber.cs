using System.Globalization;
using IrCapture.Core.Parsing;

namespace IrCapture.Core.Model;

/// <summary>
/// A code in two forms. <see cref="Text"/> is what people and online databases use (for Sony a device number and a
/// decimal command, for NEC irdb's device, subdevice and function). <see cref="Raw"/> is ESPHome's own parameters,
/// exactly as they appear in the YAML. <see cref="Tooltip"/> is the raw text plus the decoded numbers in hex.
/// A code that cannot be decoded shows its raw parameters as <see cref="Text"/>.
/// </summary>
public sealed record CodeDescription(string Text, string Raw, string Tooltip, bool IsDecoded);

public static class CodeDescriber
{
    public static CodeDescription Describe(ButtonCode button)
    {
        ArgumentNullException.ThrowIfNull(button);
        return Describe(button.Protocol, button.Parameters);
    }

    public static CodeDescription Describe(DecodedFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        return Describe(frame.Protocol, frame.Parameters);
    }

    public static CodeDescription Describe(string protocol, IEnumerable<KeyValuePair<string, string>> parameters)
    {
        ArgumentNullException.ThrowIfNull(parameters);

        var list = parameters.ToList();
        var raw = string.Join("   ", list.Select(p => p.Key + " " + p.Value));

        var decoded = TryDecode(protocol, list, out var text, out var hexLine);
        if (!decoded)
        {
            return new CodeDescription(raw, raw, raw, false);
        }

        return new CodeDescription(text, raw, raw + Environment.NewLine + hexLine, true);
    }

    private static bool TryDecode(string protocol, List<KeyValuePair<string, string>> parameters, out string text, out string hexLine)
    {
        text = string.Empty;
        hexLine = string.Empty;

        if (string.Equals(protocol, "Sony", StringComparison.OrdinalIgnoreCase))
        {
            if (!TryHex(parameters, "data", out var data) || !TryNumber(parameters, "nbits", out var bits))
            {
                return false;
            }

            if (bits is not (12 or 15 or 20) || data >> bits != 0)
            {
                return false;
            }

            var (command, address, extended) = ManualCodes.DecodeSony(data, bits);
            text = $"Sony {bits}-bit, address {address}, command {command}";
            hexLine = $"command 0x{command:X2}, address 0x{address:X2}";
            if (bits == 20)
            {
                text += $", extended {extended}";
                hexLine += $", extended 0x{extended:X2}";
            }

            return true;
        }

        if (string.Equals(protocol, "Pronto", StringComparison.OrdinalIgnoreCase))
        {
            if (Find(parameters, "data") is not { } data || !ProntoCode.TryParse(data, out var pronto) || pronto is null)
            {
                return false;
            }

            text = "Pronto " + pronto.Summary;
            hexLine = $"raw timing, {pronto.Words.Count - ProntoCode.HeaderWords} timing words";
            return true;
        }

        if (string.Equals(protocol, "NEC", StringComparison.OrdinalIgnoreCase))
        {
            if (!TryHex(parameters, "address", out var address) || !TryHex(parameters, "command", out var command))
            {
                return false;
            }

            if (address > 0xFFFF || command > 0xFFFF)
            {
                return false;
            }

            // irdb's numbers. ESPHome address = (subdevice << 8) | device; command = ((function ^ 0xFF) << 8) | function.
            var device = (int)(address & 0xFF);
            var subdevice = (int)(address >> 8);
            var function = (int)(command & 0xFF);
            if ((int)(command >> 8) != (function ^ 0xFF))
            {
                return false;   // not the standard layout, so the three numbers would mislead
            }

            text = subdevice == (device ^ 0xFF)
                ? $"NEC device {device}, function {function}"
                : $"NEC device {device}, subdevice {subdevice}, function {function}";
            hexLine = $"device 0x{device:X2}, subdevice 0x{subdevice:X2}, function 0x{function:X2}";
            return true;
        }

        return false;
    }

    private static bool TryHex(List<KeyValuePair<string, string>> parameters, string key, out uint value)
    {
        value = 0;
        var text = Find(parameters, key);
        if (text is null)
        {
            return false;
        }

        text = text.Trim();
        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            text = text[2..];
        }

        return uint.TryParse(text, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out value);
    }

    private static bool TryNumber(List<KeyValuePair<string, string>> parameters, string key, out int value)
    {
        value = 0;
        var text = Find(parameters, key);
        return text is not null && int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out value);
    }

    private static string? Find(List<KeyValuePair<string, string>> parameters, string key)
    {
        foreach (var pair in parameters)
        {
            if (string.Equals(pair.Key, key, StringComparison.OrdinalIgnoreCase))
            {
                return pair.Value;
            }
        }

        return null;
    }
}
