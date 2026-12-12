using System.Globalization;
using IrCapture.Core.Model;
using IrCapture.Core.Settings;
using IrCapture.Core.Storage;

namespace IrCapture.ConsoleApp;

/// <summary>
/// Edits a project from the command line without any hardware: for example "--repeat 4x28" or
/// "--disable num_*". Uses the same edit operations as the WinForms window.
/// </summary>
internal static class BatchRunner
{
    public static int Run(CommandLineOptions options, AppSettings settings)
    {
        var jsonPath = Path.GetFullPath(options.ProjectPath ?? "remote.json");
        var yamlPath = Path.ChangeExtension(jsonPath, ".yaml");

        if (!File.Exists(jsonPath))
        {
            Console.Error.WriteLine($"Project file not found: {jsonPath}");
            return 1;
        }

        RemoteProject project;
        try
        {
            project = ProjectStore.Load(jsonPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException)
        {
            Console.Error.WriteLine($"Could not read {jsonPath}: {ex.Message}");
            return 1;
        }

        var changed = false;
        var failed = false;

        if (options.Name is not null)
        {
            project.Name = options.Name;
            changed = true;
            Console.WriteLine($"Remote name: {project.Name}");
        }

        if (options.DeviceId is not null)
        {
            project.DeviceId = DeviceIdRules.Clean(options.DeviceId);
            changed = true;
            Console.WriteLine($"Device ID: {project.DeviceId ?? "(none)"}");
        }

        if (options.Repeat is { } repeat)
        {
            ProjectEdits.SetRepeat(project, repeat.Times, repeat.WaitMs ?? project.RepeatWaitMs);
            changed = true;
            Console.WriteLine(project.RepeatTimes > 1
                ? $"Repeat: {project.RepeatTimes} sends, {project.RepeatWaitMs} ms apart"
                : "Repeat: off (each code is sent once)");
        }

        foreach (var pattern in options.Delete)
        {
            var removed = ProjectEdits.Delete(project, GlobMatcher.Compile(pattern));
            Console.WriteLine($"Delete \"{pattern}\": {removed} button(s) removed");
            changed |= removed > 0;
            failed |= removed == 0;
        }

        foreach (var spec in options.Rename)
        {
            var equals = spec.IndexOf('=');
            if (equals <= 0 || equals == spec.Length - 1)
            {
                Console.Error.WriteLine($"--rename needs old=new, not \"{spec}\".");
                failed = true;
                continue;
            }

            var result = ProjectEdits.Rename(project, spec[..equals], spec[(equals + 1)..]);
            Console.WriteLine(result.Ok ? $"Renamed \"{spec[..equals]}\"" : $"Rename failed: {result.Message}");
            changed |= result.Ok;
            failed |= !result.Ok;
        }

        foreach (var pattern in options.Disable)
        {
            var (matched, count) = ProjectEdits.SetDisabledByDefault(project, GlobMatcher.Compile(pattern), true);
            Console.WriteLine($"Disable \"{pattern}\": {matched} matched, {count} changed");
            changed |= count > 0;
            failed |= matched == 0;
        }

        foreach (var pattern in options.Enable)
        {
            var (matched, count) = ProjectEdits.SetDisabledByDefault(project, GlobMatcher.Compile(pattern), false);
            Console.WriteLine($"Enable \"{pattern}\": {matched} matched, {count} changed");
            changed |= count > 0;
            failed |= matched == 0;
        }

        foreach (var spec in options.Category)
        {
            var equals = spec.LastIndexOf('=');
            if (equals <= 0 || !EntityCategories.TryParse(spec[(equals + 1)..], out var category))
            {
                Console.Error.WriteLine($"--category needs pattern=config|diagnostic|none, not \"{spec}\".");
                failed = true;
                continue;
            }

            var (matched, count) = ProjectEdits.SetCategory(project, GlobMatcher.Compile(spec[..equals]), category);
            Console.WriteLine($"Category \"{spec[..equals]}\": {matched} matched, {count} changed");
            changed |= count > 0;
            failed |= matched == 0;
        }

        foreach (var spec in options.AddSony)
        {
            failed |= !TryAddSony(project, spec, ref changed);
        }

        if (changed || options.ExportYaml)
        {
            try
            {
                new FileProjectWriter(jsonPath, yamlPath, settings.ToYamlOptions()).Write(project);
                Console.WriteLine($"Saved {jsonPath}");
                Console.WriteLine($"Saved {yamlPath}");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Console.Error.WriteLine($"Could not save: {ex.Message}");
                return 1;
            }
        }

        if (options.ListButtons)
        {
            PrintList(project);
        }

        return failed ? 1 : 0;
    }

    private static bool TryAddSony(RemoteProject project, string spec, ref bool changed)
    {
        var equals = spec.LastIndexOf('=');
        if (equals <= 0)
        {
            Console.Error.WriteLine($"--add-sony needs name=command[,address[,bits]], not \"{spec}\".");
            return false;
        }

        var name = spec[..equals];
        var parts = spec[(equals + 1)..].Split(',', StringSplitOptions.TrimEntries);
        var numbers = new int[3] { 0, 1, 12 };   // command, address, bits
        for (var i = 0; i < parts.Length && i < 3; i++)
        {
            if (!int.TryParse(parts[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out numbers[i]))
            {
                Console.Error.WriteLine($"\"{parts[i]}\" is not a number in \"{spec}\".");
                return false;
            }
        }

        try
        {
            var frame = ManualCodes.Sony(numbers[0], numbers[1], numbers[2]);
            var result = ProjectEdits.AddManual(project, name, frame);
            if (!result.Ok)
            {
                Console.Error.WriteLine($"Add \"{name}\" failed: {result.Message}");
                return false;
            }

            Console.WriteLine($"Added \"{name}\": Sony command {numbers[0]}, address {numbers[1]}, {numbers[2]} bits ({frame.Parameters["data"]})");
            if (result.Message is not null)
            {
                Console.WriteLine($"  warning: {result.Message}");
            }

            changed = true;
            return true;
        }
        catch (ArgumentOutOfRangeException ex)
        {
            Console.Error.WriteLine($"Add \"{name}\" failed: {ex.Message}");
            return false;
        }
    }

    private static void PrintList(RemoteProject project)
    {
        Console.WriteLine();
        Console.WriteLine(
            $"{project.Name}   repeat {project.RepeatTimes} x {project.RepeatWaitMs} ms   device-id {project.DeviceId ?? "-"}   {project.Buttons.Count} button(s)");

        foreach (var button in project.Buttons)
        {
            var flags = new List<string>();
            if (button.DisabledByDefault)
            {
                flags.Add("disabled");
            }

            if (button.Category is not null)
            {
                flags.Add(button.Category);
            }

            if (button.Manual)
            {
                flags.Add("manual");
            }

            var code = string.Join(" ", button.Parameters.Select(p => $"{p.Key}={p.Value}"));
            var flagText = flags.Count > 0 ? $"  [{string.Join(", ", flags)}]" : string.Empty;
            var notes = string.IsNullOrWhiteSpace(button.Notes) ? string.Empty : $"  - {button.Notes}";
            Console.WriteLine($"  {button.Name}   {button.Protocol} {code}{flagText}{notes}");
        }
    }
}
