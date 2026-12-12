using IrCapture.Core.Model;

namespace IrCapture.Core.Tests;

public class ManualCodesTests
{
    [Theory]
    [InlineData(21, "0x00000A90")]   // power: captured from the Sceptre remote
    [InlineData(37, "0x00000A50")]   // source: captured
    [InlineData(18, "0x00000490")]   // volume up: captured
    [InlineData(116, "0x000002F0")]  // up arrow: captured
    [InlineData(64, "0x00000030")]   // hidden: antenna
    [InlineData(65, "0x00000830")]   // hidden: AV
    [InlineData(67, "0x00000C30")]   // hidden: HDMI
    [InlineData(69, "0x00000A30")]   // hidden: YPbPr
    [InlineData(73, "0x00000930")]   // hidden: HDMI
    [InlineData(90, "0x000005B0")]   // hidden: picture
    [InlineData(98, "0x00000470")]   // hidden: aspect ratio
    public void Sony_commands_at_address_1_match_the_values_seen_on_the_real_remote(int command, string expected)
    {
        var frame = ManualCodes.Sony(command, address: 1);

        Assert.Equal("Sony", frame.Protocol);
        Assert.Equal(expected, frame.Parameters["data"]);
        Assert.Equal("12", frame.Parameters["nbits"]);
    }

    [Fact]
    public void Every_12_bit_Sony_code_decodes_back_to_its_command_and_address()
    {
        for (var command = 0; command <= 127; command++)
        {
            for (var address = 0; address <= 31; address++)
            {
                var frame = ManualCodes.Sony(command, address);
                var data = Convert.ToUInt32(frame.Parameters["data"][2..], 16);

                Assert.Equal((command, address, 0), ManualCodes.DecodeSony(data, 12));
            }
        }
    }

    [Fact]
    public void Fifteen_and_twenty_bit_Sony_codes_round_trip()
    {
        var fifteen = ManualCodes.Sony(18, 26, bits: 15);
        Assert.Equal("0x00002458", fifteen.Parameters["data"]);
        Assert.Equal("15", fifteen.Parameters["nbits"]);
        Assert.Equal((18, 26, 0), ManualCodes.DecodeSony(Convert.ToUInt32(fifteen.Parameters["data"][2..], 16), 15));

        var twenty = ManualCodes.Sony(18, 1, bits: 20, extended: 77);
        Assert.Equal("0x000490B2", twenty.Parameters["data"]);
        Assert.Equal((18, 1, 77), ManualCodes.DecodeSony(Convert.ToUInt32(twenty.Parameters["data"][2..], 16), 20));
    }

    [Fact]
    public void Out_of_range_Sony_values_are_refused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ManualCodes.Sony(128, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => ManualCodes.Sony(-1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => ManualCodes.Sony(5, 32));          // 12-bit address is 5 bits
        Assert.Throws<ArgumentOutOfRangeException>(() => ManualCodes.Sony(5, 1, bits: 13));
        Assert.Throws<ArgumentOutOfRangeException>(() => ManualCodes.Sony(5, 1, bits: 20, extended: 256));
    }

    [Theory]
    [InlineData(210, 108, 83, "0x6CD2", "0xAC53")]   // SETUP: matches the captured menu_setup button
    [InlineData(210, 108, 76, "0x6CD2", "0xB34C")]   // 1/STEREO: matches the captured modes_stereo button
    [InlineData(210, 109, 2, "0x6DD2", "0xFD02")]    // volume up: matches the captured Onkyo volume_up button
    [InlineData(210, 108, 71, "0x6CD2", "0xB847")]   // STANDBY
    public void Irdb_numbers_convert_to_the_values_ESPHome_uses_for_NEC(int device, int subdevice, int function, string address, string command)
    {
        var frame = ManualCodes.NecFromIrdb(device, subdevice, function);

        Assert.Equal("NEC", frame.Protocol);
        Assert.Equal(address, frame.Parameters["address"]);
        Assert.Equal(command, frame.Parameters["command"]);
    }

    [Fact]
    public void A_generic_code_keeps_the_protocol_and_parameters_it_was_given()
    {
        var frame = ManualCodes.Generic(
            "Samsung",
            new[] { new KeyValuePair<string, string>("data", "0xe0e040bf"), new KeyValuePair<string, string>("nbits", "32") });

        Assert.Equal("Samsung", frame.Protocol);
        Assert.Equal("0xE0E040BF", frame.Parameters["data"]);
        Assert.Throws<ArgumentException>(() => ManualCodes.Generic("NEC", Array.Empty<KeyValuePair<string, string>>()));
    }
}
