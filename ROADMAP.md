# Roadmap

Status key: **done** = written and working, **next** = the agreed next step, **later** = planned, **idea** = not committed.

## v1

| Item | Status |
|---|---|
| Core library: parser, press grouper, capture state machine, JSON project storage, YAML export, settings | done (builds; unit tests pass) |
| Minimal ESPHome capture firmware (`firmware/capture.yaml`) | done (used on the ESP32-C6 with the Adafruit 5990) |
| Serial input source (`System.IO.Ports`) | done (works on real hardware) |
| WinForms front end, including the settings dialog | done (captured two real remotes) |
| Console front end (`--port`, `--project`, `--protocol`, `--replay`, `--device-id`, interactive keys) | done (not yet tried on hardware) |
| Replay input and `samples/replay.txt` for trying the app without hardware | done |
| Optional per-remote device ID (`device_id:` on every exported button) | done (core, console and both desktop apps) |
| Ignore `command_repeats` when comparing presses | done |
| First real captures: Onkyo RC-709M (17 buttons) and Sceptre TV remote (34 buttons) | done |
| Tests for the console's argument parsing and the serial source | later (the console parser is internal; needs a small test hook) |
| Add real captured log lines from the two remotes as test cases | later |
| Build the ESPHome device config (emitter on D1) from the captured YAML, flash it, and test the buttons from Home Assistant | done |
| Per-button "disabled by default", category and notes; editable button table; delete selected | done |
| Add a button by hand (Sony command, NEC irdb numbers, or any protocol) for hidden codes | done |
| One repeat setting per remote on the main window (`repeat:` block in the YAML) | done |
| Console batch edits: `--repeat`, `--disable`, `--enable`, `--category`, `--rename`, `--delete`, `--add-sony`, `--list`, `--export` | done (not yet tried by hand) |
| Project files move to version 2 (version 1 files still load) | done |
| Shared view-model layer (`IrCapture.ViewModels`): table rows, dialogs, commands; unit tested without any UI toolkit | done (builds; tests pass) |
| Avalonia front end (`IrCapture.AvaloniaUI`) for Linux, Windows and macOS | done (used on Windows; Linux and macOS not yet tried) |
| Pronto capture for remotes ESPHome cannot decode: multi-line dumps are assembled, timings snapped to clean values, and the code is exported as `transmit_pronto` | done (verified on a real Symphonic WV806 DVD/VCR remote) |
| Release workflow: tests, self-contained builds and checksums | done |
| [Quickstart](quickstart.md) with wiring diagrams | done |
| Version in window titles and `ircapture --version`, CI on every push, third-party notices | done |

## After v1

1. **Raw microsecond capture.** ESPHome's `raw` dump (times in microseconds) is still ignored. Remotes ESPHome cannot
   decode are now handled through the `pronto` dump instead (see the table above), so this is only needed if a
   remote needs exact timings or a carrier other than the one the Pronto code states.
2. **Linux and macOS hands-on testing.** Run the Avalonia app and the console tool with real hardware, then fix
   whatever shows up. The DataGrid package is marked deprecated in Avalonia's docs (still released); revisit if it is
   removed.
3. **Home Assistant input source.** Receive presses as Home Assistant events over its WebSocket API
   (no MQTT), so the capture board can sit anywhere on the network. Needs per-protocol `on_<protocol>`
   triggers in the firmware, since ESPHome's `dump: all` only logs.
4. **Verify every protocol's transmit parameters against the ESPHome docs.** `ProtocolMap` assumes
   `transmit_<protocol>` with the same parameter names as the log; Pioneer's `rc_code_X` mapping is a guess.
5. **Test send.** A button that transmits the selected code through a transmitter board, to confirm it works before
   you paste it.
6. **Release extras.** Windows code signing (to quiet SmartScreen) and macOS builds in releases.

## Ideas

- Offer to generate the matching `esphome: devices:` block from the project's device ID and remote name.
- Import and export Flipper `.ir` files and the irdb CSV format, so existing code sets can be reused.
- Optionally allow two names for one code (v1 treats a repeated code as a rename).
- Choose the YAML output as list entries, a full `button:` block, or `remote_transmitter` scripts.
- Auto-select the protocol when exactly one decodes on every discovery press.
- A manual test checklist for the front ends (connect, discovery, capture, rename, delete, settings, reopen).
- Remember window size and position in the settings.
