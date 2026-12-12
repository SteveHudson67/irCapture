using IrCapture.Core.Model;

namespace IrCapture.Core.Tests;

public class ManualDefaultsTests
{
    private static ButtonCode Button(string name, Parsing.DecodedFrame frame) => ButtonCode.FromFrame(name, frame);

    [Fact]
    public void An_empty_remote_has_nothing_to_suggest()
    {
        var d = ManualDefaults.From(Array.Empty<ButtonCode>());

        Assert.Equal(new ManualDefaultsResult(null, null, null, null, null), d);
    }

    [Fact]
    public void A_remote_whose_buttons_all_use_address_3_defaults_to_address_3()
    {
        var buttons = new[]
        {
            Button("Power", ManualCodes.Sony(21, 3)),
            Button("Vol +", ManualCodes.Sony(18, 3)),
            Button("Vol -", ManualCodes.Sony(19, 3)),
        };

        var d = ManualDefaults.From(buttons);

        Assert.Equal("Sony", d.Protocol);
        Assert.Equal(3, d.SonyAddress);
        Assert.Equal(12, d.SonyBits);
    }

    [Fact]
    public void The_most_common_address_wins_over_a_stray_one()
    {
        var buttons = new[]
        {
            Button("A", ManualCodes.Sony(1, 1)),
            Button("B", ManualCodes.Sony(2, 1)),
            Button("C", ManualCodes.Sony(3, 7)),
        };

        Assert.Equal(1, ManualDefaults.From(buttons).SonyAddress);
    }

    [Fact]
    public void A_15_bit_remote_defaults_to_15_bits()
    {
        var buttons = new[] { Button("A", ManualCodes.Sony(1, 90, 15)), Button("B", ManualCodes.Sony(2, 90, 15)) };

        var d = ManualDefaults.From(buttons);

        Assert.Equal(15, d.SonyBits);
        Assert.Equal(90, d.SonyAddress);
    }

    [Fact]
    public void An_NEC_remote_defaults_to_its_device_and_subdevice()
    {
        var buttons = new[]
        {
            Button("Power", ManualCodes.NecFromIrdb(210, 108, 1)),
            Button("Vol", ManualCodes.NecFromIrdb(210, 109, 2)),
            Button("Mute", ManualCodes.NecFromIrdb(210, 109, 3)),
        };

        var d = ManualDefaults.From(buttons);

        Assert.Equal("NEC", d.Protocol);
        Assert.Equal(210, d.NecDevice);
        Assert.Equal(109, d.NecSubdevice);
        Assert.Null(d.SonyAddress);
    }

    [Fact]
    public void Buttons_in_other_protocols_are_ignored()
    {
        var other = Button("X", ManualCodes.Generic("Samsung", new[] { new KeyValuePair<string, string>("data", "0x4B36AA55"), new KeyValuePair<string, string>("nbits", "32") }));

        Assert.Equal(new ManualDefaultsResult(null, null, null, null, null), ManualDefaults.From(new[] { other }));
    }
}
