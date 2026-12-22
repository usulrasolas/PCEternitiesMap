# Plan 3 of 5 — Avalonia App (start menu, scaling board, feedback, tracker)

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A playable cross-platform desktop app on Avalonia that replaces the 1.x WinForms UI: a start menu generated from packs and settings, a game board that scales to any window, toasts/log/status line/glowing targets, counters that read clearly, and the player tracker — built on the Plan 1 engine and Plan 2 packs.

**Architecture:** `EternitiesMap.App` (Avalonia class library: views + view-models, MVVM with CommunityToolkit.Mvvm) holds all UI; `EternitiesMap.Desktop` is a thin executable host. View-models are plain C# and tested without a window; views are tested with Avalonia.Headless. All geometry goes through one pure `BoardLayout` function, and all user-facing text for engine states and events goes through two pure mappers (`StatusText`, `EventText`), so the rules for "what does the player see" are unit-tested.

**Tech Stack:** .NET 10, C#, Avalonia 12.2.2 (+ Avalonia.Desktop, Avalonia.Themes.Fluent, Avalonia.Fonts.Inter, Avalonia.Skia), CommunityToolkit.Mvvm 8.4.2, Avalonia.Headless.XUnit 12.2.2 with xunit.v3 3.2.x (Headless.XUnit 12.2.2 requires xunit.v3 < 4.0) — App tests only; Core/Packs tests stay on xunit 2.

**Spec:** `docs/superpowers/specs/2026-12-19-avalonia-rework-design.md` — §7 (interaction flow + Engine notes), §8.3 (start menu), §12 (board), §13 (tracker), §14 (platforms/build), §15 App tests. GitHub issues: #35, #36, #59 (scaling), #6 (card details link).

## Global Constraints

- Target `net10.0`; Nullable, ImplicitUsings, TreatWarningsAsErrors from `Directory.Build.props`. Avalonia compiled bindings on (`AvaloniaUseCompiledBindingsByDefault=true`).
- Dependencies (all MIT, GPL-compatible): exactly the Tech Stack packages, pinned versions. No others.
- `EternitiesMap.App` references Core and Packs; `EternitiesMap.Desktop` references App only. View-models never reference Avalonia controls (only `Avalonia.Media.Imaging.Bitmap` through an `IImageSource` abstraction — see Task 4).
- The UI never mutates engine state directly; every change goes through a `Game` action. After every action the board view-model re-reads `Game.State` (spec §7 Engine notes: `Turns` may be replaced by undo).
- Layout is relative: no fixed pixel positions on the board screen. Cell size formula (spec §12, derived in Task 2): board area `W × H`, 7×7 grid, plane aspect `r = 88/63`, gap fraction `k = 0.04`; `w = min(W, r·H) / (7 + 6k)`, `h = w / r`. Text sizes ∝ `h`. Minimum touch target 48 px at 1080p-equivalent (scale by `H/1080`).
- Dark theme, high contrast (text contrast ≥ 7:1 against its background).
- Toasts: 5 s, at most 3 visible (oldest dropped from view first, all kept in the log), bottom-right. Log newest-first, cleared on New Game.
- Must-acknowledge reminders (`Reminder.MustAcknowledge == true`) show as a modal dialog with an OK button; while one is open, every board action is blocked.
- Built-in packs are copied next to the executable as `packs/`; user packs from `AppPaths.UserPacks()`; settings at `AppPaths.SettingsFile()`.
- Placeholder image for a card with no image: the card back (`EternitiesMap/Resources/cards/c0.jpg` copied once into `src/EternitiesMap.App/Assets/card-back.jpg`) with the card name drawn over it.
- No card names or ids in `src/` (the Plan 2 guard test scans `src/` including the new projects).

## Review Focus

1. **Odd window shapes** — 800×600, ultrawide 3440×1440, portrait 1080×1920, and a window resized mid-game: every visible cell stays inside the window, cells never overlap, controls remain reachable (side panels move to a bottom bar when width < height). → Task 2 `Layout_*` theory incl. portrait; Task 7 `Board_AllCellsInsideWindow_*` at 6 sizes + a resize test.
2. **Rapid or out-of-order clicks** — clicking a cell while a pick overlay is open, pressing Planeswalk twice, clicking Undo during a pending choice, double-clicking New Game: nothing throws, refused actions show their reason as a toast, state stays consistent. → Task 6 `BoardVm_RefusedAction_ShowsReasonToast`, `BoardVm_CellClickDuringPending_Ignored`, `BoardVm_UndoDuringPending_RestoresAndClearsOverlay`; Task 5 `StartMenu_NewGameTwice_OneGame`.
3. **Missing or broken images** (user pack image deleted after load, unreadable/corrupt image file): the placeholder card back with the name is shown, no crash, one log line. → Task 4 `ImageCache_CorruptFile_Placeholder`, `ImageCache_MissingFile_Placeholder`.
4. **Settings file not writable** (read-only folder, disk full): a non-blocking banner "Settings couldn't be saved: <reason>", the app keeps working with in-memory settings. → Task 5 `StartMenu_SaveFails_ShowsBanner_KeepsWorking`.
5. **Many toasts at once** (Pools of Becoming + counters + forced planeswalk in one action, or a long OnMap chain): at most 3 toasts visible, all events in the log in order, a must-acknowledge dialog is never lost behind toasts, multiple must-acknowledge reminders queue one after another. → Task 6 `Toasts_MaxThreeVisible_AllLogged`, `Reminders_MustAcknowledge_QueueInOrder`.

---

### Task 1: App, Desktop and App.Tests projects; headless smoke test

**Files:**
- Create: `src/EternitiesMap.App/EternitiesMap.App.csproj`, `src/EternitiesMap.App/App.axaml`, `src/EternitiesMap.App/App.axaml.cs`, `src/EternitiesMap.App/Views/MainWindow.axaml(.cs)`, `src/EternitiesMap.App/ViewModels/MainWindowViewModel.cs`, `src/EternitiesMap.App/Assets/card-back.jpg`
- Create: `src/EternitiesMap.Desktop/EternitiesMap.Desktop.csproj`, `src/EternitiesMap.Desktop/Program.cs`, `src/EternitiesMap.Desktop/app.manifest`
- Create: `tests/EternitiesMap.App.Tests/EternitiesMap.App.Tests.csproj`, `tests/EternitiesMap.App.Tests/TestAppBuilder.cs`, `tests/EternitiesMap.App.Tests/SmokeTests.cs`
- Modify: `EternitiesMap2.sln` (add the three projects)

**Interfaces:**
- Produces:
  ```csharp
  namespace EternitiesMap.App;
  public partial class App : Application { public static AppBuilder BuildAvaloniaApp(); }   // Fluent dark theme, Inter font
  namespace EternitiesMap.App.ViewModels;
  public abstract class ViewModelBase : ObservableObject;
  public sealed partial class MainWindowViewModel : ViewModelBase {
      [ObservableProperty] ViewModelBase current;     // StartMenuViewModel or BoardViewModel (Tasks 5–6); a placeholder TextBlock VM until then
  }
  ```
  `EternitiesMap.Desktop.csproj`: `OutputType WinExe`, `ApplicationManifest app.manifest` (per-monitor-v2 DPI aware, Windows 10/11 supportedOS), `ApplicationIcon` = repo `EternitiesMap/favicon.ico` (copy into the project), and `<Content Include="../../packs/**" LinkBase="packs" CopyToOutputDirectory="PreserveNewest" />`.
  `TestAppBuilder`: `[assembly: AvaloniaTestApplication(typeof(TestAppBuilder))]`, `UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })` so frames can be captured (Task 8).

- [ ] **Step 1: Failing test** `SmokeTests.MainWindow_Opens_WithTitle` (`[AvaloniaFact]`): create `MainWindow` with `MainWindowViewModel`, `Show()`, assert `Title == "Eternities Map"` and the window's content is not null.
- [ ] **Step 2: Run** `dotnet test tests/EternitiesMap.App.Tests` → FAIL (types missing).
- [ ] **Step 3: Implement** the projects. Card back: `cp EternitiesMap/Resources/cards/c0.jpg src/EternitiesMap.App/Assets/card-back.jpg` as `AvaloniaResource`.
- [ ] **Step 4: Run** `dotnet test EternitiesMap2.sln` → PASS, 0 warnings; `dotnet build src/EternitiesMap.Desktop -c Release` → output folder contains `packs/pca/pack.json`.
- [ ] **Step 5: Commit** `"App: Avalonia app, desktop host and headless test project"`.

---

### Task 2: BoardLayout — the scaling math

**Files:**
- Create: `src/EternitiesMap.App/Layout/BoardLayout.cs`
- Test: `tests/EternitiesMap.App.Tests/Layout/BoardLayoutTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  namespace EternitiesMap.App.Layout;
  public readonly record struct CellRect(Coord Cell, double X, double Y, double Width, double Height);
  public sealed record ScreenLayout(bool SidePanelsAtBottom, Rect Board, Rect LeftPanel, Rect RightPanel, Rect BottomBar,
                                    IReadOnlyList<CellRect> Cells, double CellWidth, double CellHeight, double FontScale);
  public static class BoardLayout {
      public const double PlaneAspect = 88.0 / 63.0;
      public const double GapFraction = 0.04;                // gap = GapFraction × cell width
      public static ScreenLayout Compute(double windowWidth, double windowHeight, double topBarsHeight);
  }
  ```
  `Rect` = `Avalonia.Rect` (struct, no control dependency). Rules:
  - `SidePanelsAtBottom = windowWidth < windowHeight`. Landscape: left panel and right panel each `clamp(0.16 × windowWidth, 220, 420)` wide; board area is the rest below the top bars. Portrait: bottom bar height `clamp(0.22 × windowHeight, 260, 520)`; board area is full width between top bars and bottom bar.
  - Cell size — derivation to implement and to state in a code comment: total width `7w + 6g = w(7 + 6k)` with `k = GapFraction`; total height with vertical gap `g_v = k·h`: `7h + 6k·h = h(7 + 6k) = (w/r)(7 + 6k)`. So width fits iff `w ≤ W/(7+6k)` and height fits iff `w ≤ r·H/(7+6k)`; the largest `w` satisfying both is the min. Grid is centred in the board area.
  - Cell `(x, y)` is placed at column `x + 3`, row `3 − y` of the 7×7 grid; only the 25 `Coord.Visible` cells are emitted, in `Coord.Visible` order.
  - `FontScale = h / 143.0` (143 px = 1.x cell height at 1080p).

- [ ] **Step 1: Failing tests:**
  - `Layout_CellsInsideBoard_NoOverlap` — `[Theory]` over (1280,720), (1920,1080), (3840,2160), (2560,1080), (3440,1440), (800,600), (1080,1920), (768,1366): 25 cells; every cell within `Board`; pairwise rectangles don't intersect (touching edges allowed).
  - `Layout_OneDimensionIsTight` — for each size, either the grid's total width equals `Board.Width` or total height equals `Board.Height` within 0.5 px (proves the cells are as large as possible).
  - `Layout_AspectIsPlaneAspect` — `CellWidth / CellHeight == PlaneAspect` within 1e-9.
  - `Layout_Portrait_MovesPanelsToBottom` (1080×1920 → `SidePanelsAtBottom`, `LeftPanel`/`RightPanel` empty, `BottomBar` height in range).
  - `Layout_1080p_MatchesLegacyScale` — at 1920×1080 with top bars 120 px, `CellHeight` within 143 ± 15 px (1.x boxes were 206×143).
  - `Layout_CentreCellIsCurrentPlane` — the `Coord.Origin` rect is centred in `Board` within 0.5 px.
- [ ] **Step 2: Run** → FAIL. **Step 3: Implement.** **Step 4: Run** full suite → PASS. **Step 5: Commit** `"App: BoardLayout scaling math"`.

---

### Task 3: StatusText and EventText — what the player is told

**Files:**
- Create: `src/EternitiesMap.App/Presentation/StatusText.cs`, `src/EternitiesMap.App/Presentation/EventText.cs`, `src/EternitiesMap.App/Presentation/PlayerMessage.cs`
- Test: `tests/EternitiesMap.App.Tests/Presentation/StatusTextTests.cs`, `tests/EternitiesMap.App.Tests/Presentation/EventTextTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  namespace EternitiesMap.App.Presentation;
  public enum MessageKind { Info, Warning, MustAcknowledge }
  public sealed record PlayerMessage(string Text, MessageKind Kind);
  public static class StatusText { public static string For(GameState state); }
  public static class EventText  { public static PlayerMessage? For(GameEvent e); }   // null = log-only noise (DeckShuffled)
  ```
- Exact status texts (spec §7; `<p>` = active player or omitted when tracker off; `<name>` = card Name):
  - `Pending == null`, tracker on: `"<p>'s turn — Planeswalk, roll Chaos, or Next turn (tap a card to see it larger)"`; tracker off: `"Planeswalk or roll Chaos (tap a card to see it larger)"`.
  - `ChoosingWalkTarget`: `"Planeswalk: tap a glowing plane (diagonals = hellride)"`; if `HellrideTargets` empty: `"Planeswalk: tap a glowing plane"`.
  - `AcknowledgePhenomenon` with no `Revealed`: `"Phenomenon: <name> — resolve it, then tap Continue"`; with `Revealed` (merge): `"<name>: both planes will be active — tap Continue"`.
  - `PickOne`: `"<source name>: <Purpose>"`.
  - `RevealResolve`: `"<source name>: resolve all <n> chaos abilities in any order, then tap Done"` (`n` = Cards.Count; for n = 1: `"…: resolve the revealed card's chaos ability, then tap Done"`).
  - `ScryTop`: `"<source name>: keep <card name> on top or put it on the bottom?"`.
- Event texts: `PlaneRevealed` → `"<name> revealed"` (phenomenon on the map in OnMap mode: `"Phenomenon <name> is on the map"` — decide by `Card.Kind`, spec Plan 2 note); `Planeswalked` → `"Planeswalked to <name>"` / `"Hellrode to <name>"` / two planes `"Planeswalked to <a> and <b>"`; `PhenomenonEncountered` → `"Phenomenon: <name>"`; `CountersChanged` → `"<name>: <to> <counterName ?? counters>"`; `CountersReset` → `"<name>: counters reset (<Reason>)"`; `CardsReturned` → `"<n> distant (card|cards) returned to the deck"` (singular for 1, plural otherwise, e.g. `1 distant card returned to the deck`); `DeckShuffled` → null; `ForcedPlaneswalk` → Warning `Message`; `Reminder` → `Text` with kind `MustAcknowledge` if flagged else Info; `ChaosRolled` (Automated false) → `"Chaos on <name> — resolve its chaos ability"`; Automated true → null; `TurnAdvanced` → `"<p>'s turn"` / `"<p> takes an extra turn"`; `PlayerRemoved` → `"<p> left the game"`; `ExtraTurnGranted` → `"<p> will take an extra turn next"`; `ActivePlayerSet` → `"<p> is now the active player"`; `CardMovedInDeck` → `"<name> put on <top|bottom> of the planar deck"`; `WalkCancelled` → `"Planeswalk cancelled"`; `UndoPerformed` → `"Undid: <Description>"`.
- A test enumerates every concrete `GameEvent` and `Pending` subtype by reflection and fails if one has no mapping case (guards future engine additions).

- [ ] **Step 1: Failing tests:** one test per text above (exact strings), plus `EveryEventType_IsMapped` and `EveryPendingType_IsMapped` reflection tests.
- [ ] **Step 2–4:** RED → implement (switch expressions) → GREEN. **Step 5: Commit** `"App: status and event texts"`.

---

### Task 4: App services — catalog, settings, images

**Files:**
- Create: `src/EternitiesMap.App/Services/AppServices.cs`, `src/EternitiesMap.App/Services/IImageSource.cs`, `src/EternitiesMap.App/Services/ImageCache.cs`, `src/EternitiesMap.App/Services/IClock.cs` (+ `DispatcherClock`), `src/EternitiesMap.App/Services/ILinkOpener.cs` (+ `LauncherLinkOpener`)
- Test: `tests/EternitiesMap.App.Tests/Services/AppServicesTests.cs`, `tests/EternitiesMap.App.Tests/Services/ImageCacheTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  namespace EternitiesMap.App.Services;
  public sealed class AppServices {
      public static AppServices Load(string builtInPacksDir, string userPacksDir, IUserSettingsStore store);
      public PackCatalog Catalog { get; }
      public UserSettings Settings { get; }
      public IReadOnlyList<string> StartupWarnings { get; }     // settings-store warning + one line per pack failure ("<folder>: <error>") + one per pack warning
      public string? Save(UserSettings settings);               // null on success, else "Settings couldn't be saved: <reason>" (catches IOException/UnauthorizedAccessException)
      public ResolvedPackSettings Resolve();                    // fresh each call (holds a snapshot)
      public void Reload();                                     // re-scan packs (after the user adds a mod)
  }
  public interface IImageSource { object Get(CardDef card); }  // returns an Avalonia IImage at runtime; tests compare identity
  public sealed class ImageCache(PackCatalog catalog, Func<string, object?> loadBitmap, object placeholder) : IImageSource;
      // resolves via LocalImageResolver once per card id, caches the result; loadBitmap returning null or throwing → placeholder (+ one log callback)
  public interface IClock { IDisposable Schedule(TimeSpan delay, Action action); }
  public interface ILinkOpener { void Open(Uri uri); }
  ```

- [ ] **Step 1: Failing tests:** `Load_ReadsBuiltInAndUserPacks` (temp dirs with tiny packs); `Load_ReportsFailuresAndWarnings_AsStartupWarnings`; `Save_IOError_ReturnsMessage` (fake store throwing `IOException("disk full")` → `"Settings couldn't be saved: disk full"`); `ImageCache_SameCard_ResolvedOnce`; `ImageCache_MissingFile_Placeholder`; `ImageCache_CorruptFile_Placeholder` (loader throws) — Review Focus 3.
- [ ] **Step 2–4:** RED → implement → GREEN. **Step 5: Commit** `"App: services for packs, settings and images"`.

---

### Task 5: Start menu

**Files:**
- Create: `src/EternitiesMap.App/ViewModels/StartMenuViewModel.cs`, `PackItemViewModel.cs`, `PackSettingItemViewModel.cs`, `PlayerSetupViewModel.cs` (under `ViewModels/`), `src/EternitiesMap.App/Views/StartMenuView.axaml(.cs)`, `src/EternitiesMap.App/Assets/credits.txt` (port the 1.x `RTBCredits` and `RTBResources` texts from `EternitiesMap/MainMenu.resx`)
- Modify: `MainWindowViewModel` (navigation), `App.axaml.cs` (composition: `AppServices.Load(AppPaths.BuiltInPacks(AppContext.BaseDirectory), AppPaths.UserPacks(), new JsonUserSettingsStore(AppPaths.SettingsFile()))`)
- Test: `tests/EternitiesMap.App.Tests/ViewModels/StartMenuViewModelTests.cs`, `tests/EternitiesMap.App.Tests/Views/StartMenuViewTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  public sealed partial class StartMenuViewModel : ViewModelBase {
      public StartMenuViewModel(AppServices services, ILinkOpener links, Action<Game, AppServices> startGame);
      // Tabs (same as 1.x): "Game modes", "Settings", "Phenomena", "Card sets", "Players", "Credits"
      [ObservableProperty] bool keepDistantPlanes;            // inverse of GameSettings.CullDistantPlanes; label "Persistent map (keep planes beyond view)"
      [ObservableProperty] bool distanceReset, preTranslateReset, resetOnReturn;   // 1.x labels verbatim from MainMenu.Designer.vb
      [ObservableProperty] PhenomenonMode phenomenonMode;     // labels: Off / "Random chance (classic)" / "In the deck (official)" / "On the map (visible)"
      [ObservableProperty] int walkChance, hellrideChance;    // sliders 0..100, visible only in Classic
      public ObservableCollection<PackItemViewModel> Packs { get; }      // one per catalog entry: Enabled, Name, Description, Overridden badge, Warnings, Options (checkboxes), Settings (bool → checkbox, int → numeric up-down with min/max)
      public IReadOnlyList<string> Failures { get; }                     // pack load failures shown at the top of "Card sets"
      public PlayerSetupViewModel Players { get; }            // Names (0 or 2–12), Add, Remove, MoveUp, MoveDown, RandomFirst (rotates so a random player is first); Validation text
      [ObservableProperty] string? banner;                    // save error / startup warnings summary
      public IRelayCommand NewGameCommand { get; }            // disabled while a game is being created
      public IRelayCommand OpenModsFolderCommand { get; }     // creates AppPaths.UserPacks() if missing, opens it
      public IRelayCommand ReloadPacksCommand { get; }
  }
  ```
  Every property change builds a new `UserSettings` and calls `services.Save`; a non-null result sets `Banner` (Review Focus 4). New Game: assemble with `DeckAssembler.Assemble(catalog, services.Resolve())`; non-null `Reason` → `Banner = Reason`, stay; players invalid (1 name, or > 12, or duplicates) → `Banner = "Enter 2–12 different player names, or none to play without turn tracking"`; else `new Game(cards, settings.Game, new SystemRandom(), BehaviourRegistry.CreateDefault(), services.Resolve(), players-or-null)`, `Start()`; a refused Start → `Banner = reason`; Ok → `startGame(game, services)`. Players stored in `UserSettings`? No — player names are per session (not persisted) (my call; tell the owner).
  Override packs show "Overridden by your mods folder" and, when `defaultEnabled` is false and never toggled, a hint "Turn on to use your version".

- [ ] **Step 1: Failing tests (VM):** `StartMenu_LoadsPacksFromCatalog_WithOptionsAndSettings`; `StartMenu_ToggleSaves`; `StartMenu_SaveFails_ShowsBanner_KeepsWorking`; `StartMenu_NewGame_NothingEnabled_ShowsReason`; `StartMenu_NewGame_OnePlayer_ShowsValidation`; `StartMenu_NewGame_StartsGameWithPlayersInOrder`; `StartMenu_NewGameTwice_OneGame` (Review Focus 2); `StartMenu_RandomFirst_RotatesOrder` (seeded); `StartMenu_ChanceSliders_OnlyInClassic`. **(View, `[AvaloniaFact]`):** `StartMenuView_HasSixTabs`; `StartMenuView_CardSetsTab_ShowsFailuresAndWarnings`.
- [ ] **Step 2–4:** RED → implement → GREEN. **Step 5: Commit** `"App: start menu"`.

---

### Task 6: Board view-model

**Files:**
- Create: `src/EternitiesMap.App/ViewModels/BoardViewModel.cs`, `CellViewModel.cs`, `OverlayViewModel.cs` (zoom / pick / reveal / scry / acknowledge variants), `ToastsViewModel.cs`, `TrackerViewModel.cs` (under `ViewModels/`)
- Test: `tests/EternitiesMap.App.Tests/ViewModels/BoardViewModelTests.cs`, `ToastsViewModelTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  public sealed partial class BoardViewModel : ViewModelBase {
      public BoardViewModel(Game game, IImageSource images, IClock clock, ILinkOpener links, Action backToMenu);
      public IReadOnlyList<CellViewModel> Cells { get; }     // 25, Coord.Visible order; rebuilt in place after each action
      public string Status { get; }                          // StatusText.For(game.State)
      public OverlayViewModel? Overlay { get; }               // derived from Pending (+ zoom when the player taps a card)
      public PlayerMessage? Modal { get; }                    // front of the must-acknowledge queue
      public ToastsViewModel Toasts { get; }                  // Visible (≤3), Log (newest first)
      public TrackerViewModel? Tracker { get; }               // null when tracker off: Players (name, IsActive), NextTurn, ExtraTurn(player), SetActive(player), Remove(player)
      public IReadOnlyList<CardDef> PersistentPhenomena { get; }
      public IReadOnlyList<CounterPanelItem> ActiveCounters { get; }   // one per Active card: Name, CounterName ?? "counters", Value, Plus/Minus commands
      // Commands, each with a DisabledReason string property bound to its tooltip:
      public IRelayCommand PlaneswalkCommand { get; }  public string? PlaneswalkDisabledReason { get; }   // BeginWalk; when ChoosingWalkTarget it becomes Cancel
      public IRelayCommand ChaosCommand { get; }       public string? ChaosDisabledReason { get; }
      public IRelayCommand UndoCommand { get; }        public string? UndoDisabledReason { get; }
      public IRelayCommand MenuCommand { get; }        // asks for confirmation via Modal-like confirm overlay "Leave this game? It can't be resumed."
      public IRelayCommand<Coord> CellCommand { get; } // ChoosingWalkTarget + target → WalkTo; no Pending → zoom; other Pending → ignored
      public IRelayCommand<string> ChooseCommand { get; }  // overlay buttons → Game.Choose(id)
      public IRelayCommand AcknowledgeModalCommand { get; }
  }
  public sealed partial class CellViewModel : ObservableObject {
      public Coord Coord { get; }  public IReadOnlyList<CardDef> Cards { get; }   // 0, 1, or 2 (merged)
      public bool IsActive, IsTarget, IsHellrideTarget, IsPhenomenon;            // IsPhenomenon: OnMap phenomenon on the map
      public IReadOnlyList<object> Images { get; }                              // from IImageSource
      public string? Badge { get; }                                              // "7 scroll" when counters ≠ 0
  }
  ```
  Flow per action: call the `Game` action → if `!Ok`, push the reason as a Warning toast (Review Focus 2) → map events through `EventText` → Info/Warning to toasts (+log), MustAcknowledge to the modal queue (+log) → refresh cells/status/overlay/counters/tracker from `game.State`. While `Modal != null`, every command except `AcknowledgeModalCommand` is disabled with reason "Acknowledge the message first". Zoom overlay: shows the card large with its counter and ± buttons (AdjustCounter works for any card on the map), and a "Card details" button when the card has a `ScryfallId`, opening `https://scryfall.com/search?q=` + `Uri.EscapeDataString("!\"" + name + "\"")` via `ILinkOpener` (issue #6).
  Toasts: `ToastsViewModel(IClock clock)`; `Add(PlayerMessage)` → into `Log` (prepend) and `Visible` (append, drop oldest beyond 3); each visible toast removed after 5 s via `clock.Schedule`.

- [ ] **Step 1: Failing tests** (real `Game` from `TestCards`-style CardDefs built in the test project; a `FakeClock` advancing time manually):
  - `BoardVm_Start_ShowsActiveAndNeighbours` (5 non-empty cells; centre `IsActive`).
  - `BoardVm_Planeswalk_HighlightsTargets_ThenWalks` (after Planeswalk: 4 `IsTarget`, diagonals `IsHellrideTarget`; CellCommand on (1,0) → new active; toast "Planeswalked to …").
  - `BoardVm_CellClickDuringPending_Ignored`; `BoardVm_RefusedAction_ShowsReasonToast`; `BoardVm_UndoDuringPending_RestoresAndClearsOverlay` (Review Focus 2).
  - `BoardVm_ChaosReveal_ShowsOverlay_DoneReturnsCards`; `BoardVm_ScryTop_ButtonsTopBottom`; `BoardVm_MergedPlanes_TwoCardsInCentreCell_TwoCounterItems`.
  - `BoardVm_CounterBadge_UsesCounterName` ("3 scroll").
  - `Reminders_MustAcknowledge_QueueInOrder` (two leave reminders in one action → Modal shows first, acknowledge → second; board commands disabled meanwhile).
  - `Toasts_MaxThreeVisible_AllLogged`; `Toasts_ExpireAfterFiveSeconds` (Review Focus 5).
  - `Tracker_NextTurn_UpdatesActive_AndToasts`; `Tracker_Off_TrackerNull`.
  - `Zoom_CardDetails_OpensScryfallSearch` (fake opener receives the exact URI); `Zoom_NoScryfallId_NoDetailsButton`.
  - `Menu_AsksConfirmation_ThenGoesBack`.
- [ ] **Step 2–4:** RED → implement → GREEN. **Step 5: Commit** `"App: board view-model, toasts and tracker"`.

---

### Task 7: Board view

**Files:**
- Create: `src/EternitiesMap.App/Views/BoardView.axaml(.cs)`, `src/EternitiesMap.App/Controls/DiamondPanel.cs` (custom `Panel` that measures/arranges its children using `BoardLayout`), `src/EternitiesMap.App/Controls/CardView.axaml(.cs)` (image(s), split for merged, glow border for targets, badge), `src/EternitiesMap.App/Views/OverlayView.axaml(.cs)`, `src/EternitiesMap.App/Views/ToastHost.axaml(.cs)`, `src/EternitiesMap.App/Views/LogDrawer.axaml(.cs)`, `src/EternitiesMap.App/Views/TrackerStrip.axaml(.cs)`, `src/EternitiesMap.App/Styles/Theme.axaml` (colours, sizes ∝ FontScale)
- Test: `tests/EternitiesMap.App.Tests/Views/BoardViewTests.cs`

**Interfaces:**
- Consumes `BoardLayout.Compute` (Task 2) and `BoardViewModel` (Task 6). The window's top bars (tracker strip + status line) have height `clamp(0.11 × windowHeight, 80, 200)`; pass it to `Compute`.
- Layout per spec §12 sketch: top = tracker strip (hidden when `Tracker == null`) + status line with contextual Cancel; left = persistent phenomena; centre = diamond; right = Planeswalk/Chaos/counters/Log/Menu/Undo; portrait → right/left panel contents in the bottom bar. Toasts bottom-right above everything except the modal. Overlay centred, max 90% of window, cards inside it sized by the same aspect.
- Glow: targets get a 3-px-at-1080p (scaled) bright border and full opacity; non-targets dim to 45% opacity while `ChoosingWalkTarget`.
- Keyboard (my call, for TV/remote use): Space = Planeswalk/Cancel, C = Chaos, N = Next turn, Ctrl+Z = Undo, Esc = close zoom/cancel walk, F11 = toggle fullscreen.

- [ ] **Step 1: Failing tests (`[AvaloniaTheory]`):** `Board_AllCellsInsideWindow_NoOverlap` at (1280,720), (1920,1080), (3840,2160), (2560,1080), (800,600), (1080,1920) — find the 25 `CardView`s, use `TranslatePoint`/bounds to assert inside the window and pairwise non-overlap; `Board_Resize_RelayoutsCells` (1920×1080 → 1280×720 → cells shrink and stay inside); `Board_StatusLine_ShowsStatusText`; `Board_ClickTarget_Walks` (simulate pointer click via headless input on the (1,0) card while choosing); `Board_ModalBlocksBoard` (modal visible → Planeswalk button disabled); `Board_PortraitPanelsAtBottom`.
- [ ] **Step 2–4:** RED → implement → GREEN. **Step 5: Commit** `"App: scaling board view, overlays, toasts, tracker strip"`.

---

### Task 8: Screenshot harness (visual check)

**Files:**
- Create: `tests/EternitiesMap.App.Tests/Screenshots/ScreenshotTests.cs`
- Modify: `.github/workflows/ci.yml` (upload `artifacts/screenshots/` with `actions/upload-artifact@v4`, `if: always()`)

**Interfaces:** consumes the views. Writes PNGs to `<repo>/artifacts/screenshots/` (git-ignored — add `artifacts/` to `.gitignore`).

- [ ] **Step 1: Write tests** (`[AvaloniaFact]`, `Trait("Category","Screenshots")`) that render with built-in packs (pca + moc, seeded `SystemRandom(7)`, players "Alex, Sam, Jo, Priya") and save `CaptureRenderedFrame()` PNGs: `start-menu-card-sets_1920x1080.png`, `board-idle_1920x1080.png`, `board-choosing_1920x1080.png`, `board-idle_1280x720.png`, `board-idle_3840x2160.png`, `board-portrait_1080x1920.png`, `board-reveal-overlay_1920x1080.png` (Pools of Becoming forced to the centre by seeding), `board-modal_1920x1080.png`. Each test asserts the PNG exists and is > 10 KB.
- [ ] **Step 2: Run** `dotnet test tests/EternitiesMap.App.Tests --filter Category=Screenshots` → PASS; list the files.
- [ ] **Step 3: Commit** `"App: screenshot harness for visual review"`.

---

### Task 9: Desktop polish, publish and CI release builds

**Files:**
- Modify: `src/EternitiesMap.Desktop/Program.cs` (start maximized; window title "Eternities Map"; remember fullscreen? no — always start maximized), `src/EternitiesMap.Desktop/EternitiesMap.Desktop.csproj` (publish properties: `SelfContained=true`, `PublishSingleFile=true`, `IncludeNativeLibrariesForSelfExtract=true`, `PublishTrimmed=false`), `.github/workflows/ci.yml`
- Create: `src/EternitiesMap.Desktop/Properties/PublishProfiles/{win-x64,osx-arm64,osx-x64,linux-x64}.pubxml`

**Interfaces:** CI gets a second job `publish` (needs `test`, runs on push to any branch) with a matrix over the four RIDs on their native OS/architecture (`win-x64` on `windows-latest`, `osx-arm64` on `macos-latest`, `osx-x64` on `macos-26-intel`, `linux-x64` on `ubuntu-latest`; macOS binaries are ad-hoc signed, not notarized — note in the release notes), running `dotnet publish src/EternitiesMap.Desktop -c Release -p:PublishProfile=<rid>`, verifying the publish layout (`packs`, `LICENSE`, `THIRD-PARTY-NOTICES.txt`, `OFL.txt`, no PDBs), smoke-testing `--version`, and uploading `EternitiesMap-<rid>.zip` (folder contains the executable and `packs/`) via `actions/upload-artifact@v4`.

- [ ] **Step 1:** `dotnet publish src/EternitiesMap.Desktop -c Release -p:PublishProfile=linux-x64` locally → output has `EternitiesMap.Desktop` executable + `packs/` (14 folders). Launch it headless-safe check: `timeout 5 xvfb-run -a ./EternitiesMap.Desktop || true` if `xvfb-run` exists, else skip and say so.
- [ ] **Step 2:** Add the CI job; push; check the run's `publish` jobs succeed and artifacts list 4 zips: `gh api repos/usulrasolas/PCEternitiesMap/actions/runs/<id>/artifacts --jq '.artifacts[].name'`.
- [ ] **Step 3: Commit** `"Desktop: publish profiles and CI release builds"`.
