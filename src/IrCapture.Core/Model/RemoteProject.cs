using IrCapture.Core.Parsing;

namespace IrCapture.Core.Model;

/// <summary>
/// The master record for one remote: its name, the protocol currently being captured, and its buttons.
/// Saved as the JSON sidecar. It holds no machine-specific data (no paths, user names or hosts).
/// </summary>
public sealed class RemoteProject
{
    public const int CurrentVersion = 1;

    public int Version { get; set; } = CurrentVersion;

    public string Name { get; set; } = "Remote";

    /// <summary>The protocol used for the next captures. Each button also keeps its own protocol.</summary>
    public string? Protocol { get; set; }

    /// <summary>
    /// Optional ESPHome sub-device id. When set, every exported button gets a "device_id:" line, so Home Assistant
    /// groups this remote's buttons under their own device. Declare the same id under "esphome: devices:".
    /// </summary>
    public string? DeviceId { get; set; }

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
}
