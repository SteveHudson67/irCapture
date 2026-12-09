using System.Text.Json;
using IrCapture.Core.Storage;

namespace IrCapture.Core.Settings;

/// <summary>Loads and saves <see cref="AppSettings"/> in the per-user application-data folder.</summary>
public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public SettingsStore(string? filePath = null)
    {
        FilePath = filePath ?? DefaultPath();
    }

    public string FilePath { get; }

    /// <summary>%APPDATA%\IrCapture\settings.json on Windows, ~/.config/IrCapture/settings.json on Linux.</summary>
    public static string DefaultPath() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "IrCapture", "settings.json");

    /// <summary>Returns defaults when the file is missing or unreadable.</summary>
    public AppSettings Load()
    {
        if (!File.Exists(FilePath))
        {
            return new AppSettings().Normalize();
        }

        try
        {
            var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), Options);
            return (settings ?? new AppSettings()).Normalize();
        }
        catch (JsonException)
        {
            return new AppSettings().Normalize();
        }
    }

    public void Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        AtomicFile.WriteAllText(FilePath, JsonSerializer.Serialize(settings.Normalize(), Options) + "\n");
    }
}
