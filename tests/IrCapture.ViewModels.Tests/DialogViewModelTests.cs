using IrCapture.Core.Model;
using IrCapture.Core.Parsing;
using IrCapture.Core.Settings;
using IrCapture.ViewModels;

namespace IrCapture.ViewModels.Tests;

public class AddButtonViewModelTests
{
    private static readonly Func<string?, DecodedFrame, string?> NoProblems = (_, _) => null;

    private static ButtonCode Sony(string name, int command, int address, int bits = 12) =>
        ButtonCode.FromFrame(name, ManualCodes.Sony(command, address, bits));

    [Fact]
    public void A_new_remote_starts_at_the_usual_defaults()
    {
        var vm = new AddButtonViewModel(Array.Empty<ButtonCode>(), NoProblems);

        Assert.Equal(0, vm.KindIndex);
        Assert.True(vm.IsSony);
        Assert.Equal(1, vm.SonyAddress);
        Assert.Equal(12, vm.SonyBits);
        Assert.Contains("A TV usually uses address 1", vm.SonyHint);
        Assert.Equal("Sony 12-bit, address 1, command 0", vm.PreviewText);
        Assert.False(vm.PreviewHasProblem);
    }

    [Fact]
    public void The_address_starts_at_the_one_the_remote_already_uses()
    {
        var buttons = new[] { Sony("Power", 21, 3), Sony("Vol Up", 18, 3), Sony("Vol Dn", 19, 3) };

        var vm = new AddButtonViewModel(buttons, NoProblems);

        Assert.Equal(3, vm.SonyAddress);
        Assert.Contains("Address 3 is what this remote's other buttons use", vm.SonyHint);
        Assert.Equal("Sony 12-bit, address 3, command 0", vm.PreviewText);
    }

    [Fact]
    public void An_NEC_remote_starts_on_the_NEC_page_with_its_device_numbers()
    {
        var buttons = new[]
        {
            ButtonCode.FromFrame("Power", ManualCodes.NecFromIrdb(210, 108, 1)),
            ButtonCode.FromFrame("Mute", ManualCodes.NecFromIrdb(210, 108, 2)),
        };

        var vm = new AddButtonViewModel(buttons, NoProblems);

        Assert.True(vm.IsNec);
        Assert.Equal(210, vm.NecDevice);
        Assert.Equal(108, vm.NecSubdevice);
        Assert.Equal("NEC device 210, subdevice 108, function 0", vm.PreviewText);
    }

    [Fact]
    public void Switching_kinds_shows_the_right_page_and_preview()
    {
        var vm = new AddButtonViewModel(Array.Empty<ButtonCode>(), NoProblems);
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        vm.KindIndex = 1;
        Assert.True(vm.IsNec);
        Assert.False(vm.IsSony);
        Assert.Contains(nameof(AddButtonViewModel.IsNec), changed);
        vm.NecDevice = 4;
        vm.NecSubdevice = 251;
        vm.NecFunction = 83;
        Assert.Equal("NEC device 4, function 83", vm.PreviewText);

        vm.KindIndex = 2;
        Assert.True(vm.IsOther);
        Assert.Equal("Enter a protocol name.", vm.PreviewText);
        Assert.True(vm.PreviewHasProblem);
    }

    [Fact]
    public void The_extended_field_and_address_range_follow_the_bit_count()
    {
        var vm = new AddButtonViewModel(Array.Empty<ButtonCode>(), NoProblems);
        Assert.False(vm.IsTwentyBit);
        Assert.Equal(31, vm.SonyAddressMax);

        vm.SonyBits = 15;
        vm.SonyAddress = 90;
        Assert.Equal(255, vm.SonyAddressMax);
        Assert.Equal(90, vm.SonyAddress);
        Assert.Equal("Sony 15-bit, address 90, command 0", vm.PreviewText);

        vm.SonyBits = 20;
        Assert.True(vm.IsTwentyBit);
        Assert.Equal(31, vm.SonyAddressMax);
        Assert.Equal(31, vm.SonyAddress);   // pulled back into range
        vm.SonyExtended = 119;
        Assert.Contains("extended 119", vm.PreviewText);

        vm.SonyBits = 14;                   // not a real size: falls back to 12
        Assert.Equal(12, vm.SonyBits);
        Assert.False(vm.IsTwentyBit);
    }

    [Fact]
    public void Numbers_are_kept_in_range()
    {
        var vm = new AddButtonViewModel(Array.Empty<ButtonCode>(), NoProblems);

        vm.SonyCommand = 500;
        vm.NecDevice = -5;

        Assert.Equal(127, vm.SonyCommand);
        Assert.Equal(0, vm.NecDevice);
    }

    [Fact]
    public void A_code_or_name_already_used_is_shown_as_you_type_and_refused()
    {
        var checks = new List<string?>();
        var vm = new AddButtonViewModel(Array.Empty<ButtonCode>(), (name, frame) =>
        {
            checks.Add(name);
            return frame.Parameters.Any(p => p.Value == "0x00000A30") ? "\"YPbPr\" already uses this code." : null;
        });

        vm.SonyCommand = 69;

        Assert.True(vm.PreviewHasProblem);
        Assert.Equal("\"YPbPr\" already uses this code.", vm.PreviewDetail);
        Assert.Equal("(new button)", checks.Last());   // a stand-in name while the name is still blank

        vm.Name = "source_ypbpr";
        Assert.Equal("source_ypbpr", checks.Last());
        Assert.False(vm.TryAccept());
        Assert.Equal("\"YPbPr\" already uses this code.", vm.ErrorText);
        Assert.Null(vm.Frame);

        vm.SonyCommand = 70;
        Assert.False(vm.PreviewHasProblem);
        Assert.StartsWith("Sony", vm.PreviewDetail);
        Assert.True(vm.TryAccept());
        Assert.Equal(string.Empty, vm.ErrorText);
    }

    [Fact]
    public void A_blank_name_is_refused_with_a_message()
    {
        var vm = new AddButtonViewModel(Array.Empty<ButtonCode>(), NoProblems);

        Assert.False(vm.TryAccept());

        Assert.Equal("Enter a name for the button.", vm.ErrorText);
    }

    [Fact]
    public void Accepting_fills_in_the_result()
    {
        var vm = new AddButtonViewModel(Array.Empty<ButtonCode>(), NoProblems)
        {
            Name = "  Picture ",
            SonyCommand = 90,
            Notes = "  Alternates: Vivid  ",
            DisabledByDefault = true,
            CategoryIndex = 2,
        };

        Assert.True(vm.TryAccept());

        Assert.Equal("Picture", vm.ButtonName);
        Assert.Equal("Alternates: Vivid", vm.NotesValue);
        Assert.True(vm.DisabledByDefault);
        Assert.Equal(EntityCategories.Diagnostic, vm.CategoryValue);
        Assert.Equal("Sony", vm.Frame!.Protocol);
        Assert.Equal("0x000005B0", vm.Frame.Parameters.First(p => p.Key == "data").Value);
    }

    [Fact]
    public void Blank_notes_and_no_category_come_back_as_null()
    {
        var vm = new AddButtonViewModel(Array.Empty<ButtonCode>(), NoProblems) { Name = "A", Notes = "   " };

        Assert.True(vm.TryAccept());

        Assert.Null(vm.NotesValue);
        Assert.Null(vm.CategoryValue);
    }

    [Fact]
    public void Other_protocols_take_key_value_lines()
    {
        var vm = new AddButtonViewModel(Array.Empty<ButtonCode>(), NoProblems)
        {
            Name = "Samsung Power",
            KindIndex = 2,
            OtherProtocol = "Samsung",
            OtherParameters = "data=0xE0E040BF\nnbits = 32\n",
        };

        Assert.True(vm.TryAccept());

        Assert.Equal("Samsung", vm.Frame!.Protocol);
        Assert.Equal("0xE0E040BF", vm.Frame.Parameters.First(p => p.Key == "data").Value);
        Assert.Equal("32", vm.Frame.Parameters.First(p => p.Key == "nbits").Value);

        vm.OtherParameters = "data 0xE0E040BF";
        Assert.False(vm.TryAccept());
        Assert.Equal("\"data 0xE0E040BF\" is not key=value.", vm.ErrorText);
        Assert.Equal("\"data 0xE0E040BF\" is not key=value.", vm.PreviewText);
    }
}

public class SmallViewModelTests
{
    [Fact]
    public void The_name_prompt_explains_itself()
    {
        var fresh = new NamePromptViewModel("NEC device 4, function 83", null, 3);
        var redo = new NamePromptViewModel("NEC device 4, function 83", "Power", 3, disabledByDefault: true);

        Assert.StartsWith("Captured after 3 identical presses:", fresh.InfoText);
        Assert.Contains("NEC device 4, function 83", fresh.InfoText);
        Assert.Equal("Button name:", fresh.PromptText);
        Assert.False(fresh.CanAccept);
        Assert.Contains("already has a name", redo.PromptText);
        Assert.Equal("Power", redo.Name);
        Assert.True(redo.DisabledByDefault);
        Assert.True(redo.CanAccept);
    }

    [Fact]
    public void The_name_prompt_trims_and_tells_the_window_when_it_can_be_accepted()
    {
        var vm = new NamePromptViewModel("code", null, 3);
        var raised = new List<string?>();
        vm.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        vm.Name = "  Volume Up ";

        Assert.Equal("Volume Up", vm.ButtonName);
        Assert.True(vm.CanAccept);
        Assert.Contains(nameof(NamePromptViewModel.CanAccept), raised);
    }

    [Fact]
    public void Settings_are_clamped_and_keep_the_last_project_and_port()
    {
        var current = new AppSettings { LastProjectPath = "/tmp/remote.json", LastPortName = "COM4" };
        var vm = new SettingsViewModel(current)
        {
            PressGapMs = 5,
            RequiredPresses = 99,
            BaudRate = 9600,
            YamlBaseIndent = 4,
            YamlIndentSize = 0,
            YamlIncludeComments = false,
            ProtocolPreference = "Sony, NEC;  ; Samsung",
        };

        var built = vm.Build(current);

        Assert.Equal(20, built.PressGapMs);
        Assert.Equal(10, built.RequiredPresses);
        Assert.Equal(9600, built.BaudRate);
        Assert.Equal(4, built.YamlBaseIndent);
        Assert.Equal(1, built.YamlIndentSize);
        Assert.False(built.YamlIncludeComments);
        Assert.Equal(new[] { "Sony", "NEC", "Samsung" }, built.ProtocolPreference.ToArray());
        Assert.Equal("/tmp/remote.json", built.LastProjectPath);
        Assert.Equal("COM4", built.LastPortName);
    }

    [Fact]
    public void Settings_can_be_reset_to_the_defaults()
    {
        var vm = new SettingsViewModel(new AppSettings { PressGapMs = 500, RequiredPresses = 5 });
        Assert.Equal(500, vm.PressGapMs);

        vm.ResetToDefaults();

        Assert.Equal(200, vm.PressGapMs);
        Assert.Equal(3, vm.RequiredPresses);
        Assert.StartsWith("NEC", vm.ProtocolPreference);
    }

    [Fact]
    public void Commands_respect_their_can_execute()
    {
        var ran = 0;
        var allowed = false;
        var command = new RelayCommand(() => ran++, () => allowed);
        var raised = 0;
        command.CanExecuteChanged += (_, _) => raised++;

        command.Execute(null);
        Assert.Equal(0, ran);

        allowed = true;
        command.RaiseCanExecuteChanged();
        command.Execute(null);

        Assert.Equal(1, ran);
        Assert.Equal(1, raised);
        Assert.True(command.CanExecute(null));
    }

    [Fact]
    public void An_async_command_that_fails_reports_instead_of_crashing()
    {
        Exception? seen = null;
        var command = new AsyncRelayCommand(() => throw new InvalidOperationException("boom"), onError: ex => seen = ex);

        command.Execute(null);

        Assert.Equal("boom", seen?.Message);
    }

    [Fact]
    public void A_row_only_reports_edits_the_person_makes()
    {
        var row = new ButtonRow();
        var edits = new List<string>();
        row.Edited += (_, property) => edits.Add(property);

        row.Load(ButtonCode.FromFrame("Power", ManualCodes.Sony(21, 1)));
        Assert.Empty(edits);
        Assert.Equal("Power", row.CommittedName);

        row.Notes = "x";
        row.Name = "Power 2";
        row.RevertName();

        Assert.Equal(new[] { "Notes", "Name" }, edits.ToArray());
        Assert.Equal("Power", row.Name);
    }
}
