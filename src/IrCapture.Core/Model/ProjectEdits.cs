using IrCapture.Core.Capture;
using IrCapture.Core.Parsing;

namespace IrCapture.Core.Model;

/// <summary>The outcome of an edit. When Ok is false, Message says why; when true it may carry a warning.</summary>
public sealed record EditResult(bool Ok, string? Message = null);

/// <summary>
/// Every way the project can be edited, in one place, so the front ends (and the console's batch mode) all behave
/// the same. These work on a plain <see cref="RemoteProject"/>; the capture session adds locking and saving.
/// </summary>
public static class ProjectEdits
{
    public static (int Matched, int Changed) SetDisabledByDefault(RemoteProject project, Func<string, bool> match, bool value)
    {
        int matched = 0, changed = 0;
        foreach (var button in project.Buttons)
        {
            if (!match(button.Name))
            {
                continue;
            }

            matched++;
            if (button.DisabledByDefault != value)
            {
                button.DisabledByDefault = value;
                changed++;
            }
        }

        return (matched, changed);
    }

    /// <summary>Pass a category already checked with <see cref="EntityCategories.TryParse"/>.</summary>
    public static (int Matched, int Changed) SetCategory(RemoteProject project, Func<string, bool> match, string? category)
    {
        int matched = 0, changed = 0;
        foreach (var button in project.Buttons)
        {
            if (!match(button.Name))
            {
                continue;
            }

            matched++;
            if (!string.Equals(button.Category, category, StringComparison.Ordinal))
            {
                button.Category = category;
                changed++;
            }
        }

        return (matched, changed);
    }

    public static int Delete(RemoteProject project, Func<string, bool> match) =>
        project.Buttons.RemoveAll(b => match(b.Name));

    public static EditResult Rename(RemoteProject project, string oldName, string? newName)
    {
        var button = project.FindByName(oldName);
        if (button is null)
        {
            return new EditResult(false, $"There is no button named \"{oldName}\".");
        }

        var clean = NameRules.Clean(newName);
        if (clean is null)
        {
            return new EditResult(false, "Please enter a name.");
        }

        var other = project.FindByName(clean);
        if (other is not null && !ReferenceEquals(other, button))
        {
            return new EditResult(false, $"There is already a button named \"{other.Name}\".");
        }

        button.Name = clean;
        project.SortButtons();
        return new EditResult(true);
    }

    public static EditResult SetNotes(RemoteProject project, string name, string? notes)
    {
        var button = project.FindByName(name);
        if (button is null)
        {
            return new EditResult(false, $"There is no button named \"{name}\".");
        }

        button.Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        return new EditResult(true);
    }

    /// <summary>
    /// Says why a typed-in button cannot be added, or null when it can. The name must be new, and no other button may
    /// already send the same code (names become Home Assistant entity ids, and two buttons for one code only confuse).
    /// </summary>
    public static string? CheckManual(RemoteProject project, string? name, DecodedFrame frame)
    {
        var clean = NameRules.Clean(name);
        if (clean is null)
        {
            return "Please enter a name.";
        }

        var existing = project.FindByName(clean);
        if (existing is not null)
        {
            return $"There is already a button named \"{existing.Name}\".";
        }

        var sameCode = project.FindByCode(frame);
        if (sameCode is not null)
        {
            return $"\"{sameCode.Name}\" already uses this code.";
        }

        return null;
    }

    /// <summary>Adds a button that was typed in rather than captured. Refused (see <see cref="CheckManual"/>) if the name or the code is already used.</summary>
    public static EditResult AddManual(
        RemoteProject project,
        string? name,
        DecodedFrame frame,
        string? notes = null,
        bool disabledByDefault = false,
        string? category = null)
    {
        var problem = CheckManual(project, name, frame);
        if (problem is not null)
        {
            return new EditResult(false, problem);
        }

        var button = ButtonCode.FromFrame(NameRules.Clean(name)!, frame);
        button.Manual = true;
        button.DisabledByDefault = disabledByDefault;
        button.Category = EntityCategories.Normalize(category);
        button.Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        project.Buttons.Add(button);
        project.SortButtons();
        return new EditResult(true);
    }

    public static void SetRepeat(RemoteProject project, int times, int waitMs)
    {
        project.RepeatTimes = times;
        project.RepeatWaitMs = waitMs;
        project.Normalize();
    }
}
