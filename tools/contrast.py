"""WCAG 2.x contrast check for the Blind Eternities theme (docs/design-guide.md, section "Contrast").

Usage: python3 tools/contrast.py

Colours are read directly from src/EternitiesMap.App/Styles/Theme.axaml (#AARRGGBB or #RRGGBB), so the
check cannot drift from the theme tokens. Translucent surfaces are composited ("source over") onto the
backdrop first, then
    L = 0.2126 R + 0.7152 G + 0.0722 B   (linearised sRGB channels)
    ratio = (L_lighter + 0.05) / (L_darker + 0.05)
Worst-case backdrop: the brightest void colour with all three haze blobs stacked at full strength.
Exits non-zero if any body-text pair falls below 7:1 (WCAG AAA) or any large-text pair below 4.5:1.
"""
from pathlib import Path
import sys
import xml.etree.ElementTree as ET

XAML_KEY = "{http://schemas.microsoft.com/winfx/2006/xaml}Key"
THEME = Path(__file__).resolve().parent.parent / "src" / "EternitiesMap.App" / "Styles" / "Theme.axaml"


def parse(h):
    h = h.lstrip("#")
    a = 1.0
    if len(h) == 8:
        a, h = int(h[:2], 16) / 255, h[2:]
    return tuple(int(h[i:i + 2], 16) for i in (0, 2, 4)), a


def over(fg, bg):
    (c, a), (b, _) = parse(fg), parse(bg)
    return "#%02X%02X%02X" % tuple(round(a * x + (1 - a) * y) for x, y in zip(c, b))


def luminance(h):
    def lin(v):
        v /= 255
        return v / 12.92 if v <= 0.03928 else ((v + 0.055) / 1.055) ** 2.4

    r, g, b = map(lin, parse(h)[0])
    return 0.2126 * r + 0.7152 * g + 0.0722 * b


def ratio(a, b):
    hi, lo = sorted([luminance(a), luminance(b)], reverse=True)
    return (hi + 0.05) / (lo + 0.05)


def load_tokens(path):
    try:
        root = ET.parse(path).getroot()
    except (OSError, ET.ParseError) as ex:
        raise SystemExit(f"Could not read theme tokens from {path}: {ex}") from ex
    tokens = {}
    for el in root.iter():
        key = el.attrib.get(XAML_KEY)
        if not key:
            continue
        tag = el.tag.rsplit("}", 1)[-1]
        if tag == "SolidColorBrush" and "Color" in el.attrib:
            tokens[key] = el.attrib["Color"]
        elif tag in ("LinearGradientBrush", "RadialGradientBrush"):
            stops = [child.attrib["Color"] for child in el
                     if child.tag.rsplit("}", 1)[-1] == "GradientStop" and "Color" in child.attrib]
            if stops:
                tokens[key] = stops
        elif tag == "Color" and el.text and el.text.strip():
            tokens[key] = el.text.strip()
    return tokens


def solid(tokens, key):
    value = tokens.get(key)
    if not isinstance(value, str):
        raise SystemExit(f"Theme token {key} is missing or is not a solid colour")
    return value


def stops(tokens, key):
    value = tokens.get(key)
    if not isinstance(value, list) or not value:
        raise SystemExit(f"Theme token {key} is missing or has no gradient stops")
    return value


tokens = load_tokens(THEME)

VOID_DARK = solid(tokens, "Void.Base")
# centre + Haze.Violet / Teal / Orchid, brightest stop of each blob
VOID_WORST = over(stops(tokens, "Haze.Orchid")[0],
                  over(stops(tokens, "Haze.Teal")[0],
                       over(stops(tokens, "Haze.Violet")[0], stops(tokens, "Void.Gradient")[0])))

SURFACES = {name: solid(tokens, name) for name in (
    "Glass.Panel", "Glass.Strong", "Glass.Toast", "Glass.Card", "Glass.Warning",
    "Glass.Badge", "Glass.Tag", "Error.TagFill")}
TEXT = {name: solid(tokens, name) for name in (
    "Text.Primary", "Text.Secondary", "Text.Hover", "Text.OnGold", "Text.Link", "Gold.Text")}
# Body text actually used on each surface (text >= 7:1).
BODY_USED = {
    "Glass.Panel": ["Text.Primary", "Text.Secondary", "Gold.Text"],
    "Glass.Strong": ["Text.Primary", "Text.Secondary", "Gold.Text"],
    "Glass.Toast": ["Text.Primary", "Text.Secondary", "Gold.Text"],
    "Glass.Card": ["Text.Primary", "Text.Secondary", "Gold.Text"],
    "Glass.Warning": ["Text.Primary"],
    "Glass.Badge": ["Text.Primary", "Gold.Text"],
    "Glass.Tag": ["Text.Primary"],
    "Error.TagFill": ["Text.Primary"],
}

button_fill = stops(tokens, "Button.Fill")
button_hover = stops(tokens, "Button.FillHover")
accent_fill = stops(tokens, "Accent.Fill")
SOLID = [  # text token, background name, background colour
    ("Text.Primary", "Button.Fill top", button_fill[0]),
    ("Text.Primary", "Button.Fill bottom", button_fill[-1]),
    ("Text.Hover", "Button.FillHover top", button_hover[0]),
    ("Text.OnGold", "Accent.Fill top", accent_fill[0]),
    ("Text.OnGold", "Accent.Fill mid", accent_fill[1]),
    ("Text.OnGold", "Accent.Fill bottom", accent_fill[-1]),
    ("Gold.Text", "Glass.Badge on Card.Fill", over(solid(tokens, "Glass.Badge"), solid(tokens, "Card.Fill"))),
]

rows = []
for sname, s in SURFACES.items():
    for bname, bg in (("dark void", VOID_DARK), ("worst-case haze", VOID_WORST)):
        surface = over(s, bg)
        rows += [(t, f"{sname} over {bname}", surface, ratio(TEXT[t], surface)) for t in BODY_USED[sname]]
rows += [(t, bn, b, ratio(TEXT[t], b)) for t, bn, b in SOLID]
# Error card footer text (14 px body text) sits directly on the Error.Frame gradient.
for i, bg in enumerate(stops(tokens, "Error.Frame")):
    rows.append(("Text.Secondary", f"Error.Frame stop {i}", bg, ratio(TEXT["Text.Secondary"], bg)))
disabled = over(solid(tokens, "Button.FillDisabled"), over(SURFACES["Glass.Panel"], VOID_WORST))

# Text.Link is used only on unselected tab headers (30 px: large text, AAA threshold 4.5:1).
large_rows = []
for bname, bg in (("dark void", VOID_DARK), ("worst-case haze", VOID_WORST)):
    surface = over(SURFACES["Glass.Panel"], bg)
    large_rows.append(("Text.Link (large tab text)", f"Glass.Panel over {bname}", surface,
                       ratio(TEXT["Text.Link"], surface)))

for t, bn, b, r in rows + large_rows:
    print(f"{t:30} {bn:36} {b}  {r:5.1f}")
print(f"{'Text.Disabled':30} {'Button.FillDisabled (exempt)':36} {disabled}  "
      f"{ratio(solid(tokens, 'Text.Disabled'), disabled):5.1f}")
worst = min(rows, key=lambda x: x[3])
worst_large = min(large_rows, key=lambda x: x[3])
print(f"lowest body-text ratio: {worst[3]:.2f} ({worst[0]} on {worst[1]})")
print(f"lowest large-text ratio: {worst_large[3]:.2f} ({worst_large[0]} on {worst_large[1]})")
sys.exit(0 if worst[3] >= 7 and worst_large[3] >= 4.5 else 1)
