# Living Starfield Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A random sky per game with parallax (on by default) and optional random twinkle (off by default), at zero idle cost by default.

**Architecture:** Pure, seedable logic (`Starfield`, `TwinkleSchedule`) is separate from drawing (`VoidBackdrop`, `TwinkleLayer`). `BoardView` connects the viewport, the view model and the window state to the backdrop. Settings reach the board through `BoardViewModel`.

**Tech Stack:** .NET 10, C#, Avalonia 12.2.2, xUnit v3, Avalonia.Headless.

**Spec:** `docs/superpowers/specs/2026-12-25-living-starfield-design.md` (values in its tables are binding)

## Global Constraints
- `TreatWarningsAsErrors` is on. No new packages.
- With twinkle off and no glide running, no timer or animation-frame request may be active.
- No hex colour literals outside `Styles/Theme.axaml` (tints use `HslColor`; `Colors.White` is allowed).
- Player text comes from `Strings.resx` (`Area_Name` keys); no literal text in XAML. Every new key is also added to `Strings.es.resx` and `Strings.de.resx`, following `docs/translations.md` if present and the neighbouring entries (comments included).
- `EternitiesMap.Core` references no other project. No card names or ids in `src/`.
- Randomness for the sky and twinkle is an injected `System.Random` (default `Random.Shared`), never the game's `IRandom`: seeded games must not change.
- The backdrop is never hit-testable or focusable.
- Focused tests while iterating; before each commit the whole suite: `dotnet test EternitiesMap2.sln -c Release --filter "Category!=Network"`.

## Review Focus
1. Leaving a game and starting another, repeatedly → tile bitmaps, timers and event subscriptions of the old board are released (Tasks 2–4).
2. The window is resized, or first laid out at size 0 → the stars cover the whole window, no exception (Task 2).
3. Several planeswalks in one action, or a walk during a glide → the sky ends at the sum of the steps, without a jump (Task 3).
4. The window is minimised or a dialog is open for minutes with twinkle on → no burst of twinkles on resume (Task 4).
5. An old `settings.json` without the new fields → moving on, twinkle off, no "settings were reset" warning (Task 1).

## File Structure
| File | Responsibility |
|---|---|
| `src/EternitiesMap.App/Layout/Starfield.cs` | random layers, parallax arithmetic (pure) |
| `src/EternitiesMap.App/Layout/TwinkleSchedule.cs` | when and which stars twinkle (pure) |
| `src/EternitiesMap.App/Controls/VoidBackdrop.axaml(.cs)` | cached void, star layers, shift and glide |
| `src/EternitiesMap.App/Controls/TwinkleLayer.cs` | draws lit stars, owns the 15/s timer |
| `src/EternitiesMap.App/Services/GraphicsProbe.cs` | finds the drawing backend |

Tests mirror these paths under `tests/EternitiesMap.App.Tests/`.

---

### Task 1: Settings and checkboxes

**Files:** Modify `src/EternitiesMap.Packs/Settings/{UserSettings,JsonUserSettingsStore}.cs`, `src/EternitiesMap.App/ViewModels/StartMenuViewModel.cs`, `src/EternitiesMap.App/Views/StartMenuView.axaml` (Settings tab), `src/EternitiesMap.App/Strings{,.es,.de}.resx`. Test: `tests/EternitiesMap.Packs.Tests/UserSettingsTests.cs`, `tests/EternitiesMap.App.Tests/ViewModels/StartMenuViewModelTests.cs`, `.../Views/StartMenuViewTests.cs`.

**Interfaces — Produces:** `UserSettings.MovingStars : bool` (init, default true), `UserSettings.TwinklingStars : bool` (init, default false); `StartMenuViewModel.MovingStars`, `.TwinklingStars` (observable).

- [ ] **Step 1:** Failing tests: a file without the fields loads as `true`/`false` with a null warning; both values round-trip when flipped; `"movingStars": "yes"` → `true` plus the existing fields-reset warning; toggling each view-model property saves exactly that field and constructing the menu saves nothing; the view's twinkle checkbox (`Name="TwinklingStarsBox"`) is disabled while `MovingStars` is false and its saved value is unchanged.
- [ ] **Step 2:** Run the focused tests; expect a build failure (missing members).
- [ ] **Step 3:** Implement, following `UseScryfallImages` throughout. Keys `Settings_MovingStars`, `Settings_TwinklingStars`, with the spec's labels verbatim (English), plus Spanish and German translations. Checkbox names `MovingStarsBox`, `TwinklingStarsBox`.
- [ ] **Step 4:** Whole suite passes. **Step 5:** Commit `Starfield: settings for moving and twinkling stars`.

### Task 2: Random sky on a cached void

**Files:** Create `Layout/Starfield.cs`; modify `Controls/VoidBackdrop.axaml(.cs)`; delete `Assets/starfield.png`, `tools/gen-starfield.py` and the README sentence about it. Tests: `Layout/StarfieldTests.cs`, `Controls/VoidBackdropTests.cs`.

**Interfaces — Produces** (namespace `EternitiesMap.App.Layout`):
```csharp
public sealed record Star(double X, double Y, byte Alpha, double Hue);
public sealed record StarLayer(int Tile, double Depth, double Radius, bool Halo, IReadOnlyList<Star> Stars);
public sealed record Starfield(IReadOnlyList<StarLayer> Layers)   // dust, small, bright
{
    public static Starfield Create(Random random);
    /// Whole-pixel offset of a layer, not wrapped.
    public static double Offset(double shift, double depth);      // Math.Round(shift * depth)
    /// The same offset wrapped into [-tile, 0).
    public static double Wrap(double offset, int tile);
}
```
`VoidBackdrop`: `internal Starfield Sky { get; }`, `public void NewSky(Random? random = null)`, `internal Vector Shift { get; }`, `internal void SetShift(Vector shift)`.

- [ ] **Step 1:** Failing `StarfieldTests`: counts, tiles, depths and radii equal the spec table; every star is within `[6, tile − 6]` and its layer's alpha and hue range, over 20 seeds; same seed → equal star lists, different seeds → different; tiles pairwise coprime (gcd 1); `Wrap` for offsets −5000…5000 is in `[−tile, 0)` and differs from the offset by a multiple of the tile.
- [ ] **Step 2:** Failing `VoidBackdropTests` (`[AvaloniaFact]`): at 1280×720 and after resizing to 1920×1080, for shifts (0,0), (±10000, ±10000), every star layer's bounds plus its offset cover the whole backdrop; layout at size 0 does not throw; `NewSky` changes `Sky`; detaching disposes the tile bitmaps and attaching again shows stars; the void panel has a `BitmapCache`; the control stays `IsHitTestVisible == false`.
- [ ] **Step 3:** Run; expect a build failure.
- [ ] **Step 4:** Implement. Void gradient, hazes and vignette go in one `Panel` with `CacheMode` = `BitmapCache`. Each layer is a `Border` sized window + tile, with a tiled `ImageBrush` (`Stretch.None`, absolute `DestinationRect`, brush `Opacity` = `Void.StarOpacity`) over a `RenderTargetBitmap`, moved by a `TranslateTransform`. The backdrop clips to its bounds and the oversized layers must not affect its measured size. Tiles are built on attach and disposed on detach.
- [ ] **Step 5:** Whole suite passes; open the `board-idle` screenshots in `artifacts/screenshots/` and confirm stars are visible and the haze looks as in `docs/design/board-idle.jpg`. **Step 6:** Commit `Starfield: a new random sky on a cached backdrop`.

### Task 3: Parallax and the planeswalk glide

**Files:** Modify `src/EternitiesMap.Core/Events/GameEvent.cs`, `src/EternitiesMap.Core/Engine/WalkEngine.cs`, `ViewModels/{BoardViewModel,MainWindowViewModel}.cs`, `Controls/{BoardViewport,VoidBackdrop.axaml}.cs`, `Views/BoardView.axaml(.cs)`. Tests: `tests/EternitiesMap.Core.Tests/WalkTests.cs`, and in the App tests `Controls/VoidBackdropTests.cs`, `ViewModels/BoardViewModelTests.cs`, `Views/BoardViewTests.cs`.

**Interfaces**
- Consumes: Task 1's settings; Task 2's `SetShift`, `NewSky`.
- Produces: `Planeswalked(IReadOnlyList<CardDef> To, bool Hellride, Coord Step = default)`, where `Step` is the walk's target; `BoardViewModel` constructor's last optional parameters `bool movingStars = true, bool twinklingStars = false`, exposed as `MovingStars` and `TwinklingStars` (the latter false whenever moving is off); `event Action<Coord>? BoardViewModel.Walked`; `event Action? BoardViewport.ViewChanged`; `Vector BoardViewport.SkyShift` = pan + (zoom − 1)·size/2; `VoidBackdrop.SetView(Vector shift)`, `.Glide(Vector delta)`, `internal bool IsGliding`, `internal void AdvanceGlide(TimeSpan elapsed)` (elapsed since the glide started).

- [ ] **Step 1:** Failing tests. Core: walking to (1,0) and hellriding to (1,1) give those `Step`s. View model: `Walked` fires once per `Planeswalked` with a non-zero step, not for undo; twinkling is false when moving is false. Viewport: `SkyShift` is (0,0) within 1e-9 after `ZoomAt(centre, 2)`, and changes by exactly the applied pan after a drag at zoom 2. Backdrop: `Glide((100,0))` is at 0 at 0 ms, 87.5 at 200 ms (cubic ease-out: 1 − 0.5³), 100 at 400 ms and then `IsGliding` is false; a second glide of (50,0) started at 200 ms is continuous and ends at 150; `SetView` during a glide adds to it. View: walking right moves the sky by −1 cell pitch in x, walking up by +1 pitch in y; with `movingStars: false` neither pan nor walk changes `Shift`; a new data context gives a new sky with zero shift; a detached view no longer reacts to the old view model.
- [ ] **Step 2:** Run; expect a build failure.
- [ ] **Step 3:** Implement. The glide is driven by `TopLevel.RequestAnimationFrame`, requested only while gliding, and stops on detach. The pitch comes from the current `ScreenLayout` (cells (0,0), (1,0), (0,1)).
- [ ] **Step 4:** Whole suite passes. **Step 5:** Commit `Starfield: parallax and planeswalk glide`.

### Task 4: Random twinkle

**Files:** Create `Layout/TwinkleSchedule.cs`, `Controls/TwinkleLayer.cs`; modify `Controls/VoidBackdrop.axaml(.cs)`, `Views/BoardView.axaml.cs`. Tests: `Layout/TwinkleScheduleTests.cs`, `Controls/TwinkleLayerTests.cs`, `Views/BoardViewTests.cs`.

**Interfaces**
- Consumes: `Starfield`, `StarLayer`, `Star`, `VoidBackdrop.Shift`, `BoardViewModel.TwinklingStars`.
- Produces:
```csharp
/// X and Y: position with the layer's unwrapped offset at zero, so on screen it is X + Starfield.Offset(shift, layer.Depth).
public sealed record Twinkle(StarLayer Layer, Star Star, double X, double Y, double Start, double Duration, double PeakAt, double Peak, double Radius)
{ public double OpacityAt(double seconds); }                      // 0 outside [Start, Start + Duration]
public sealed class TwinkleSchedule(Starfield sky, Random random)
{
    public const int MaxLit = 16; public const double Rate = 2.5;
    public IReadOnlyList<Twinkle> Lit { get; }
    public void Advance(double seconds, Size area, Vector shift);  // seconds: running time, paused time excluded
}
```
`VoidBackdrop.IsTwinkling : bool` (set by the view), `internal bool IsTwinkleTimerRunning`.

- [ ] **Step 1:** Failing schedule tests with fixed seeds, stepping 1/15 s: over 4000 s the starts average 2.5/s ± 5 %, and the gaps' standard deviation ÷ mean is 1 ± 0.1 (exponential, so independent; groups would not be); the lit count never exceeds 16, averages 4–6 and takes at least 6 different values; durations are in [0.6, 5]; each lit twinkle belongs to a star of the sky and was on screen when it started; no two lit twinkles share a star copy; `OpacityAt` is 0 at both ends and `Peak` at `Start + PeakAt * Duration`; a zero-size area lights nothing and does not throw.
- [ ] **Step 2:** Failing control and view tests: the timer runs only when twinkling is on, attached, and not paused; it stops for a modal, an overlay, `MainWindowViewModel.Notice`, a minimised window and detach, and starts again afterwards; a pause of any length leaves `Lit` unchanged on resume; with twinkle off there is no timer; glows follow `Shift` exactly like their layer; `NewSky` clears lit stars.
- [ ] **Step 3:** Run; expect a build failure.
- [ ] **Step 4:** Implement. `TwinkleLayer` holds a fixed pool of 16 small controls (radial gradient: white centre, the star's tint at 40 % at 0.3, transparent edge), each its own visual so that only its own square is redrawn; unused ones are `IsVisible = false`. Never invalidate the whole layer. Running time comes from a `Stopwatch` stopped while paused; the timer is a `DispatcherTimer` at 1/15 s.
- [ ] **Step 5:** Whole suite passes. **Step 6:** Commit `Starfield: optional random twinkle`.

### Task 5: Compositor options, graphics log line, docs

**Files:** Create `Services/GraphicsProbe.cs`; modify `App.axaml.cs`, `docs/design-guide.md`, `docs/release-notes/v2.0.1.md` (only if tag `v2.0.1` does not exist). Tests: `Services/GraphicsProbeTests.cs`.

**Interfaces — Produces:** `GraphicsProbe.Attach(Window window, Action<string> write)`: writes one line after the first draw, then removes itself; `internal static string Describe(string? backend)`.

- [ ] **Step 1:** Failing tests: `Describe(null)` is `Graphics: software (no GPU)`; `Describe("OpenGL")` is `Graphics: GPU (OpenGL)`; attached to a headless window, exactly one line is written after rendering and a second render writes none; a throwing `write` does not escape.
- [ ] **Step 2:** Run; expect a build failure.
- [ ] **Step 3:** Implement with a `CompositionCustomVisualHandler` whose `OnRender` leases `ISkiaSharpApiLeaseFeature` and reads `GrContext?.Backend`; it posts to the UI thread. Any failure is swallowed after writing `Graphics: unknown`. Attach it in `App` with `appLog.Write`.
- [ ] **Step 4:** Add `.With(new CompositionOptions { UseRegionDirtyRectClipping = true, MaxDirtyRects = 16 })` to `BuildAvaloniaApp`, with a comment on why (spec, "Compositor and diagnostics").
- [ ] **Step 5:** Design guide: update the `Void.StarOpacity` row, layer order and `VoidBackdrop` row; add a short "Living sky" section (depths, glide 400 ms, twinkle rules, the zero-idle-redraw rule, both settings).
- [ ] **Step 6:** Whole suite and `python3 tools/contrast.py` pass. **Step 7:** Commit `Starfield: small redraw areas, graphics line in the app log, docs`.

---

### After the tasks (controller)
1. Measure the built app on a virtual display: idle CPU with default settings about 0 %; with twinkle on, near the spec's figure.
2. Whole-branch review, then open the pull request, ready for review. Do not merge.
3. When CI's `publish` job passes, give the user the `EternitiesMap-win-x64` artifact and the steps for the GPU check.
