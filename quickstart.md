# IrCapture quickstart

Capture the buttons of any IR remote and get paste-ready ESPHome code for them, in about 15 minutes.

```
remote  --IR-->  receiver on an ESP32  --USB-->  IrCapture  -->  YAML  -->  your ESPHome device  --IR-->  the TV, stereo, ...
```

## 1. What you need

| | |
|---|---|
| **Capture board** | Seeed XIAO ESP32-C6 and an [Adafruit 5990](https://www.adafruit.com/product/5990) IR transceiver (receiver plus LED) with its 4-wire JST PH cable |
| **USB cable** | a data cable, not a charge-only one |
| **Computer** | Windows, Linux or macOS. The IrCapture release files need no .NET installed |
| **ESPHome** | to flash the board: [ESPHome](https://esphome.io) Device Builder (the Home Assistant add-on) or the `esphome` command line |
| **Remotes** | the remotes you want to copy |

To send the codes later you might also want a high power board with transmit only IR LEDs, which is the same XIAO ESP32-C6 with a high-power emitter (see [section 6](#6-send-the-codes)).

## 2. Wire the capture board

The XIAO ESP32-C6 has no connector: you solder wires to its edge pads. Four wires go between it and the Adafruit IR transceiver, whose 4-pin JST PH connector takes the other ends:

![Wiring: XIAO ESP32-C6 to Adafruit 5990 IR transceiver](docs/images/capture-board.png)

- **Finding the pads:** hold the board front side up with the USB-C plug on the left. The top row of pads is 5V, GND, 3V3, D10, D9, D8, D7 and the bottom row is D0, D1, D2, D3, D4, D5, D6 (left to right). Every pad is labeled on the back of the board.
- **Use 3V3, not 5V.** The receiver's output follows the supply voltage, and the ESP32-C6's pins only tolerate 3.3 V.
- The "3 OUT to D0 In" connection is not used while capturing, but wiring it now means the same board can send later.
- Power comes from the USB cable, which also carries the log that IrCapture reads.

Higher-resolution diagram: [capture-board.svg](docs/images/capture-board.svg). Both diagrams are drawn by [make_diagrams.py](docs/wiring/make_diagrams.py), so the wiring is easy to change.

## 3. Flash the capture firmware

`firmware/capture.yaml` is plain ESPHome, with no Wi-Fi or Home Assistant needed. It prints every IR signal it sees to the USB serial log.

1. Plug the XIAO into your computer.
2. Flash `firmware/capture.yaml` with ESPHome:
   - **Device Builder:** create a device, paste the file's contents into it, and choose **Install → Plug into this computer**.
   - **Command line:** `esphome run firmware/capture.yaml`
3. If the computer does not see the board, hold the **BOOT** button while plugging in the USB cable, then try again.

You only do this once. Leave the board plugged in for the next step. Only one program can use the serial port at a time, so close any ESPHome log window before starting IrCapture.

## 4. Get IrCapture

Download a release from the [Releases page](../../releases). Every file is self-contained, so you do not need to install .NET.

| File | Use it for |
|---|---|
| `IrCaptureWin-<version>-win-x64.zip` | Windows desktop app |
| `IrCaptureUI-<version>-linux-x64.tar.gz` / `-linux-arm64.tar.gz` | Linux desktop app (PC, or Arm boards such as a Raspberry Pi) |
| `IrCaptureUI-<version>-osx-arm64.tar.gz` / `-osx-x64.tar.gz` | macOS desktop app (Apple silicon / Intel); untested |
| `IrCapture-Console-<version>-<platform>` | command-line version for Windows (x64), Linux (x64, Arm64) and macOS (Apple silicon, Intel) |

- **Windows:** unzip and run `IrCaptureWin.exe`.
- **Linux:** `tar -xzf IrCaptureUI-*.tar.gz`, then `./IrCaptureUI`. Reading a serial port needs permission, usually the `dialout` group: `sudo usermod -aG dialout $USER`, then log out and in (`uucp` on Arch).
- **macOS:** unpack with `tar -xzf`, then `./IrCaptureUI`. The builds are not notarized, so if macOS refuses to open it, run `xattr -d com.apple.quarantine IrCaptureUI`. The serial port is usually `/dev/cu.usbmodem…`.
- **From source (any system):** install the .NET SDK, then `dotnet run --project src/IrCapture.AvaloniaUI` (or `src/IrCapture.WinForms` on Windows, `src/IrCapture.Console` for the command line).

## 5. Capture a remote

The steps are the same in the Windows, Linux and macOS apps (the macOS app is the Linux one built for Mac). Wherever the apps differ, both are shown.

1. **Connect.** Choose the board's serial port (a `COM` port on Windows, usually `/dev/ttyACM0` on Linux) and click **Connect**. The log should start to show lines when you point a remote at the receiver and press a button. If **Show raw input lines** is ticked you will see everything the board sends.
2. **Start a project, one per remote.**
   - Windows app: **Open…** (type a new name to create a project).
   - Linux app: **File → New project…** (or **Open project…** for an existing one).
   - Give it a **Device ID** such as `onkyo` and click **Set**. Its buttons will be grouped under that name in ESPHome and Home Assistant.
3. **Find the right protocol (Discovery mode).** Press three or four *different* buttons. IrCapture lists the protocols that decoded on every press:

   ```
   4 press(es) seen. NEC 4/4 (4 different codes), JVC 4/4 (same code every time), ...
   Decoded on every press: NEC, LG, ...
   ```

   Choose the **first** one listed, by clicking it (Linux app) or picking it and clicking **Use protocol**. Skip protocols marked "same code every time", because they cannot tell your buttons apart. IrCapture then switches to Capture mode.
4. **Capture each button.** Press the button **three times**. The count goes `1 / 3`, `2 / 3`, `3 / 3`, then you type the name printed on the remote ("Vol +", "Mute", "Power"). Tick **Disabled by default** for buttons you do not need right now (you can change your mind later in Home Assistant without having to rescan your remote and reflash your ESP32). The checkbox is remembered for the next button.

   Names matter: Home Assistant uses them as entity names, and renaming an ESPHome entity later creates a new entity. Home Assistant filters out all special characters, so "Vol+" and "Vol-" will both be treated as "Vol", and will create a conflict. Do not use unicode characters like ⏭ or ▶; these will be filtered out by Home Assistant and cause duplicates. Settle the names before you flash.
5. **Set the repeat count.** *Send each code N time(s)* is one setting per remote. Most receivers need `1`. Sony TVs usually need several sends, for example `4` times with `28` ms.
6. **Tidy up** in the table: edit names, add notes, set categories, delete mistakes, or **Add by hand…** for codes nobody can capture (such as hidden Sony commands). Hold Ctrl to select several rows for **Disable / Enable / Delete selected**.
7. **Get the YAML.** The project is saved as you work: a `.json` file plus a `.yaml` next to it. **Copy YAML** puts the paste-ready entries on the clipboard.

### Nothing decodes?

If you see lines like `Received Pronto:` but no `Received NEC:` (or other protocol) lines, ESPHome has no decoder for that remote. Type `Pronto` as the protocol and capture as usual. IrCapture records the signal's timing instead, and exports it as `transmit_pronto`. See [Remotes ESPHome cannot decode](README.md#remotes-esphome-cannot-decode-pronto).

### Command line version

```
ircapture --version
ircapture --list-ports
ircapture --port COM5 --project onkyo.json --name "Onkyo" --device-id onkyo
```

Add `--protocol NEC` to skip discovery, and `--raw` to print everything the board sends. Keys while running: `d` discovery, `p` choose protocol, `c` capture, `l` list buttons, `q` quit. `ircapture --help` shows every option, including batch edits with no hardware at all.

### Try it without hardware

```
dotnet run --project src/IrCapture.Console -- --replay samples/replay.txt --protocol NEC
```

## 6. Send the codes

The optional sending board is a second XIAO ESP32-C6 with a high-power IR emitter. The advantage is that it is wired with 5V so it transmits more power for longer range.

![Wiring: XIAO ESP32-C6 to Adafruit 5639 IR emitter](docs/images/emitter-board.png)

Power this board from a wall charger. At least a 1a (5W) charger is recommended (and required if you add an optional 3rd LED for range). A USB port on a KVM switch can reset it when the emitter fires. Solder the wires to the pads as before; the diagram is [emitter-board.svg](docs/images/emitter-board.svg).

Then build your ESPHome config, with the standard Wi-Fi, `api` and `ota` settings that every ESPHome device has, and add:

```yaml
esphome:
  name: living-room-ir
  devices:                      # one entry per Device ID you set in IrCapture
    - id: onkyo
      name: "Onkyo RC-709M"

esp32:
  board: seeed_xiao_esp32c6
  framework:
    type: esp-idf

remote_transmitter:
  pin: GPIO1
  carrier_duty_percent: 50%

button:
  # paste IrCapture's YAML here
```

1. Paste the copied YAML (or the contents of the `.yaml` file) under `button:`. Each remote's entries start with a `# IrCapture - remote: ...` comment, so you can replace one remote's block later without touching the others.
2. Install the config on the sending board.
3. In Home Assistant the board appears under **Settings → Devices & services → ESPHome**, with one device per Device ID and a button per remote key.
4. **Test a button from Home Assistant while pointing the emitter at the device.** If the device does not respond, raise the repeat count (section 5, step 5), or move the emitter closer.

On recent ESPHome releases a sub-device may also need a `relation:` setting; if the compile complains about the `devices:` block, check ESPHome's sub-devices documentation.

Buttons marked **Disabled by default** appear under "+N disabled entities" in Home Assistant, and cannot be used from scripts or dashboards until you enable them there. Home Assistant only applies this when an entity is first created.

## Troubleshooting

| Problem | Try |
|---|---|
| No serial ports listed | Check the USB cable carries data, then **Refresh**. On Linux, check you are in the `dialout` group. |
| Connected, but no log lines when you press buttons | Tick **Show raw input lines**. In the console app add `--raw`, and try `--dtr`. If you see nothing at all, check `hardware_uart` in `firmware/capture.yaml`. |
| Lines appear but no remote's codes | Check the wiring (3V3, GND, **D0**), point the remote straight at the receiver from about a hand's width away, and put fresh batteries in it. |
| "Port in use" or access denied | Close the ESPHome log window or any other program using that port. |
| Different buttons come out as the same code | You chose a protocol that cannot tell them apart. Go back to Discovery and pick one marked "different codes", or use `Pronto`. |
| The code works from the remote but not from your ESPHome device | Raise the repeat count, check the emitter wiring, and check the protocol was one ESPHome can send. |

## Where to go next

- [README.md](README.md): all options, batch edits, the button table, and the Pronto details.
- [ROADMAP.md](ROADMAP.md): what is planned.
