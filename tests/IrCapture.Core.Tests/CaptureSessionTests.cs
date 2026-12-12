using IrCapture.Core.Capture;
using IrCapture.Core.Model;
using IrCapture.Core.Storage;

namespace IrCapture.Core.Tests;

public class CaptureSessionTests
{
    private const string VolUp = "[D][remote.nec:068]: Received NEC: address=0xD26C, command=0x1EE1";
    private const string VolDown = "[D][remote.nec:068]: Received NEC: address=0xD26C, command=0x1FE0";
    private const string OnkyoVolUp = "[D][remote.onkyo:070]: Received Onkyo: address=0xD26C, command=0x1EE1";

    private sealed class FakeWriter : IProjectWriter
    {
        public int WriteCount;
        public bool Throw;
        public readonly List<string[]> Snapshots = new();

        public void Write(RemoteProject project)
        {
            if (Throw)
            {
                throw new IOException("disk full");
            }

            WriteCount++;
            Snapshots.Add(project.Buttons.Select(b => b.Name).ToArray());
        }
    }

    private sealed class Harness
    {
        public DateTime Now = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);
        public readonly FakeWriter Writer = new();
        public readonly CaptureSession Session;
        public readonly List<CountChangedArgs> Counts = new();
        public readonly List<NameRequestedArgs> NameRequests = new();
        public readonly List<NoticeArgs> Notices = new();
        public readonly List<DiscoveryChangedArgs> Discoveries = new();
        public int ButtonsChanged;

        public Harness(string? protocol = "NEC", SessionMode mode = SessionMode.Capture)
        {
            var project = new RemoteProject { Name = "Test", Protocol = protocol };
            var options = new SessionOptions(TimeSpan.FromMilliseconds(200), 3, new[] { "NEC", "Onkyo" });

            Session = new CaptureSession(project, options, () => Now, Writer);
            Session.SetMode(mode);
            Session.CountChanged += a => Counts.Add(a);
            Session.NameRequested += a => NameRequests.Add(a);
            Session.Notice += a => Notices.Add(a);
            Session.DiscoveryChanged += a => Discoveries.Add(a);
            Session.ButtonsChanged += () => ButtonsChanged++;
        }

        /// <summary>One button press: the given log lines arrive together, then the press ends.</summary>
        public void Press(params string[] lines)
        {
            foreach (var line in lines)
            {
                Session.ProcessLine(line);
            }

            Now = Now.AddMilliseconds(300);
            Session.Tick();
            Now = Now.AddMilliseconds(300);
        }

        public void PressThrice(string line)
        {
            Press(line);
            Press(line);
            Press(line);
        }

        public void Learn(string line, string name)
        {
            PressThrice(line);
            Assert.True(Session.SubmitName(name));
        }
    }

    [Fact]
    public void Three_identical_presses_ask_for_a_name()
    {
        var h = new Harness();

        h.PressThrice(VolUp);

        Assert.Equal(new[] { 1, 2, 3 }, h.Counts.Select(c => c.Count).ToArray());
        Assert.Single(h.NameRequests);
        Assert.Equal(CaptureState.AwaitingName, h.Session.State);
        Assert.Equal("0x1EE1", h.NameRequests[0].Frame.Parameters["command"]);
        Assert.Null(h.NameRequests[0].SuggestedName);
    }

    [Fact]
    public void A_held_button_counts_as_a_single_press()
    {
        var h = new Harness();

        // Four frames 110 ms apart, as a held button would send.
        for (var i = 0; i < 4; i++)
        {
            h.Session.ProcessLine(VolUp);
            h.Now = h.Now.AddMilliseconds(110);
        }

        h.Now = h.Now.AddMilliseconds(300);
        h.Session.Tick();

        Assert.Equal(new[] { 1 }, h.Counts.Select(c => c.Count).ToArray());
    }

    [Fact]
    public void A_different_button_restarts_the_count()
    {
        var h = new Harness();

        h.Press(VolUp);
        h.Press(VolDown);

        Assert.Equal(new[] { 1, 1 }, h.Counts.Select(c => c.Count).ToArray());
        Assert.Contains(h.Notices, n => n.Level == NoticeLevel.Warning);

        h.Press(VolDown);
        h.Press(VolDown);

        Assert.Single(h.NameRequests);
        Assert.Equal("0x1FE0", h.NameRequests[0].Frame.Parameters["command"]);
    }

    [Fact]
    public void Submitting_a_name_saves_the_button_and_starts_over()
    {
        var h = new Harness();

        h.PressThrice(VolUp);
        Assert.True(h.Session.SubmitName("  Volume   Up "));

        var buttons = h.Session.GetButtons();
        Assert.Single(buttons);
        Assert.Equal("Volume Up", buttons[0].Name);
        Assert.Equal("NEC", buttons[0].Protocol);
        Assert.Equal("0x1EE1", buttons[0].Parameters["command"]);
        Assert.Equal(1, h.Writer.WriteCount);
        Assert.Equal(1, h.ButtonsChanged);
        Assert.Equal(CaptureState.Waiting, h.Session.State);

        h.Press(VolDown);
        Assert.Equal(1, h.Counts.Last().Count);
    }

    [Fact]
    public void Capturing_a_known_code_again_suggests_its_existing_name()
    {
        var h = new Harness();
        h.Learn(VolUp, "Volume Up");

        h.PressThrice(VolUp);

        Assert.Equal("Volume Up", h.NameRequests.Last().SuggestedName);
    }

    [Fact]
    public void A_new_name_for_a_known_code_renames_it()
    {
        var h = new Harness();
        h.Learn(VolUp, "Volume Up");

        h.PressThrice(VolUp);
        Assert.True(h.Session.SubmitName("Vol +"));

        Assert.Equal(new[] { "Vol +" }, h.Session.GetButtons().Select(b => b.Name).ToArray());
        Assert.Contains(h.Notices, n => n.Message.Contains("Renamed"));
    }

    [Fact]
    public void An_existing_name_with_a_new_code_replaces_the_code()
    {
        var h = new Harness();
        h.Learn(VolUp, "Volume Up");

        h.PressThrice(VolDown);
        Assert.True(h.Session.SubmitName("volume up"));

        var buttons = h.Session.GetButtons();
        Assert.Single(buttons);
        Assert.Equal("volume up", buttons[0].Name);
        Assert.Equal("0x1FE0", buttons[0].Parameters["command"]);
        Assert.Contains(h.Notices, n => n.Message.Contains("Replaced"));
    }

    [Fact]
    public void A_new_capture_can_be_flagged_disabled_by_default()
    {
        var h = new Harness();

        h.PressThrice(VolUp);
        Assert.True(h.Session.SubmitName("Volume Up", disabledByDefault: true));
        h.PressThrice(VolDown);
        Assert.True(h.Session.SubmitName("Volume Down"));

        var buttons = h.Session.GetButtons();
        Assert.True(buttons.Single(b => b.Name == "Volume Up").DisabledByDefault);
        Assert.False(buttons.Single(b => b.Name == "Volume Down").DisabledByDefault);
    }

    [Fact]
    public void Redoing_a_capture_keeps_the_flag_unless_a_new_one_is_given()
    {
        var h = new Harness();
        h.PressThrice(VolUp);
        Assert.True(h.Session.SubmitName("Volume Up", true));

        h.PressThrice(VolUp);
        Assert.True(h.Session.SubmitName("Volume Up"));
        Assert.True(h.Session.GetButtons().Single().DisabledByDefault);

        h.PressThrice(VolUp);
        Assert.True(h.Session.SubmitName("Volume Up", false));
        Assert.False(h.Session.GetButtons().Single().DisabledByDefault);
    }

    [Fact]
    public void CheckManual_sees_captured_buttons()
    {
        var h = new Harness();
        h.Learn(VolUp, "Volume Up");

        var sameCode = new IrCapture.Core.Parsing.DecodedFrame("NEC", new[]
        {
            new KeyValuePair<string, string>("address", "0xD26C"),
            new KeyValuePair<string, string>("command", "0x1EE1"),
        });

        Assert.Contains("Volume Up", h.Session.CheckManual("Another name", sameCode));
        Assert.False(h.Session.AddManual("Another name", sameCode, null, false, null, out var message));
        Assert.Contains("already uses this code", message);
    }

    [Fact]
    public void A_blank_name_is_rejected_and_the_capture_is_kept()
    {
        var h = new Harness();
        h.PressThrice(VolUp);

        Assert.False(h.Session.SubmitName("   "));

        Assert.Equal(CaptureState.AwaitingName, h.Session.State);
        Assert.Empty(h.Session.GetButtons());
        Assert.Contains(h.Notices, n => n.Level == NoticeLevel.Warning);
    }

    [Fact]
    public void Extra_presses_while_waiting_for_a_name_are_ignored()
    {
        var h = new Harness();
        h.PressThrice(VolUp);

        h.Press(VolDown);

        Assert.Equal(3, h.Counts.Count);
        Assert.Equal(CaptureState.AwaitingName, h.Session.State);
    }

    [Fact]
    public void Cancel_abandons_the_capture()
    {
        var h = new Harness();
        h.Press(VolUp);
        h.Press(VolUp);

        h.Session.Cancel();

        Assert.Equal(CaptureState.Waiting, h.Session.State);
        Assert.Equal(0, h.Session.Count);

        h.Press(VolUp);
        Assert.Equal(1, h.Counts.Last().Count);
    }

    [Fact]
    public void Presses_that_do_not_decode_as_the_chosen_protocol_are_ignored()
    {
        var h = new Harness(protocol: "Onkyo");

        h.Press(VolUp);

        Assert.Empty(h.Counts);
        Assert.Equal(CaptureState.Waiting, h.Session.State);
        Assert.Contains(h.Notices, n => n.Level == NoticeLevel.Info);
    }

    [Fact]
    public void Capturing_without_a_protocol_warns()
    {
        var h = new Harness(protocol: null, mode: SessionMode.Capture);

        h.Press(VolUp);

        Assert.Empty(h.Counts);
        Assert.Contains(h.Notices, n => n.Level == NoticeLevel.Warning);
    }

    [Fact]
    public void Discovery_tallies_protocols_and_lists_those_seen_on_every_press()
    {
        var h = new Harness(protocol: null, mode: SessionMode.Discovery);

        h.Press(VolUp, OnkyoVolUp);
        h.Press(VolDown);

        var last = h.Discoveries.Last();
        Assert.Equal(2, last.PressesSeen);
        Assert.Equal(2, last.Tally["NEC"]);
        Assert.Equal(1, last.Tally["Onkyo"]);
        Assert.Equal(new[] { "NEC" }, last.CommonProtocols.ToArray());
    }

    [Fact]
    public void Common_protocols_follow_the_preference_order()
    {
        var h = new Harness(protocol: null, mode: SessionMode.Discovery);

        h.Press(OnkyoVolUp, VolUp);

        Assert.Equal(new[] { "NEC", "Onkyo" }, h.Discoveries.Last().CommonProtocols.ToArray());
    }

    [Fact]
    public void Selecting_a_protocol_saves_it_and_switching_modes_works()
    {
        var h = new Harness(protocol: null, mode: SessionMode.Discovery);

        h.Session.SelectProtocol("NEC");
        h.Session.SetMode(SessionMode.Capture);

        Assert.Equal("NEC", h.Session.Protocol);
        Assert.Equal(SessionMode.Capture, h.Session.Mode);
        Assert.Equal(1, h.Writer.WriteCount);
    }

    [Fact]
    public void A_failed_save_keeps_the_capture_so_it_can_be_retried()
    {
        var h = new Harness();
        h.PressThrice(VolUp);
        h.Writer.Throw = true;

        Assert.False(h.Session.SubmitName("Volume Up"));
        Assert.Equal(CaptureState.AwaitingName, h.Session.State);
        Assert.Contains(h.Notices, n => n.Level == NoticeLevel.Error);

        h.Writer.Throw = false;
        Assert.True(h.Session.SubmitName("Volume Up"));
        Assert.Single(h.Session.GetButtons());
    }

    [Fact]
    public void Buttons_are_kept_sorted_by_name_ignoring_case()
    {
        var h = new Harness();

        h.Learn(VolUp, "volume up");
        h.Learn(VolDown, "Mute");

        Assert.Equal(new[] { "Mute", "volume up" }, h.Session.GetButtons().Select(b => b.Name).ToArray());
        Assert.Equal(new[] { "Mute", "volume up" }, h.Writer.Snapshots.Last());
    }

    [Fact]
    public void Delete_removes_a_button_and_saves()
    {
        var h = new Harness();
        h.Learn(VolUp, "Volume Up");

        Assert.True(h.Session.Delete("volume up"));
        Assert.Empty(h.Session.GetButtons());
        Assert.False(h.Session.Delete("volume up"));
        Assert.Equal(2, h.Writer.WriteCount);
    }


    [Fact]
    public void The_device_id_is_cleaned_and_saved_only_when_it_changes()
    {
        var h = new Harness();

        h.Session.SetDeviceId("Onkyo RC-709M");
        Assert.Equal("onkyo_rc_709m", h.Session.DeviceId);
        Assert.Equal(1, h.Writer.WriteCount);

        h.Session.SetDeviceId("onkyo_rc_709m");
        Assert.Equal(1, h.Writer.WriteCount);

        h.Session.SetDeviceId("   ");
        Assert.Null(h.Session.DeviceId);
        Assert.Equal(2, h.Writer.WriteCount);
    }

    [Fact]
    public void Disabled_by_default_is_saved_and_survives_capturing_the_button_again()
    {
        var h = new Harness();
        h.Learn(VolUp, "Volume Up");

        Assert.Equal(1, h.Session.SetDisabledByDefault(new[] { "volume up" }, true));
        Assert.True(h.Session.GetButtons()[0].DisabledByDefault);
        Assert.Equal(0, h.Session.SetDisabledByDefault(new[] { "Volume Up" }, true));
        Assert.Equal(2, h.ButtonsChanged);   // one for naming the button, one for the flag

        h.PressThrice(VolUp);
        Assert.True(h.Session.SubmitName("Vol +"));

        var button = Assert.Single(h.Session.GetButtons());
        Assert.Equal("Vol +", button.Name);
        Assert.True(button.DisabledByDefault);
    }

    [Fact]
    public void Buttons_can_be_renamed_categorised_and_given_notes_from_the_list()
    {
        var h = new Harness();
        h.Learn(VolUp, "Volume Up");
        h.Learn(VolDown, "Volume Down");

        Assert.True(h.Session.Rename("Volume Down", "Vol -"));
        Assert.False(h.Session.Rename("Vol -", "volume up"));
        Assert.Contains(h.Notices, n => n.Message.Contains("already"));

        Assert.Equal(2, h.Session.SetCategory(new[] { "Vol -", "Volume Up" }, "Config"));
        Assert.Equal(0, h.Session.SetCategory(new[] { "Vol -" }, "bogus"));
        Assert.True(h.Session.SetNotes("Vol -", "quiet"));

        var buttons = h.Session.GetButtons();
        Assert.Equal(new[] { "Vol -", "Volume Up" }, buttons.Select(b => b.Name).ToArray());
        Assert.All(buttons, b => Assert.Equal("config", b.Category));
        Assert.Equal("quiet", buttons[0].Notes);
    }

    [Fact]
    public void A_hidden_code_can_be_added_by_hand_and_then_deleted()
    {
        var h = new Harness();
        var frame = ManualCodes.Sony(98, 1);

        Assert.True(h.Session.AddManual("Aspect Ratio", frame, "cycles modes", true, "config", out var message));
        Assert.Null(message);

        var button = Assert.Single(h.Session.GetButtons());
        Assert.True(button.Manual);
        Assert.True(button.DisabledByDefault);
        Assert.Equal("config", button.Category);
        Assert.Equal("cycles modes", button.Notes);

        Assert.False(h.Session.AddManual("aspect ratio", frame, null, false, null, out var refusal));
        Assert.Contains("already", refusal);

        Assert.Equal(1, h.Session.DeleteMany(new[] { "ASPECT RATIO", "no such button" }));
        Assert.Empty(h.Session.GetButtons());
    }

    [Fact]
    public void The_repeat_setting_is_clamped_and_saved_only_when_it_changes()
    {
        var h = new Harness();

        h.Session.SetRepeat(4, 28);
        Assert.Equal(4, h.Session.RepeatTimes);
        Assert.Equal(28, h.Session.RepeatWaitMs);
        Assert.Equal(1, h.Writer.WriteCount);

        h.Session.SetRepeat(4, 28);
        Assert.Equal(1, h.Writer.WriteCount);

        h.Session.SetRepeat(99, 5000);
        Assert.Equal(20, h.Session.RepeatTimes);
        Assert.Equal(1000, h.Session.RepeatWaitMs);
    }
}
