# Eternities Map — graphic design guide

The look is called **Blind Eternities**: an indigo void with faint stars and aether haze, translucent navy
"glass" panels with thin gold edges, gold titles and symbols, and cards that float on soft shadows.
Gold glows mark the planes you can walk to; violet marks a hellride.

![Board, 1280×720](design/board-idle.jpg)

**Single source of truth:** every colour, radius, spacing, shadow and glow is a named token in
[`src/EternitiesMap.App/Styles/Theme.axaml`](../src/EternitiesMap.App/Styles/Theme.axaml).
Views reference tokens (`{DynamicResource Gold.Text}`). They contain no hex colours or glow recipes of their own.
The one allowed exception is the Fluent palette in `App.axaml`, because palettes can't reference resources.
If you need a new value, add a token first.

## 1. Principles

1. **The board is the hero.** The backdrop is dark and its corners are vignetted. Panels sit at the edges, and the
   diamond of planes is the brightest thing on screen.
2. **Glow means "you can act here."** Gold marks a walk target and violet marks a hellride target. Everything else
   dims to `Opacity.Dim` (0.4) while you choose. Cyan marks the active plane. Glows are never decoration.
3. **Gold is ink, navy is paper.** Text and symbols are gold or off-white on navy glass. The New Game button is the
   one large gold surface (accent), so the primary action is unmistakable.
4. **Everything floats.** Nothing touches the window edge. The outer margin `Space.Outer` (12 px at 1080p) scales
   with the window, and panels have rounded corners and drop shadows.
5. **Scale with the window, not the monitor.** Sizes are defined at a 1080 px-tall reference and multiplied by
   `windowHeight / 1080`. Card text follows the cell height. See section 6.
6. **Readable first.** All body text is at least 7:1 contrast (WCAG AAA) on the worst-case backdrop. See section 4.

## 2. Colour tokens

| Group | Token | Value | Use |
|---|---|---|---|
| Void | `Void.Base` | `#05060F` | window fill, darkest backdrop |
| | `Void.Gradient` | radial `#161A40` → `#0B0D24` → `#05060F`, centred near the board | backdrop |
| | `Haze.Violet` / `Haze.Teal` / `Haze.Orchid` | `#7B4FD6` 12 %, `#2FB8B0` 10 %, `#9B5CE0` 8 % radial blobs | aether haze |
| | `Void.Vignette`, `Void.StarOpacity` | transparent → `#000005` 69 % from 55 % radius; 0.85, multiplied with each star's own opacity | corners (under the stars), star layers |
| Glass | `Glass.Panel` | `#1A2240` @ 75 % | side panels, top bars, log drawer, start-menu frame |
| | `Glass.Strong` | `#151C38` @ 92 % | modal, overlay |
| | `Glass.Card` | `#1A2240` @ 55 % | pack tiles on the start menu |
| | `Glass.Toast` | `#1A2240` @ 85 % | toasts |
| | `Glass.Warning` / `Glass.Badge` / `Glass.Tag` | `#3A2408` @ 90 % / `#070914` @ 90 % / `#2A3A6E` | warning toast and banner / counter pills / "overridden" tag |
| | `Scrim` | `#03040C` @ 62 % | behind the overlay and modal |
| Gold | `Gold.Edge` / `Gold.EdgeFaint` | `#C9A45C` @ 60 % / 30 % | panel and button borders / tiles, disabled |
| | `Gold.Bright` | `#E9CB86` | hover and focus edges, selected tab |
| | `Gold.Text` | `#E3C27A` | titles, symbols, counter names, pill values, toast bar, error-card names/tags (never text inside normal buttons — those inherit `Text.Primary`/`Text.Hover`) |
| | `Gold.Warn` | `#F0B44A` | warning bar |
| Text | `Text.Primary` / `Text.Hover` | `#F2EEE3` / `#FFFFFF` | body text / hovered button text |
| | `Text.Secondary` | `#B9BCD0` | descriptions, secondary lines |
| | `Text.Disabled` | `#8D92AE` | disabled buttons |
| | `Text.OnGold` | `#1A1206` | text on the gold accent |
| | `Text.Link` | `#B8A57E` | unselected tabs |
| Buttons | `Button.Fill` / `FillHover` / `FillPressed` | vertical gradients `#2C3866`→`#171E3D` / `#3B4A82`→`#212A52` / `#141A35`→`#1E2750` | normal buttons |
| | `Button.FillDisabled` | `#1A2038` @ 50 %, no edge | disabled: flat and hollow |
| | `Accent.Fill` / `FillHover`, `Accent.Edge` | `#F0D28E`→`#DCB86C`→`#C9A04A` / brighter; edge `#F3D38F` | New Game only |
| Cards | `Card.EmptyFill` / `Card.EmptyOutline` | `#E8E4FF` @ 3 % / `#D9C08A` @ 24 % | empty map slots |
| | `Card.Fill`, `Card.NameBackdrop` | `#0D1024`, `#070914` @ 80 % | filled cell, placeholder nameplate |
| Glows | `Glow.Walk.*` | `#FFC857` @ 94 %, blur 26, spread 5, edge `#FFD98A` | walk targets |
| | `Glow.Hellride.*` | `#9A66FF` @ 94 %, blur 26, spread 5, edge `#C7A2FF`, fill `#8C5CFF` @ 20 % | hellride targets |
| | `Glow.Active.*` | `#8FE3FF` @ 69 %, blur 20, spread 3, edge `#8FE3FF` | the plane you are on |
| | `Glow.Focus` | 2 px `#E9CB86` ring + 16 px gold halo | keyboard focus |
| | `Glow.Edge`, `Opacity.Dim`, `Opacity.DisabledSymbol` | 1.5 px, 0.4, 0.45 | card edge, dimmed non-targets, disabled symbol |
| Toast | `Toast.Bar` / `Toast.WarningBar` | `#E3C27A` / `#F0B44A` | 4 px left accent bar |

**Error crimson.** `Error.Edge` `#D9485F`, `Error.EdgeFaint` `#66D9485F`, `Error.TagFill` `#4A1426`, `Error.Symbol` `#38D9485F`, the `Error.Frame` gradient `#1E1230`→`#0D1024`, the `Error.Art` radial `#4A1430`→`#1A1036`→`#070914` and `Glow.Error` mean "something went wrong" and appear only on error cards. Contrast (see section 4): `Gold.Text` on the `Error.TagFill` error-tag pill is 8.6:1, `Text.Secondary` on the brightest `Error.Art` stop is 7.8:1, error-card rules (`Text.Primary` on `Glass.Strong` over `Error.Frame`) are 14.5:1 and flavour (`Text.Secondary` on the same surface) is 9.0:1.

**Glow semantics.** Each glow colour has exactly one meaning: gold for walk, violet for hellride, cyan for active,
and the gold ring for focus. Do not reuse them for decoration. A new state that needs highlighting gets its own
`Glow.<State>.*` tokens.

## 3. Shape, depth and spacing

| Token | Value (1080p) | Use |
|---|---|---|
| `Radius.Card` | 5 (scaled) | board cells |
| `Radius.Panel` / `Dialog` / `Tile` / `Overlay` | 10 / 12 / 8 / 8 | panels, modal, pack tiles, overlay cards |
| `Radius.Button` / `Accent` / `Pill` / `Toast` | 6 / 10 / 999 / 4,8,8,4 | buttons, New Game, counters, toasts (square on the bar side) |
| `Shadow.Card` | 0 6 18 `#000` @ 69 % (scaled) | filled cells |
| `Shadow.Panel` / `Toast` / `OverlayCard` | 0 8 28 / 0 4 16 / 0 10 30 + faint gold halo | depth |
| `Space.XS … XL` | 4 / 6 / 8 / 12 / 16 | stack and wrap spacing |
| `Space.Outer` | 12 (scaled; `Margin.Outer` at runtime) | window margin for the board, panels and log drawer |
| `Pad.*` | Panel 8, Dialog 20, Tile 16×12, Button 16×8, Toast 14×10, Pill 12×2, Drawer 12, Strip 8×4, Nameplate 4×2, OverlayNameplate 6 | insets |
| `Margin.BadgeBottom` / `DrawerHeader` | 0,0,0,4 / 0,0,0,8 | counter badge above the card edge; log drawer header |
| `Size.ErrorCardMaxWidth` / `DialogButtonMinWidth` | 900 / 120 | error card column; OK / Quit style buttons |
| `Gap.TopBars` / `LeftPanel` / `RightPanel` | 6 toward the neighbour | gap between a panel and the board |

**Layers, back to front:** void backdrop (the void gradient, haze and vignette, then the star layers, then the
twinkles), then the board cells and panels (`DiamondPanel`), then the overlay with
its scrim, then toasts, then the modal with its scrim.
Toasts sit above the overlay because actions inside the overlay raise them. The modal covers everything.
The test `Board_Toasts_AboveOverlay_BelowModal` enforces the order of the overlay, toasts and modal.

### Living sky

The stars are random: each game gets a new sky, and so does the start menu each time it opens (`Layout/Starfield`).
There is no star image. `VoidBackdrop` draws three layers of stars as square tiles and repeats them:

| Layer | Tile (px) | Stars per tile | Depth |
|---|---|---|---|
| dust | 701 | 90 | 0.10 |
| small | 853 | 35 | 0.20 |
| bright (with a halo) | 997 | 9 | 0.35 |

- **Parallax:** a layer moves by its depth × the board's movement when you drag or zoom, in whole pixels so the stars
  stay sharp. Zooming about the centre does not move the sky.
- **Planeswalk:** the cards jump to their new places, and the sky then glides the way they moved (400 ms, cubic
  ease-out). Undo and Reset view do not glide back.
- **Twinkle:** each star starts on its own at a random moment, never in groups: 2.5 starts a second on average, each
  0.6–5 s long, about 5 lit at a time and never more than 16. It brightens a star of the sky and moves with it,
  15 updates a second. It pauses while the window is minimised or an overlay, modal or error card is open.
- **An idle sky costs nothing:** with twinkle off and no glide running, no timer or animation frame may be active.
  Nothing in the backdrop may redraw repeatedly by default.
- **Small redraw areas:** the void, haze and vignette are cached as one bitmap, and moving the sky only moves the
  layers. The compositor options in `App.axaml.cs` keep the redraw of a twinkle to the small squares around the lit stars.

Two settings (start menu, **Settings** tab) apply from the next game:

| Setting | `settings.json` | Default | Effect |
|---|---|---|---|
| Moving starfield | `movingStars` | on | parallax and glide; when off, nothing in the sky moves, twinkle included. This is the switch for people sensitive to motion |
| Twinkling stars | `twinklingStars` | off | twinkle; can't be changed while the moving starfield is off, and its value is kept |

The start menu's own sky neither moves nor twinkles.

## 4. Contrast

Glass is translucent, so a text colour is checked against the glass **composited over the brightest point of the
backdrop**. That point is the void centre `#161A40` with all three haze blobs stacked at full strength.
Compositing is "source over": C = α·C_glass + (1 − α)·C_backdrop for each channel.
Then, with WCAG 2.x relative luminance:

  L = 0.2126 R + 0.7152 G + 0.0722 B (linearised sRGB), ratio = (L_light + 0.05) / (L_dark + 0.05)

| Text | On | Worst case (brightest stop / backdrop) | Dark void |
|---|---|---|---|
| `Text.Primary` | Panel / Strong / Toast / Card | 11.9 (Glass.Card) | 14.1–15.6 |
| `Text.Secondary` | Panel / Strong / Toast / Card | **7.4** (Glass.Card) | 8.7–9.6 |
| `Gold.Text` | Panel / Strong / Toast / Card | 8.1 (Glass.Card) | 9.6–10.5 |
| `Text.Primary` | `Button.Fill` (top / bottom) | 9.7 / 14.0 | — |
| `Text.Hover` | `Button.FillHover` (top / bottom) | 8.4 / 13.8 | — |
| `Text.Primary` | `Button.FillPressed` (top / bottom) | 14.7 / 12.4 | — |
| `Text.OnGold` | `Accent.Fill` (top / mid / bottom) | 12.6 / 9.8 / **7.6** | — |
| `Text.OnGold` | `Accent.FillHover` (top / mid / bottom — hover) | 14.7 / 10.3 / 8.1 | — |
| `Gold.Text` | `Glass.Badge` over worst-case white card art (counter badge) | 9.4 | — |
| `Text.Primary` | `Card.NameBackdrop` over `Card.Fill` (placeholder name) | 17.0 | — |
| `Text.Primary` | `Glass.Warning` / `Glass.Tag` | 12.5 / 9.4 | — |
| `Gold.Text` | `Error.TagFill` (error-tag pill) | 8.6 | — |
| `Text.OnGold` | `Text.Secondary` (`{N}` mana pip) | 9.9 | — |
| `Text.Primary` | `Error.Frame` (top / bottom) and `Glass.Badge` / `Glass.Strong` over it | 15.3 / 16.2; 14.5–17.0 | — |
| `Gold.Text` | `Error.Frame` (top / bottom) and `Glass.Badge` over it (error name) | 10.4 / 11.0; 11.5 | — |
| `Text.Secondary` | `Error.Frame` (top / bottom) footer / `Error.Art` highlight (error code) / `Glass.Strong` over `Error.Frame` (flavour) | 9.4 / 10.0; **7.8**; **9.0** | — |
| `Text.Link` | `Glass.Panel` (30 px tab headers, large text) | 6.1 (≥ 4.5 large-text AAA) | 7.0 |
| `Text.Disabled` | `Button.FillDisabled` | 5.0 (disabled text is exempt from WCAG; still above AA 4.5) | — |

All checked body-text rows are ≥ 7:1, so body text meets AAA, and the large-text thresholds (4.5:1 AAA / 3:1 AA)
are met. The lowest body row is 7.36:1 (`Text.Secondary` on `Glass.Card` over worst-case haze) and the lowest
large-text row is 6.08:1 (`Text.Link` on `Glass.Panel` over worst-case haze).

**Scope of the script.** `tools/contrast.py` checks the actual rendered text/surface pairs defined by `Theme.axaml`:
the glass surfaces (also over dark void), normal/hover/pressed buttons, accent normal/hover, error-card surfaces
and tag, card badge and placeholder nameplate, and large tab headers. Nested glass and error-card surfaces are
checked over the raw worst-case backdrop/frame (conservative). The model does **not** cover individual stars and
twinkles (small points above the vignette that can be brighter than the modelled haze), arbitrary card artwork behind translucent overlays such as
the log drawer or toasts, or `FluentTheme`'s own control templates (checkboxes, inputs, combo boxes, scroll bars),
which take their colours from the dark Fluent palette in `App.axaml`.

**To change a colour, edit `Theme.axaml` and run `python3 tools/contrast.py`. The script reads the tokens directly
from the theme. It exits non-zero if any body-text pair drops below 7:1 (or a large-text pair below 4.5:1).**
CI runs the script with the tests.

## 5. Typography and symbols

| Token | Font | Use |
|---|---|---|
| `TitleFont` | *Planewalker* (Pixel Sagas) | tab headers, New Game, log/persistent-phenomena headings, tracker names, error-card names |
| (fallback) | interface font | a `TitleFont` text with an accented or non-Latin letter, which *Planewalker* draws as a blank (`Controls/TitleFonts`) |
| `SymbolFont` | *Planewalker Dings* (Pixel Sagas) | packaged but unused for now (the buttons use vector symbols); available for future glyphs |
| (default) | Inter | all body text, buttons, overlay titles, modal messages, toasts, the log, error-card rules/flavour |

Sizes scale with the window: `UiFontSize` 20, `StatusFontSize` 26 at 1080p (`BoardView` scales the theme's 24 default), tab headers 30, all at 1080p.
`CardFontSize` follows the cell height (`16` at the 1080p reference, scaled from `BoardView`'s theme default 14).
The title font is a display face: use it for short headings, tabs, New Game, and names; keep sentence-length text and
multi-line prose (modal messages, overlay titles, error-card rules/flavour, pack descriptions, log entries, toasts) in
the default Inter face.

The **planeswalker** and **chaos** symbols are vector `StreamGeometry` resources (`PlaneswalkerSymbol`,
`ChaosSymbol`) drawn with `Path.symbol`. They are filled with `Gold.Text` (via the `Path.symbol` style), sized by
`Size.Symbol` (30 at 1080p, scaled), and dimmed to `Opacity.DisabledSymbol` on a disabled button. Being vectors, they stay
sharp at any size and don't depend on the fonts. See [`Assets/Fonts/README.md`](../src/EternitiesMap.App/Assets/Fonts/README.md)
and [`Assets/Fonts/OFL.txt`](../src/EternitiesMap.App/Assets/Fonts/OFL.txt) for the fonts' SIL Open Font License
1.1 (separate from this project's GPLv3) and the symbols' origin (Wizards of the Coast Fan Content Policy).

## 6. Scaling rules

Avalonia measures in device-independent pixels (1 dip = 1 px at 100 %), so OS scaling (125 %, 150 %, 200 %) is
already applied. On top of that the board scales to the *window*:

- **UI sizes** (fonts, `TouchTarget` 48, `Size.Symbol`, glow blur and spread, `Radius.Card`, `Space.Outer`) are
  multiplied by `windowHeight / 1080`. `BoardView.ApplyScale` rebuilds them whenever the layout changes.
  `TouchTarget` never goes below 40 px (`BoardView.MinTouchTarget`), so buttons stay tappable on small laptops.
- **Start menu and error card:** their content has fixed sizes, so above 1920×1080 each is scaled as a whole by
  min(width / 1920, height / 1080), capped at 3 (`Layout/UiScale`, applied through a `LayoutTransformControl` so
  content reflows). At or below 1080p, and in portrait, the scale is 1 and the content scrolls.
- **Cells:** the cell width is w = min(W, r·H) / (7 + 6k), with r = 88/63 (card aspect) and k = 0.04 (gap).
  W × H is the board area inside the outer margin and panels. This is the largest grid that fits, and it is
  centred (proof in `BoardLayout.cs`).
- **Orientation:** if the window is taller than it is wide, the side panels move to a bottom bar.
- **Glows and shadows** can't be bound to a multiplier. They are built from the `Glow.*` and `Shadow.*` tokens in
  code, never from literals.

### Keyboard and assistive technology

| Key | Action |
|---|---|
| Space | Planeswalk / Cancel (or presses the focused button) |
| Arrows, then Enter | pick a walk target while choosing; Enter also walks to a Tab-focused target |
| `+` / `-` | zoom the board in / out about its centre |
| Arrows (while zoomed in, not choosing) | pan the board |
| `R` | reset zoom and pan |
| `C` / `N` / Ctrl+Z | Chaos / Next turn / Undo |
| `L` / `M` | log / menu |
| Esc | close the zoom, cancel the walk, or close the log |
| F11 | full screen |

Rules that keep this safe on a TV with a remote or a keyboard resting on a key:

- The action keys (Space, Enter, `C`, `N`, `L`, `M`, `R`, F11) ignore auto-repeat while held.
- While an overlay or a modal is open, everything behind it is disabled, so Tab cannot leave it.
- Every card announces its name plus what the glow and badge show: "current plane", "walk target",
  "hellride target", "phenomenon", and its counters. Counter buttons and tracker player buttons are named
  ("Add a scroll counter to …"), not read as a bare sign.

## 7. Components

| Class / control | What it is |
|---|---|
| `Border.panel` (+ `.strong`) | glass panel with a gold edge, `Radius.Panel` and `Shadow.Panel`; strong is for dialogs and overlays |
| `Border.glasscard` | lighter glass tile (start-menu packs) |
| `Border.toast` (+ `.warning`) | toast: glass with a 4 px gold (or amber) left bar |
| `Border.logentry` (+ `.warning`) | log drawer line with the same bar |
| `Border.pill` (+ `.badge`, `.errortag`) | rounded counter value in gold on dark; badge = over a card cell; errortag = gold on `Error.TagFill` with `Error.Edge` |
| `Border.banner`, `Border.tag` | start-menu warning banner, "overridden" tag |
| `Button` | navy gradient, gold edge; hover lighter with a bright edge; pressed inverted gradient; disabled flat, hollow, no edge |
| `Button.accent` | the gold New Game button: one per screen at most |
| `Button.card` | a card in the overlay: no chrome, drop shadow and gold halo |
| `CardView` | board cell: `Frame` (shadow and glow, unclipped) wrapping `Glow` (clips to the rounded corners); classes `filled`, `active`, `target`, `hellride`, `dimmed` |
| `TextBlock.title` / `.gold` / `.secondary` | title font in gold / gold ink / secondary text |
| `Path.symbol` | a planeswalker or chaos symbol on a button |
| `ErrorCardView` | an error card drawn by the app (`Presentation/ErrorCards`, `Assets/error-cards.json`): crimson `Error.*` frame and glow, name plate, art box, type line with the error's meaning, rules text with `{chaos}`/`{planeswalk}`/`{N}` symbols; shown over the window by `MainWindow`'s `ErrorLayer`. 12 cards are bundled; 10 are wired at runtime (`NoPlanes`, `Unhandled`, `CriticalLogic`, `MajorLogic`, `MinorLogic` and the four stand-ins drawn in a board cell and the zoom in place of a card whose behaviour failed, plus `ExpectedException` at start-up), 2 are data/gallery-only (see [error-cards.md](error-cards.md)) |
| `VoidBackdrop` | the void and its random stars (section 3, "Living sky"): first child of the board and start menu, not hit-testable or focusable. The board also moves it and lets it twinkle (`TwinkleLayer`) |

### Board, choosing where to planeswalk (1280×720)
![Choosing a walk target](design/board-choosing.jpg)

### Portrait (720×1280): panels move to the bottom bar
![Portrait](design/board-portrait.jpg)

### Modal message, with focus glow on OK (1280×720)
![Modal](design/board-modal.jpg)

### Start menu (1280×720)
![Start menu, card sets](design/start-menu-card-sets.jpg)

> **Screenshot note:** the committed images in `docs/design/` are current captures (1280×720; portrait 720×1280)
> generated from `tests/EternitiesMap.App.Tests/Screenshots/ScreenshotTests.cs`. Full-resolution captures (including
> 1920×1080, 3840×2160, portrait 1080×1920, the Scryfall download view, and the error-card gallery) are written to
> `artifacts/screenshots/` and uploaded by CI as the `screenshots-<os>` artifacts (one per test runner).
> The stars differ in every capture, and the committed images predate the random sky.

## 8. Avalonia notes (why the XAML looks the way it does)

1. A `UserControl` clips by default. A control whose glow must spill out needs `ClipToBounds="False"`.
2. A `Border` draws no `BoxShadow` without a background or pen, so give it `Background="Transparent"`.
3. A `Border` with `ClipToBounds` clips its own shadow. Hence the two borders in `CardView` (shadow outside, clip inside).
4. `Button` has no `BoxShadow`. Style `/template/ ContentPresenter#PART_ContentPresenter` instead.
5. There is no backdrop blur for in-window panels, so the glass is translucency only.
6. Later siblings paint over earlier ones. Cells are inserted first so panels, overlay, toasts and modal draw above them.

## 9. Checklist for a UI change

- [ ] No new hex, radius or shadow literal outside `Theme.axaml`. Add a token instead. `grep -rn '#[0-9A-Fa-f]\{6\}' src/EternitiesMap.App --include=*.axaml` should list only `Styles/Theme.axaml` and the palette line in `App.axaml`.
- [ ] New text colour or surface checked with `tools/contrast.py` (≥ 7:1 for body text, ≥ 4.5:1 for large text);
      add the real rendered pair to the script when adding a new surface.
- [ ] Looks right at 1280×720, 1920×1080, 3840×2160 and portrait 1080×1920. The screenshot tests in
      `tests/EternitiesMap.App.Tests/Screenshots/ScreenshotTests.cs` produce current captures of these sizes; CI
      uploads them as the `screenshots-<os>` artifacts.
- [ ] Glow colours keep their one meaning (section 2).
- [ ] Nothing touches the window edge; layering is as in section 3.
