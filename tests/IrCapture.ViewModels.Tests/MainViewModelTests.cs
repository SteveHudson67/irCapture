using IrCapture.Core.Capture;
using IrCapture.Core.Model;
using IrCapture.ViewModels;
using static IrCapture.ViewModels.Tests.Harness;

namespace IrCapture.ViewModels.Tests;

public class MainViewModelTests
{
    private static void AddSony(Harness h, string name, int command, bool disabled = false)
    {
        Assert.True(h.Vm.Session!.AddManual(name, ManualCodes.Sony(command, 1), null, disabled, null, out var message), message);
    }

    // ---- Start up ----------------------------------------------------------------------------------

    [Fact]
    public void Starting_up_opens_a_new_project_in_the_default_place_and_lists_the_ports()
    {
        using var h = new Harness();

        Assert.NotNull(h.Vm.Session);
        Assert.Equal(h.DefaultPath, h.Vm.ProjectPath);
        Assert.Contains(h.DefaultPath, h.Vm.RemoteLabel);
        Assert.Equal(new[] { "COM3", "COM4" }, h.Vm.Ports.ToArray());
        Assert.Equal("COM3", h.Vm.SelectedPort);
        Assert.Empty(h.Vm.Buttons);
        Assert.StartsWith("Discovery:", h.Vm.StateText);
        Assert.False(h.Vm.IsCaptureMode);
        Assert.True(h.Vm.IsDiscoveryMode);
    }

    [Fact]
    public void The_last_project_and_port_come_back_next_time()
    {
        string dir;
        using (var first = new Harness())
        {
            dir = first.Dir;
            first.UseNec();
            first.Learn(VolUp, "Volume Up");
            first.Vm.SelectedPort = "COM4";
            first.Vm.ToggleConnectionCommand.Execute(null);   // remembers COM4
            first.Vm.Shutdown();

            using var second = new Harness(dir);
            Assert.Equal("Volume Up", Assert.Single(second.Vm.Buttons).Name);
            Assert.Equal("COM4", second.Vm.SelectedPort);
            Assert.True(second.Vm.IsCaptureMode);
            Assert.Equal("NEC", second.Vm.ProtocolText);
        }
    }

    [Fact]
    public void A_project_that_cannot_be_read_is_reported_and_a_fresh_one_is_started()
    {
        var dir = Path.Combine(Path.GetTempPath(), "ircapture-vm-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "settings.json"), "{ \"lastProjectPath\": \"" + Path.Combine(dir, "broken.json").Replace("\\", "\\\\") + "\" }");
        File.WriteAllText(Path.Combine(dir, "broken.json"), "this is not json");

        using var h = new Harness(dir);

        Assert.Contains("Could not open", Assert.Single(h.Ui.Messages));
        Assert.Equal(h.DefaultPath, h.Vm.ProjectPath);
    }

    // ---- Capture -----------------------------------------------------------------------------------

    [Fact]
    public void Capturing_a_button_prompts_for_a_name_and_adds_a_row_with_the_decoded_code()
    {
        using var h = new Harness();
        h.UseNec();

        Assert.True(h.Vm.IsCaptureMode);
        h.Learn(VolUp, "Volume Up");

        var row = Assert.Single(h.Vm.Buttons);
        Assert.Equal("Volume Up", row.Name);
        Assert.Equal("NEC", row.Protocol);
        Assert.Equal("NEC device 108, subdevice 210, function 225", row.CodeText);
        Assert.Contains("address 0xD26C", row.CodeTooltip);
        Assert.Equal("Captured", row.Source);
        Assert.False(row.DisabledByDefault);
        Assert.Contains("Press a button 3 times", h.Vm.StateText);
        Assert.True(File.Exists(h.DefaultPath));
        Assert.True(File.Exists(Path.ChangeExtension(h.DefaultPath, ".yaml")));
    }

    [Fact]
    public void The_count_and_frame_follow_the_presses()
    {
        using var h = new Harness();
        h.UseNec();
        h.Ui.NameAnswer = _ => false;

        h.Press(VolUp);
        Assert.Equal("1 / 3", h.Vm.CountText);
        Assert.Contains("NEC", h.Vm.FrameText);
        Assert.Contains("0x1EE1", h.Vm.FrameText);
        Assert.True(h.Vm.CanCancel);
        Assert.True(h.Vm.CancelCommand.CanExecute(null));

        h.Vm.CancelCommand.Execute(null);

        Assert.Equal("—", h.Vm.CountText);
        Assert.False(h.Vm.CanCancel);
    }

    [Fact]
    public void Discarding_the_name_prompt_cancels_the_capture()
    {
        using var h = new Harness();
        h.UseNec();
        h.Ui.NameAnswer = _ => false;

        h.PressThrice(VolUp);

        Assert.Empty(h.Vm.Buttons);
        Assert.Equal(CaptureState.Waiting, h.Vm.Session!.State);
    }

    [Fact]
    public void The_disabled_tick_is_remembered_for_the_next_new_button()
    {
        using var h = new Harness();
        h.UseNec();

        h.Learn(VolUp, "Volume Up", disabled: true);
        Assert.False(h.Ui.NamePrompts[0].Disabled);   // the very first prompt starts unticked

        h.Ui.NameAnswer = vm =>
        {
            vm.Name = "Volume Down";
            return true;                                        // leaves the remembered tick alone
        };
        h.PressThrice(VolDown);

        Assert.True(h.Ui.NamePrompts[1].Disabled);     // started ticked, like the last choice
        Assert.True(h.Vm.Buttons.Single(b => b.Name == "Volume Down").DisabledByDefault);
    }

    [Fact]
    public void Recapturing_a_stored_button_starts_from_its_own_flag_and_name()
    {
        using var h = new Harness();
        h.UseNec();
        h.Learn(VolUp, "Volume Up", disabled: true);
        h.Learn(VolDown, "Volume Down", disabled: false);

        h.Ui.NameAnswer = _ => true;
        h.PressThrice(VolUp);

        var prompt = h.Ui.NamePrompts.Last();
        Assert.Equal("Volume Up", prompt.Name);
        Assert.True(prompt.Disabled);                           // its own flag, not the last choice (false)
        Assert.Contains("already has a name", prompt.PromptText);
        Assert.Equal(2, h.Vm.Buttons.Count);
    }

    [Fact]
    public void A_blank_name_counts_as_discarding()
    {
        using var h = new Harness();
        h.UseNec();
        h.Ui.NameAnswer = vm =>
        {
            vm.Name = "   ";
            return true;
        };

        h.PressThrice(VolUp);

        Assert.Empty(h.Vm.Buttons);
        Assert.Equal(CaptureState.Waiting, h.Vm.Session!.State);
    }

    [Fact]
    public void Naming_a_button_with_a_name_in_use_replaces_that_buttons_code()
    {
        using var h = new Harness();
        h.UseNec();
        h.Learn(VolDown, "Volume");
        h.Learn(VolUp, "Volume");

        var row = Assert.Single(h.Vm.Buttons);
        Assert.Contains("function 225", row.CodeText);   // the 0x1EE1 code now sits under that name
        Assert.Contains("Replaced the previous code", h.Vm.LogText);
    }

    [Fact]
    public void Using_a_protocol_switches_to_capture_mode()
    {
        using var h = new Harness();
        Assert.True(h.Vm.IsDiscoveryMode);

        h.Vm.ProtocolText = "NEC";
        h.Vm.UseProtocolCommand.Execute(null);

        Assert.True(h.Vm.IsCaptureMode);
        Assert.Equal("NEC", h.Vm.Session!.Protocol);
        Assert.False(h.Vm.IsDiscoveryMode);
    }

    [Fact]
    public void The_mode_radio_buttons_switch_the_session()
    {
        using var h = new Harness();
        h.UseNec();

        h.Vm.IsDiscoveryMode = true;
        Assert.Equal(SessionMode.Discovery, h.Vm.Session!.Mode);
        Assert.False(h.Vm.IsCaptureMode);
        Assert.Contains("Discovery", h.Vm.StateText);

        h.Vm.IsCaptureMode = true;
        Assert.Equal(SessionMode.Capture, h.Vm.Session.Mode);
        Assert.True(h.Vm.IsCaptureMode);
    }

    [Fact]
    public void Discovery_lists_the_protocols_that_decoded_on_every_press()
    {
        using var h = new Harness();

        h.Press(VolUp, OnkyoVolUp);

        Assert.Contains("1 press(es) seen", h.Vm.DiscoveryText);
        Assert.Contains("Decoded on every press", h.Vm.DiscoveryText);
        Assert.Equal(new[] { "NEC", "Onkyo" }, h.Vm.ProtocolChoices.OrderBy(p => p).ToArray());
        Assert.Contains("NEC", h.Vm.FrameText);
        Assert.Contains("Onkyo", h.Vm.FrameText);

        h.Vm.ResetDiscoveryCommand.Execute(null);
        Assert.Equal(string.Empty, h.Vm.DiscoveryText);
    }

    [Fact]
    public void The_device_id_is_cleaned_when_applied()
    {
        using var h = new Harness();

        h.Vm.DeviceIdText = "Sceptre TV";
        h.Vm.ApplyDeviceIdCommand.Execute(null);

        Assert.Equal(h.Vm.Session!.DeviceId, h.Vm.DeviceIdText);
        Assert.Equal("sceptre_tv", h.Vm.DeviceIdText);
    }

    [Fact]
    public void Changing_the_repeat_boxes_updates_the_remote()
    {
        using var h = new Harness();

        h.Vm.RepeatTimes = 4;
        h.Vm.RepeatWaitMs = 28;

        Assert.Equal(4, h.Vm.Session!.RepeatTimes);
        Assert.Equal(28, h.Vm.Session.RepeatWaitMs);

        h.Vm.RepeatTimes = 500;   // out of range, clamped
        Assert.Equal(RemoteProject.MaxRepeatTimes, h.Vm.Session.RepeatTimes);
    }

    // ---- The table ---------------------------------------------------------------------------------

    [Fact]
    public void Editing_a_cell_changes_the_button()
    {
        using var h = new Harness();
        AddSony(h, "Aspect Ratio", 98);
        var row = h.Vm.Buttons.Single();

        row.Notes = "Alternates: Auto, Normal, Wide";
        row.DisabledByDefault = true;
        row.Category = "Config";

        var button = h.Vm.Session!.GetButtons().Single();
        Assert.Equal("Alternates: Auto, Normal, Wide", button.Notes);
        Assert.True(button.DisabledByDefault);
        Assert.Equal(EntityCategories.Config, button.Category);
        Assert.Same(row, h.Vm.Buttons.Single());   // the row was updated, not replaced
    }

    [Fact]
    public void Renaming_a_row_renames_the_button_and_a_refused_name_is_put_back()
    {
        using var h = new Harness();
        AddSony(h, "Picture", 90);
        AddSony(h, "Aspect Ratio", 98);
        var picture = h.Vm.Buttons.Single(b => b.Name == "Picture");

        picture.Name = "Picture Mode";
        Assert.Equal("Picture Mode", picture.CommittedName);
        Assert.Same(picture, h.Vm.Buttons.Single(b => b.Name == "Picture Mode"));   // same row, not a replacement
        Assert.Contains(h.Vm.Session!.GetButtons(), b => b.Name == "Picture Mode");
        Assert.Equal(new[] { "Aspect Ratio", "Picture Mode" }, h.Vm.Buttons.Select(b => b.Name).ToArray());

        picture.Name = "aspect ratio";   // already taken
        Assert.Equal("Picture Mode", picture.Name);
        Assert.Equal("Picture Mode", picture.CommittedName);
    }

    [Fact]
    public void The_table_stays_in_order_and_keeps_its_rows_when_buttons_are_added_and_removed()
    {
        using var h = new Harness();
        AddSony(h, "Mute", 20);
        AddSony(h, "Power", 21);
        var mute = h.Vm.Buttons[0];
        var power = h.Vm.Buttons[1];

        AddSony(h, "Menu", 96);
        AddSony(h, "Zoom", 97);

        Assert.Equal(new[] { "Menu", "Mute", "Power", "Zoom" }, h.Vm.Buttons.Select(b => b.Name).ToArray());
        Assert.Same(mute, h.Vm.Buttons[1]);
        Assert.Same(power, h.Vm.Buttons[2]);

        h.Vm.Session!.Delete("Menu");
        Assert.Equal(new[] { "Mute", "Power", "Zoom" }, h.Vm.Buttons.Select(b => b.Name).ToArray());
        Assert.Same(mute, h.Vm.Buttons[0]);
    }

    [Fact]
    public void Manual_buttons_are_marked_and_decoded()
    {
        using var h = new Harness();
        AddSony(h, "Picture", 90);

        var row = h.Vm.Buttons.Single();

        Assert.Equal("Manual", row.Source);
        Assert.Equal("Sony 12-bit, address 1, command 90", row.CodeText);
        Assert.Contains("0x5A", row.CodeTooltip);
    }

    // ---- Selection and bulk edits ------------------------------------------------------------------

    [Fact]
    public void Bulk_commands_only_run_with_a_selection()
    {
        using var h = new Harness();
        AddSony(h, "A", 1);
        AddSony(h, "B", 2);
        Assert.False(h.Vm.DisableSelectedCommand.CanExecute(null));
        Assert.False(h.Vm.DeleteSelectedCommand.CanExecute(null));

        h.Vm.SetSelection(h.Vm.Buttons);
        Assert.True(h.Vm.DisableSelectedCommand.CanExecute(null));

        h.Vm.DisableSelectedCommand.Execute(null);
        Assert.All(h.Vm.Buttons, b => Assert.True(b.DisabledByDefault));

        h.Vm.EnableSelectedCommand.Execute(null);
        Assert.All(h.Vm.Buttons, b => Assert.False(b.DisabledByDefault));
    }

    [Fact]
    public void Deleting_asks_first()
    {
        using var h = new Harness();
        AddSony(h, "A", 1);
        AddSony(h, "B", 2);
        h.Vm.SetSelection(new[] { h.Vm.Buttons[0] });

        h.Ui.ConfirmAnswer = false;
        h.Vm.DeleteSelectedCommand.Execute(null);
        Assert.Equal(2, h.Vm.Buttons.Count);
        Assert.Equal("Delete \"A\"?", Assert.Single(h.Ui.Confirms));

        h.Ui.ConfirmAnswer = true;
        h.Vm.DeleteSelectedCommand.Execute(null);
        Assert.Equal("B", Assert.Single(h.Vm.Buttons).Name);
    }

    [Fact]
    public void Pasting_sets_the_notes_of_every_selected_row()
    {
        using var h = new Harness();
        AddSony(h, "Panel Power", 1);
        AddSony(h, "Panel Source", 2);
        AddSony(h, "Other", 3);
        h.Vm.SetSelection(h.Vm.Buttons.Where(b => b.Name.StartsWith("Panel")));

        h.Vm.PasteNotes("In the box at the\r\nbottom of the remote\n");

        var notes = h.Vm.Session!.GetButtons().ToDictionary(b => b.Name, b => b.Notes);
        Assert.Equal("In the box at the bottom of the remote", notes["Panel Power"]);
        Assert.Equal("In the box at the bottom of the remote", notes["Panel Source"]);
        Assert.Null(notes["Other"]);
        Assert.Contains("Notes set on 2 buttons", h.Vm.LogText);
    }

    [Fact]
    public void Pasting_from_the_clipboard_command_uses_the_clipboard_and_ignores_empty_text()
    {
        using var h = new Harness();
        AddSony(h, "A", 1);
        h.Vm.SetSelection(h.Vm.Buttons);

        h.Ui.Clipboard = "  ";
        h.Vm.PasteNotesCommand.Execute(null);
        Assert.Null(h.Vm.Session!.GetButtons().Single().Notes);

        h.Ui.Clipboard = "from the clipboard";
        h.Vm.PasteNotesCommand.Execute(null);
        Assert.Equal("from the clipboard", h.Vm.Session.GetButtons().Single().Notes);
        Assert.Equal("from the clipboard", h.Vm.Buttons.Single().Notes);
    }

    // ---- Dialogs -----------------------------------------------------------------------------------

    [Fact]
    public void Adding_by_hand_goes_through_the_dialog()
    {
        using var h = new Harness();
        h.Ui.AddAnswer = vm =>
        {
            vm.Name = "Picture";
            vm.SonyCommand = 90;
            vm.Notes = "Alternates: Vivid, Standard";
            vm.DisabledByDefault = true;
            return vm.TryAccept();
        };

        h.Vm.AddManualCommand.Execute(null);

        var row = Assert.Single(h.Vm.Buttons);
        Assert.Equal("Picture", row.Name);
        Assert.Equal("Manual", row.Source);
        Assert.True(row.DisabledByDefault);
        Assert.Equal("Alternates: Vivid, Standard", row.Notes);
    }

    [Fact]
    public void Adding_by_hand_cannot_repeat_a_code()
    {
        using var h = new Harness();
        AddSony(h, "YPbPr", 69);
        string? error = null;
        h.Ui.AddAnswer = vm =>
        {
            vm.Name = "source_ypbpr";
            vm.SonyCommand = 69;
            var accepted = vm.TryAccept();
            error = vm.ErrorText;
            return accepted;
        };

        h.Vm.AddManualCommand.Execute(null);

        Assert.Equal("\"YPbPr\" already uses this code.", error);
        Assert.Single(h.Vm.Buttons);
    }

    [Fact]
    public void Copying_the_yaml_puts_it_on_the_clipboard()
    {
        using var h = new Harness();
        h.Vm.CopyYamlCommand.Execute(null);
        Assert.Null(h.Ui.Clipboard);
        Assert.Contains("Nothing to copy", h.Vm.LogText);

        h.UseNec();
        h.Learn(VolUp, "Volume Up");
        h.Vm.CopyYamlCommand.Execute(null);

        Assert.Contains("Volume Up", h.Ui.Clipboard);
        Assert.Contains("transmit_nec", h.Ui.Clipboard);
        Assert.Contains("YAML copied", h.Vm.LogText);
    }

    [Fact]
    public void Changing_settings_keeps_the_buttons_and_the_repeat_and_saves_the_settings()
    {
        using var h = new Harness();
        h.UseNec();
        h.Learn(VolUp, "Volume Up");
        h.Vm.RepeatTimes = 4;
        h.Vm.RepeatWaitMs = 28;
        h.Vm.IsDiscoveryMode = true;
        var before = h.Vm.Session;

        h.Ui.SettingsAnswer = vm =>
        {
            vm.RequiredPresses = 2;
            vm.YamlIncludeComments = false;
            return true;
        };
        h.Vm.ShowSettingsCommand.Execute(null);

        Assert.NotSame(before, h.Vm.Session);
        Assert.Equal(2, h.Vm.Session!.RequiredPresses);
        Assert.Equal("Volume Up", Assert.Single(h.Vm.Buttons).Name);
        Assert.Equal(4, h.Vm.Session.RepeatTimes);
        Assert.Equal(28, h.Vm.Session.RepeatWaitMs);
        Assert.Equal(SessionMode.Discovery, h.Vm.Session.Mode);
        Assert.Contains("\"requiredPresses\": 2", File.ReadAllText(h.Store.FilePath));
        Assert.DoesNotContain("# IrCapture", File.ReadAllText(Path.ChangeExtension(h.DefaultPath, ".yaml")));
    }

    [Fact]
    public void Cancelling_the_settings_dialog_changes_nothing()
    {
        using var h = new Harness();
        var before = h.Vm.Session;

        h.Vm.ShowSettingsCommand.Execute(null);

        Assert.Same(before, h.Vm.Session);
        Assert.Equal(3, h.Vm.Settings.RequiredPresses);
    }

    // ---- Projects ----------------------------------------------------------------------------------

    [Fact]
    public void Opening_and_creating_projects()
    {
        using var h = new Harness();
        AddSony(h, "Picture", 90);
        var first = h.DefaultPath;

        var other = Path.Combine(h.Dir, "tv.json");
        h.Ui.NewProject = other;
        h.Vm.NewProjectCommand.Execute(null);
        Assert.Equal(other, h.Vm.ProjectPath);
        Assert.Empty(h.Vm.Buttons);
        Assert.Contains("tv", h.Vm.RemoteLabel);

        h.Ui.ProjectToOpen = first;
        h.Vm.OpenProjectCommand.Execute(null);
        Assert.Equal(first, h.Vm.ProjectPath);
        Assert.Equal("Picture", Assert.Single(h.Vm.Buttons).Name);
    }

    [Fact]
    public void An_empty_file_from_a_save_dialog_opens_as_a_new_project()
    {
        using var h = new Harness();
        var empty = Path.Combine(h.Dir, "bedroom_tv.json");
        File.WriteAllBytes(empty, Array.Empty<byte>());
        h.Ui.NewProject = empty;

        h.Vm.NewProjectCommand.Execute(null);

        Assert.Equal(empty, h.Vm.ProjectPath);
        Assert.Contains("bedroom_tv", h.Vm.RemoteLabel);
        Assert.Empty(h.Ui.Messages);
    }

    [Fact]
    public void Cancelling_a_picker_changes_nothing()
    {
        using var h = new Harness();
        var path = h.Vm.ProjectPath;
        h.Ui.ProjectToOpen = null;
        h.Ui.NewProject = null;

        h.Vm.OpenProjectCommand.Execute(null);
        h.Vm.NewProjectCommand.Execute(null);

        Assert.Equal(path, h.Vm.ProjectPath);
    }

    [Fact]
    public void A_broken_project_file_is_reported_and_the_current_project_stays()
    {
        using var h = new Harness();
        var path = h.Vm.ProjectPath;
        var broken = Path.Combine(h.Dir, "broken.json");
        File.WriteAllText(broken, "{ nope");
        h.Ui.ProjectToOpen = broken;

        h.Vm.OpenProjectCommand.Execute(null);

        Assert.Contains("Could not open", Assert.Single(h.Ui.Messages));
        Assert.Equal(path, h.Vm.ProjectPath);
    }

    // ---- Input -------------------------------------------------------------------------------------

    [Fact]
    public void Connecting_reads_lines_until_disconnected()
    {
        using var h = new Harness();
        h.UseNec();
        h.Ui.NameAnswer = vm => { vm.Name = "Volume Up"; return true; };

        h.Vm.SelectedPort = "COM4";
        h.Vm.ToggleConnectionCommand.Execute(null);

        Assert.True(h.Vm.IsConnected);
        Assert.Equal("Disconnect", h.Vm.ConnectButtonText);
        Assert.Equal("Connected to COM4", h.Vm.ConnectionText);
        Assert.Equal(("COM4", 115200), h.Sources.LastRequest);
        Assert.True(h.Sources.Last!.IsOpen);

        // Three presses arrive from the input; the clock moves between them as in the capture tests.
        for (var i = 0; i < 3; i++)
        {
            h.Sources.Last.Emit(VolUp);
            h.Now = h.Now.AddMilliseconds(300);
            h.Vm.Session!.Tick();
            h.Now = h.Now.AddMilliseconds(300);
        }

        Assert.Equal("Volume Up", Assert.Single(h.Vm.Buttons).Name);

        h.Vm.ToggleConnectionCommand.Execute(null);
        Assert.False(h.Vm.IsConnected);
        Assert.Equal("Connect", h.Vm.ConnectButtonText);
        Assert.Equal("Not connected", h.Vm.ConnectionText);
        Assert.False(h.Sources.Last.IsOpen);
        Assert.True(h.Sources.Last.Disposed);
    }

    [Fact]
    public void Connecting_without_a_port_explains_what_to_do()
    {
        using var h = new Harness();
        h.Vm.SelectedPort = "  ";

        h.Vm.ToggleConnectionCommand.Execute(null);

        Assert.Contains("Choose a serial port", Assert.Single(h.Ui.Messages));
        Assert.False(h.Vm.IsConnected);
    }

    [Fact]
    public void A_port_that_will_not_open_is_reported()
    {
        using var h = new Harness();
        h.Sources.OpenFails = new UnauthorizedAccessException("Permission denied");

        h.Vm.ToggleConnectionCommand.Execute(null);

        Assert.Contains("Permission denied", Assert.Single(h.Ui.Messages));
        Assert.False(h.Vm.IsConnected);
        Assert.True(h.Sources.Last!.Disposed);
    }

    [Fact]
    public void An_input_error_is_logged_and_disconnects()
    {
        using var h = new Harness();
        h.Vm.ToggleConnectionCommand.Execute(null);

        h.Sources.Last!.Fail("device unplugged");

        Assert.Contains("Input error: device unplugged", h.Vm.LogText);
        Assert.False(h.Vm.IsConnected);
    }

    [Fact]
    public void Raw_lines_are_logged_only_when_asked_for()
    {
        using var h = new Harness();
        h.Vm.ToggleConnectionCommand.Execute(null);

        h.Sources.Last!.Emit("hello");
        Assert.DoesNotContain("> hello", h.Vm.LogText);

        h.Vm.ShowRaw = true;
        h.Sources.Last.Emit("hello again");
        Assert.Contains("> hello again", h.Vm.LogText);
    }

    [Fact]
    public void Replaying_a_file_starts_an_input_from_it()
    {
        using var h = new Harness();
        var file = Path.Combine(h.Dir, "replay.txt");
        File.WriteAllText(file, VolUp + "\n");
        h.Ui.ReplayFile = file;

        h.Vm.ReplayFileCommand.Execute(null);

        Assert.Equal("Replaying replay.txt", h.Vm.ConnectionText);
        Assert.True(h.Vm.IsConnected);
    }

    [Fact]
    public void Replay_cancelled_or_missing_does_nothing_or_reports()
    {
        using var h = new Harness();
        h.Ui.ReplayFile = null;
        h.Vm.ReplayFileCommand.Execute(null);
        Assert.False(h.Vm.IsConnected);

        h.Ui.ReplayFile = Path.Combine(h.Dir, "nope.txt");
        h.Vm.ReplayFileCommand.Execute(null);
        Assert.False(h.Vm.IsConnected);
        Assert.Single(h.Ui.Messages);
    }

    [Fact]
    public void The_log_keeps_only_its_recent_part_when_it_grows_large()
    {
        using var h = new Harness();

        for (var i = 0; i < 3000; i++)
        {
            h.Vm.AppendLog(new string('x', 50) + i);
        }

        Assert.True(h.Vm.LogText.Length < 125_000);
        Assert.EndsWith("2999\n", h.Vm.LogText);
    }
}
