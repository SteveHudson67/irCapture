using IrCapture.Core.Input;
using IrCapture.Core.Settings;
using IrCapture.ViewModels;

namespace IrCapture.ViewModels.Tests;

internal sealed class FakeUi : IUserInterface
{
    private int _counter;

    public List<string> Messages { get; } = new();

    public List<string> Confirms { get; } = new();

    /// <summary>What each name prompt looked like when it was shown, before the scripted answer changed it.</summary>
    public List<(string Name, bool Disabled, string PromptText)> NamePrompts { get; } = new();

    public Func<NamePromptViewModel, bool> NameAnswer { get; set; }

    public Func<AddButtonViewModel, bool> AddAnswer { get; set; } = _ => false;

    public Func<SettingsViewModel, bool> SettingsAnswer { get; set; } = _ => false;

    public bool ConfirmAnswer { get; set; } = true;

    public string? ProjectToOpen { get; set; }

    public string? NewProject { get; set; }

    public string? ReplayFile { get; set; }

    public string? Clipboard { get; set; }

    public FakeUi()
    {
        NameAnswer = vm =>
        {
            vm.Name = "Button " + (++_counter);
            return true;
        };
    }

    public void Post(Action action) => action();

    public Task<bool> ShowNamePromptAsync(NamePromptViewModel dialog)
    {
        NamePrompts.Add((dialog.Name, dialog.DisabledByDefault, dialog.PromptText));
        return Task.FromResult(NameAnswer(dialog));
    }

    public Task<bool> ShowAddButtonAsync(AddButtonViewModel dialog) => Task.FromResult(AddAnswer(dialog));

    public Task<bool> ShowSettingsAsync(SettingsViewModel dialog) => Task.FromResult(SettingsAnswer(dialog));

    public Task<string?> PickProjectToOpenAsync(string? startFolder) => Task.FromResult(ProjectToOpen);

    public Task<string?> PickNewProjectAsync(string? startFolder, string suggestedFileName) => Task.FromResult(NewProject);

    public Task<string?> PickReplayFileAsync() => Task.FromResult(ReplayFile);

    public Task<bool> ConfirmAsync(string message)
    {
        Confirms.Add(message);
        return Task.FromResult(ConfirmAnswer);
    }

    public Task ShowMessageAsync(string message)
    {
        Messages.Add(message);
        return Task.CompletedTask;
    }

    public Task SetClipboardTextAsync(string text)
    {
        Clipboard = text;
        return Task.CompletedTask;
    }

    public Task<string?> GetClipboardTextAsync() => Task.FromResult(Clipboard);
}

internal sealed class FakeInputSource : IInputSource
{
    public event Action<string>? LineReceived;

    public event Action<string>? Error;

    public bool IsOpen { get; private set; }

    public bool Disposed { get; private set; }

    public Exception? OpenFails { get; set; }

    public void Open()
    {
        if (OpenFails is not null)
        {
            throw OpenFails;
        }

        IsOpen = true;
    }

    public void Close() => IsOpen = false;

    public void Dispose() => Disposed = true;

    public void Emit(string line) => LineReceived?.Invoke(line);

    public void Fail(string message) => Error?.Invoke(message);
}

internal sealed class FakeSources : IInputSourceFactory
{
    public List<string> Ports { get; } = new() { "COM3", "COM4" };

    public FakeInputSource? Last { get; private set; }

    public Exception? OpenFails { get; set; }

    public (string Port, int Baud)? LastRequest { get; private set; }

    public IReadOnlyList<string> GetPortNames() => Ports;

    public IInputSource CreateSerial(string portName, int baudRate)
    {
        LastRequest = (portName, baudRate);
        Last = new FakeInputSource { OpenFails = OpenFails };
        return Last;
    }
}

/// <summary>A main view model wired to fakes, a temporary folder and a clock the test controls.</summary>
internal sealed class Harness : IDisposable
{
    public const string VolUp = "[D][remote.nec:068]: Received NEC: address=0xD26C, command=0x1EE1";
    public const string VolDown = "[D][remote.nec:068]: Received NEC: address=0xD26C, command=0x1FE0";
    public const string OnkyoVolUp = "[D][remote.onkyo:070]: Received Onkyo: address=0xD26C, command=0x1EE1";

    public readonly string Dir;
    public DateTime Now = new(2026, 12, 12, 12, 0, 0, DateTimeKind.Utc);
    public readonly FakeUi Ui = new();
    public readonly FakeSources Sources = new();
    public readonly SettingsStore Store;
    public readonly MainViewModel Vm;

    public Harness(string? dir = null, bool initialize = true)
    {
        Dir = dir ?? Path.Combine(Path.GetTempPath(), "ircapture-vm-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Dir);
        Store = new SettingsStore(Path.Combine(Dir, "settings.json"));
        Vm = new MainViewModel(Ui, Sources, Store, () => Now, () => DefaultPath);
        if (initialize)
        {
            Vm.Initialize(startTimer: false);
        }
    }

    public string DefaultPath => Path.Combine(Dir, "remote.json");

    /// <summary>Chooses NEC for the remote, as the "Use protocol" button does.</summary>
    public void UseNec()
    {
        Vm.ProtocolText = "NEC";
        Vm.UseProtocolCommand.Execute(null);
    }

    /// <summary>One button press: the log lines arrive together, then the press ends.</summary>
    public void Press(params string[] lines)
    {
        foreach (var line in lines)
        {
            Vm.Session!.ProcessLine(line);
        }

        Now = Now.AddMilliseconds(300);
        Vm.Session!.Tick();
        Now = Now.AddMilliseconds(300);
    }

    public void PressThrice(string line)
    {
        Press(line);
        Press(line);
        Press(line);
    }

    /// <summary>Captures one button, naming it as the fake dialog is told to.</summary>
    public void Learn(string line, string name, bool disabled = false)
    {
        Ui.NameAnswer = vm =>
        {
            vm.Name = name;
            vm.DisabledByDefault = disabled;
            return true;
        };
        PressThrice(line);
    }

    public void Dispose()
    {
        Vm.Dispose();
        try
        {
            Directory.Delete(Dir, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
