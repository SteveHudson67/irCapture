using System.Text.Json;
using System.Text.Json.Serialization;
using IrCapture.Core.Model;

namespace IrCapture.Core.Storage;

/// <summary>Reads and writes the JSON sidecar that holds the master list of buttons for one remote.</summary>
public static class ProjectStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static string Serialize(RemoteProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        project.Version = RemoteProject.CurrentVersion;
        return JsonSerializer.Serialize(project, Options) + "\n";
    }

    public static RemoteProject Deserialize(string json)
    {
        var project = JsonSerializer.Deserialize<RemoteProject>(json, Options)
            ?? throw new InvalidDataException("The project file is empty.");

        if (project.Version > RemoteProject.CurrentVersion)
        {
            throw new InvalidDataException(
                $"This project file is version {project.Version}, but this program only understands up to version {RemoteProject.CurrentVersion}.");
        }

        project.Normalize();
        return project;
    }

    public static RemoteProject Load(string path) => Deserialize(File.ReadAllText(path));

    public static void Save(string path, RemoteProject project)
    {
        project.SortButtons();
        AtomicFile.WriteAllText(path, Serialize(project));
    }
}
