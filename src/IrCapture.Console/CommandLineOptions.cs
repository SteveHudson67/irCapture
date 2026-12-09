namespace IrCapture.ConsoleApp;

internal sealed class CommandLineOptions
{
    public const string Usage = """
        Usage: ircapture [options]

          --port <name>      Serial port of the ESP32 (COM5, /dev/ttyACM0, ...). Asked for if omitted.
          --project <file>   Project JSON file (default: remote.json). The YAML is written next to it.
          --name <text>      Remote name used in the YAML comment (default: the project file name).
          --device-id <id>   ESPHome sub-device id. Adds "device_id:" to every exported button.
          --protocol <name>  Protocol to capture (for example NEC). Skips discovery mode.
          --baud <n>         Baud rate (default: from settings, 115200).
          --dtr              Assert DTR when opening the port (try this if no log lines arrive).
          --raw              Also print every serial line, for troubleshooting.
          --settings <file>  Settings file (default: per-user application-data folder).
          --replay <file>    Play log lines from a text file instead of a serial port (see samples/replay.txt).
          --list-ports       List serial ports and exit.
          -h, --help         Show this help.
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

    /// <returns>The options, or null with <paramref name="error"/> set when the arguments are invalid.</returns>
    public static CommandLineOptions? Parse(string[] args, out string? error)
    {
        var options = new CommandLineOptions();
        error = null;

        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            string? value;

            if (arg is "-h" or "--help" or "-?")
            {
                options.Help = true;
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
            else if (arg is "--port" or "--project" or "--name" or "--protocol" or "--settings" or "--baud" or "--replay" or "--device-id")
            {
                if (i + 1 >= args.Length)
                {
                    error = $"Missing value for {arg}.";
                    return null;
                }

                value = args[++i];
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
