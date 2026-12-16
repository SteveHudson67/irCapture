using IrCapture.Core.Export;
using IrCapture.Core.Model;
using IrCapture.Core.Parsing;
using static IrCapture.Core.Tests.ProntoSamples;

namespace IrCapture.Core.Tests;

public class ProntoCodeTests
{
    [Fact]
    public void A_dump_parses_and_describes_itself()
    {
        var code = Make(BitsA, 1);

        Assert.True(ProntoCode.TryParse(code, out var parsed));

        Assert.Equal(26, parsed!.OncePairs);
        Assert.Equal(0, parsed.RepeatPairs);
        Assert.Equal(4 + 52, parsed.Words.Count);
        Assert.Equal("38 kHz, 26 pulse pairs", parsed.Summary);
        Assert.InRange(parsed.FrequencyHz, 37900, 38100);
    }

    [Theory]
    [InlineData("")]
    [InlineData("0000 006D")]
    [InlineData("0000 006D 0001 0000 0020 0022 0020")]          // word count does not match the header
    [InlineData("0000 006D 0001 0000 0020 0022 0020 0022")]     // header says 1 pair, there are 2
    [InlineData("0100 006D 0001 0000 0020 0022")]               // unmodulated codes are not supported
    [InlineData("0000 0000 0001 0000 0020 0022")]               // no carrier
    [InlineData("0000 006D 0000 0000")]                         // nothing to send
    [InlineData("0000 006D 0001 0000 00ZZ 0022")]               // not hex
    [InlineData("0000 006D 0001 0000 00020 0022")]              // word too long
    public void Malformed_codes_are_rejected(string text)
    {
        Assert.False(ProntoCode.TryParse(text, out var code));
        Assert.Null(code);
    }

    [Fact]
    public void Words_are_written_as_four_upper_case_digits()
    {
        Assert.True(ProntoCode.TryParse("0 6d 1 0 20 22", out var code));

        Assert.Equal("0000 006D 0001 0000 0020 0022", code!.ToString());
    }

    [Fact]
    public void Normalizing_snaps_timings_to_clean_values_and_fixes_the_trailing_gap()
    {
        Assert.True(ProntoCode.TryParse(Make(BitsA, 7), out var code));

        var words = code!.Normalize().Words;

        Assert.Equal(code.Words.Count, words.Count);
        Assert.Equal(code.Words.Take(4), words.Take(4));              // the header is untouched
        var marks = words.Skip(6).Where((_, i) => i % 2 == 0).SkipLast(1).Distinct().ToList();
        var spaces = words.Skip(6).Where((_, i) => i % 2 == 1).SkipLast(1).Distinct().ToList();
        Assert.Single(marks);                                          // every on-time is the same value
        Assert.Equal(2, spaces.Count);                                 // short and long spaces
        Assert.Equal(0x0400, words[^1]);                               // fixed trailing gap
    }

    [Fact]
    public void Normalizing_twice_changes_nothing()
    {
        for (var seed = 1; seed <= 25; seed++)
        {
            Assert.True(ProntoCode.TryParse(Make(BitsA, seed), out var code));
            var once = code!.Normalize();
            var twice = once.Normalize();

            Assert.Equal(once.ToString(), twice.ToString());
            Assert.Equal(code.Signature(), once.Signature());
        }
    }

    [Fact]
    public void Presses_of_one_button_have_one_shape_and_different_buttons_do_not()
    {
        var shapes = new HashSet<string>();
        for (var seed = 1; seed <= 40; seed++)
        {
            Assert.True(ProntoCode.TryParse(Make(BitsA, seed), out var a));
            shapes.Add(a!.Signature());
        }

        Assert.Single(shapes);

        Assert.True(ProntoCode.TryParse(Make(BitsA, 1), out var first));
        Assert.True(ProntoCode.TryParse(Make(BitsB, 1), out var other));
        Assert.NotEqual(first!.Signature(), other!.Signature());
    }

    [Fact]
    public void A_code_with_a_repeat_section_keeps_its_own_gaps()
    {
        // 1 pair once, 1 pair repeating.
        Assert.True(ProntoCode.TryParse("0000 006D 0001 0001 0020 0100 0020 0300", out var code));

        var words = code!.Normalize().Words;

        Assert.Equal(0x0300, words[^1]);
        Assert.Contains("repeating", code.Summary);
    }

    [Fact]
    public void TryNormalize_leaves_junk_alone()
    {
        Assert.False(ProntoCode.TryNormalize("not a code", out var text));
        Assert.Equal("not a code", text);
        Assert.True(ProntoCode.TryNormalize(Make(BitsA, 3), out var good));
        Assert.StartsWith("0000 006D 001A 0000", good);
    }
}

public class ProntoFrameTests
{
    [Fact]
    public void Two_presses_of_a_button_are_the_same_code_though_the_timings_differ()
    {
        var a = new DecodedFrame("Pronto", new[] { new KeyValuePair<string, string>("data", Make(BitsA, 1)) });
        var b = new DecodedFrame("Pronto", new[] { new KeyValuePair<string, string>("data", Make(BitsA, 2)) });
        var c = new DecodedFrame("Pronto", new[] { new KeyValuePair<string, string>("data", Make(BitsB, 1)) });

        Assert.NotEqual(a.Parameters["data"], b.Parameters["data"]);   // the numbers do differ
        Assert.Equal(a, b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
        Assert.NotEqual(a, c);
    }

    [Fact]
    public void A_stored_button_is_found_again_from_a_fresh_press()
    {
        var stored = ButtonCode.FromFrame("Play", new DecodedFrame("Pronto", new[]
        {
            new KeyValuePair<string, string>("data", ProntoCode.TryParse(Make(BitsA, 1), out var c) ? c!.Normalize().ToString() : string.Empty),
        }));
        var fresh = new DecodedFrame("Pronto", new[] { new KeyValuePair<string, string>("data", Make(BitsA, 9)) });
        var project = new RemoteProject { Buttons = { stored } };

        Assert.Same(stored, project.FindByCode(fresh));
    }

    [Fact]
    public void A_pronto_code_is_described_briefly_with_the_full_data_in_the_tooltip()
    {
        var frame = new DecodedFrame("Pronto", new[] { new KeyValuePair<string, string>("data", Make(BitsA, 1)) });

        var d = CodeDescriber.Describe(frame);

        Assert.True(d.IsDecoded);
        Assert.Equal("Pronto 38 kHz, 26 pulse pairs", d.Text);
        Assert.StartsWith("data 0000 006D 001A 0000", d.Raw);
        Assert.Contains("52 timing words", d.Tooltip);
    }

    [Fact]
    public void A_broken_pronto_value_falls_back_to_the_raw_text()
    {
        var d = CodeDescriber.Describe("Pronto", new[] { new KeyValuePair<string, string>("data", "0000 006D") });

        Assert.False(d.IsDecoded);
        Assert.Equal("data 0000 006D", d.Text);
    }

    [Fact]
    public void Pronto_buttons_do_not_upset_the_defaults_for_adding_buttons_by_hand()
    {
        var pronto = ButtonCode.FromFrame("Play", new DecodedFrame("Pronto", new[] { new KeyValuePair<string, string>("data", Make(BitsA, 1)) }));

        var defaults = ManualDefaults.From(new[] { pronto });

        Assert.Equal(new ManualDefaultsResult(null, null, null, null, null), defaults);
    }

    [Fact]
    public void The_export_sends_the_code_with_transmit_pronto_and_quotes_it()
    {
        Assert.True(ProntoCode.TryParse(Make(BitsA, 1), out var code));
        var data = code!.Normalize().ToString();
        var project = new RemoteProject { Name = "DVD-VCR", DeviceId = "dvd_vcr", RepeatTimes = 2, RepeatWaitMs = 40 };
        project.Buttons.Add(ButtonCode.FromFrame("Play", new DecodedFrame("Pronto", new[] { new KeyValuePair<string, string>("data", data) })));

        var yaml = YamlExporter.Export(project);

        Assert.Contains("- remote_transmitter.transmit_pronto:", yaml);
        Assert.Contains($"data: \"{data}\"", yaml);
        Assert.Contains("times: 2", yaml);
        Assert.Contains("device_id: dvd_vcr", yaml);
    }

    [Fact]
    public void Ordinary_values_are_still_written_without_quotes()
    {
        var project = new RemoteProject { Name = "TV" };
        project.Buttons.Add(ButtonCode.FromFrame("Power", ManualCodes.Sony(21, 1)));

        var yaml = YamlExporter.Export(project);

        Assert.Contains("data: 0x00000A90", yaml);
        Assert.Contains("nbits: 12", yaml);
    }
}

public class LogLineReaderTests
{
    private const string NecLine = "[D][remote.nec:068]: Received NEC: address=0xD26C, command=0x1EE1";

    private static List<DecodedFrame> ReadAll(LogLineReader reader, IEnumerable<string> lines)
    {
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

    [Fact]
    public void A_multi_line_dump_becomes_one_normalized_frame_on_its_last_line()
    {
        var reader = new LogLineReader();
        var lines = DumpLines(Make(BitsA, 5));
        Assert.Equal(4, lines.Length);   // beo4 debug, header, two chunks

        Assert.False(reader.TryRead(lines[0], out _));
        Assert.False(reader.TryRead(lines[1], out _));
        Assert.False(reader.TryRead(lines[2], out _));
        Assert.True(reader.TryRead(lines[3], out var frame));

        Assert.Equal("Pronto", frame!.Protocol);
        var data = frame.Parameters["data"];
        Assert.StartsWith("0000 006D 001A 0000", data);
        Assert.Equal(4 + 52, data.Split(' ').Length);
        Assert.EndsWith("0400", data);
        Assert.True(ProntoCode.TryNormalize(data, out var again));
        Assert.Equal(data, again);
    }

    [Fact]
    public void A_code_on_a_single_line_works_too()
    {
        var reader = new LogLineReader();

        var frames = ReadAll(reader, new[] { "[I][remote.pronto:231]: Received Pronto: data=" + Make(BitsA, 4) });

        Assert.Single(frames);
        Assert.Equal("Pronto", frames[0].Protocol);
    }

    [Fact]
    public void Several_codes_in_a_row_each_give_a_frame_and_ordinary_lines_still_parse()
    {
        var reader = new LogLineReader();
        var lines = DumpLines(Make(BitsA, 1)).Concat(new[] { NecLine }).Concat(DumpLines(Make(BitsB, 2))).ToList();

        var frames = ReadAll(reader, lines);

        Assert.Equal(3, frames.Count);
        Assert.Equal(new[] { "Pronto", "NEC", "Pronto" }, frames.Select(f => f.Protocol).ToArray());
        Assert.NotEqual(frames[0], frames[2]);
    }

    [Fact]
    public void A_dump_cut_short_by_another_line_is_dropped_and_that_line_is_still_read()
    {
        var reader = new LogLineReader();
        var lines = DumpLines(Make(BitsA, 1));

        var frames = ReadAll(reader, new[] { lines[1], lines[2], NecLine });

        Assert.Equal("NEC", Assert.Single(frames).Protocol);
        // and the leftover second chunk does not come back to life on its own
        Assert.Empty(ReadAll(reader, new[] { lines[3] }));
    }

    [Fact]
    public void A_new_header_starts_over()
    {
        var reader = new LogLineReader();
        var first = DumpLines(Make(BitsA, 1));
        var second = DumpLines(Make(BitsB, 2));

        var frames = ReadAll(reader, new[] { first[1], first[2] }.Concat(second));

        Assert.Equal("Pronto", Assert.Single(frames).Protocol);
    }

    [Fact]
    public void Too_many_or_broken_words_give_no_frame()
    {
        var reader = new LogLineReader();
        var good = Make(BitsA, 1);

        Assert.Empty(ReadAll(reader, DumpLines(good + " 0020")));
        Assert.Empty(ReadAll(reader, DumpLines(good.Replace("0000 006D", "0100 006D"))));
        Assert.Empty(ReadAll(reader, DumpLines("0000 006D 0001 0000 0020")));
    }

    [Fact]
    public void Hex_looking_lines_outside_a_dump_are_ignored()
    {
        var reader = new LogLineReader();

        var frames = ReadAll(reader, new[] { "[I][remote.pronto:239]: 0020 0065 0020 0066", "0020 0065", "[D][remote.beo4:085]: Beo4: n_sym=52", "", null! });

        Assert.Empty(frames);
    }

    [Fact]
    public void Reset_forgets_a_half_read_dump()
    {
        var reader = new LogLineReader();
        var lines = DumpLines(Make(BitsA, 1));
        reader.TryRead(lines[1], out _);
        reader.TryRead(lines[2], out _);

        reader.Reset();

        Assert.False(reader.TryRead(lines[3], out _));
    }

    [Fact]
    public void Colour_codes_are_stripped_for_display()
    {
        Assert.Equal("[D][remote.beo4:085]: Beo4: n_sym=52", LogLineParser.StripEscapes("\u001b[0;36m[D][remote.beo4:085]: Beo4: n_sym=52\u001b[0m"));
        Assert.Equal(string.Empty, LogLineParser.StripEscapes(null));
    }
}
