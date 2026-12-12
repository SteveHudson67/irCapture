using IrCapture.Core.Export;
using IrCapture.Core.Model;
using IrCapture.Core.Parsing;
using IrCapture.Core.Settings;
using IrCapture.Core.Storage;

namespace IrCapture.Core.Tests;

public class StorageAndSettingsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "IrCaptureTests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    private static RemoteProject SampleProject()
    {
        var frame = new DecodedFrame(
            "NEC",
            new Dictionary<string, string> { ["address"] = "0xD26C", ["command"] = "0x1EE1" });

        var project = new RemoteProject { Name = "Onkyo", Protocol = "NEC" };
        project.Buttons.Add(ButtonCode.FromFrame("Volume Up", frame));
        return project;
    }

    [Fact]
    public void A_project_survives_a_save_and_load()
    {
        var path = Path.Combine(_dir, "onkyo.json");

        ProjectStore.Save(path, SampleProject());
        var loaded = ProjectStore.Load(path);

        Assert.Equal("Onkyo", loaded.Name);
        Assert.Equal("NEC", loaded.Protocol);
        var button = Assert.Single(loaded.Buttons);
        Assert.Equal("Volume Up", button.Name);
        Assert.Equal("0x1EE1", button.Parameters["command"]);
    }

    [Fact]
    public void Project_files_hold_no_machine_specific_paths()
    {
        var path = Path.Combine(_dir, "onkyo.json");

        ProjectStore.Save(path, SampleProject());
        var json = File.ReadAllText(path);

        Assert.DoesNotContain(_dir, json);
    }

    [Fact]
    public void A_project_from_a_newer_version_is_refused()
    {
        var json = "{ \"version\": 99, \"name\": \"X\", \"buttons\": [] }";

        Assert.Throws<InvalidDataException>(() => ProjectStore.Deserialize(json));
    }

    [Fact]
    public void Saving_leaves_no_temp_files_behind()
    {
        var path = Path.Combine(_dir, "onkyo.json");

        ProjectStore.Save(path, SampleProject());
        ProjectStore.Save(path, SampleProject());

        Assert.Equal(new[] { path }, Directory.GetFiles(_dir));
    }

    [Fact]
    public void The_file_writer_rewrites_both_files_sorted()
    {
        var json = Path.Combine(_dir, "onkyo.json");
        var yaml = Path.Combine(_dir, "onkyo.yaml");
        var writer = new FileProjectWriter(json, yaml);

        var project = SampleProject();
        project.Buttons.Add(ButtonCode.FromFrame(
            "Mute",
            new DecodedFrame("NEC", new Dictionary<string, string> { ["address"] = "0xD26C", ["command"] = "0x0A" })));

        writer.Write(project);

        var text = File.ReadAllText(yaml);
        Assert.Contains("- platform: template", text);
        Assert.True(text.IndexOf("\"Mute\"", StringComparison.Ordinal) < text.IndexOf("\"Volume Up\"", StringComparison.Ordinal));
        Assert.Equal("Mute", ProjectStore.Load(json).Buttons[0].Name);
    }

    [Fact]
    public void Settings_default_to_a_200_ms_gap_and_three_presses()
    {
        var settings = new AppSettings().Normalize();

        Assert.Equal(200, settings.PressGapMs);
        Assert.Equal(3, settings.RequiredPresses);
        Assert.Equal(TimeSpan.FromMilliseconds(200), settings.ToSessionOptions().PressGap);
    }

    [Fact]
    public void Normalize_clamps_out_of_range_values()
    {
        var settings = new AppSettings
        {
            PressGapMs = 1,
            RequiredPresses = 99,
            BaudRate = -5,
            YamlBaseIndent = 100,
            YamlIndentSize = 0,
        }.Normalize();

        Assert.Equal(20, settings.PressGapMs);
        Assert.Equal(10, settings.RequiredPresses);
        Assert.Equal(115200, settings.BaudRate);
        Assert.Equal(16, settings.YamlBaseIndent);
        Assert.Equal(1, settings.YamlIndentSize);
    }

    [Fact]
    public void Settings_round_trip_and_fall_back_to_defaults_when_the_file_is_corrupt()
    {
        var path = Path.Combine(_dir, "settings.json");
        var store = new SettingsStore(path);

        store.Save(new AppSettings
        {
            PressGapMs = 350,
            YamlIncludeComments = false,
            LastProjectPath = "remote.json",
            LastPortName = "COM5",
        });
        var loaded = store.Load();
        Assert.Equal(350, loaded.PressGapMs);
        Assert.False(loaded.YamlIncludeComments);
        Assert.Equal("remote.json", loaded.LastProjectPath);
        Assert.Equal("COM5", loaded.LastPortName);

        File.WriteAllText(path, "{ not json");
        Assert.Equal(200, store.Load().PressGapMs);
    }

    [Fact]
    public void Missing_settings_file_gives_defaults()
    {
        var store = new SettingsStore(Path.Combine(_dir, "nope.json"));

        Assert.Equal(200, store.Load().PressGapMs);
    }

    [Fact]
    public void Settings_convert_to_yaml_options()
    {
        var yaml = new AppSettings { YamlBaseIndent = 4, YamlIndentSize = 3, YamlIncludeComments = false }.ToYamlOptions();

        Assert.Equal(4, yaml.BaseIndent);
        Assert.Equal(3, yaml.IndentSize);
        Assert.False(yaml.IncludeComments);
    }


    [Fact]
    public void The_device_id_round_trips_and_is_left_out_when_not_set()
    {
        var with = SampleProject();
        with.DeviceId = "onkyo";
        var without = SampleProject();

        var json = ProjectStore.Serialize(with);
        Assert.Contains("\"deviceId\": \"onkyo\"", json);
        Assert.Equal("onkyo", ProjectStore.Deserialize(json).DeviceId);
        Assert.DoesNotContain("deviceId", ProjectStore.Serialize(without));
    }

    [Fact]
    public void A_version_1_project_loads_with_defaults_and_is_saved_as_version_2()
    {
        var v1 = "{ \"version\": 1, \"name\": \"Old\", \"protocol\": \"NEC\", \"buttons\": [ " +
                 "{ \"name\": \"Power\", \"protocol\": \"NEC\", \"parameters\": " +
                 "{ \"address\": \"0x6CD2\", \"command\": \"0x34CB\", \"command_repeats\": \"1\" } } ] }";

        var project = ProjectStore.Deserialize(v1);

        Assert.Equal(1, project.RepeatTimes);
        Assert.Equal(25, project.RepeatWaitMs);
        var button = Assert.Single(project.Buttons);
        Assert.False(button.DisabledByDefault);
        Assert.False(button.Manual);
        Assert.Null(button.Category);
        Assert.False(button.Parameters.ContainsKey("command_repeats"));

        Assert.Contains("\"version\": 2", ProjectStore.Serialize(project));
    }

    [Fact]
    public void Flags_repeat_settings_and_notes_round_trip_and_false_flags_are_left_out()
    {
        var project = SampleProject();
        project.RepeatTimes = 4;
        project.RepeatWaitMs = 28;
        project.Buttons[0].DisabledByDefault = true;
        project.Buttons[0].Category = "config";
        project.Buttons[0].Notes = "cycles modes";
        project.Buttons[0].Manual = true;

        var json = ProjectStore.Serialize(project);
        Assert.Contains("\"disabledByDefault\": true", json);
        Assert.Contains("\"manual\": true", json);

        var loaded = ProjectStore.Deserialize(json);
        Assert.Equal((4, 28), (loaded.RepeatTimes, loaded.RepeatWaitMs));
        var button = Assert.Single(loaded.Buttons);
        Assert.True(button.DisabledByDefault);
        Assert.True(button.Manual);
        Assert.Equal("config", button.Category);
        Assert.Equal("cycles modes", button.Notes);

        var plain = ProjectStore.Serialize(SampleProject());
        Assert.DoesNotContain("disabledByDefault", plain);
        Assert.DoesNotContain("manual", plain);
        Assert.DoesNotContain("notes", plain);
    }
}
