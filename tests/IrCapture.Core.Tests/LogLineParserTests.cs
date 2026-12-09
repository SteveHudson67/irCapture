using IrCapture.Core.Parsing;

namespace IrCapture.Core.Tests;

public class LogLineParserTests
{
    [Fact]
    public void Parses_nec_line_with_timestamp_and_log_tag()
    {
        var ok = LogLineParser.TryParse("[08:53:41][D][remote.nec:068]: Received NEC: address=0xFF00, command=0xBF40", out var frame);

        Assert.True(ok);
        Assert.NotNull(frame);
        Assert.Equal("NEC", frame!.Protocol);
        Assert.Equal("0xFF00", frame.Parameters["address"]);
        Assert.Equal("0xBF40", frame.Parameters["command"]);
    }

    [Fact]
    public void Strips_colour_escape_codes()
    {
        var line = "\u001b[0;36m[D][remote.nec:068]: Received NEC: address=0xD26C, command=0x1EE1\u001b[0m";

        Assert.True(LogLineParser.TryParse(line, out var frame));
        Assert.Equal("0xD26C", frame!.Parameters["address"]);
        Assert.Equal("0x1EE1", frame.Parameters["command"]);
    }

    [Fact]
    public void Accepts_space_separated_parameters()
    {
        Assert.True(LogLineParser.TryParse("[D][remote.panasonic] Received Panasonic: address=0x4004 command=0x8140DFA2", out var frame));
        Assert.Equal("Panasonic", frame!.Protocol);
        Assert.Equal("0x4004", frame.Parameters["address"]);
        Assert.Equal("0x8140DFA2", frame.Parameters["command"]);
    }

    [Fact]
    public void Parses_data_and_nbits_protocols()
    {
        Assert.True(LogLineParser.TryParse("[08:53:41][D][remote.lg:053]: Received LG: data=0x00FF02FD, nbits=32", out var frame));
        Assert.Equal("LG", frame!.Protocol);
        Assert.Equal("0x00FF02FD", frame.Parameters["data"]);
        Assert.Equal("32", frame.Parameters["nbits"]);
    }

    [Fact]
    public void Normalises_hex_digits_to_upper_case()
    {
        Assert.True(LogLineParser.TryParse("Received NEC: address=0xff00, command=0xbf40", out var frame));
        Assert.Equal("0xFF00", frame!.Parameters["address"]);
        Assert.Equal("0xBF40", frame.Parameters["command"]);
    }

    [Fact]
    public void Ignores_command_repeats_so_a_longer_hold_is_the_same_button()
    {
        Assert.True(LogLineParser.TryParse("[D][remote.nec:068]: Received NEC: address=0x4B36, command=0xAA55, command_repeats=1", out var tap));
        Assert.True(LogLineParser.TryParse("[D][remote.nec:068]: Received NEC: address=0x4B36, command=0xAA55, command_repeats=4", out var hold));

        Assert.False(tap!.Parameters.ContainsKey("command_repeats"));
        Assert.Equal(tap, hold);
        Assert.Equal(2, tap.Parameters.Count);
    }

    [Theory]
    [InlineData("[08:53:41][D][remote.raw:041]: Received Raw: 261, -1864, 267")]
    [InlineData("[08:53:41][D][remote.raw:041]: Received Raw: 206")]
    [InlineData("[08:53:41][D][remote.pronto:041]: Received Pronto: data=")]
    [InlineData("[08:53:41][I][app:029]: ESPHome version 2026.1.0 compiled on Dec  1 2026")]
    [InlineData("")]
    [InlineData("   ")]
    public void Ignores_lines_that_are_not_decoded_frames(string line)
    {
        Assert.False(LogLineParser.TryParse(line, out var frame));
        Assert.Null(frame);
    }

    [Fact]
    public void Ignores_null_line()
    {
        Assert.False(LogLineParser.TryParse(null, out var frame));
        Assert.Null(frame);
    }

    [Fact]
    public void Frames_with_the_same_protocol_and_values_are_equal_whatever_the_case_or_order()
    {
        LogLineParser.TryParse("Received NEC: address=0xd26c, command=0x1ee1", out var a);
        LogLineParser.TryParse("Received NEC: command=0x1EE1, address=0xD26C", out var b);
        LogLineParser.TryParse("Received NEC: address=0xD26C, command=0x1FE0", out var c);

        Assert.Equal(a, b);
        Assert.NotEqual(a, c);
    }

    [Fact]
    public void Same_values_under_a_different_protocol_are_not_equal()
    {
        LogLineParser.TryParse("Received NEC: address=0xD26C, command=0x1EE1", out var nec);
        LogLineParser.TryParse("Received Onkyo: address=0xD26C, command=0x1EE1", out var onkyo);

        Assert.NotEqual(nec, onkyo);
    }
}
