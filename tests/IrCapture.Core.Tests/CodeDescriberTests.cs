using IrCapture.Core.Model;
using IrCapture.Core.Parsing;

namespace IrCapture.Core.Tests;

public class CodeDescriberTests
{
    private static CodeDescription Sony(string data, string nbits = "12") =>
        CodeDescriber.Describe("Sony", new[]
        {
            new KeyValuePair<string, string>("data", data),
            new KeyValuePair<string, string>("nbits", nbits),
        });

    // Values from the Sceptre TV remote table (address 1 throughout).
    [Theory]
    [InlineData("0x00000090", 16)]    // channel up
    [InlineData("0x00000890", 17)]    // channel down
    [InlineData("0x00000490", 18)]    // volume up
    [InlineData("0x00000A90", 21)]    // power
    [InlineData("0x00000C50", 35)]    // closed captions
    [InlineData("0x00000D10", 11)]    // enter
    [InlineData("0x00000CD0", 51)]    // right
    [InlineData("0x000002D0", 52)]    // left
    [InlineData("0x000002F0", 116)]   // up
    [InlineData("0x00000AF0", 117)]   // down
    [InlineData("0x000005B0", 90)]    // picture (hidden)
    [InlineData("0x00000A30", 69)]    // YPbPr
    public void Sony_codes_show_their_decimal_command_and_address(string data, int command)
    {
        var d = Sony(data);

        Assert.True(d.IsDecoded);
        Assert.Equal($"Sony 12-bit, address 1, command {command}", d.Text);
    }

    [Fact]
    public void The_raw_text_is_exactly_what_the_grid_showed_before()
    {
        var d = Sony("0x00000890");

        Assert.Equal("data 0x00000890   nbits 12", d.Raw);
        Assert.StartsWith("data 0x00000890   nbits 12", d.Tooltip);
        Assert.Contains("command 0x11", d.Tooltip);
        Assert.Contains("address 0x01", d.Tooltip);
    }

    [Fact]
    public void Sony_15_and_20_bit_codes_decode_with_their_wider_address()
    {
        var fifteen = CodeDescriber.Describe(ManualCodes.Sony(21, 0x5A, 15));
        Assert.Equal("Sony 15-bit, address 90, command 21", fifteen.Text);

        var twenty = CodeDescriber.Describe(ManualCodes.Sony(21, 1, 20, 0x77));
        Assert.Equal("Sony 20-bit, address 1, command 21, extended 119", twenty.Text);
    }

    [Fact]
    public void Every_manual_Sony_code_decodes_back_to_the_numbers_it_was_built_from()
    {
        for (var command = 0; command < 128; command++)
        {
            for (var address = 0; address < 32; address++)
            {
                var d = CodeDescriber.Describe(ManualCodes.Sony(command, address));
                Assert.Equal($"Sony 12-bit, address {address}, command {command}", d.Text);
            }
        }
    }

    [Fact]
    public void NEC_codes_show_irdb_device_subdevice_and_function()
    {
        // Onkyo RC-709M: address 0x6DD2, command 0xF609 (verified irdb conversion).
        var d = CodeDescriber.Describe("NEC", new[]
        {
            new KeyValuePair<string, string>("address", "0x6DD2"),
            new KeyValuePair<string, string>("command", "0xF609"),
        });

        Assert.Equal("NEC device 210, subdevice 109, function 9", d.Text);
        Assert.StartsWith("address 0x6DD2   command 0xF609", d.Tooltip);
        Assert.Contains("device 0xD2, subdevice 0x6D, function 0x09", d.Tooltip);
    }

    [Fact]
    public void A_plain_NEC_code_shows_only_device_and_function()
    {
        var d = CodeDescriber.Describe(ManualCodes.NecFromIrdb(4, 251, 83));

        Assert.Equal("NEC device 4, function 83", d.Text);
    }

    [Fact]
    public void NEC_round_trips_through_the_irdb_conversion()
    {
        var d = CodeDescriber.Describe(ManualCodes.NecFromIrdb(210, 108, 83));

        Assert.Equal("NEC device 210, subdevice 108, function 83", d.Text);
    }

    [Fact]
    public void A_code_that_cannot_be_decoded_shows_its_raw_parameters()
    {
        var other = CodeDescriber.Describe("Samsung", new[] { new KeyValuePair<string, string>("data", "0x4B36AA55"), new KeyValuePair<string, string>("nbits", "32") });
        Assert.False(other.IsDecoded);
        Assert.Equal("data 0x4B36AA55   nbits 32", other.Text);
        Assert.Equal(other.Raw, other.Tooltip);

        // NEC whose command is not the usual function + inverse layout.
        var odd = CodeDescriber.Describe("NEC", new[] { new KeyValuePair<string, string>("address", "0x6DD2"), new KeyValuePair<string, string>("command", "0x1234") });
        Assert.False(odd.IsDecoded);
        Assert.Equal("address 0x6DD2   command 0x1234", odd.Text);

        // Sony with a bit count it does not use, or data wider than the bit count.
        Assert.False(Sony("0x00000A90", "13").IsDecoded);
        Assert.False(Sony("0x00001A90").IsDecoded);
        Assert.False(Sony("nonsense").IsDecoded);
        Assert.False(CodeDescriber.Describe("Sony", new[] { new KeyValuePair<string, string>("data", "0x0A90") }).IsDecoded);
    }
}
