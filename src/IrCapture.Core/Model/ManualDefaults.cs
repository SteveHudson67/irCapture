namespace IrCapture.Core.Model;

/// <summary>
/// What the "Add a button by hand" dialog should start with, taken from the buttons the remote already has.
/// A remote whose captured buttons all use Sony address 3 starts the dialog at address 3. Every value is null
/// when the remote has nothing to learn it from; the dialog then uses its own fallbacks.
/// </summary>
public sealed record ManualDefaultsResult(string? Protocol, int? SonyAddress, int? SonyBits, int? NecDevice, int? NecSubdevice);

public static class ManualDefaults
{
    public static ManualDefaultsResult From(IEnumerable<ButtonCode> buttons)
    {
        ArgumentNullException.ThrowIfNull(buttons);

        var sony = new Dictionary<(int Address, int Bits), int>();
        var nec = new Dictionary<(int Device, int Subdevice), int>();

        foreach (var button in buttons)
        {
            var description = CodeDescriber.Describe(button);
            if (!description.IsDecoded)
            {
                continue;
            }

            if (string.Equals(button.Protocol, "Sony", StringComparison.OrdinalIgnoreCase))
            {
                var bits = int.Parse(button.Parameters.First(p => string.Equals(p.Key, "nbits", StringComparison.OrdinalIgnoreCase)).Value.Trim(), System.Globalization.CultureInfo.InvariantCulture);
                var data = Convert.ToUInt32(StripHex(button.Parameters.First(p => string.Equals(p.Key, "data", StringComparison.OrdinalIgnoreCase)).Value), 16);
                var key = (ManualCodes.DecodeSony(data, bits).Address, bits);
                sony[key] = sony.GetValueOrDefault(key) + 1;
            }
            else if (string.Equals(button.Protocol, "NEC", StringComparison.OrdinalIgnoreCase))
            {
                var address = Convert.ToUInt32(StripHex(button.Parameters.First(p => string.Equals(p.Key, "address", StringComparison.OrdinalIgnoreCase)).Value), 16);
                var key = ((int)(address & 0xFF), (int)(address >> 8));
                nec[key] = nec.GetValueOrDefault(key) + 1;
            }
        }

        var sonyCount = sony.Values.Sum();
        var necCount = nec.Values.Sum();
        if (sonyCount == 0 && necCount == 0)
        {
            return new ManualDefaultsResult(null, null, null, null, null);
        }

        var topSony = sony.OrderByDescending(p => p.Value).ThenBy(p => p.Key.Bits).ThenBy(p => p.Key.Address).Select(p => (p.Key.Address, p.Key.Bits)).FirstOrDefault();
        var topNec = nec.OrderByDescending(p => p.Value).ThenBy(p => p.Key.Device).ThenBy(p => p.Key.Subdevice).Select(p => (p.Key.Device, p.Key.Subdevice)).FirstOrDefault();

        return new ManualDefaultsResult(
            sonyCount >= necCount ? "Sony" : "NEC",
            sonyCount > 0 ? topSony.Address : null,
            sonyCount > 0 ? topSony.Bits : null,
            necCount > 0 ? topNec.Device : null,
            necCount > 0 ? topNec.Subdevice : null);
    }

    private static string StripHex(string value)
    {
        var v = value.Trim();
        return v.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? v[2..] : v;
    }
}
