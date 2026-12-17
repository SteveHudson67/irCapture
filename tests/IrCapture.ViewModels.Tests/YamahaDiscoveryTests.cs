using IrCapture.Core.Capture;

namespace IrCapture.ViewModels.Tests;

public class YamahaDiscoveryTests
{
    private static void PressAll(Harness h)
    {
        h.Press(YamahaLog.Line1);
        h.Press(YamahaLog.Line2);
        h.Press(YamahaLog.Line3);
    }

    [Fact]
    public void Discovery_suggests_the_protocols_that_can_tell_the_buttons_apart_first()
    {
        using var h = new Harness();

        PressAll(h);

        Assert.Equal(new[] { "NEC", "LG", "Pioneer", "JVC", "Pronto" }, h.Vm.ProtocolChoices.ToArray());
    }

    [Fact]
    public void The_summary_lists_protocols_in_that_order_and_says_which_ones_repeat_themselves()
    {
        using var h = new Harness();

        PressAll(h);

        var text = h.Vm.DiscoveryText;
        Assert.Contains("NEC 3/3 (3 different codes)", text);
        Assert.Contains("JVC 3/3 (same code every time)", text);
        Assert.Contains("Pronto 3/3 (3 different codes)", text);
        Assert.True(text.IndexOf("NEC 3/3", StringComparison.Ordinal) < text.IndexOf("JVC 3/3", StringComparison.Ordinal));
        Assert.DoesNotContain("Beo4", text);   // a decoder's debug line is not a protocol that decoded
    }

    [Fact]
    public void Pressing_one_button_over_and_over_does_not_claim_the_codes_are_the_same_everywhere()
    {
        using var h = new Harness();

        h.Press(YamahaLog.Line1);
        h.Press(YamahaLog.Line1);
        h.Press(YamahaLog.Line1);

        // all protocols give one code, so nothing is singled out; the order falls back to the usual preference
        Assert.Equal(new[] { "NEC", "LG", "JVC", "Pioneer", "Pronto" }, h.Vm.ProtocolChoices.ToArray());
    }

    [Fact]
    public void Capturing_the_three_buttons_with_nec_gives_three_different_buttons()
    {
        using var h = new Harness();
        PressAll(h);
        var names = new Queue<string>(new[] { "Line 1", "Line 2", "Line 3" });
        h.Ui.NameAnswer = vm => { vm.Name = names.Dequeue(); return true; };

        h.Vm.UsePickedProtocolCommand.Execute("NEC");
        foreach (var press in new[] { YamahaLog.Line1, YamahaLog.Line2, YamahaLog.Line3 })
        {
            h.Press(press);
            h.Press(press);
            h.Press(press);
        }

        Assert.Equal(new[] { "Line 1", "Line 2", "Line 3" }, h.Vm.Buttons.Select(b => b.Name).ToArray());
        Assert.Equal(
            new[] { "NEC device 122, function 193", "NEC device 122, function 25", "NEC device 122, function 24" },
            h.Vm.Buttons.Select(b => b.CodeText).ToArray());
        Assert.DoesNotContain("different NEC codes", h.Vm.LogText);
    }

    [Fact]
    public void Capturing_with_jvc_cannot_tell_the_buttons_apart()
    {
        using var h = new Harness();
        h.Ui.NameAnswer = vm => { vm.Name = vm.Name.Length > 0 ? vm.Name : "Line 1"; return true; };

        h.Vm.UsePickedProtocolCommand.Execute("JVC");
        foreach (var press in new[] { YamahaLog.Line1, YamahaLog.Line2, YamahaLog.Line3 })
        {
            h.Press(press);
            h.Press(press);
            h.Press(press);
        }

        // all three buttons read as the same code, so only one button exists and the later ones were offered its name
        Assert.Equal("Line 1", Assert.Single(h.Vm.Buttons).Name);
        Assert.Equal(3, h.Ui.NamePrompts.Count);
        Assert.Equal("Line 1", h.Ui.NamePrompts[2].Name);
    }

    [Fact]
    public void Capturing_with_pronto_works_too_and_the_repeat_dump_causes_no_warning()
    {
        using var h = new Harness();
        var names = new Queue<string>(new[] { "Line 1", "Line 2", "Line 3" });
        h.Ui.NameAnswer = vm => { vm.Name = names.Dequeue(); return true; };

        h.Vm.UsePickedProtocolCommand.Execute("Pronto");
        foreach (var press in new[] { YamahaLog.Line1, YamahaLog.Line2, YamahaLog.Line3 })
        {
            h.Press(press);
            h.Press(press);
            h.Press(press);
        }

        Assert.Equal(3, h.Vm.Buttons.Count);
        Assert.All(h.Vm.Buttons, b => Assert.Equal("Pronto 38 kHz, 34 pulse pairs", b.CodeText));
        Assert.DoesNotContain("different Pronto codes", h.Vm.LogText);
    }
}
