# Living Starfield Design

**Status:** approved in conversation, 2026-12-25.

## Intent
The play area's sky should feel alive: different every game, with depth when the board moves, and with stars that twinkle at random. It must not make an idle board cost anything by default.

## Goals
- A new random sky for each game (and each time the start menu opens).
- Parallax: the stars follow the board's pan and zoom at a fraction of its movement, and glide briefly on each planeswalk.
- Optional twinkle in which every star starts independently, never in groups.
- The board redraws faster than today, even with parallax.
- A tester can tell from `app.log` whether the app draws on the GPU.

**Non-goals:** twinkle or parallax on the start menu; shooting stars; following the system's reduce-motion setting (Avalonia 12.2.2 does not expose it).
**Anti-goal:** any repeated redraw while the board is idle and twinkle is off.

## Approaches considered
| Approach | Idle cost (1080p, software drawing, one 2.1 GHz core) | Verdict |
|---|---|---|
| Animate everything, default compositor settings | 100 % (saturated) | rejected |
| Twinkle with 16 small dirty rectangles, 15 updates/s | about 27 % (about 70 % at 4K) | **chosen as an option, off by default** |
| Random static sky + parallax | 0.1 % | **chosen, on by default** |

Cost model: load = f · (c₀ + k·c₁), for f updates per second, k lit stars, c₀ ≈ 18 ms at 1080p (copying the window; grows with its area) and c₁ ≈ 0: 15/s · 18 ms ≈ 27 %. An idle parallax sky has f = 0, so it adds nothing; the 0.1 % is the rest of the app.

Caching the gradients and haze as one bitmap cuts a pan step from about 156 ms to 30 ms; with parallax it is about 49 ms.

The figures for twinkle, the idle board (default settings) and a pan step with parallax were measured on the finished feature; the others on the prototype. All are ±30 %.

## The sky
- Three layers of stars, drawn once into square tiles and repeated. Star positions stay 6 px clear of the tile edge.

| Layer | Tile (px) | Stars | Depth | Radius (px) | Alpha | Halo |
|---|---|---|---|---|---|---|
| dust | 701 | 90 | 0.10 | 0.6 | 70–130 | no |
| small | 853 | 35 | 0.20 | 0.9 | 130–190 | no |
| bright | 997 | 9 | 0.35 | 1.3 | 190–250 | radius 4, alpha 40 |

- The tile sizes are pairwise coprime (701, 853 and 997 are primes), so the combined pattern repeats only after 701 · 853 · 997 px.
- Hue 210–250°, saturation 80 %, lightness 92 %. Alpha is multiplied by the `Void.StarOpacity` token.
- Order, back to front: cached void (gradient, three hazes, vignette), star layers, twinkles. Stars are therefore no longer dimmed by the vignette.
- `starfield.png` and `tools/gen-starfield.py` are no longer used and are removed.

## Parallax
- Sky shift **s = pan + (zoom − 1)·V/2 + walk**, where V is the board area's size.
  - *Zooming about the centre does not move the sky:* then pan = V/2 − zoom·V/2, so pan + (zoom − 1)·V/2 = 0.
  - *Dragging moves it with the board:* at fixed zoom, Δs = Δpan.
- A layer at depth d is offset by round(d·s), wrapped into [−T, 0) for tile size T. Whole pixels keep the stars sharp.
- **Planeswalk:** cards move by −target cells, so walk changes by (−x·pitchX, +y·pitchY) (map y points up, screen y down), where pitch is the on-screen distance between neighbouring cells at zoom 1. The glide takes 400 ms with cubic ease-out. A second walk during a glide starts from the current position.
- Undo and Reset view do not glide back; the sky has no fixed place.

## Twinkle
- The gap to the next start is exponential with mean 0.4 s (rate λ = 2.5/s), whatever is already lit: a Poisson process, so starts are independent.
- Duration 0.6 s + an exponential with mean 1.4 s, capped at 5 s. Peak opacity 0.35–1. The peak comes 20–60 % of the way through, with a smoothstep rise and fall. Glow radius 2.5–4 px + 1.5 × the star's radius.
- The number lit averages about λ·E[T] ≈ 5. At most 16 are lit, matching the compositor's rectangle limit; P(N ≥ 16) ≈ 0.007 % for a mean of 5. A start that finds 16 lit is skipped.
- Stars of the sky itself brighten (dust 45 %, small 36 %, bright 19 %), and stay with their layer in parallax. One star copy never has two glows.
- 15 updates per second. Paused while the window is minimised, or a modal, overlay or error card is open; paused time does not count, so nothing jumps on resume.

## Settings
Start menu, Settings tab, saved at once, applied to the next game:

| Setting | `settings.json` | Default | Label |
|---|---|---|---|
| Moving starfield | `movingStars` | on | Moving starfield (the stars drift with the board) |
| Twinkling stars | `twinklingStars` | off | Twinkling stars (uses more power) |

The labels are translated into Spanish and German like the rest of the interface.

With moving stars off nothing in the sky moves, so twinkle is off too and its checkbox is disabled (its saved value is kept). This is the switch for people sensitive to motion. The sky is still new each game.

## Compositor and diagnostics
- `CompositionOptions { UseRegionDirtyRectClipping = true, MaxDirtyRects = 16 }`. By default scattered stars merge into large rectangles, about ten times the cost.
- When the window first draws, `app.log` gets one line:
  - `Graphics: GPU (OpenGL; <renderer>)`, or `Graphics: GPU (<backend>)` when the renderer's name can't be read or the backend isn't OpenGL.
  - `Graphics: software (OpenGL; <renderer>)` when OpenGL itself is drawn by the processor. The renderer's name then contains llvmpipe, softpipe, SwiftShader, Microsoft Basic Render or GDI Generic.
  - `Graphics: software (no GPU)`, or `Graphics: unknown` when it can't be found out.
- The renderer's name comes from the driver, so it is kept to one line and 200 characters.

## Delivery
One pull request with everything, because the Windows test build must include twinkle for the GPU check. It is not merged until that check is done.

## Not verified here
Cost and appearance on a real graphics card.
