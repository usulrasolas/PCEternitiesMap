"""WCAG 2.x contrast check for the Blind Eternities theme (docs/design-guide.md, section "Contrast").

Usage: python3 tools/contrast.py

Colours are read directly from src/EternitiesMap.App/Styles/Theme.axaml (#AARRGGBB or #RRGGBB), so the
check cannot drift from the theme tokens. Translucent surfaces are composited ("source over") onto the
backdrop first, then
    L = 0.2126 R + 0.7152 G + 0.0722 B   (linearised sRGB channels)
    ratio = (L_lighter + 0.05) / (L_darker + 0.05)
Worst-case backdrop for glass: the brightest void colour with all three haze blobs stacked at full
strength. Nested glass is checked over that raw backdrop (conservative: a real panel underneath only
darkens it).

The rows are the text/background pairs the views actually render:
- body text on the glass surfaces, cards and the warning banner;
- button text on the normal, hover and pressed gradients, and the gold accent button normal + hover;
- error-card text on Error.Frame, Error.Art, Error.TagFill (Border.pill gives the tag Gold.Text),
  Glass.Badge / Glass.Strong over Error.Frame, and the mana pips;
- the card badge (Glass.Badge over worst-case white card art) and placeholder nameplate;
- unselected tab headers (30 px, large text) on Glass.Panel.

It does not model individual star pixels in the starfield or card artwork behind glass; see the scope
note in docs/design-guide.md.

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
    "Glass.Badge", "Glass.Tag")}
TEXT = {name: solid(tokens, name) for name in (
    "Text.Primary", "Text.Secondary", "Text.Hover", "Text.OnGold", "Text.Link", "Gold.Text")}
# Body text actually used on each surface (text >= 7:1). Border.pill renders its TextBlock in Gold.Text;
# Border.errortag is checked separately against Error.TagFill below.
BODY_USED = {
    "Glass.Panel": ["Text.Primary", "Text.Secondary", "Gold.Text"],
    "Glass.Strong": ["Text.Primary", "Text.Secondary", "Gold.Text"],
    "Glass.Toast": ["Text.Primary", "Text.Secondary", "Gold.Text"],
    "Glass.Card": ["Text.Primary", "Text.Secondary", "Gold.Text"],
    "Glass.Warning": ["Text.Primary"],
    "Glass.Badge": ["Text.Primary", "Gold.Text"],
    "Glass.Tag": ["Text.Primary"],
}

button_fill = stops(tokens, "Button.Fill")
button_hover = stops(tokens, "Button.FillHover")
button_pressed = stops(tokens, "Button.FillPressed")
accent_fill = stops(tokens, "Accent.Fill")
accent_hover = stops(tokens, "Accent.FillHover")
SOLID = [  # text token, background name, background colour
    ("Text.Primary", "Button.Fill top", button_fill[0]),
    ("Text.Primary", "Button.Fill bottom", button_fill[-1]),
    ("Text.Hover", "Button.FillHover top", button_hover[0]),
    ("Text.Hover", "Button.FillHover bottom", button_hover[-1]),
    ("Text.Primary", "Button.FillPressed top", button_pressed[0]),
    ("Text.Primary", "Button.FillPressed bottom", button_pressed[-1]),
    ("Text.OnGold", "Accent.Fill top", accent_fill[0]),
    ("Text.OnGold", "Accent.Fill mid", accent_fill[1]),
    ("Text.OnGold", "Accent.Fill bottom", accent_fill[-1]),
    ("Text.OnGold", "Accent.FillHover top", accent_hover[0]),
    ("Text.OnGold", "Accent.FillHover mid", accent_hover[1]),
    ("Text.OnGold", "Accent.FillHover bottom", accent_hover[-1]),
    # Card counter badge: Glass.Badge sits over card art, so use white as the worst-case artwork.
    ("Gold.Text", "Glass.Badge over white card art", over(solid(tokens, "Glass.Badge"), "#FFFFFF")),
    # Placeholder nameplate over a filled cell (Card.NameBackdrop at 80 % over Card.Fill).
    ("Text.Primary", "Card.NameBackdrop over Card.Fill",
     over(solid(tokens, "Card.NameBackdrop"), solid(tokens, "Card.Fill"))),
    # Error card: error tag is a Border.pill, whose TextBlock is Gold.Text, over Error.TagFill.
    ("Gold.Text", "Error.TagFill (error tag pill)", solid(tokens, "Error.TagFill")),
    # Error card: {N} mana pip (Text.OnGold on Text.Secondary).
    ("Text.OnGold", "Text.Secondary (mana pip)", solid(tokens, "Text.Secondary")),
]

rows = []
for sname, s in SURFACES.items():
    for bname, bg in (("dark void", VOID_DARK), ("worst-case haze", VOID_WORST)):
        surface = over(s, bg)
        rows += [(t, f"{sname} over {bname}", surface, ratio(TEXT[t], surface)) for t in BODY_USED[sname]]
rows += [(t, bn, b, ratio(TEXT[t], b)) for t, bn, b in SOLID]

# Error card: Error.Frame is an opaque gradient behind the whole card; Error.Art is the art box.
frame_stops = stops(tokens, "Error.Frame")
art_stops = stops(tokens, "Error.Art")
for i, bg in enumerate(frame_stops):
    rows.append(("Text.Primary", f"Error.Frame stop {i}", bg, ratio(TEXT["Text.Primary"], bg)))
    rows.append(("Gold.Text", f"Error.Frame stop {i}", bg, ratio(TEXT["Gold.Text"], bg)))
    rows.append(("Text.Secondary", f"Error.Frame stop {i}", bg, ratio(TEXT["Text.Secondary"], bg)))
for i, bg in enumerate(art_stops):
    rows.append(("Text.Secondary", f"Error.Art stop {i}", bg, ratio(TEXT["Text.Secondary"], bg)))
# Error card plates and text boxes: translucent glass over Error.Frame.
for i, bg in enumerate(frame_stops):
    badge = over(solid(tokens, "Glass.Badge"), bg)
    strong = over(solid(tokens, "Glass.Strong"), bg)
    rows.append(("Text.Primary", f"Glass.Badge over Error.Frame stop {i}", badge,
                 ratio(TEXT["Text.Primary"], badge)))
    rows.append(("Gold.Text", f"Glass.Badge over Error.Frame stop {i}", badge,
                 ratio(TEXT["Gold.Text"], badge)))
    rows.append(("Text.Primary", f"Glass.Strong over Error.Frame stop {i}", strong,
                 ratio(TEXT["Text.Primary"], strong)))
    rows.append(("Text.Secondary", f"Glass.Strong over Error.Frame stop {i}", strong,
                 ratio(TEXT["Text.Secondary"], strong)))

disabled = over(solid(tokens, "Button.FillDisabled"), over(SURFACES["Glass.Panel"], VOID_WORST))

# Text.Link is used only on unselected tab headers (30 px: large text, AAA threshold 4.5:1).
large_rows = []
for bname, bg in (("dark void", VOID_DARK), ("worst-case haze", VOID_WORST)):
    surface = over(SURFACES["Glass.Panel"], bg)
    large_rows.append(("Text.Link (large tab text)", f"Glass.Panel over {bname}", surface,
                       ratio(TEXT["Text.Link"], surface)))

for t, bn, b, r in rows + large_rows:
    print(f"{t:30} {bn:40} {b}  {r:5.1f}")
print(f"{'Text.Disabled':30} {'Button.FillDisabled (exempt)':40} {disabled}  "
      f"{ratio(solid(tokens, 'Text.Disabled'), disabled):5.1f}")
worst = min(rows, key=lambda x: x[3])
worst_large = min(large_rows, key=lambda x: x[3])
print(f"lowest body-text ratio: {worst[3]:.2f} ({worst[0]} on {worst[1]})")
print(f"lowest large-text ratio: {worst_large[3]:.2f} ({worst_large[0]} on {worst_large[1]})")
sys.exit(0 if worst[3] >= 7 and worst_large[3] >= 4.5 else 1)
