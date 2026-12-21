#!/usr/bin/env python3
# /// script
# dependencies = [
#   "cairosvg",
# ]
# ///
"""Draws the two wiring diagrams in docs/images (SVG and, if cairosvg is installed, PNG).

    python docs/wiring/make_diagrams.py

The XIAO ESP32-C6 has no connector: wires are soldered to its edge pads. It is drawn with the USB-C plug on the
left, so the right-hand pad column of Seeed's pinout (5V, GND, 3V3, D10 ... D7) is the top row here and the
left-hand column (D0 ... D6) is the bottom row.

To change the wiring, edit the two `Diagram(...)` calls at the bottom.
"""
from dataclasses import dataclass
from pathlib import Path
from xml.sax.saxutils import escape

TOP = ["5V", "GND", "3V3", "D10", "D9", "D8", "D7"]            # left to right
BOTTOM = ["D0", "D1", "D2", "D3", "D4", "D5", "D6"]            # left to right
GPIO = {"D0": "GPIO0", "D1": "GPIO1"}

WIRE = {
    "red": "#d32f2f", 
    "black": "#212121", 
    "yellow": "#f5c400", 
    "white": "#ffffff",
    "gray": "#9e9e9e"
}

FONT = "DejaVu Sans, Arial, Helvetica, sans-serif"


@dataclass
class Wire:
    pad: str            # XIAO pad name, e.g. "3V3"
    color: str          # wire color
    signal: str         # what it is on the other board
    note: str = ""      # shown under the signal name


@dataclass
class Diagram:
    file: str
    title: str
    board_name: str                 # the other board
    board_sub: str
    wires: list                      # in connector pin order, top to bottom
    footer: str
    pad_names: tuple = ("PIN",)


def text(x, y, s, size=13, weight="normal", anchor="start", fill="#222", rotate=None, style=""):
    t = f' transform="rotate({rotate} {x} {y})"' if rotate else ""
    return (f'<text x="{x}" y="{y}" font-family="{FONT}" font-size="{size}" font-weight="{weight}" '
            f'text-anchor="{anchor}" fill="{fill}"{t}{style}>{escape(s)}</text>')


def render(d: Diagram) -> str:
    W, H = 1060, 600
    out = [f'<svg xmlns="http://www.w3.org/2000/svg" width="{W}" height="{H}" viewBox="0 0 {W} {H}">',
           f'<rect width="{W}" height="{H}" fill="#ffffff"/>',
           text(W / 2, 34, d.title, 22, "bold", "middle")]

    # ---- XIAO ESP32-C6 ---------------------------------------------------------------------------------
    bx, by, bw, bh = 90, 210, 380, 150
    pad_x = lambda i: bx + 40 + i * 50
    pos = {}
    for i, n in enumerate(TOP):
        pos[n] = (pad_x(i), by)
    for i, n in enumerate(BOTTOM):
        pos[n] = (pad_x(i), by + bh)

    out.append(f'<rect x="{bx - 38}" y="{by + 48}" width="40" height="54" rx="6" fill="#c9ced3" stroke="#6b7177" stroke-width="2"/>')  # USB-C
    out.append(text(bx - 18, by + 80, "USB-C", 11, "bold", "middle", "#333", rotate=-90))
    out.append(f'<rect x="{bx}" y="{by}" width="{bw}" height="{bh}" rx="9" fill="#1c1c1c" stroke="#000" stroke-width="2"/>')
    out.append(f'<rect x="{bx + 70}" y="{by + 44}" width="240" height="62" rx="4" fill="#e9ecef" stroke="#9aa0a6"/>')
    out.append(text(bx + 190, by + 64, "seeed studio  XIAO ESP32-C6", 14, "bold", "middle", "#222"))
    out.append(text(bx + 190, by + 82, "no connector: solder wires to the pads", 11, "normal", "middle", "#444"))
    out.append(text(bx + 190, by + 98, "(front view, USB-C on the left)", 10, "normal", "middle", "#666"))

    used = {w.pad for w in d.wires}
    for n, (x, y) in pos.items():
        on = n in used
        out.append(f'<rect x="{x - 8}" y="{y - 8 if y == by else y - 8}" width="16" height="16" rx="3" '
                   f'fill="{"#e6b422" if on else "#b8a14a"}" stroke="#7a6414" stroke-width="1"/>')
        out.append(f'<circle cx="{x}" cy="{y}" r="3.2" fill="#1c1c1c"/>')
        top = n in TOP
        weight, fill = ("bold", "#ffffff") if on else ("normal", "#8a8a8a")
        size = 14 if on else 12
        if top:
            out.append(text(x, y + 28, n, size, weight, "middle", fill))
        else:
            ly = y - 30 if n in GPIO else y - 16
            out.append(text(x, ly, n, size, weight, "middle", fill))
            if n in GPIO:
                out.append(text(x, ly + 14, GPIO[n], 10, "normal", "middle", fill))

    # ---- other board ------------------------------------------------------------------------------------
    n = len(d.wires)
    cx, cy = 770, 150                    # connector top-left
    pitch = 62
    ch = 30 + pitch * (n - 1)            # connector height
    px_, py_, pw_, ph_ = cx - 14, cy - 40, 300, ch + 80
    out.append(f'<rect x="{px_}" y="{py_}" width="{pw_}" height="{ph_}" rx="10" fill="#222" stroke="#000" stroke-width="2"/>')
    out.append(text(px_ + pw_ / 2, py_ - 28, d.board_name, 15, "bold", "middle", "#222"))
    out.append(text(px_ + pw_ / 2, py_ - 10, d.board_sub, 12, "normal", "middle", "#555"))
    out.append(f'<rect x="{cx - 24}" y="{cy - 14}" width="40" height="{ch}" rx="4" fill="#f1ead2" stroke="#8d8667" stroke-width="2"/>')

    pins = []
    for i, w in enumerate(d.wires):
        pin_y = cy + 15 + i * pitch
        pins.append((cx - 10, pin_y))
        out.append(f'<circle cx="{cx - 10}" cy="{pin_y}" r="7" fill="#d8d2b4" stroke="#8d8667" stroke-width="1.5"/>')
        out.append(text(cx + 24, pin_y - 3, f"{i + 1}  {w.signal}", 14, "bold", "start", "#fff"))
        if w.note:
            out.append(text(cx + 40, pin_y + 14, w.note, 11, "normal", "start", "#bbb"))

    # ---- wires (drawn after the boards, each with a halo so crossings stay readable) -------------------
    for w, (ex, ey) in zip(d.wires, pins):
        sx, sy = pos[w.pad]
        up = w.pad in TOP
        # leave the pad straight out of the board edge, then sweep to the connector pin
        if up:
            path = f"M {sx} {sy} C {sx} {sy - 95} {ex - 160} {ey - 45} {ex} {ey}"
        else:
            path = f"M {sx} {sy} C {sx} {sy + 120} {ex - 160} {ey + 75} {ex} {ey}"
        out.append(f'<path d="{path}" fill="none" stroke="#ffffff" stroke-width="11" stroke-linecap="round"/>')
        out.append(f'<path d="{path}" fill="none" stroke="#000" stroke-width="8.5" stroke-linecap="round"/>')
        out.append(f'<path d="{path}" fill="none" stroke="{WIRE[w.color]}" stroke-width="5.5" stroke-linecap="round"/>')
        out.append(f'<circle cx="{sx}" cy="{sy}" r="5.5" fill="{WIRE[w.color]}" stroke="#000" stroke-width="1.5"/>')

    # ---- legend -----------------------------------------------------------------------------------------
    ly = 470
    out.append(text(60, ly, "XIAO pad", 13, "bold", "start", "#333"))
    out.append(text(190, ly, "Other board", 13, "bold", "start", "#333"))
    for i, w in enumerate(d.wires):
        y = ly + 24 + i * 22
        label = w.pad + (f" ({GPIO[w.pad]})" if w.pad in GPIO else "")
        out.append(text(60, y - 1, label, 13, "bold"))
        out.append(text(190, y - 1, w.signal, 13))
    # out.append(text(W / 2, H - 16, d.footer, 12, "normal", "middle", "#555"))
    lines = d.footer.split("\n")
    for idx, line in enumerate(lines):
        y_pos = H - 28 + (idx * 16) if len(lines) > 1 else H - 16
        out.append(text(W / 2, y_pos, line, 12, "normal", "middle", "#555"))    
    out.append("</svg>")
    return "\n".join(out)

def save(d: Diagram, out_dir: Path) -> None:
    svg = render(d)
    (out_dir / f"{d.file}.svg").write_text(svg, encoding="utf-8")
    try:
        import cairosvg
        cairosvg.svg2png(bytestring=svg.encode("utf-8"), write_to=str(out_dir / f"{d.file}.png"), scale=1.6)
    except ImportError:
        print("cairosvg not installed: wrote the SVG only (pip install cairosvg for the PNG)")


if __name__ == "__main__":
    out = Path(__file__).resolve().parent.parent / "images"
    out.mkdir(parents=True, exist_ok=True)

    # Capture board: the receiver listens, so it needs power, ground and the receiver's data line.
    # The LED line is wired too so the same board can send later.
    save(Diagram(
        file="capture-board",
        title="Capture board: XIAO ESP32-C6 to Adafruit 5990 IR transceiver (4 wires)",
        board_name="Adafruit 5990 IR transceiver",
        board_sub="4-pin JST PH connector",
        wires=[
            Wire("GND", "gray", "GND", "Top: GND"),
            Wire("3V3", "gray", "Vin", "Top: VIN (Use 3V3, not 5V)"),
            Wire("D0", "gray", "OUT", "Top: ◁IRin"),
            Wire("D1", "gray", "IN", "Top: IRout▷"),
        ],
        footer="Wire colors are purposely not shown. Go by the signal names because your cable's colors may differ.\nYou can also solder both sides instead of using the JST PH connector.",
    ), out)

    # Sending board: the high-power emitter takes 5V and one data line.
    save(Diagram(
        file="emitter-board",
        title="Sending board: XIAO ESP32-C6 to Adafruit 5639 high-power IR emitter (3 wires)",
        board_name="Adafruit 5639 IR emitter",
        board_sub="JST PH connector",
        wires=[
            Wire("GND", "gray", "GND"),
            Wire("5V", "gray", "V+"),
            Wire("D1", "gray", "In", "from the ESP32 output"),
        ],
        footer="Power this board from a wall charger. Wire colors are purposely not shown. Go by the signal names because your cable's colors may differ.\nYou can also solder both sides instead of using the JST PH connector.",
    ), out)
    print("wrote", out)
