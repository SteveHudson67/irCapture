using IrCapture.Core.Model;
using IrCapture.Core.Parsing;

namespace IrCapture.Core.Tests;

public class ProjectEditsTests
{
    private static DecodedFrame Frame(int i) =>
        new("NEC", new Dictionary<string, string> { ["address"] = "0x0001", ["command"] = $"0x{i:X4}" });

    private static RemoteProject Project(params string[] names) => new()
    {
        Buttons = names.Select((n, i) => ButtonCode.FromFrame(n, Frame(i + 1))).ToList(),
    };

    // ---- name matching ----

    [Theory]
    [InlineData("num_*", "num_1", true)]
    [InlineData("num_*", "NUM_0", true)]
    [InlineData("num_*", "number", false)]
    [InlineData("vol?", "vol+", true)]
    [InlineData("vol?", "volume", false)]
    [InlineData("input_cbl/sat(HDMI-1&2)", "input_cbl/sat(hdmi-1&2)", true)]
    [InlineData("*", "anything at all", true)]
    public void Glob_patterns_match_names_ignoring_case(string pattern, string name, bool expected)
    {
        Assert.Equal(expected, GlobMatcher.Compile(pattern)(name));
    }

    // ---- disabling, categories, deleting ----

    [Fact]
    public void Disabling_by_pattern_reports_what_matched_and_what_changed()
    {
        var project = Project("num_0", "num_1", "volume up");

        var first = ProjectEdits.SetDisabledByDefault(project, GlobMatcher.Compile("num_*"), true);
        Assert.Equal((2, 2), first);
        Assert.True(project.FindByName("num_1")!.DisabledByDefault);
        Assert.False(project.FindByName("volume up")!.DisabledByDefault);

        var second = ProjectEdits.SetDisabledByDefault(project, GlobMatcher.Compile("num_*"), true);
        Assert.Equal((2, 0), second);

        var third = ProjectEdits.SetDisabledByDefault(project, GlobMatcher.Compile("num_0"), false);
        Assert.Equal((1, 1), third);
    }

    [Fact]
    public void Categories_can_be_set_and_cleared()
    {
        var project = Project("menu", "info");

        Assert.Equal((2, 2), ProjectEdits.SetCategory(project, _ => true, "config"));
        Assert.Equal("config", project.FindByName("info")!.Category);
        Assert.Equal((1, 1), ProjectEdits.SetCategory(project, GlobMatcher.Compile("info"), null));
        Assert.Null(project.FindByName("info")!.Category);
    }

    [Fact]
    public void Deleting_by_pattern_returns_the_number_removed()
    {
        var project = Project("power_on", "power_off", "power");

        Assert.Equal(2, ProjectEdits.Delete(project, GlobMatcher.Compile("power_*")));
        Assert.Equal(new[] { "power" }, project.Buttons.Select(b => b.Name).ToArray());
    }

    // ---- renaming and notes ----

    [Fact]
    public void Renaming_cleans_the_name_and_keeps_the_list_sorted()
    {
        var project = Project("b", "c");

        var result = ProjectEdits.Rename(project, "c", "  A   first ");

        Assert.True(result.Ok);
        Assert.Equal(new[] { "A first", "b" }, project.Buttons.Select(b => b.Name).ToArray());
    }

    [Fact]
    public void A_rename_that_only_changes_case_is_allowed_but_a_clash_is_not()
    {
        var project = Project("volume up", "mute");

        Assert.True(ProjectEdits.Rename(project, "volume up", "Volume Up").Ok);

        var clash = ProjectEdits.Rename(project, "mute", "VOLUME UP");
        Assert.False(clash.Ok);
        Assert.Contains("already", clash.Message);

        Assert.False(ProjectEdits.Rename(project, "mute", "   ").Ok);
        Assert.False(ProjectEdits.Rename(project, "no such button", "x").Ok);
    }

    [Fact]
    public void Notes_are_trimmed_and_blank_notes_are_cleared()
    {
        var project = Project("picture");

        Assert.True(ProjectEdits.SetNotes(project, "picture", "  cycles Vivid, Standard  ").Ok);
        Assert.Equal("cycles Vivid, Standard", project.Buttons[0].Notes);

        Assert.True(ProjectEdits.SetNotes(project, "picture", "   ").Ok);
        Assert.Null(project.Buttons[0].Notes);
    }

    // ---- adding by hand ----

    [Fact]
    public void A_manual_button_is_marked_and_carries_its_flags()
    {
        var project = new RemoteProject();

        var result = ProjectEdits.AddManual(project, "Aspect Ratio", ManualCodes.Sony(98, 1), " cycles modes ", true, "Config");

        Assert.True(result.Ok);
        Assert.Null(result.Message);
        var button = Assert.Single(project.Buttons);
        Assert.True(button.Manual);
        Assert.True(button.DisabledByDefault);
        Assert.Equal("config", button.Category);
        Assert.Equal("cycles modes", button.Notes);
        Assert.Equal("0x00000470", button.Parameters["data"]);
    }

    [Fact]
    public void A_manual_button_needs_a_new_name_and_warns_about_a_repeated_code()
    {
        var project = new RemoteProject();
        var frame = ManualCodes.Sony(98, 1);
        Assert.True(ProjectEdits.AddManual(project, "Aspect Ratio", frame).Ok);

        var sameName = ProjectEdits.AddManual(project, "aspect ratio", ManualCodes.Sony(90, 1));
        Assert.False(sameName.Ok);
        Assert.Contains("already", sameName.Message);

        var sameCode = ProjectEdits.AddManual(project, "Zoom", frame);
        Assert.False(sameCode.Ok);
        Assert.Contains("Aspect Ratio", sameCode.Message);
        Assert.Contains("already uses this code", sameCode.Message);
        Assert.Single(project.Buttons);

        Assert.False(ProjectEdits.AddManual(project, "  ", frame).Ok);
    }

    [Fact]
    public void CheckManual_reports_the_problem_without_changing_the_project()
    {
        var project = new RemoteProject();
        var frame = ManualCodes.Sony(69, 1);
        Assert.Null(ProjectEdits.CheckManual(project, "YPbPr", frame));
        Assert.True(ProjectEdits.AddManual(project, "YPbPr", frame).Ok);

        Assert.Contains("already uses this code", ProjectEdits.CheckManual(project, "source_ypbpr", frame));
        Assert.Contains("already a button named", ProjectEdits.CheckManual(project, "ypbpr", ManualCodes.Sony(70, 1)));
        Assert.Equal("Please enter a name.", ProjectEdits.CheckManual(project, "  ", ManualCodes.Sony(70, 1)));
        Assert.Null(ProjectEdits.CheckManual(project, "Another", ManualCodes.Sony(70, 1)));
        Assert.Single(project.Buttons);
    }

    // ---- repeat ----

    [Fact]
    public void The_repeat_setting_is_clamped()
    {
        var project = new RemoteProject();

        ProjectEdits.SetRepeat(project, 4, 28);
        Assert.Equal((4, 28), (project.RepeatTimes, project.RepeatWaitMs));

        ProjectEdits.SetRepeat(project, 99, 5000);
        Assert.Equal((20, 1000), (project.RepeatTimes, project.RepeatWaitMs));

        ProjectEdits.SetRepeat(project, 0, -5);
        Assert.Equal((1, 0), (project.RepeatTimes, project.RepeatWaitMs));
    }

    [Theory]
    [InlineData("4x28", 4, 28)]
    [InlineData("4 x 28", 4, 28)]
    [InlineData("4×28ms", 4, 28)]
    [InlineData("3X25", 3, 25)]
    [InlineData("6", 6, null)]
    [InlineData("off", 1, null)]
    [InlineData("None", 1, null)]
    public void Repeat_text_is_understood(string text, int times, int? wait)
    {
        Assert.True(RepeatSpec.TryParse(text, out var spec));
        Assert.Equal(new RepeatSpec(times, wait), spec);
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("0x5")]
    [InlineData("30x10")]
    [InlineData("4x")]
    public void Repeat_text_that_makes_no_sense_is_refused(string text)
    {
        Assert.False(RepeatSpec.TryParse(text, out _));
    }

    // ---- categories ----

    [Theory]
    [InlineData("Config", "config", true)]
    [InlineData("configuration", "config", true)]
    [InlineData("DIAGNOSTIC", "diagnostic", true)]
    [InlineData("none", null, true)]
    [InlineData("", null, true)]
    [InlineData("bogus", null, false)]
    public void Category_text_is_normalised(string text, string? expected, bool valid)
    {
        Assert.Equal(valid, EntityCategories.TryParse(text, out var category));
        Assert.Equal(expected, category);
    }
}
