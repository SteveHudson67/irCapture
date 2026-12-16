using IrCapture.Core.Capture;
using static IrCapture.ViewModels.Tests.ProntoSamples;

namespace IrCapture.ViewModels.Tests;

public class ProntoCaptureTests
{
    private static void UseProntoProtocol(Harness h)
    {
        h.Vm.ProtocolText = "Pronto";
        h.Vm.UseProtocolCommand.Execute(null);
    }

    /// <summary>Three presses of one button, each a little different, as a real remote gives.</summary>
    private static void PressThrice(Harness h, string bits, int firstSeed)
    {
        for (var i = 0; i < 3; i++)
        {
            h.Press(DumpLines(Make(bits, firstSeed + i)));
        }
    }

    [Fact]
    public void A_remote_with_no_decoder_can_be_captured_through_pronto()
    {
        using var h = new Harness();
        UseProntoProtocol(h);
        h.Ui.NameAnswer = vm => { vm.Name = "Play"; return true; };

        PressThrice(h, BitsA, firstSeed: 10);

        var row = Assert.Single(h.Vm.Buttons);
        Assert.Equal("Play", row.Name);
        Assert.Equal("Pronto", row.Protocol);
        Assert.Equal("Pronto 38 kHz, 26 pulse pairs", row.CodeText);
        Assert.StartsWith("data 0000 006D 001A 0000", row.CodeTooltip);
        Assert.Equal("Captured", row.Source);

        var yaml = File.ReadAllText(Path.ChangeExtension(h.DefaultPath, ".yaml"));
        Assert.Contains("- remote_transmitter.transmit_pronto:", yaml);
        Assert.Contains("data: \"0000 006D 001A 0000", yaml);
    }

    [Fact]
    public void The_count_and_last_press_show_a_short_summary_not_the_whole_code()
    {
        using var h = new Harness();
        UseProntoProtocol(h);
        h.Ui.NameAnswer = _ => false;

        h.Press(DumpLines(Make(BitsA, 1)));

        Assert.Equal("1 / 3", h.Vm.CountText);
        Assert.Equal("Pronto 38 kHz, 26 pulse pairs", h.Vm.FrameText);
    }

    [Fact]
    public void Two_buttons_stay_apart_and_a_repeated_button_is_recognised()
    {
        using var h = new Harness();
        UseProntoProtocol(h);
        var names = new Queue<string>(new[] { "Play", "Stop" });
        h.Ui.NameAnswer = vm => { vm.Name = names.Count > 0 ? names.Dequeue() : vm.Name; return true; };

        PressThrice(h, BitsA, 100);
        PressThrice(h, BitsB, 200);
        PressThrice(h, BitsA, 300);   // the first button again, with different timing noise

        Assert.Equal(new[] { "Play", "Stop" }, h.Vm.Buttons.Select(b => b.Name).ToArray());
        Assert.Equal("Play", h.Ui.NamePrompts.Last().Name);   // offered the name it already has
        Assert.Contains("already has a name", h.Ui.NamePrompts.Last().PromptText);
    }

    [Fact]
    public void Pronto_is_suggested_after_the_real_protocols_even_when_it_would_sort_earlier()
    {
        using var h = new Harness();
        const string toshiba = "[D][remote.toshiba:100]: Received Toshiba: data=0x1234, nbits=32";

        h.Press(new[] { toshiba, Harness.VolUp }.Concat(DumpLines(Make(BitsA, 1))).ToArray());

        Assert.Equal(new[] { "NEC", "Toshiba", "Pronto" }, h.Vm.ProtocolChoices.ToArray());
        Assert.Contains("Decoded on every press", h.Vm.DiscoveryText);
    }

    [Fact]
    public void The_raw_log_has_no_colour_codes()
    {
        using var h = new Harness();
        h.Vm.ToggleConnectionCommand.Execute(null);
        h.Vm.ShowRaw = true;

        h.Sources.Last!.Emit("\u001b[0;36m[D][remote.beo4:085]: Beo4: n_sym=52\u001b[0m");

        Assert.Contains("> [D][remote.beo4:085]: Beo4: n_sym=52", h.Vm.LogText);
        Assert.False(h.Vm.LogText.Contains('\u001b'));
    }

    [Fact]
    public void Lines_from_a_connected_board_are_assembled_into_codes()
    {
        using var h = new Harness();
        UseProntoProtocol(h);
        h.Ui.NameAnswer = vm => { vm.Name = "Power"; return true; };
        h.Vm.ToggleConnectionCommand.Execute(null);

        for (var i = 0; i < 3; i++)
        {
            foreach (var line in DumpLines(Make(BitsB, 50 + i)))
            {
                h.Sources.Last!.Emit(line);
            }

            h.Now = h.Now.AddMilliseconds(300);
            h.Vm.Session!.Tick();
            h.Now = h.Now.AddMilliseconds(300);
        }

        Assert.Equal("Power", Assert.Single(h.Vm.Buttons).Name);
    }
}
