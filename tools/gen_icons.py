"""Sinh Converters/IconGlyphs.cs từ Lucide (ISC). Chuẩn hoá path data để parser WPF đọc chắc chắn."""
import re, sys, xml.etree.ElementTree as ET

ICONS = sys.argv[1]
OUT = sys.argv[2]

BLUE, GREEN, ORANGE, RED, PURPLE, TEAL, INDIGO, PINK, GRAY = (
    "#0A7AFF", "#28A745", "#F08A00", "#E5342A", "#9B51E0", "#1A9DB5", "#5856D6", "#E8336A", "#6E6E73")

# khoá trong app → (tên Lucide, màu glyph)
MAP = {
    "home": ("house", BLUE), "gear": ("settings", GRAY), "download": ("download", BLUE),
    "disk": ("hard-drive", INDIGO), "sparkle": ("wrench", ORANGE), "clipboard": ("clipboard-check", GREEN),
    "laptop": ("laptop", BLUE), "listcheck": ("list-checks", BLUE), "clock": ("clock", ORANGE),
    "globe": ("globe", BLUE), "doc": ("file-text", BLUE), "keyboard": ("keyboard", GRAY),
    "archive": ("archive", ORANGE), "play": ("circle-play", PINK), "grid": ("layout-grid", PURPLE),
    "chat": ("message-circle", GREEN), "video": ("video", TEAL), "refresh": ("refresh-cw", TEAL),
    "monitor": ("monitor", BLUE), "lock": ("lock", TEAL), "bolt": ("zap", ORANGE),
    "wifi": ("wifi", BLUE), "bluetooth": ("bluetooth", BLUE), "speaker": ("volume-2", PINK),
    "mic": ("mic", RED), "camera": ("camera", GRAY), "touchpad": ("square-mouse-pointer", GRAY),
    "plug": ("plug", GREEN), "badge": ("badge-check", BLUE), "chip": ("microchip", INDIGO),
    "cpu": ("cpu", INDIGO), "battery": ("battery-medium", GREEN), "shield": ("shield-check", GREEN),
    "user": ("user", INDIGO), "pie": ("chart-pie", ORANGE), "trash": ("trash-2", RED),
    "broom": ("sparkles", PURPLE), "report": ("chart-column", PURPLE), "folder": ("folder", BLUE),
    "terminal": ("terminal", GRAY), "store": ("store", BLUE), "search": ("search", GRAY),
    "list": ("list", BLUE), "eye": ("eye", BLUE), "xcircle": ("circle-x", RED),
    "check": ("circle-check", GREEN), "alert": ("triangle-alert", ORANGE), "info": ("info", BLUE),
    "memory": ("memory-stick", TEAL), "external": ("external-link", BLUE), "power": ("power", RED),
    "puzzle": ("puzzle", PURPLE), "history": ("history", ORANGE),
}

TOKEN = re.compile(r"[MmLlHhVvCcSsQqTtAaZz]|[-+]?(?:\d+\.?\d*|\.\d+)(?:[eE][-+]?\d+)?")
ARGS = {"m": 2, "l": 2, "h": 1, "v": 1, "c": 6, "s": 4, "q": 4, "t": 2, "a": 7, "z": 0}


def fmt(v):
    s = ("%.3f" % v).rstrip("0").rstrip(".")
    return "0" if s in ("-0", "") else s


def norm_path(d):
    """Đọc tuần tự theo lệnh; cờ arc (tham số 4, 5) là đúng 1 ký tự 0/1 nên tách được '011'."""
    pos, n, res, cmd = 0, len(d), [], None
    num = re.compile(r"[-+]?(?:\d+\.?\d*|\.\d+)(?:[eE][-+]?\d+)?")

    def skip(p):
        while p < n and (d[p].isspace() or d[p] == ","):
            p += 1
        return p

    while True:
        pos = skip(pos)
        if pos >= n:
            break
        if d[pos].isalpha():
            cmd = d[pos]; res.append(cmd); pos += 1
            if cmd in "Zz":
                continue
        cnt = ARGS[cmd.lower()]
        group = []
        for idx in range(cnt):
            pos = skip(pos)
            if cmd in "Aa" and idx in (3, 4):
                group.append(d[pos]); pos += 1
            else:
                m = num.match(d, pos); group.append(fmt(float(m.group(0)))); pos = m.end()
        res.append(" ".join(group))
        if cmd in "Mm":
            cmd = "l" if cmd == "m" else "L"
            pos2 = skip(pos)
            if pos2 < n and not d[pos2].isalpha():
                res.append(cmd)
    return " ".join(res)


def el_to_path(e):
    tag = e.tag.split("}")[-1]
    a = {k: float(v) if re.fullmatch(r"[-\d.]+", v or "") else v for k, v in e.attrib.items()}
    if tag == "path":
        p = norm_path(e.attrib["d"])
        return "M" + p[1:] if p.startswith("m") else p
    if tag == "line":
        return f"M {fmt(a['x1'])} {fmt(a['y1'])} L {fmt(a['x2'])} {fmt(a['y2'])}"
    if tag in ("polyline", "polygon"):
        pts = [float(x) for x in re.split(r"[\s,]+", e.attrib["points"].strip())]
        s = "M " + " L ".join(f"{fmt(pts[i])} {fmt(pts[i+1])}" for i in range(0, len(pts), 2))
        return s + (" Z" if tag == "polygon" else "")
    if tag in ("circle", "ellipse"):
        cx, cy = a["cx"], a["cy"]
        rx = a.get("r", a.get("rx")); ry = a.get("r", a.get("ry"))
        return (f"M {fmt(cx - rx)} {fmt(cy)} A {fmt(rx)} {fmt(ry)} 0 1 0 {fmt(cx + rx)} {fmt(cy)} "
                f"A {fmt(rx)} {fmt(ry)} 0 1 0 {fmt(cx - rx)} {fmt(cy)} Z")
    if tag == "rect":
        x, y, w, h = a.get("x", 0), a.get("y", 0), a["width"], a["height"]
        r = a.get("rx", a.get("ry", 0)) or 0
        if not r:
            return f"M {fmt(x)} {fmt(y)} H {fmt(x + w)} V {fmt(y + h)} H {fmt(x)} Z"
        r = min(r, w / 2, h / 2)
        return (f"M {fmt(x + r)} {fmt(y)} H {fmt(x + w - r)} A {fmt(r)} {fmt(r)} 0 0 1 {fmt(x + w)} {fmt(y + r)} "
                f"V {fmt(y + h - r)} A {fmt(r)} {fmt(r)} 0 0 1 {fmt(x + w - r)} {fmt(y + h)} "
                f"H {fmt(x + r)} A {fmt(r)} {fmt(r)} 0 0 1 {fmt(x)} {fmt(y + h - r)} "
                f"V {fmt(y + r)} A {fmt(r)} {fmt(r)} 0 0 1 {fmt(x + r)} {fmt(y)} Z")
    raise ValueError(tag)


lines = []
for key, (name, color) in MAP.items():
    root = ET.parse(f"{ICONS}/{name}.svg").getroot()
    parts = [el_to_path(e) for e in root if not e.tag.endswith("title")]
    data = " ".join(parts)
    lines.append(f'        ["{key}"] = new("{color}", "{data}"),')

cs = f'''// <auto-generated>
// Sinh tự động từ Lucide Icons v0.460.0 (ISC License, https://lucide.dev) — không sửa tay.
// Lưới 24×24, nét 2 px, đầu tròn. Màu glyph theo bảng màu hệ thống kiểu macOS.
// </auto-generated>
namespace LamMotCham.App.Converters;

internal static class IconGlyphs
{{
    internal readonly record struct Glyph(string Color, string Data);

    internal static readonly Dictionary<string, Glyph> All = new(StringComparer.OrdinalIgnoreCase)
    {{
{chr(10).join(lines)}
    }};
}}
'''
open(OUT, "w", encoding="utf-8").write(cs)
print(len(lines), "icons")
