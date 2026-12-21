using IrCapture.Core.Parsing;

namespace IrCapture.Core.Model;

/// <summary>
/// Builds the same frames the capture would have produced, from numbers typed in by hand.
/// Used for hidden codes that no physical button sends.
/// </summary>
public static class ManualCodes
{
    /// <summary>
    /// A Sony SIRC code. The command is 7 bits; the address is 5 bits (12-bit codes), 8 bits (15-bit codes) or
    /// 5 bits plus an 8-bit extension (20-bit codes). Bits go out least-significant first, and ESPHome's
    /// "data" holds them in the order they are sent, first bit highest.
    /// </summary>
    public static DecodedFrame Sony(int command, int address, int bits = 12, int extended = 0)
    {
        if (bits is not (12 or 15 or 20))
        {
            throw new ArgumentOutOfRangeException(nameof(bits), "Sony codes are 12, 15 or 20 bits long.");
        }

        var addressBits = bits == 15 ? 8 : 5;
        Require(command, 127, nameof(command));
        Require(address, (1 << addressBits) - 1, nameof(address));
        if (bits == 20)
        {
            Require(extended, 255, nameof(extended));
        }

        var order = new List<int>();
        AddBits(order, command, 7);
        AddBits(order, address, addressBits);
        if (bits == 20)
        {
            AddBits(order, extended, 8);
        }

        uint data = 0;
        foreach (var bit in order)
        {
            data = (data << 1) | (uint)bit;
        }

        return new DecodedFrame("Sony", new[]
        {
            new KeyValuePair<string, string>("data", $"0x{data:X8}"),
            new KeyValuePair<string, string>("nbits", bits.ToString(System.Globalization.CultureInfo.InvariantCulture)),
        });
    }

    /// <summary>Splits a Sony "data" value back into command, address and extension.</summary>
    public static (int Command, int Address, int Extended) DecodeSony(uint data, int bits)
    {
        if (bits is not (12 or 15 or 20))
        {
            throw new ArgumentOutOfRangeException(nameof(bits), "Sony codes are 12, 15 or 20 bits long.");
        }

        var addressBits = bits == 15 ? 8 : 5;
        var sent = new int[bits];
        for (var i = 0; i < bits; i++)
        {
            sent[i] = (int)((data >> (bits - 1 - i)) & 1);
        }

        int Read(int start, int count)
        {
            var value = 0;
            for (var i = 0; i < count; i++)
            {
                value |= sent[start + i] << i;
            }

            return value;
        }

        var command = Read(0, 7);
        var address = Read(7, addressBits);
        var extended = bits == 20 ? Read(7 + addressBits, 8) : 0;
        return (command, address, extended);
    }

    /// <summary>
    /// An NEC code from the numbers used by the irdb database (device, subdevice, function), converted the way
    /// ESPHome logs and transmits it. For a plain NEC code the subdevice is the inverse of the device
    /// (device 4 uses subdevice 251).
    /// </summary>
    public static DecodedFrame NecFromIrdb(int device, int subdevice, int function)
    {
        Require(device, 255, nameof(device));
        Require(subdevice, 255, nameof(subdevice));
        Require(function, 255, nameof(function));

        var address = (subdevice << 8) | device;
        var command = ((function ^ 0xFF) << 8) | function;

        return new DecodedFrame("NEC", new[]
        {
            new KeyValuePair<string, string>("address", $"0x{address:X4}"),
            new KeyValuePair<string, string>("command", $"0x{command:X4}"),
        });
    }

    /// <summary>Any other protocol: a protocol name and its parameters, exactly as ESPHome would log them.</summary>
    public static DecodedFrame Generic(string protocol, IEnumerable<KeyValuePair<string, string>> parameters)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(protocol);
        var list = parameters.ToList();
        if (list.Count == 0)
        {
            throw new ArgumentException("At least one parameter is needed.", nameof(parameters));
        }

        return new DecodedFrame(protocol, list);
    }

    private static void AddBits(List<int> order, int value, int count)
    {
        for (var i = 0; i < count; i++)
        {
            order.Add((value >> i) & 1);
        }
    }

    private static void Require(int value, int max, string name)
    {
        if (value < 0 || value > max)
        {
            throw new ArgumentOutOfRangeException(name, $"{name} must be between 0 and {max}, but got {value}.");
        }
    }
}
