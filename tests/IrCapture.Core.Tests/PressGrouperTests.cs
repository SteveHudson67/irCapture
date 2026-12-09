using IrCapture.Core.Capture;
using IrCapture.Core.Parsing;

namespace IrCapture.Core.Tests;

public class PressGrouperTests
{
    private static readonly DateTime T0 = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

    private static DecodedFrame Frame(string protocol = "NEC", string command = "0x1EE1") =>
        new(protocol, new Dictionary<string, string> { ["address"] = "0xD26C", ["command"] = command });

    [Fact]
    public void Frames_inside_the_gap_form_one_press_even_when_held()
    {
        var grouper = new PressGrouper(TimeSpan.FromMilliseconds(200));

        Assert.Null(grouper.Add(Frame(), T0));
        Assert.Null(grouper.Add(Frame(), T0.AddMilliseconds(110)));
        Assert.Null(grouper.Add(Frame(), T0.AddMilliseconds(220)));
        Assert.Null(grouper.Poll(T0.AddMilliseconds(300)));   // only 80 ms since the last frame

        var press = grouper.Poll(T0.AddMilliseconds(450));
        Assert.NotNull(press);
        Assert.Single(press!.Frames);
        Assert.Equal(3, press.FrameCount);
    }

    [Fact]
    public void One_press_decoded_two_ways_keeps_both_decodes()
    {
        var grouper = new PressGrouper(TimeSpan.FromMilliseconds(200));

        grouper.Add(Frame("NEC"), T0);
        grouper.Add(Frame("Onkyo"), T0.AddMilliseconds(3));

        var press = grouper.Poll(T0.AddMilliseconds(400));
        Assert.NotNull(press);
        Assert.Equal(2, press!.Frames.Count);
        Assert.Equal(new[] { "NEC", "Onkyo" }, press.Protocols.ToArray());
    }

    [Fact]
    public void A_frame_after_the_gap_closes_the_previous_press_and_starts_a_new_one()
    {
        var grouper = new PressGrouper(TimeSpan.FromMilliseconds(200));

        grouper.Add(Frame(), T0);
        var first = grouper.Add(Frame("NEC", "0x1FE0"), T0.AddMilliseconds(500));

        Assert.NotNull(first);
        Assert.Equal(1, first!.FrameCount);

        var second = grouper.Poll(T0.AddMilliseconds(900));
        Assert.NotNull(second);
        Assert.Equal("0x1FE0", second!.Frames[0].Parameters["command"]);
    }

    [Fact]
    public void Polling_with_nothing_pending_returns_null()
    {
        var grouper = new PressGrouper(TimeSpan.FromMilliseconds(200));

        Assert.False(grouper.HasPending);
        Assert.Null(grouper.Poll(T0));
    }

    [Fact]
    public void A_closed_press_is_not_returned_twice()
    {
        var grouper = new PressGrouper(TimeSpan.FromMilliseconds(200));

        grouper.Add(Frame(), T0);
        Assert.NotNull(grouper.Poll(T0.AddMilliseconds(300)));
        Assert.Null(grouper.Poll(T0.AddMilliseconds(600)));
    }

    [Fact]
    public void Rejects_a_zero_gap()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new PressGrouper(TimeSpan.Zero));
    }
}
