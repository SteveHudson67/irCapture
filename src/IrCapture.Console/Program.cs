using IrCapture.Core;
using IrCapture.Core.Capture;
using IrCapture.Core.Input;
using IrCapture.Core.Model;
using IrCapture.Core.Settings;
using IrCapture.Core.Storage;
using IrCapture.Serial;

namespace IrCapture.ConsoleApp;

internal static class Program
{
    private static int Main(string[] args)
    {
        var options = CommandLineOptions.Parse(args, out var error);
        if (options is null)
        {
            Console.Error.WriteLine(error);
            Console.Error.WriteLine();
            Console.Error.WriteLine(CommandLineOptions.Usage);
            return 2;
        }

        if (options.ShowVersion)
        {
            Console.WriteLine($"ircapture {AppInfo.VersionWithRevision}");
            return 0;
        }

        if (options.Help)
        {
            Console.WriteLine($"IrCapture {AppInfo.Version}");
            Console.WriteLine();
            Console.WriteLine(CommandLineOptions.Usage);
            return 0;
        }

        if (options.ListPorts)
        {
            foreach (var name in SerialInputSource.GetPortNames())
            {
                Console.WriteLine(name);
            }

            return 0;
        }

        var settings = new SettingsStore(options.SettingsPath).Load();

        if (options.HasBatchWork)
        {
            return BatchRunner.Run(options, settings);
        }

        var jsonPath = Path.GetFullPath(options.ProjectPath ?? "remote.json");
        var yamlPath = Path.ChangeExtension(jsonPath, ".yaml");

        RemoteProject project;
        try
        {
            project = File.Exists(jsonPath)
                ? ProjectStore.Load(jsonPath)
                : new RemoteProject { Name = Path.GetFileNameWithoutExtension(jsonPath) };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException)
        {
            Console.Error.WriteLine($"Could not read {jsonPath}: {ex.Message}");
            return 1;
        }

        if (options.Name is not null)
        {
            project.Name = options.Name;
        }

        if (options.Protocol is not null)
        {
            project.Protocol = options.Protocol;
        }

        if (options.DeviceId is not null)
        {
            project.DeviceId = DeviceIdRules.Clean(options.DeviceId);
        }

        // Choose where the log lines come from: a replay file, or a serial port.
        IInputSource source;
        string description;
        if (options.Replay is not null)
        {
            try
            {
                source = ReplayInputSource.FromFile(options.Replay);
                description = $"Replaying {Path.GetFileName(options.Replay)}.";
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Console.Error.WriteLine($"Could not read {options.Replay}: {ex.Message}");
                return 1;
            }
        }
        else
        {
            var port = options.Port ?? ChoosePort(SerialInputSource.GetPortNames());
            if (port is null)
            {
                return 1;
            }

            source = new SerialInputSource(port, options.Baud ?? settings.BaudRate, options.Dtr);
            description = $"Listening on {port}.";
        }

        using var sourceScope = source;

        var writer = new FileProjectWriter(jsonPath, yamlPath, settings.ToYamlOptions());
        var session = new CaptureSession(project, settings.ToSessionOptions(), writer: writer);
        var runner = new ConsoleRunner(session, jsonPath, yamlPath);

        source.LineReceived += session.ProcessLine;
        if (options.Raw)
        {
            source.LineReceived += line => runner.Print($"  > {line}");
        }

        source.Error += message =>
        {
            runner.Print($"  input error: {message}");
            runner.SerialFailed();
        };

        try
        {
            source.Open();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
            Console.Error.WriteLine($"Could not start the input: {ex.Message}");
            return 1;
        }

        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            runner.RequestQuit();
        };

        runner.Print(description);
        runner.Run();

        source.Close();
        runner.Print("Bye.");
        return 0;
    }

    private static string? ChoosePort(IReadOnlyList<string> ports)
    {
        if (ports.Count == 0)
        {
            Console.Error.WriteLine("No serial ports found. Plug in the ESP32, pass --port, or try --replay samples/replay.txt.");
            return null;
        }

        if (ports.Count == 1)
        {
            Console.WriteLine($"Using {ports[0]}.");
            return ports[0];
        }

        Console.WriteLine("Serial ports:");
        for (var i = 0; i < ports.Count; i++)
        {
            Console.WriteLine($"  {i + 1}. {ports[i]}");
        }

        Console.Write("Choose a port number: ");
        if (int.TryParse(Console.ReadLine(), out var number) && number >= 1 && number <= ports.Count)
        {
            return ports[number - 1];
        }

        Console.Error.WriteLine("That is not one of the listed ports.");
        return null;
    }
}
