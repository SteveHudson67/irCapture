using IrCapture.Core.Parsing;

namespace IrCapture.Core.Model;

/// <summary>
/// The master record for one remote: its name, the protocol currently being captured, how its codes are repeated,
/// and its buttons. Saved as the JSON sidecar. It holds no machine-specific data (no paths, user names or hosts).
/// </summary>
public sealed class RemoteProject
{
    /// <summary>Version 2 added repeat settings and per-button flags. Version 1 files load with defaults.</summary>
    public const int CurrentVersion = 2;

    public const int MaxRepeatTimes = 20;
    public const int MaxRepeatWaitMs = 1000;

    public int Version { get; set; } = CurrentVersion;

    public string Name { get; set; } = "Remote";

    /// <summary>The protocol used for the next captures. Each button also keeps its own protocol.</summary>
    public string? Protocol { get; set; }

    /// <summary>
    /// Optional ESPHome sub-device id. When set, every exported button gets a "device_id:" line, so Home Assistant
    /// groups this remote's buttons under their own device. Declare the same id under "esphome: devices:".
    /// </summary>
    public string? DeviceId { get; set; }

    /// <summary>How many times each code is sent. 1 means no repeat block is written.</summary>
    public int RepeatTimes { get; set; } = 1;

    /// <summary>Pause between repeats, in milliseconds. Only used when <see cref="RepeatTimes"/> is above 1.</summary>
    public int RepeatWaitMs { get; set; } = 25;

    public List<ButtonCode> Buttons { get; set; } = new();

    public ButtonCode? FindByName(string name) =>
        Buttons.FirstOrDefault(b => string.Equals(b.Name, name, StringComparison.OrdinalIgnoreCase));

    public ButtonCode? FindByCode(DecodedFrame frame) => Buttons.FirstOrDefault(b => b.HasSameCode(frame));

    public bool Remove(string name) =>
        Buttons.RemoveAll(b => string.Equals(b.Name, name, StringComparison.OrdinalIgnoreCase)) > 0;

    public void SortButtons() =>
        Buttons.Sort((a, b) =>
        {
            var byIgnoreCase = string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            return byIgnoreCase != 0 ? byIgnoreCase : string.CompareOrdinal(a.Name, b.Name);
        });

    /// <summary>Clamps the repeat settings and drops category values that are not recognized.</summary>
    public void Normalize()
    {
        RepeatTimes = Math.Clamp(RepeatTimes, 1, MaxRepeatTimes);
        RepeatWaitMs = Math.Clamp(RepeatWaitMs, 0, MaxRepeatWaitMs);
        foreach (var button in Buttons)
        {
            button.Category = EntityCategories.Normalize(button.Category);

            // Files written before command_repeats was ignored may still hold it.
            foreach (var key in button.Parameters.Keys.Where(LogLineParser.IsIgnoredParameter).ToList())
            {
                button.Parameters.Remove(key);
            }
        }
    }
}
