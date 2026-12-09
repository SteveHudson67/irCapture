using IrCapture.Core.Export;
using IrCapture.Core.Model;

namespace IrCapture.Core.Storage;

/// <summary>Called by the capture session after every change, so files are always up to date.</summary>
public interface IProjectWriter
{
    void Write(RemoteProject project);
}

/// <summary>Rewrites the JSON sidecar and the sorted YAML file in full each time.</summary>
public sealed class FileProjectWriter : IProjectWriter
{
    private readonly string _jsonPath;
    private readonly string _yamlPath;
    private readonly YamlExportOptions _yamlOptions;

    public FileProjectWriter(string jsonPath, string yamlPath, YamlExportOptions? yamlOptions = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jsonPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(yamlPath);
        _jsonPath = jsonPath;
        _yamlPath = yamlPath;
        _yamlOptions = yamlOptions ?? new YamlExportOptions();
    }

    public void Write(RemoteProject project)
    {
        project.SortButtons();
        AtomicFile.WriteAllText(_jsonPath, ProjectStore.Serialize(project));
        AtomicFile.WriteAllText(_yamlPath, YamlExporter.Export(project, _yamlOptions));
    }
}
