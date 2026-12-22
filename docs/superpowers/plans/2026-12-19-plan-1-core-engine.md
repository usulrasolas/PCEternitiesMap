# Plan 1 of 5 — Core Game Engine Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A UI-free, fully tested C# game engine (`EternitiesMap.Core`) that plays the Blind Eternities Map: map geometry, planar deck, walking and hellriding, culling, counters, the 2.0 behaviour menu, both phenomenon modes, turn tracker and undo.

**Architecture:** One `Game` object owns a cloneable `GameState`. The UI (later plans) only calls `Game` actions, which return an `ActionResult` with `GameEvent`s, and reads `Game.State.Pending` to know what the game is waiting for. Card-specific rules live in small behaviour classes created from data (`BehaviourDef`) through a `BehaviourRegistry`; no card is named in engine code.

**Tech Stack:** .NET 10 SDK (10.0.1xx), C# (`LangVersion` latest), xUnit, no other packages in Core.

**Spec:** `docs/superpowers/specs/2026-12-19-avalonia-rework-design.md` (§5, §6, §7, §8.4, §11, §13, §14 CI, §15 Core tests).

**Plan series:** 1 Core engine (this) → 2 Packs, loader, converter, built-in packs → 3 Avalonia app (start menu, board, toasts/log/status, tracker UI) → 4 Scryfall images → 5 parity checklist, README, VB removal, release builds.

## Global Constraints

- Target `net10.0`; `<Nullable>enable</Nullable>`, `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>`, `<ImplicitUsings>enable</ImplicitUsings>`.
- `EternitiesMap.Core` references no NuGet packages and no other project; no file I/O, no UI types.
- No card id, card name or image path in `src/` code (anti-goal). Tests may define their own test cards.
- All randomness through `IRandom`; tests inject a seeded or scripted implementation.
- Coordinates: current plane at origin, y up; distance `|x|+|y|`; visible = distance ≤ 3 (25 cells).
- Deck list index 0 = top. "Return to deck" always means bottom.
- Settings defaults (spec §6.3, §8.3, 1.x): `CullDistantPlanes = true`, `DistanceReset = false`, `PreTranslateReset = false`, `ResetOnReturn = true`, `PhenomenonMode = Classic`, `PhenomenonWalkChance = 0`, `PhenomenonHellrideChance = 25`.
- Undo depth 20.
- Player count 2–12 at game start.
- License GPLv3: any dependency must be GPL-compatible (xUnit Apache-2.0 ✓).

## Review Focus

1. **Deck runs out** (small packs, or cull off): walk targets are only occupied orthogonal cells; hellride targets are not offered; filling leaves cells empty; nothing throws. → Task 4, `DeckExhaustion_*` tests.
2. **Two active planes after Spatial Merging**: chaos, upkeep and leave behaviours fire for *both* cards; walking away returns both correctly; status data shows both. → Task 9, `MergedPlanes_*` tests.
3. **A chaos ability needing more cards than the deck has** (Pools of Becoming with 2 cards left): `RollChaos` is refused with a reason, state unchanged, no undo snapshot pushed. → Task 8, `ChaosReveal_RefusedWhenDeckTooSmall`.
4. **Undo across a multi-step resolution** (phenomenon pick then walk): one `Undo` after completion restores deck order, map, counters and pending exactly. → Task 11, `Undo_AfterPhenomenonPickWalk_RestoresExactState`.
5. **Official mode with a deck that is mostly or only phenomena**: filling and hellriding terminate; leftover cells stay empty. → Task 9, `Official_AllPhenomenaDeck_Terminates`.

---

### Task 1: Solution scaffold and map geometry

**Files:**
- Create: `EternitiesMap2.sln`, `Directory.Build.props` (repo root; Global Constraints MSBuild properties), `src/EternitiesMap.Core/EternitiesMap.Core.csproj`, `src/EternitiesMap.Core/Geometry/Coord.cs`, `tests/EternitiesMap.Core.Tests/EternitiesMap.Core.Tests.csproj`, `tests/EternitiesMap.Core.Tests/Geometry/CoordTests.cs`
- Modify: `.gitignore` (add `bin/`, `obj/` under `src/`, `tests/`, `tools/` if not already covered)

**Interfaces:**
- Produces:
  ```csharp
  namespace EternitiesMap.Core.Geometry;
  public readonly record struct Coord(int X, int Y) {
      public static readonly Coord Origin;
      public int Distance { get; }                       // |X|+|Y|
      public static Coord operator +(Coord a, Coord b);
      public static Coord operator -(Coord a, Coord b);
      public static IReadOnlyList<Coord> Orthogonals { get; } // N(0,1), S(0,-1), E(1,0), W(-1,0) — this order
      public static IReadOnlyList<Coord> Diagonals { get; }   // (1,1), (-1,1), (1,-1), (-1,-1)
      public static IReadOnlyList<Coord> Visible { get; }     // all Distance<=3, ordered Y desc then X asc
  }
  ```

- [ ] **Step 1: Prerequisite.** Install SDK if `dotnet --version` fails: `apt-get install -y dotnet-sdk-10.0` (Ubuntu 24.04 package). Expected: `dotnet --version` prints `10.0.1…`.
- [ ] **Step 2: Scaffold** with `dotnet new sln -n EternitiesMap2`, `dotnet new classlib -o src/EternitiesMap.Core`, `dotnet new xunit -o tests/EternitiesMap.Core.Tests`, add both to the solution, add the project reference test→Core, delete template `Class1.cs`/`UnitTest1.cs`.
- [ ] **Step 3: Write failing tests** in `CoordTests.cs`:
  ```csharp
  [Fact] public void Visible_Has25Cells_AllWithinDistance3()
  { Assert.Equal(25, Coord.Visible.Count); Assert.All(Coord.Visible, c => Assert.True(c.Distance <= 3));
    Assert.Equal(25, Coord.Visible.Distinct().Count()); }
  [Fact] public void Visible_RowSizes_Are_1_3_5_7_5_3_1()
  { var sizes = Coord.Visible.GroupBy(c => c.Y).OrderByDescending(g => g.Key).Select(g => g.Count());
    Assert.Equal(new[]{1,3,5,7,5,3,1}, sizes); }
  [Fact] public void Visible_FirstIsTop_LastIsBottom()
  { Assert.Equal(new Coord(0,3), Coord.Visible[0]); Assert.Equal(new Coord(0,-3), Coord.Visible[^1]); }
  [Fact] public void Orthogonals_And_Diagonals_HaveExpectedDistance()
  { Assert.All(Coord.Orthogonals, c => Assert.Equal(1, c.Distance)); Assert.All(Coord.Diagonals, c => Assert.Equal(2, c.Distance));
    Assert.Equal(new Coord(0,1), Coord.Orthogonals[0]); }
  [Theory, InlineData(2,-1,1,1)] public void Subtracting_Target_MovesTargetToOrigin(int x,int y,int tx,int ty)
  { var t = new Coord(tx,ty); Assert.Equal(Coord.Origin, t - t);
    var p = new Coord(x,y); var q = new Coord(-1,2); Assert.Equal(p - q, (p - t) - (q - t)); } // offsets preserved
  ```
- [ ] **Step 4: Run** `dotnet test EternitiesMap2.sln` → FAIL (Coord not defined).
- [ ] **Step 5: Implement `Coord`** in `src/EternitiesMap.Core/Geometry/Coord.cs`; build `Visible` by iterating `y = 3..-3`, `x = -(3-|y|)..(3-|y|)`.
- [ ] **Step 6: Run** `dotnet test EternitiesMap2.sln` → PASS (5 tests).
- [ ] **Step 7: Commit** `git add -A EternitiesMap2.sln Directory.Build.props src tests .gitignore && git commit -m "Core: solution scaffold and map geometry"`

---

### Task 2: Randomness and planar deck

**Files:**
- Create: `src/EternitiesMap.Core/Randomness/IRandom.cs`, `src/EternitiesMap.Core/Randomness/SystemRandom.cs`, `src/EternitiesMap.Core/Cards/CardKind.cs`, `src/EternitiesMap.Core/Cards/CardDef.cs`, `src/EternitiesMap.Core/Cards/BehaviourDef.cs`, `src/EternitiesMap.Core/Deck/PlanarDeck.cs`
- Test: `tests/EternitiesMap.Core.Tests/TestSupport/ScriptedRandom.cs`, `tests/EternitiesMap.Core.Tests/TestSupport/TestCards.cs`, `tests/EternitiesMap.Core.Tests/Deck/PlanarDeckTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  namespace EternitiesMap.Core.Randomness;
  public interface IRandom { int NextInt(int maxExclusive); }          // uniform in [0, maxExclusive)
  public sealed class SystemRandom(int? seed = null) : IRandom;        // wraps System.Random

  namespace EternitiesMap.Core.Cards;
  public enum CardKind { Plane, Phenomenon }
  public sealed record BehaviourDef(string Type, IReadOnlyDictionary<string, string> Params);
  public sealed record CardDef(string Id /* "packId:cardId" */, string Name, CardKind Kind,
      string? CounterName, IReadOnlyList<BehaviourDef> Behaviours,
      string? ImagePath = null, string? ScryfallId = null) { public string PackId { get; } } // text before ':'

  namespace EternitiesMap.Core.Deck;
  public sealed class PlanarDeck {
      public PlanarDeck(IEnumerable<CardDef> cards);   // first = top
      public int Count { get; }
      public IReadOnlyList<CardDef> Cards { get; }     // index 0 = top
      public CardDef? Peek();
      public CardDef Draw();                           // throws InvalidOperationException when empty
      public void PutBottom(CardDef card);
      public void PutTop(CardDef card);
      public void Shuffle(IRandom random);             // Fisher–Yates
      public PlanarDeck Clone();
  }
  ```
- Test support produced: `ScriptedRandom(params int[] values)` returns values in order (each must be `< maxExclusive`, else throw); `TestCards.Plane(string id, string? counterName = null, params BehaviourDef[] b)`, `TestCards.Phenomenon(string id, params BehaviourDef[] b)`, `TestCards.B(string type, params (string key, string value)[] p)`; ids prefixed `"test:"`.

- [ ] **Step 1: Write failing tests** in `PlanarDeckTests.cs`:
  - `Draw_TakesTop_PutBottom_AppendsLast`: deck [a,b,c]; `Draw()==a`; `PutBottom(a)`; `Cards == [b,c,a]`.
  - `PutTop_MakesCardNextDraw`.
  - `Draw_Empty_Throws`.
  - `Shuffle_FisherYates_WithScriptedRandom_ProducesExpectedOrder`: deck [a,b,c,d], `ScriptedRandom(0,0,0)` (i=3→j=0 swap a,d; i=2→j=0 swap d,c; i=1→j=0 swap c,b) → `Cards == [b,c,d,a]`. Asserts the exact algorithm `for i=n-1..1: j=NextInt(i+1); swap(i,j)`.
  - `Shuffle_IsUniform_ChiSquare`: 3 cards, `SystemRandom(12345)`, 60 000 shuffles, count each of the 6 orderings, chi-square statistic `< 20.5` (df=5, p≈0.001).
  - `Clone_IsIndependent`.
- [ ] **Step 2: Run** `dotnet test --filter PlanarDeckTests` → FAIL.
- [ ] **Step 3: Implement** the types above. `CardDef.PackId` = substring before the first `:`.
- [ ] **Step 4: Run** `dotnet test --filter PlanarDeckTests` → PASS.
- [ ] **Step 5: Commit** `git commit -m "Core: cards, IRandom, planar deck with Fisher-Yates"` (add the files listed).

---

### Task 3: Game state, settings, events, pending, and the Game shell

**Files:**
- Create: `src/EternitiesMap.Core/GameSettings.cs`, `src/EternitiesMap.Core/State/GameState.cs`, `src/EternitiesMap.Core/State/Pending.cs`, `src/EternitiesMap.Core/Events/GameEvent.cs`, `src/EternitiesMap.Core/ActionResult.cs`, `src/EternitiesMap.Core/Settings/IPackSettings.cs`, `src/EternitiesMap.Core/Game.cs`
- Test: `tests/EternitiesMap.Core.Tests/TestSupport/GameFactory.cs`, `tests/EternitiesMap.Core.Tests/GameStartTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  namespace EternitiesMap.Core;
  public enum PhenomenonMode { Off, Classic, Official }
  public sealed record GameSettings {
      public bool CullDistantPlanes { get; init; } = true;
      public bool DistanceReset { get; init; }
      public bool PreTranslateReset { get; init; }
      public bool ResetOnReturn { get; init; } = true;
      public PhenomenonMode PhenomenonMode { get; init; } = PhenomenonMode.Classic;
      public int PhenomenonWalkChance { get; init; } = 0;       // percent 0..100
      public int PhenomenonHellrideChance { get; init; } = 25;  // percent 0..100
  }
  public interface IPackSettings { string? Get(string packId, string settingId); }  // Plan 2 implements; tests use a dictionary fake

  public sealed record ActionResult(bool Ok, string? Reason, IReadOnlyList<GameEvent> Events) {
      public static ActionResult Refused(string reason); }

  namespace EternitiesMap.Core.Events;
  public abstract record GameEvent;
  public sealed record PlaneRevealed(CardDef Card, Coord At) : GameEvent;
  public sealed record Planeswalked(IReadOnlyList<CardDef> To, bool Hellride) : GameEvent;
  public sealed record PhenomenonEncountered(CardDef Card) : GameEvent;
  public sealed record CountersChanged(CardDef Card, int From, int To) : GameEvent;
  public sealed record CountersReset(CardDef Card, string Reason) : GameEvent;
  public sealed record CardsReturned(IReadOnlyList<CardDef> Cards) : GameEvent;
  public sealed record DeckShuffled : GameEvent;
  public sealed record ForcedPlaneswalk(CardDef Source, string Message) : GameEvent;
  public sealed record Reminder(CardDef Source, string Text, bool MustAcknowledge) : GameEvent;
  public sealed record ChaosRolled(CardDef Card, bool Automated) : GameEvent;
  public sealed record TurnAdvanced(string Player, bool Extra) : GameEvent;
  public sealed record PlayerRemoved(string Player) : GameEvent;
  public sealed record UndoPerformed : GameEvent;

  namespace EternitiesMap.Core.State;
  public abstract record Pending;
  public sealed record ChoosingWalkTarget(IReadOnlyList<Coord> Targets, IReadOnlyList<Coord> HellrideTargets) : Pending;
  public sealed record AcknowledgePhenomenon(CardDef Phenomenon, IReadOnlyList<CardDef> Revealed) : Pending;  // choice "continue"
  public sealed record PickOne(CardDef Source, string Purpose, IReadOnlyList<CardDef> Options) : Pending;      // choice = card Id
  public sealed record RevealResolve(CardDef Source, IReadOnlyList<CardDef> Cards) : Pending;                 // choice "done"
  public sealed record ScryTop(CardDef Source, CardDef Card) : Pending;                                       // choice "top" | "bottom"

  public sealed class GameState {
      public PlanarDeck Deck { get; }
      public IReadOnlyDictionary<Coord, IReadOnlyList<CardDef>> Map { get; }   // usually 1 card per cell
      public IReadOnlyList<CardDef> Active { get; }                           // cards at Origin
      public IReadOnlyList<CardDef> PhenomenonPool { get; }                   // Classic mode
      public IReadOnlyList<CardDef> PersistentPhenomena { get; }
      public int GetCounters(CardDef card);
      public Pending? Pending { get; }
      public TurnTracker? Turns { get; }                                      // Task 10; null until then / when skipped
      public GameState Clone();                                               // deep copy (cards are immutable records)
  }

  public sealed class Game {
      public Game(IReadOnlyList<CardDef> cards, GameSettings settings, IRandom random,
                  BehaviourRegistry registry, IPackSettings packSettings, IReadOnlyList<string>? players = null);
      public GameState State { get; }
      public ActionResult Start();          // Task 4
  }
  ```
  `GameState` mutators are `internal` (engine only). `BehaviourRegistry` is a placeholder empty class in this task, filled in Task 6. `TurnTracker` is a placeholder in this task, filled in Task 10.
- Test support produced: `GameFactory.Create(IEnumerable<CardDef> cards, GameSettings? settings = null, IRandom? random = null, IReadOnlyList<string>? players = null, IDictionary<string,string>? packSettings = null)` — uses `BehaviourRegistry.CreateDefault()` once Task 6 exists; `random` defaults to `SystemRandom(1)`.

- [ ] **Step 1: Write failing test** `GameStartTests.Constructor_PlacesNothing_UntilStart`: new game from 6 planes → `State.Map` empty, `State.Deck.Count == 6`, `State.Pending == null`.
- [ ] **Step 2: Run** → FAIL. **Step 3: Implement** the types above (Game constructor puts planes into the deck, phenomena into the pool in Classic mode, into the deck in Official mode, nowhere in Off mode). Add test `Constructor_PhenomenaRouting_ByMode` (Theory over the three modes, assert pool/deck counts).
- [ ] **Step 4: Run** `dotnet test` → PASS. **Step 5: Commit** `"Core: game state, settings, events, pending"`.

---

### Task 4: Start, walking, hellriding, filling, culling, deck exhaustion

**Files:**
- Modify: `src/EternitiesMap.Core/Game.cs`
- Create: `src/EternitiesMap.Core/Engine/WalkEngine.cs` (internal; walking/fill/cull logic kept out of `Game.cs`)
- Test: `tests/EternitiesMap.Core.Tests/WalkTests.cs`

**Interfaces:**
- Produces on `Game`:
  ```csharp
  public ActionResult Start();
  public ActionResult BeginWalk();        // sets Pending = ChoosingWalkTarget
  public ActionResult CancelWalk();
  public ActionResult WalkTo(Coord target);
  public string? WalkBlockedReason { get; }   // null when BeginWalk is allowed
  ```
- Rules (spec §6.1, 1.x `PopulateBoard`/`TranslateBoard`/`CullBoard`):
  - `Start`: shuffle deck; draw to Origin (Official mode: a phenomenon drawn here goes to bottom, draw again, at most `Deck.Count` attempts); fill orthogonals in `Coord.Orthogonals` order; emit `DeckShuffled`, `PlaneRevealed`s.
  - Fill: each empty orthogonal gets `Deck.Draw()` if deck non-empty.
  - Targets: orthogonal cells that are occupied. Hellride targets: diagonals that are empty, only if `Deck.Count > 0`.
  - `WalkTo(t)` (no phenomenon path yet — Task 9 hooks in before step 2): (1) leave hooks (Task 7) and `PreTranslateReset` on Active; (2) if hellride, draw into `t`; (3) translate every card by `-t`; (4) fill; (5) if `DistanceReset`, reset counters of cards with Distance>3; (6) if `CullDistantPlanes`, return Distance>3 cards to the bottom in `Coord.Visible`-style order (Y desc, X asc), reset their counters if `ResetOnReturn`, emit `CardsReturned`, shuffle the deck and emit `DeckShuffled`; (7) clear `PersistentPhenomena`; (8) enter hooks (Task 7); (9) `Pending = null`; emit `Planeswalked`.
  - Refusals (exact reasons): `WalkTo` when Pending isn't `ChoosingWalkTarget` → "Start a planeswalk first"; target not in either list → "That plane can't be reached from here"; `BeginWalk` while another Pending → "Finish the current step first"; hellride requested with empty deck is impossible because it isn't a target; `WalkBlockedReason` = "No plane can be reached" when both lists are empty.

- [ ] **Step 1: Write failing tests** (`ScriptedRandom` or a seed; build expected positions from deck order):
  - `Start_PlacesActiveAndFourNeighbours`: 10 planes → `Map.Count == 5`, `Active.Count == 1`, `Deck.Count == 5`.
  - `BeginWalk_TargetsAreFourOrthogonals_AndFourDiagonals`.
  - `WalkTo_Orthogonal_MovesTargetToOrigin_AndRefills`: card that was at (1,0) is now `Active[0]`; old active is at (-1,0); map has the new active's 4 orthogonals filled.
  - `WalkTo_Hellride_DrawsIntoDiagonal_AndMovesThere`: `Planeswalked.Hellride == true`; the previous deck top is now `Active[0]`.
  - `Cull_ReturnsDistanceOver3_ToBottom_AndShuffles` (walk east 3 times with cull on; no card with Distance > 3 remains; deck count conserved: map+deck == total).
  - `CullOff_KeepsDistantPlanes`.
  - `DistanceReset_ResetsCountersBeyond3` (needs counters: set via internal test hook `GameTestAccess.SetCounters` — add `[assembly: InternalsVisibleTo("EternitiesMap.Core.Tests")]`).
  - `DeckExhaustion_HellrideNotOffered_FillLeavesEmpty_NoThrow`: 5 planes, cull off → after start deck is 0; `HellrideTargets` empty; walk east; cells stay empty; total cards conserved.
  - `DeckExhaustion_WalkBlockedReason_WhenNothingReachable`: 1 plane only → `WalkBlockedReason == "No plane can be reached"`.
  - `WalkTo_RefusedReasons` (the three exact strings above).
- [ ] **Step 2: Run** `dotnet test --filter WalkTests` → FAIL.
- [ ] **Step 3: Implement** `Start`, `BeginWalk`, `CancelWalk`, `WalkTo`, `WalkBlockedReason` in `Game` delegating to `WalkEngine`.
- [ ] **Step 4: Run** `dotnet test` → PASS. **Step 5: Commit** `"Core: start, walking, hellride, fill, cull"`.

---

### Task 5: Manual counters and reset settings

**Files:**
- Modify: `src/EternitiesMap.Core/Game.cs`, `src/EternitiesMap.Core/Engine/WalkEngine.cs`
- Test: `tests/EternitiesMap.Core.Tests/CounterTests.cs`

**Interfaces:**
- Produces: `public ActionResult AdjustCounter(string cardId, int delta);` — allowed for any card on the map; negative totals allowed (1.x allows); emits `CountersChanged`. Refused: card not on map → "That card isn't on the map"; while a Pending other than null → "Finish the current step first".
- Consumes: Task 4 walk steps (1), (5), (6).

- [ ] **Step 1: Failing tests:** `AdjustCounter_ChangesAndEmits`, `AdjustCounter_AllowsNegative`, `PreTranslateReset_ResetsLeavingPlane`, `ResetOnReturn_ResetsCulledCard`, `ResetOnReturnOff_KeepsCountersOfCulledCard` (counter survives a return-and-redraw), `AdjustCounter_RefusedOffMap`.
- [ ] **Step 2: Run** → FAIL. **Step 3: Implement.** **Step 4: Run** `dotnet test` → PASS. **Step 5: Commit** `"Core: counters and reset settings"`.

---

### Task 6: Behaviour framework and registry

**Files:**
- Create: `src/EternitiesMap.Core/Behaviours/IBehaviour.cs`, `src/EternitiesMap.Core/Behaviours/IBehaviourContext.cs`, `src/EternitiesMap.Core/Behaviours/BehaviourRegistry.cs`, `src/EternitiesMap.Core/Behaviours/BehaviourParams.cs`, `src/EternitiesMap.Core/Engine/BehaviourContext.cs` (internal implementation)
- Modify: `src/EternitiesMap.Core/Game.cs` (build behaviours per card at construction; throw `ArgumentException` naming card id and error if any `BehaviourDef` is invalid)
- Test: `tests/EternitiesMap.Core.Tests/Behaviours/RegistryTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  namespace EternitiesMap.Core.Behaviours;
  public interface IBehaviour {
      int RequiredDeckCards => 0;                       // for chaos refusal and phenomenon eligibility
      void OnChaos(IBehaviourContext ctx, CardDef self) { }
      void OnUpkeep(IBehaviourContext ctx, CardDef self) { }
      void OnEnterActive(IBehaviourContext ctx, CardDef self) { }
      void OnLeaveActive(IBehaviourContext ctx, CardDef self) { }
      void OnCounterChanged(IBehaviourContext ctx, CardDef self, int from, int to) { }
      bool OnEncounteredAsPhenomenon(IBehaviourContext ctx, CardDef self) => false; // true = it set its own Pending
      bool PersistsUntilPlaneswalk => false;
  }
  public interface IBehaviourContext {
      GameState State { get; }
      int GetCounters(CardDef card);
      void SetCounters(CardDef card, int value, string? resetReason = null); // emits CountersChanged or CountersReset
      void Emit(GameEvent e);
      void SetPending(Pending pending);
      string? ActivePlayer { get; }                     // null when tracker off
      string Format(string template, CardDef card);     // {card} {counters} {counterName} {player} ("the active player" if none)
      bool Setting(CardDef card, string valueOrRef);     // "true"/"false" or "setting:<id>" via IPackSettings for card.PackId
      int SettingInt(CardDef card, string valueOrRef);
      void RequestPlaneswalk();                          // sets Pending = ChoosingWalkTarget (same as BeginWalk)
  }
  public sealed class BehaviourRegistry {
      public static BehaviourRegistry CreateDefault();  // all types from Tasks 7–9
      public void Register(string type, Func<BehaviourParams, IBehaviour> factory);
      public bool TryCreate(BehaviourDef def, out IBehaviour? behaviour, out string? error);
      public IReadOnlyCollection<string> KnownTypes { get; }
  }
  public sealed class BehaviourParams {               // wraps BehaviourDef.Params; records errors instead of throwing
      public string Required(string key);
      public string Optional(string key, string fallback);
      public int RequiredInt(string key);              // literal whole numbers only
      public IReadOnlyList<string> Errors { get; }
  }
  ```
  Error strings produced by `TryCreate` (Plan 2 shows them in the start menu): unknown type → `Unknown behaviour "<type>"`; missing parameter → `Behaviour "<type>" needs parameter "<key>"`; non-integer where integer required → `Behaviour "<type>": "<key>" must be a whole number`.
  Parameters that may be a setting reference (`setting:<id>`) are read with `Required`/`Optional` as strings and resolved at use time via `ctx.Setting` / `ctx.SettingInt`.
  `IBehaviourContext.SetCounters` calls `OnCounterChanged` on the card's behaviours, so counters added by any behaviour or by `AdjustCounter` reach `thresholdPlaneswalk` the same way.

- [ ] **Step 1: Failing tests:** `TryCreate_UnknownType_ReturnsError` (exact string), `TryCreate_MissingParam_ReturnsError` (register a test type needing `amount`), `TryCreate_BadInt_ReturnsError`, `Game_InvalidBehaviour_ThrowsNamingCard`, `Context_Setting_ResolvesPackSettingReference` (fake `IPackSettings` with `("test","flag")="true"` → `Setting(card,"setting:flag") == true`), `Context_Format_ReplacesPlaceholders`.
- [ ] **Step 2: Run** → FAIL. **Step 3: Implement.** Remove the placeholder `BehaviourRegistry` from Task 3. **Step 4: Run** `dotnet test` → PASS. **Step 5: Commit** `"Core: behaviour framework and registry"`.

---

### Task 7: Counter and reminder behaviours; RollChaos and leave/enter hooks

**Files:**
- Create: `src/EternitiesMap.Core/Behaviours/Builtin/CounterOnChaos.cs`, `CounterOnUpkeep.cs`, `CounterOnEnter.cs`, `ThresholdPlaneswalk.cs`, `OnLeaveReset.cs`, `OnLeaveReminder.cs`, `ChaosReminder.cs` (all under `Behaviours/Builtin/`)
- Modify: `BehaviourRegistry.CreateDefault`, `Game.cs` (add `RollChaos`, `ChaosBlockedReason`), `Engine/WalkEngine.cs` (call `OnLeaveActive`/`OnEnterActive`), `AdjustCounter` (call `OnCounterChanged`)
- Test: `tests/EternitiesMap.Core.Tests/Behaviours/CounterBehaviourTests.cs`

**Interfaces:**
- Produces on `Game`: `public ActionResult RollChaos();` — runs `OnChaos` of every Active card's behaviours; if none set a Pending or emitted an event, emits `ChaosRolled(card, Automated:false)` per active card (UI zooms it); otherwise `ChaosRolled(card, true)`. `public string? ChaosBlockedReason { get; }` — "Finish the current step first" when Pending ≠ null; "The planar deck has too few cards for this chaos ability" when any active behaviour's `RequiredDeckCards > Deck.Count`.
- Behaviour types and params (spec §8.4):

  | type | params | effect |
  |---|---|---|
  | `counterOnChaos` | `amount` (int) | +amount on chaos |
  | `counterOnUpkeep` | `amount` (int), `message` (optional template) | +amount on upkeep (Task 10 calls `OnUpkeep`); if message, emit `Reminder(…, false)` after adding |
  | `counterOnEnter` | `amount` (int) | +amount when becoming active |
  | `thresholdPlaneswalk` | `count` (int or `setting:`), `resetAfter` (bool or `setting:`, default `"true"`) | `OnCounterChanged` reaching ≥ count: emit `ForcedPlaneswalk(self, "{card} has {counters} {counterName} — planeswalk now")` and `RequestPlaneswalk()`; `OnLeaveActive`: if counters ≥ count and resetAfter → reset to 0 |
  | `onLeaveReset` | `enabled` (bool or `setting:`, default `"true"`) | on leave, reset counters to 0 |
  | `onLeaveReminder` | `message` (template), `onlyIfCounters` (bool, default `"true"`), `resetAfter` (bool, default `"true"`) | on leave, if counters > 0 or !onlyIfCounters: emit `Reminder(text, MustAcknowledge: true)`; then reset if resetAfter |
  | `chaosReminder` | `message` (template) | on chaos emit `Reminder(text, false)` |

- [ ] **Step 1: Failing tests** (one per row, plus): `ThresholdPlaneswalk_UsesPackSetting_NotHardcoded10` (setting = 3, third counter forces walk — covers spec bug §11.6); `ThresholdPlaneswalk_ResetAfterWalk`; `OnLeaveReminder_MountKeraliaStyle_FiresOnRealCard` (template "{card} deals {counters} damage to each creature and planeswalker" → exact text; MustAcknowledge true — covers §11.4); `RollChaos_PlainPlane_EmitsNotAutomated`; `RollChaos_RefusedDuringPending`.
- [ ] **Step 2: Run** → FAIL. **Step 3: Implement.** **Step 4: Run** `dotnet test` → PASS. **Step 5: Commit** `"Core: counter and reminder behaviours, RollChaos"`.

---

### Task 8: Chaos reveal/scry/holodeck behaviours and `Choose`

**Files:**
- Create: `src/EternitiesMap.Core/Behaviours/Builtin/ChaosRevealResolve.cs`, `ChaosScryTop.cs`, `ChaosPlaneswalkThenChaos.cs`
- Modify: `BehaviourRegistry.CreateDefault`, `Game.cs` (add `Choose`)
- Test: `tests/EternitiesMap.Core.Tests/Behaviours/ChaosPickTests.cs`

**Interfaces:**
- Produces on `Game`: `public ActionResult Choose(string choiceId);` — valid choices per Pending (Task 3 comments). Refused: no Pending → "Nothing to choose right now"; invalid id → "That isn't one of the choices".
- Behaviours:
  - `chaosRevealResolve` (`count` int; `RequiredDeckCards = count`): draw `count` cards, `Pending = RevealResolve(self, cards)`; `"done"` → put them on the bottom in revealed order, Pending null. (1.x Pools of Becoming = 3, Fertile Lands = 1.)
  - `chaosScryTop` (`count` int, must be 1 in v1; `RequiredDeckCards = 1`): `Pending = ScryTop(self, Deck.Peek())` (card stays in deck); `"top"` → unchanged; `"bottom"` → move top card to bottom.
  - `chaosPlaneswalkThenChaos` (`message` template): emit `Reminder(text,false)`, `RequestPlaneswalk()`. (Holodeck — covers §11.5.)

- [ ] **Step 1: Failing tests:** `ChaosReveal_ThreeCards_DoneReturnsToBottomInOrder`; `ChaosReveal_RefusedWhenDeckTooSmall` (2 cards left, count 3: `Ok == false`, Reason == ChaosBlockedReason text, deck order unchanged — Review Focus 3); `ChaosScry_Bottom_MovesTopToBottom`; `ChaosScry_Top_KeepsOrder`; `Holodeck_SetsChoosingWalkTarget`; `Choose_InvalidId_Refused`.
- [ ] **Step 2: Run** → FAIL. **Step 3: Implement.** **Step 4: Run** `dotnet test` → PASS. **Step 5: Commit** `"Core: chaos reveal, scry, planeswalk-then-chaos; Choose"`.

---

### Task 9: Phenomena — classic and official modes, pick-to-top, merge, persist

**Files:**
- Create: `src/EternitiesMap.Core/Behaviours/Builtin/PersistUntilPlaneswalk.cs`, `PhenomenonPickToTop.cs`, `PhenomenonMergePlanes.cs`, `src/EternitiesMap.Core/Engine/PhenomenonEngine.cs`
- Modify: `Engine/WalkEngine.cs` (encounter check before walk step 2; resume after resolution), `GameState` (internal `WalkInProgress? { Coord Target; bool Hellride; CardDef? Phenomenon }`, included in `Clone`)
- Test: `tests/EternitiesMap.Core.Tests/PhenomenonTests.cs`

**Interfaces / rules (spec §6.3, 1.x `PhenomEvent`/`ResolvePhenom`):**
- **Classic:** on `WalkTo`, roll `random.NextInt(100) < chance` (walk or hellride chance). On success pick uniformly (`NextInt(eligible.Count)`) from pool cards whose behaviours' max `RequiredDeckCards ≤ Deck.Count` (covers §11.3); card stays in pool.
- **Official:** only a hellride draws for the destination: if the drawn card is a phenomenon → encounter it; after resolution put it on the bottom and draw again for the destination (repeat while phenomena come up, at most `Deck.Count` draws). If no plane turns up, the walk is abandoned: nothing moves, `Pending = null`, emit `Reminder(phenomenon, "No plane could be drawn — the planeswalk is cancelled", false)`. Fill: phenomenon drawn → bottom, draw again, at most `Deck.Count` attempts per cell.
- **Encounter:** store `WalkInProgress`, emit `PhenomenonEncountered`; if a behaviour's `OnEncounteredAsPhenomenon` returns true it has set the Pending; else `Pending = AcknowledgePhenomenon(card, [])`. `Choose("continue")` (or the behaviour's final choice) resumes the walk at step 2. After the walk completes, if any of the phenomenon's behaviours `PersistsUntilPlaneswalk`, add it to `PersistentPhenomena` (step 7 cleared the old ones first).
- `persistUntilPlaneswalk` (no params): sets `PersistsUntilPlaneswalk = true`.
- `phenomenonPickToTop` (`reveal` int, default 5; `RequiredDeckCards = reveal`): draw `reveal` → `Pending = PickOne(self, "Choose the plane to put on top of the planar deck", cards)`; choice → chosen on top, others to bottom in revealed order; resume walk (a hellride then draws the chosen card).
- `phenomenonMergePlanes` (no params; `RequiredDeckCards = 2`): draw two planes → `Pending = AcknowledgePhenomenon(self, [p1,p2])`; on `"continue"`: if the target is orthogonal, return its card to the bottom; place both planes at the target; complete the walk (both become `Active`).
- Mode `Off`: no encounters ever.

- [ ] **Step 1: Failing tests:**
  - `Classic_ChanceZero_NeverEncounters`; `Classic_Hellride_ScriptedRoll_EncountersAndKeepsInPool` (`ScriptedRandom` value 0 < 25).
  - `Classic_IneligibleWhenDeckTooSmall` (pick-to-top phenomenon, deck 3 → never chosen; covers §11.3).
  - `Official_Hellride_DrawsPhenomenon_EncountersThenPlaneTakesCell`.
  - `Official_FillSkipsPhenomena`.
  - `Official_AllPhenomenaDeck_Terminates` (Review Focus 5).
  - `PickToTop_ChosenBecomesHellrideDestination`.
  - `MergedPlanes_BothActive_AfterWalk`; `MergedPlanes_ChaosAndLeaveFireForBoth` (each active card has `counterOnChaos 1`; both get +1; walking away fires both leave hooks — Review Focus 2); `MergedPlanes_OrthogonalTarget_ExistingCardReturnedToBottom` (covers §11.8: total card count conserved).
  - `Persist_ShownUntilNextWalk`.
  - `Off_NoEncounters_PoolEmpty`.
- [ ] **Step 2: Run** → FAIL. **Step 3: Implement.** **Step 4: Run** `dotnet test` → PASS. **Step 5: Commit** `"Core: phenomena (classic, official), pick-to-top, merge, persist"`.

---

### Task 10: Turn tracker and upkeep

**Files:**
- Create: `src/EternitiesMap.Core/Turns/TurnTracker.cs` (replace placeholder)
- Modify: `Game.cs`
- Test: `tests/EternitiesMap.Core.Tests/TurnTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  namespace EternitiesMap.Core.Turns;
  public sealed class TurnTracker {
      public IReadOnlyList<string> Players { get; }
      public string Active { get; }
      public string? NextOverride { get; }      // set by ExtraTurn
      public TurnTracker Clone();
  }
  // on Game:
  public ActionResult NextTurn();                          // Active = NextOverride ?? player after Active; clear override; run OnUpkeep for every Active card; emit TurnAdvanced(player, Extra: override was used)
  public ActionResult ExtraTurn(string? player = null);    // default current Active; sets NextOverride
  public ActionResult SetActivePlayer(string player);      // no upkeep
  public ActionResult RemovePlayer(string player);         // if Active removed -> next turn starts at once (upkeep included), honoring NextOverride; clears NextOverride if it was them
  public string? NextTurnBlockedReason { get; }
  ```
  `Game` constructor: `players` null → `Turns == null`; else 2–12 distinct non-empty names, first = Active (UI handles "random first player" by ordering), else `ArgumentException`.
  Refusals: tracker off → "Turn tracking is off"; Pending ≠ null → "Finish the current step first"; unknown player → "No player named <name>"; removing the last remaining player → "Can't remove the last player".

- [ ] **Step 1: Failing tests:** `NextTurn_CyclesInOrder_WrapsAround`; `NextTurn_FiresUpkeep_OnAllActiveCards` (with `counterOnUpkeep 1` and message → Reminder text contains the active player's name); `ExtraTurn_SamePlayerAgain_ThenOrderResumesFromThem`; `ExtraTurn_OtherPlayer_ThenOrderResumesFromThem`; `SetActivePlayer_NoUpkeep`; `RemovePlayer_Active_NextBecomesActive`; `RemovePlayer_Last_Refused`; `NextTurn_TrackerOff_Refused`; `Constructor_RejectsOnePlayer_And13Players`.
- [ ] **Step 2: Run** → FAIL. **Step 3: Implement.** **Step 4: Run** `dotnet test` → PASS. **Step 5: Commit** `"Core: turn tracker and upkeep"`.

---

### Task 11: Undo

**Files:**
- Modify: `Game.cs` (snapshot stack), `GameState.Clone` completeness
- Test: `tests/EternitiesMap.Core.Tests/UndoTests.cs`

**Interfaces:**
- Produces: `public ActionResult Undo();`, `public string? UndoBlockedReason { get; }` ("Nothing to undo"). Every action that returns `Ok == true` and changed state pushes a `GameState.Clone()` taken *before* it ran; refused actions push nothing; stack capped at 20 (oldest dropped). `Undo` restores the snapshot and emits `UndoPerformed`. `Start` is not undoable (stack starts empty after Start).
- State equality helper for tests: `GameStateAssert.Equal(GameState a, GameState b)` in test support (deck order, map contents per coord, counters, pool, persistent, pending, turns, walk-in-progress).

- [ ] **Step 1: Failing tests:** `Undo_Walk_RestoresMapDeckCounters`; `Undo_NextTurn_RestoresActivePlayerAndUpkeepCounters`; `Undo_AfterPhenomenonPickWalk_RestoresExactState` (snapshot before `WalkTo`; WalkTo→PickOne→Choose; Undo once → equals state before `Choose`; Undo again → equals snapshot — Review Focus 4); `Undo_RefusedActionPushesNothing`; `Undo_DepthCappedAt20`; `Undo_Empty_Refused`.
- [ ] **Step 2: Run** → FAIL. **Step 3: Implement.** **Step 4: Run** `dotnet test` → PASS. **Step 5: Commit** `"Core: undo"`.

---

### Task 12: Continuous integration

**Files:**
- Create: `.github/workflows/ci.yml`

**Interfaces:** none.

- [ ] **Step 1: Write workflow:** trigger on `push` and `pull_request`; job `test` on `ubuntu-latest`: `actions/checkout@v4`, `actions/setup-dotnet@v4` with `dotnet-version: 10.0.x`, `dotnet test EternitiesMap2.sln --configuration Release`.
- [ ] **Step 2: Verify locally** `dotnet test EternitiesMap2.sln --configuration Release` → all tests PASS, 0 warnings.
- [ ] **Step 3: Commit and push**; check the run with `gh api repos/usulrasolas/PCEternitiesMap/actions/runs?branch=claude/elegant-bardeen-8k5a98 --jq '.workflow_runs[0].conclusion'` → `success`.
