# IrCapture

[![CI](https://github.com/SteveHudson67/irCapture/actions/workflows/ci.yml/badge.svg)](https://github.com/SteveHudson67/irCapture/actions/workflows/ci.yml)

Capture IR remote codes with an ESP32 and turn them into ESPHome button entries you can paste straight
into your config.

Plug an ESP32 with an IR receiver into your PC over USB, press a button on a remote three times,
name it ("Volume Up"), and IrCapture adds it to a sorted YAML file ready to paste under the
`button:` section of an ESPHome `remote_transmitter` config.

**New here? Start with the [quickstart](quickstart.md)**: wiring diagram, flashing the board, and capturing your first remote.

> **Status: early.** The Windows apps (WinForms and Avalonia) have captured real remotes on real hardware, including
> one that needed Pronto. The Linux x64 desktop app has been tested on
> Ubuntu 22.04. The Arm64 and macOS builds and the command-line tool are untested. See [ROADMAP.md](ROADMAP.md).

## Download

Get a build from the [Releases page](../../releases). Each one is self-contained, so you do not need to install .NET:
a Windows desktop app, a desktop app for Linux (x64, Arm64) and macOS (Apple silicon, Intel), and a command-line
tool for Windows, Linux and macOS. The [quickstart](quickstart.md#4-get-ircapture) says which file to pick.

`ircapture --version` prints the version you have, and the desktop apps show it in the window title. Builds you make
yourself say `0.0.0-dev`.

## How it works

1. Flash `firmware/capture.yaml` (plain ESPHome, no custom firmware) to the ESP32. It logs every decoded
   IR frame over USB serial.
2. The app reads those log lines, groups them into button presses, and counts three identical presses.
3. You type a name. The app saves a JSON project file and regenerates the YAML file, sorted by name.
4. In *discovery* mode you can press a few buttons first to see which protocols decode on every press,
   then choose one for the remote.

## Layout

```
src/IrCapture.Core          UI-independent library: parser, press grouping, capture state machine,
                            project storage, YAML export, settings
src/IrCapture.Serial        reads the ESP32's log lines from a USB serial port
src/IrCapture.Console       text front end (the `ircapture` program)
src/IrCapture.WinForms      Windows desktop front end (IrCaptureWin)
src/IrCapture.ViewModels    what the graphical front ends share: table rows, dialogs' rules, commands (no UI toolkit)
src/IrCapture.AvaloniaUI    Avalonia desktop front end for Linux, Windows and macOS (IrCaptureUI)
samples/replay.txt          sample log lines, to try the front ends without hardware
samples/pronto-replay.txt   the same for a remote captured as Pronto
tests/IrCapture.Core.Tests        xUnit tests of the core; they need no hardware
tests/IrCapture.ViewModels.Tests  xUnit tests of the view models
firmware/capture.yaml       minimal ESPHome config for the capture board
docs/                       wiring diagrams and the script that draws them
tools/                      maintenance scripts (package version pinning)
.github/workflows/          CI and release builds
quickstart.md               from wiring to your first captured remote
THIRD-PARTY-NOTICES.txt     licenses of the components in the released programs
```

Front ends (console, WinForms, Avalonia) only call `CaptureSession` commands and listen to its events. The Avalonia
front end keeps all of its behavior in `IrCapture.ViewModels`, which has no UI or serial dependency and is unit tested.

## Build and test

Requires the .NET SDK (the target framework is set once in `Directory.Build.props`; it is currently `net10.0`,
change it there if you have a different SDK).

```
dotnet build IrCapture.slnx                        # everything; needs Windows because of the WinForms app
dotnet test tests/IrCapture.Core.Tests
dotnet test tests/IrCapture.ViewModels.Tests
```

On Linux or macOS, build the project you want instead of the whole solution (`dotnet run --project ...`, below).

NuGet package versions are exact. To move to newer releases, set a version back to a floating one (such as `12.*`),
run `python tools/pin-package-versions.py`, and review the diff. CI fails if any version is left floating. The
Avalonia packages, including the DataGrid, must stay on the same major.minor line, and `System.IO.Ports` stays on
10.x while the project targets .NET 10.

## Run the console app

```
dotnet run --project src/IrCapture.Console -- --project onkyo.json --name "Onkyo"
```

Add `--port COM5` (or `/dev/ttyACM0`) to skip the port prompt, and `--protocol NEC` to skip discovery.
Run with `--help` for every option. If no lines show up, add `--raw` to print everything the board sends,
and try `--dtr`.

Keys while running: `d` discovery, `p` choose protocol, `c` capture, `x` cancel the current button,
`l` list buttons, `k` delete a button, `s` status, `h` help, `q` quit.

To capture a button, press it three times. The app prints `[1/3]`, `[2/3]`, `[3/3]` with the decoded
address and command, then asks for a name. Press the same button three more times later to rename it
or replace its code.

## Run the WinForms app (Windows only)

```
dotnet run --project src/IrCapture.WinForms
```

Pick the serial port and click **Connect**. Discovery mode lists the protocols that decode on every press;
choose one and click **Use protocol**, then press a button three times and name it. Buttons appear in a sorted
list, **Copy YAML** puts the paste-ready entries on the clipboard, and **Tools > Settings** holds the rarely
changed options (press gap, presses needed, YAML layout). The window remembers the last project and port.
The WinForms project does not build on Linux or macOS; the Core, Serial and Console projects do.

## Run the Avalonia app (Linux, Windows, macOS)

```
dotnet run --project src/IrCapture.AvaloniaUI
```

It does the same job as the WinForms window: connect or replay, capture and name buttons, edit the table, add hidden
codes by hand, copy the YAML. Two differences: **Open…** and **New…** are separate commands (the file pickers differ),
and **Delete** and **Ctrl+C / Ctrl+V** work on the table the same way as in WinForms.

On Linux your user needs permission to read the serial port. On most distributions that means being in the
`dialout` group (`sudo usermod -aG dialout $USER`, then log out and in), or `uucp` on Arch.

## Remotes ESPHome cannot decode (Pronto)

If a remote shows no `Received <protocol>:` lines but you do see `Received Pronto:` lines in the raw log, ESPHome heard
the signal but has no decoder for it. IrCapture can still capture it:

1. In Discovery mode press a few buttons. **Pronto** is listed as decoding on every press (always last).
2. Type `Pronto` as the protocol, click **Use protocol**, and capture as usual.

The code is stored and exported as `remote_transmitter.transmit_pronto` with the data in quotes. Things to know:

- It is a copy of the signal's timing, not a decoded button, so the table shows only a summary such as
  `Pronto 38 kHz, 26 pulse pairs`; the full code is in the tooltip and the YAML.
- Timings are snapped to clean values so repeated presses match, and the trailing gap is set to a fixed value (it
  comes from the receiver's idle time, not the remote). Two presses are the same button when their pulse shapes match.
- Try it without a remote: `samples/pronto-replay.txt` (see the comments at the top of the file).
- The export assumes ESPHome's `transmit_pronto` takes the code as `data: "..."` and, like the other actions, a `repeat:` block.
  ESPHome refuses a code whose word count does not match its header, so do not edit the data by hand.

## Try it without hardware

`samples/replay.txt` holds illustrative log lines for nine button presses (the codes are made up).

```
dotnet run --project src/IrCapture.Console -- --replay samples/replay.txt --protocol NEC
```

In either desktop app, switch to Capture mode, set the protocol to NEC, then click **Replay file…**.

## Device ID (optional)

Set a **Device ID** (the box in the desktop apps, or `--device-id onkyo` in the console) and every exported button gets a
`device_id:` line, so ESPHome and Home Assistant group that remote's buttons under their own sub-device. The id is
stored in the project JSON (one per remote) and cleaned to letters, digits and underscores. Declare the same id in
your device config:

```yaml
esphome:
  name: living-room-ir
  devices:
    - id: onkyo
      name: "Onkyo RC-709M"
```

## Editing buttons

The button table in both desktop apps is editable:

- **Name** is the text printed on the remote ("Vol +", "Mute"). Home Assistant uses it as the entity name, so settle names
  before flashing; renaming an ESPHome entity later creates a new entity.
- **Disabled by default** writes `disabled_by_default: true`, so Home Assistant lists the button under "+N disabled
  entities" until you enable it. (Home Assistant applies this only when an entity is first created. Existing entities
  stay enabled until you disable them in Settings > Entities.)
- **Category** (Config or Diagnostic) writes `entity_category:`, which moves the button to the device page's
  Configuration or Diagnostic section.
- **Notes** is free text for you ("cycles Vivid, Standard, Mild").
- Select several rows for **Disable selected**, **Enable selected** or **Delete selected**.
- **Add by hand...** adds a code nobody can capture, such as a hidden Sony command (give the command number and address;
  the program works out ESPHome's `data` value), an NEC code from irdb numbers, or any protocol with its parameters.
- **Send each code N time(s), waiting M ms** is one setting per remote. With N above 1, every button gets a
  `repeat:` block. Sony TVs usually need several sends (for example 4 x 28 ms); an NEC receiver usually needs one.

## Batch edits from the command line

The console app can edit a project without any hardware, which is handy for changes to many buttons at once:

```
ircapture --project Sceptre_TV.json --repeat 4x28
ircapture --project Sceptre_TV.json --disable "num_*" --category "num_*=config"
ircapture --project Sceptre_TV.json --add-sony "Aspect Ratio=98" --add-sony "Source HDMI 2=73"
ircapture --project Sceptre_TV.json --rename "volume_up=Vol +" --list
```

Patterns use `*` and `?` and ignore case. Each edit rewrites the JSON and the YAML next to it.

## Output

The YAML contains list entries only, so it pastes under an existing `button:` key:

```yaml
  - platform: template
    name: "Volume Up"
    on_press:
      - remote_transmitter.transmit_nec:
          address: 0xD26C
          command: 0x1EE1
```

## Privacy

Project files and generated YAML contain no paths, user names, host names or credentials. Per-user
settings live in the application-data folder, separate from project files. The capture firmware needs no
Wi-Fi credentials.

## License

This project is licensed under the [GNU General Public License v3.0](LICENSE).
The released programs include third-party components under their own licenses; see
[THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt).
