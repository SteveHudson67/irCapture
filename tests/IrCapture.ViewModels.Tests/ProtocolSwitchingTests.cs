using IrCapture.Core.Capture;
using static IrCapture.ViewModels.Tests.Harness;

namespace IrCapture.ViewModels.Tests;

public class ProtocolSwitchingTests
{
    private const string SamsungLine = "[D][remote.samsung:150]: Received Samsung: data=0xE0E040BF, nbits=32";

    [Fact]
    public void Switching_back_to_discovery_keeps_the_protocol_and_lets_you_pick_another()
    {
        using var h = new Harness();
        h.UseNec();
        Assert.True(h.Vm.IsCaptureMode);

        h.Vm.IsDiscoveryMode = true;
        Assert.Equal(SessionMode.Discovery, h.Vm.Session!.Mode);
        Assert.Equal("NEC", h.Vm.ProtocolText);        // still shows what the remote uses

        h.Vm.ProtocolText = "Onkyo";                    // typing a different one is allowed
        h.Vm.UseProtocolCommand.Execute(null);

        Assert.Equal("Onkyo", h.Vm.Session.Protocol);
        Assert.True(h.Vm.IsCaptureMode);
        Assert.Equal("Onkyo", h.Vm.ProtocolText);
    }

    [Fact]
    public void A_protocol_typed_in_discovery_mode_is_not_overwritten_by_new_presses()
    {
        using var h = new Harness();
        h.UseNec();
        h.Vm.IsDiscoveryMode = true;
        h.Vm.ProtocolText = "Samsung";

        h.Press(VolUp, OnkyoVolUp);
        h.Press(VolDown);

        Assert.Equal("Samsung", h.Vm.ProtocolText);
        Assert.Equal("NEC", h.Vm.Session!.Protocol);    // nothing applied until "Use protocol"
    }

    [Fact]
    public void Clicking_a_suggestion_selects_that_protocol_and_starts_capturing()
    {
        using var h = new Harness();
        h.Press(VolUp, OnkyoVolUp, SamsungLine);

        Assert.True(h.Vm.HasProtocolChoices);
        Assert.Contains("Onkyo", h.Vm.ProtocolChoices);

        h.Vm.UsePickedProtocolCommand.Execute("Onkyo");

        Assert.Equal("Onkyo", h.Vm.Session!.Protocol);
        Assert.Equal("Onkyo", h.Vm.ProtocolText);
        Assert.True(h.Vm.IsCaptureMode);
    }

    [Fact]
    public void Empty_suggestions_do_nothing()
    {
        using var h = new Harness();

        h.Vm.UsePickedProtocolCommand.Execute(null);
        h.Vm.UsePickedProtocolCommand.Execute("  ");

        Assert.Null(h.Vm.Session!.Protocol);
        Assert.True(h.Vm.IsDiscoveryMode);
    }

    [Fact]
    public void Suggestions_disappear_when_discovery_starts_over()
    {
        using var h = new Harness();
        h.Press(VolUp, OnkyoVolUp);
        Assert.True(h.Vm.HasProtocolChoices);

        h.Vm.ResetDiscoveryCommand.Execute(null);

        Assert.False(h.Vm.HasProtocolChoices);
        Assert.Empty(h.Vm.ProtocolChoices);

        // and switching to capture and back to discovery starts from nothing too
        h.Press(VolUp, OnkyoVolUp);
        Assert.True(h.Vm.HasProtocolChoices);
        h.Vm.UsePickedProtocolCommand.Execute("NEC");
        h.Vm.IsDiscoveryMode = true;
        Assert.False(h.Vm.HasProtocolChoices);
    }

    [Fact]
    public void A_press_with_several_different_frames_is_called_out_once()
    {
        using var h = new Harness();
        h.UseNec();
        h.Ui.NameAnswer = _ => false;

        h.Press(VolUp, VolDown);   // one press, two different NEC codes
        h.Press(VolUp, VolDown);

        var text = h.Vm.LogText;
        Assert.Contains("This press sent 2 different NEC codes; only the first is used", text);
        Assert.Equal(1, text.Split("This press sent 2 different").Length - 1);   // not repeated on every press
    }

    [Fact]
    public void A_single_frame_per_press_gives_no_warning()
    {
        using var h = new Harness();
        h.UseNec();
        h.Ui.NameAnswer = _ => false;

        h.Press(VolUp);
        h.Press(VolDown);

        Assert.DoesNotContain("different NEC codes", h.Vm.LogText);
    }
}
