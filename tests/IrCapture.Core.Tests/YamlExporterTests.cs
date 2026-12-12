using IrCapture.Core.Export;
using IrCapture.Core.Model;
using IrCapture.Core.Parsing;

namespace IrCapture.Core.Tests;

public class YamlExporterTests
{
    private static ButtonCode Button(string name, string protocol, params (string Key, string Value)[] parameters) =>
        ButtonCode.FromFrame(
            name,
            new DecodedFrame(protocol, parameters.Select(p => new KeyValuePair<string, string>(p.Key, p.Value))));

    private static RemoteProject Project(params ButtonCode[] buttons) =>
        new() { Name = "Onkyo", Buttons = buttons.ToList() };

    [Fact]
    public void Writes_sorted_paste_ready_entries_for_a_button_section()
    {
        var project = Project(
            Button("Volume Up", "NEC", ("address", "0xD26C"), ("command", "0x1EE1")),
            Button("Mute", "NEC", ("address", "0xD26C"), ("command", "0x0A")));

        var expected = string.Join("\n", new[]
        {
            "  # IrCapture - remote: Onkyo",
            "  # Paste these entries under the existing \"button:\" section.",
            "  - platform: template",
            "    name: \"Mute\"",
            "    on_press:",
            "      - remote_transmitter.transmit_nec:",
            "          address: 0xD26C",
            "          command: 0x0A",
            "  - platform: template",
            "    name: \"Volume Up\"",
            "    on_press:",
            "      - remote_transmitter.transmit_nec:",
            "          address: 0xD26C",
            "          command: 0x1EE1",
        }) + "\n";

        Assert.Equal(expected, YamlExporter.Export(project));
    }

    [Fact]
    public void Can_drop_comments_and_the_base_indent()
    {
        var project = Project(Button("Mute", "NEC", ("address", "0xD26C"), ("command", "0x0A")));
        var options = new YamlExportOptions { BaseIndent = 0, IncludeComments = false };

        var expected = string.Join("\n", new[]
        {
            "- platform: template",
            "  name: \"Mute\"",
            "  on_press:",
            "    - remote_transmitter.transmit_nec:",
            "        address: 0xD26C",
            "        command: 0x0A",
        }) + "\n";

        Assert.Equal(expected, YamlExporter.Export(project, options));
    }

    [Fact]
    public void Lists_data_before_nbits_and_uses_the_protocol_in_the_action_name()
    {
        var project = Project(Button("Power", "Samsung", ("nbits", "32"), ("data", "0xE0E040BF")));
        var yaml = YamlExporter.Export(project, new YamlExportOptions { BaseIndent = 0, IncludeComments = false });

        Assert.Contains("- remote_transmitter.transmit_samsung:", yaml);
        Assert.True(
            yaml.IndexOf("data: 0xE0E040BF", StringComparison.Ordinal) < yaml.IndexOf("nbits: 32", StringComparison.Ordinal));
    }

    [Fact]
    public void Quotes_and_escapes_names()
    {
        var project = Project(Button("He said \"hi\" \\ bye", "NEC", ("address", "0x1"), ("command", "0x2")));

        var yaml = YamlExporter.Export(project);

        Assert.Contains("name: \"He said \\\"hi\\\" \\\\ bye\"", yaml);
    }

    [Fact]
    public void An_empty_project_exports_only_the_comments()
    {
        var yaml = YamlExporter.Export(Project());

        Assert.DoesNotContain("platform", yaml);
        Assert.Contains("# IrCapture", yaml);
    }

    [Fact]
    public void Output_is_identical_whatever_order_the_buttons_were_added()
    {
        var a = Button("A", "NEC", ("address", "0x1"), ("command", "0x2"));
        var b = Button("B", "NEC", ("address", "0x1"), ("command", "0x3"));

        Assert.Equal(YamlExporter.Export(Project(a, b)), YamlExporter.Export(Project(b, a)));
    }


    [Fact]
    public void Adds_a_device_id_to_every_button_and_a_reminder_comment()
    {
        var project = Project(
            Button("Mute", "NEC", ("address", "0xD26C"), ("command", "0x0A")),
            Button("Volume Up", "NEC", ("address", "0xD26C"), ("command", "0x1EE1")));
        project.DeviceId = "Onkyo RC-709M";

        var yaml = YamlExporter.Export(project);

        Assert.Equal(2, yaml.Split("    device_id: onkyo_rc_709m\n").Length - 1);
        Assert.Contains("  # Buttons below use device_id: onkyo_rc_709m - declare it under esphome: devices: in your device config.\n", yaml);

        var name = yaml.IndexOf("name: \"Mute\"", StringComparison.Ordinal);
        var device = yaml.IndexOf("device_id:", name, StringComparison.Ordinal);
        var onPress = yaml.IndexOf("on_press:", name, StringComparison.Ordinal);
        Assert.True(name < device && device < onPress);
    }

    [Fact]
    public void Leaves_device_id_out_when_it_is_not_set()
    {
        var project = Project(Button("Mute", "NEC", ("address", "0x1"), ("command", "0x2")));

        Assert.DoesNotContain("device_id", YamlExporter.Export(project));
    }

    [Fact]
    public void Writes_disabled_by_default_and_category_between_the_name_and_on_press()
    {
        var button = Button("Aspect Ratio", "Sony", ("data", "0x00000470"), ("nbits", "12"));
        button.DisabledByDefault = true;
        button.Category = "config";

        var yaml = YamlExporter.Export(Project(button), new YamlExportOptions { BaseIndent = 0, IncludeComments = false });

        var expected = string.Join("\n", new[]
        {
            "- platform: template",
            "  name: \"Aspect Ratio\"",
            "  disabled_by_default: true",
            "  entity_category: config",
            "  on_press:",
            "    - remote_transmitter.transmit_sony:",
            "        data: 0x00000470",
            "        nbits: 12",
        }) + "\n";

        Assert.Equal(expected, yaml);
    }

    [Fact]
    public void Leaves_the_flag_lines_out_for_ordinary_buttons()
    {
        var yaml = YamlExporter.Export(Project(Button("Mute", "NEC", ("address", "0x1"), ("command", "0x2"))));

        Assert.DoesNotContain("disabled_by_default", yaml);
        Assert.DoesNotContain("entity_category", yaml);
        Assert.DoesNotContain("repeat", yaml);
    }

    [Fact]
    public void Writes_a_repeat_block_after_the_parameters_when_the_remote_repeats_its_codes()
    {
        var project = Project(Button("Power", "Sony", ("data", "0x00000A90"), ("nbits", "12")));
        project.RepeatTimes = 4;
        project.RepeatWaitMs = 28;

        var yaml = YamlExporter.Export(project, new YamlExportOptions { BaseIndent = 0, IncludeComments = false });

        var expected = string.Join("\n", new[]
        {
            "- platform: template",
            "  name: \"Power\"",
            "  on_press:",
            "    - remote_transmitter.transmit_sony:",
            "        data: 0x00000A90",
            "        nbits: 12",
            "        repeat:",
            "          times: 4",
            "          wait_time: 28ms",
        }) + "\n";

        Assert.Equal(expected, yaml);
    }
}
