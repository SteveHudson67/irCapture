using IrCapture.Core.Model;

namespace IrCapture.ConsoleApp;

internal sealed class CommandLineOptions
{
    public const string Usage = """
        Usage: ircapture [options]

        Capture (needs the ESP32, or --replay):
          --port <name>        Serial port of the ESP32 (COM5, /dev/ttyACM0, ...). Asked for if omitted.
          --protocol <name>    Protocol to capture (for example NEC). Skips discovery mode.
          --baud <n>           Baud rate (default: from settings, 115200).
          --dtr                Assert DTR when opening the port (try this if no log lines arrive).
          --raw                Also print every serial line, for troubleshooting.
          --replay <file>      Play log lines from a text file instead of a serial port (see samples/replay.txt).
          --list-ports         List serial ports and exit.

        Project (both modes):
          --project <file>     Project JSON file (default: remote.json). The YAML is written next to it.
          --name <text>        Remote name used in the YAML comment.
          --device-id <id>     ESPHome sub-device id. Adds "device_id:" to every exported button.
          --settings <file>    Settings file (default: per-user application-data folder).

        Batch edits (no hardware; any of these edits the project and exits):
          --repeat <spec>      How often each code is sent, for example 4x28 (4 sends, 28 ms apart), 4, or off.
          --disable <pattern>  Mark matching buttons "disabled by default". Patterns use * and ?, ignore case.
          --enable <pattern>   Clear "disabled by default" on matching buttons.
          --category <p>=<c>   Set the category of matching buttons: config, diagnostic or none.
          --rename <old>=<new> Rename one button.
          --delete <pattern>   Delete matching buttons.
          --add-sony <n>=<c>[,<address>[,<bits>]]
                               Add a hidden Sony code, for example "Aspect Ratio=98" (address 1, 12 bits).
          --list               Print the buttons and their settings.
          --export             Rewrite the JSON and YAML even if nothing changed.
          (--disable, --enable, --category, --rename, --delete and --add-sony can be repeated.)

          -h, --help           Show this help.
          --version            Show the version and exit.
        """;

    public string? Port { get; private set; }

    public string? ProjectPath { get; private set; }

    public string? Name { get; private set; }

    public string? Protocol { get; private set; }

    public string? SettingsPath { get; private set; }

    public string? Replay { get; private set; }

    public string? DeviceId { get; private set; }

    public int? Baud { get; private set; }

    public bool Dtr { get; private set; }

    public bool Raw { get; private set; }

    public bool ListPorts { get; private set; }

    public bool Help { get; private set; }

    public bool ShowVersion { get; private set; }

    // ---- Batch editing ----

    public RepeatSpec? Repeat { get; private set; }

    public List<string> Disable { get; } = new();

    public List<string> Enable { get; } = new();

    public List<string> Delete { get; } = new();

    public List<string> Category { get; } = new();

    public List<string> Rename { get; } = new();

    public List<string> AddSony { get; } = new();

    public bool ListButtons { get; private set; }

    public bool ExportYaml { get; private set; }

    /// <summary>True when any batch option was given: the program edits the project and exits without touching hardware.</summary>
    public bool HasBatchWork =>
        ListButtons || ExportYaml || Repeat is not null ||
        Disable.Count > 0 || Enable.Count > 0 || Delete.Count > 0 ||
        Category.Count > 0 || Rename.Count > 0 || AddSony.Count > 0;

    /// <returns>The options, or null with <paramref name="error"/> set when the arguments are invalid.</returns>
    public static CommandLineOptions? Parse(string[] args, out string? error)
    {
        var options = new CommandLineOptions();
        error = null;

        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];

            if (arg is "-h" or "--help" or "-?")
            {
                options.Help = true;
            }
            else if (arg == "--version")
            {
                options.ShowVersion = true;
            }
            else if (arg == "--list-ports")
            {
                options.ListPorts = true;
            }
            else if (arg == "--dtr")
            {
                options.Dtr = true;
            }
            else if (arg == "--raw")
            {
                options.Raw = true;
            }
            else if (arg == "--list")
            {
                options.ListButtons = true;
            }
            else if (arg == "--export")
            {
                options.ExportYaml = true;
            }
            else if (arg is "--port" or "--project" or "--name" or "--protocol" or "--settings" or "--baud" or "--replay"
                     or "--device-id" or "--repeat" or "--disable" or "--enable" or "--delete" or "--category" or "--rename"
                     or "--add-sony")
            {
                if (i + 1 >= args.Length)
                {
                    error = $"Missing value for {arg}.";
                    return null;
                }

                var value = args[++i];
                switch (arg)
                {
                    case "--port":
                        options.Port = value;
                        break;
                    case "--project":
                        options.ProjectPath = value;
                        break;
                    case "--name":
                        options.Name = value;
                        break;
                    case "--protocol":
                        options.Protocol = value;
                        break;
                    case "--settings":
                        options.SettingsPath = value;
                        break;
                    case "--replay":
                        options.Replay = value;
                        break;
                    case "--device-id":
                        options.DeviceId = value;
                        break;
                    case "--baud":
                        if (!int.TryParse(value, out var baud) || baud <= 0)
                        {
                            error = $"\"{value}\" is not a valid baud rate.";
                            return null;
                        }

                        options.Baud = baud;
                        break;
                    case "--repeat":
                        if (!RepeatSpec.TryParse(value, out var spec))
                        {
                            error = $"\"{value}\" is not a valid repeat. Use something like 4x28, 4 or off.";
                            return null;
                        }

                        options.Repeat = spec;
                        break;
                    case "--disable":
                        options.Disable.Add(value);
                        break;
                    case "--enable":
                        options.Enable.Add(value);
                        break;
                    case "--delete":
                        options.Delete.Add(value);
                        break;
                    case "--category":
                        options.Category.Add(value);
                        break;
                    case "--rename":
                        options.Rename.Add(value);
                        break;
                    case "--add-sony":
                        options.AddSony.Add(value);
                        break;
                }
            }
            else
            {
                error = $"Unknown option: {arg}";
                return null;
            }
        }

        return options;
    }
}
