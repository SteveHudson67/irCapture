using IrCapture.Core.Model;
using IrCapture.Core.Parsing;

namespace IrCapture.Core.Tests;

public class YamahaCaptureTests
{
    private static List<DecodedFrame> Read(string[] lines)
    {
        var reader = new LogLineReader();
        var frames = new List<DecodedFrame>();
        foreach (var line in lines)
        {
            if (reader.TryRead(line, out var frame) && frame is not null)
            {
                frames.Add(frame);
            }
        }

        return frames;
    }

    private static DecodedFrame Of(string[] lines, string protocol) =>
        Read(lines).Single(f => f.Protocol.Equals(protocol, StringComparison.OrdinalIgnoreCase));

    [Fact]
    public void Each_press_gives_one_frame_per_protocol_and_the_repeat_dump_is_not_one_of_them()
    {
        foreach (var press in new[] { YamahaLog.Line1, YamahaLog.Line2, YamahaLog.Line3 })
        {
            var protocols = Read(press).Select(f => f.Protocol).ToArray();

            Assert.Equal(new[] { "JVC", "LG", "NEC", "Pioneer", "Pronto" }, protocols);
        }
    }

    [Fact]
    public void The_three_buttons_have_three_different_NEC_codes_with_the_same_device()
    {
        var nec = new[] { YamahaLog.Line1, YamahaLog.Line2, YamahaLog.Line3 }.Select(p => Of(p, "NEC")).ToArray();

        Assert.All(nec, f => Assert.Equal("0x857A", f.Parameters["address"]));
        Assert.Equal(new[] { "0x3EC1", "0xE619", "0xE718" }, nec.Select(f => f.Parameters["command"]).ToArray());
        Assert.All(nec, f => Assert.False(f.Parameters.ContainsKey("command_repeats")));
        Assert.Equal(3, nec.Distinct().Count());

        Assert.Equal(
            new[] { "NEC device 122, function 193", "NEC device 122, function 25", "NEC device 122, function 24" },
            nec.Select(f => CodeDescriber.Describe(f).Text).ToArray());
    }

    [Fact]
    public void JVC_reads_the_same_value_for_all_three_buttons_so_it_cannot_tell_them_apart()
    {
        var jvc = new[] { YamahaLog.Line1, YamahaLog.Line2, YamahaLog.Line3 }.Select(p => Of(p, "JVC")).ToArray();

        Assert.Equal(1, jvc.Distinct().Count());
        Assert.Equal("0x5EA1", jvc[0].Parameters["data"]);
    }

    [Fact]
    public void The_three_buttons_have_three_different_pronto_codes_of_34_pairs()
    {
        var pronto = new[] { YamahaLog.Line1, YamahaLog.Line2, YamahaLog.Line3 }.Select(p => Of(p, "Pronto")).ToArray();

        Assert.Equal(3, pronto.Distinct().Count());
        foreach (var frame in pronto)
        {
            Assert.True(ProntoCode.TryParse(frame.Parameters["data"], out var code));
            Assert.Equal(34, code!.OncePairs);
            Assert.EndsWith("0400", frame.Parameters["data"]);
        }
    }

    [Fact]
    public void Pressing_the_same_button_again_gives_the_same_pronto_code_despite_timing_noise()
    {
        // Line 2's dump has slightly different timings from Line 1's; a second Line 1 press should still match Line 1.
        var first = Of(YamahaLog.Line1, "Pronto");
        var noisy = Of(YamahaLog.Line1.Select(l => l.Replace("0016", "0015")).ToArray(), "Pronto");

        Assert.Equal(first, noisy);
        Assert.NotEqual(first, Of(YamahaLog.Line2, "Pronto"));
    }

    [Fact]
    public void A_short_repeat_dump_on_its_own_is_ignored()
    {
        var reader = new LogLineReader();

        var frames = new[] { "[I][remote.pronto:231]: Received Pronto: data=", "[I][remote.pronto:239]: 0000 006D 0002 0000 015A 0057 0015 0181 " }
            .Select(l => reader.TryRead(l, out var f) ? f : null)
            .Where(f => f is not null)
            .ToList();

        Assert.Empty(frames);
    }
}
