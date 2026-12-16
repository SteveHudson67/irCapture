# Roadmap

Status key: **done** = written (see the build note in README), **next** = the agreed next step, **later** = planned, **idea** = not committed.

## v1

| Item | Status |
|---|---|
| Core library: parser, press grouper, capture state machine, JSON project storage, YAML export, settings | done (builds; unit tests pass) |
| Minimal ESPHome capture firmware (`firmware/capture.yaml`) | done (used on the ESP32-C6 with the Adafruit 5990) |
| Serial input source (`System.IO.Ports`) | done (works on real hardware) |
| WinForms front end, including the settings dialog | done (captured two real remotes) |
| Console front end (`--port`, `--project`, `--protocol`, `--replay`, `--device-id`, interactive keys) | done (not yet tried on hardware) |
| Replay input and `samples/replay.txt` for trying the app without hardware | done |
| Optional per-remote device ID (`device_id:` on every exported button) | done (core, console and WinForms; not yet compiled or run) |
| Ignore `command_repeats` when comparing presses | done |
| First real captures: Onkyo RC-709M (17 buttons) and Sceptre TV remote (34 buttons) | done |
| Tests for the console's argument parsing and the serial source | later (the console parser is internal; needs a small test hook) |
| Add real captured log lines from the two remotes as test cases | later |
| Build the ESPHome device config (emitter on D1) from the captured YAML, flash it, and test the buttons from Home Assistant | done |
| Per-button "disabled by default", category and notes; editable button table; delete selected | done (not yet compiled or run) |
| Add a button by hand (Sony command, NEC irdb numbers, or any protocol) for hidden codes | done (not yet compiled or run) |
| One repeat setting per remote on the main window (`repeat:` block in the YAML) | done (not yet compiled or run) |
| Console batch edits: `--repeat`, `--disable`, `--enable`, `--category`, `--rename`, `--delete`, `--add-sony`, `--list`, `--export` | done (not yet compiled or run) |
| Project files move to version 2 (version 1 files still load) | done |
| Re-scan the remotes for the missing buttons; flag, label and add hidden codes; export; flash once | next (user) |
| Scan the remaining Sony commands for the missing HDMI 1 code, then build the HDMI macro | next (user) |
| LR Remotes dashboard: add a Sceptre page and rebuild the pages with text labels | later |
| Shared view-model layer (`IrCapture.ViewModels`): table rows, dialogs, commands; unit tested without any UI toolkit | done (builds; tests pass) |
| Avalonia front end (`IrCapture.AvaloniaUI`) for Linux, Windows and macOS | done (written but not yet built or run: first build needs the Avalonia packages) |
| Pronto capture for remotes ESPHome cannot decode: multi-line dumps are assembled, timings snapped to clean values, and the code is exported as `transmit_pronto` | done (tested with a replay file; not yet tried on a real remote) |

## After v1

1. **Raw microsecond capture.** ESPHome's `raw` dump (times in microseconds) is still ignored. Remotes ESPHome cannot
   decode are now handled through the `pronto` dump instead (see the table above), so this is only needed if a
   remote needs exact timings or a carrier other than the one the Pronto code states.
2. **Avalonia front end polish.** Build and run it on Linux, then fix whatever the first run shows. The DataGrid package is marked deprecated in Avalonia's docs (still released); revisit if it is removed.
3. **Home Assistant input source.** Receive presses as Home Assistant events over its WebSocket API
   (no MQTT), so the capture board can sit anywhere on the network. Needs per-protocol `on_<protocol>`
   triggers in the firmware, since ESPHome's `dump: all` only logs.
4. **Verify every protocol's transmit parameters against the ESPHome docs.** `ProtocolMap` assumes
   `transmit_<protocol>` with the same parameter names as the log; Pioneer's `rc_code_X` mapping is a guess.
5. **Send and test.** A button that transmits the captured code through a second ESPHome device (or the
   same board) to confirm it works before you paste it.

## Ideas

- Check whether two sub-devices may each have a button with the same name (for example "Volume Up"); if not, add an optional name prefix to the export.
- Offer to generate the matching `esphome: devices:` block from the project's device ID and remote name.
- Optionally add a `repeat:` setting to the export (Sony devices often need a code sent more than once).

- Import and export Flipper `.ir` files and the irdb CSV format, so existing code sets can be reused.
- Optionally allow two names for one code (v1 treats a repeated code as a rename).
- Choose the YAML output as list entries, a full `button:` block, or `remote_transmitter` scripts.
- Auto-select the protocol when exactly one decodes on every discovery press.
- Packaging: single-file release builds, a CI workflow, a license.
- A manual test checklist for the front ends (connect, discovery, capture, rename, delete, settings, reopen).
- A "Test send" button that fires the selected code through a transmitter board.
- Remember window size and position in the settings.
