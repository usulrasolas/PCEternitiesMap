# Eternities Map 2.0 — .NET 10 / Avalonia Rework

Status: implemented in the 2.0 rework (reference spec; kept in sync with the code) · Date: 2026-12-19

## 1. Intent

Eternities Map is a free, offline-capable fan app that runs the *Blind Eternities Map* Planechase variant on a TV or monitor so a table doesn't need a second table of cards. The current app (VB.NET WinForms, .NET Framework 4.7.2) works but:

- only renders correctly at 1920×1080 (25 hand-placed PictureBoxes on a fixed canvas);
- every card is a bare integer hard-wired in ~5 places (a 280-branch `CardImage` chain, `.resx`, `ReadyDeck` ranges, `PhenomInitalize`, magic flag numbers), and ~300 MB of images are compiled into the exe, so adding a set is painful and user mods are impossible;
- players get little feedback about what just happened or what the game expects next;
- the code is hard to change safely.

The owner's goals, in their words: *"rebase/rework to newest/widest supported .NET for future device/OS ports, fix resolution scaling issues, modular card loading so not baked in and future support user mods, clear [up the] main page."*

## 2. Goals, non-goals, anti-goals

**Goals (first release, "2.0")**
1. Port to **.NET 10 (LTS) + C# + Avalonia**; runs on Windows, macOS and Linux desktop.
2. **Game board scales** to any window size/aspect (720p → 4K, ultrawide, TV).
3. **Card packs**: every card set (official, fan, user mod) is a folder with `pack.json` + images, loaded at runtime. No card is referenced from code.
4. **Feedback**: toasts for every automatic event, a must-acknowledge dialog only where missing it matters, an event log, an always-visible status line saying what the game is waiting for, glowing legal targets, disabled controls that say why.
5. **Counters**: named, clearly displayed, large +/- controls, automated by card behaviours where possible.
6. **Player tracker**: turn order for 2–12 players, Next-turn button that fires upkeep triggers, extra-turn / set-active-player / remove-player overrides, undo.
7. **Feature parity** with today's app (every setting and every special card behaviour that works today), with the known bugs in §11 fixed rather than ported.
8. **Scryfall images**: packs may reference cards by Scryfall ID; the app downloads and caches those images.

**Non-goals for 2.0 (planned later)**
- Unfinished/disabled cards: Spatial Twining (full), Norn's Seedcore, Salivation/Digestion/Eradication Chamber, Past Blast, Steamflogger Workshop contraptions, Glacial Prison, bosses (Marit Lage, God-Pharaoh), Skylight Tower.
- Schemes, Vanguard, Challenge decks (different game modes).
- Mod scripting (option B) — the format must leave room for it (§8.5), but none is built.
- Mobile and browser builds — the architecture must not block them (§14), but none ships.
- Life totals or other per-player tracking beyond turn order.
- Deeper start-menu UX redesign (e.g. search/filtering or a custom deck builder): 2.0 moved to the Blind Eternities themed tabbed start menu (Game modes, Settings, Phenomena, Card sets, Players, Credits), with card-set checkboxes generated from packs.

**Anti-goals (would be failure even if it "works")**
- Any card id, name or image referenced in C# code.
- A mod able to execute code on the user's machine.
- The app needing the internet to start a game in release 2.0.
- Hard pixel layouts anywhere on the board screen.
- Losing a card or setting that works in 1.x.

## 3. Constraints

- License is **GPLv3**; all dependencies must be GPL-compatible (Avalonia: MIT ✓, CommunityToolkit.Mvvm: MIT ✓, xUnit: Apache-2.0 ✓).
- Fan project under the Wizards of the Coast Fan Content Policy: free, no monetisation.
- Must run offline after install (2.0). After the Scryfall downloader is proven (§9, phase 2), the promise becomes "offline after first run" and the README must say so.
- Developer audience is hobbyist; prefer plain, well-known patterns (MVVM, records, xUnit) over clever ones.

## 4. Approaches considered (decided with owner)

| Decision | Options | Chosen | Why |
|---|---|---|---|
| Runtime | .NET 10 LTS | .NET 10 | Newest LTS (Nov 2025 – Nov 2028). |
| Language | VB / C# | **C#** | No cross-platform .NET UI toolkit supports VB properly; ~2.5k lines of logic port nearly line-for-line. |
| UI toolkit | Avalonia / MAUI / Uno | **Avalonia** | Only option reaching Windows+Mac+Linux+mobile+browser from one codebase; layout-based scaling. MAUI lacks Linux; Uno heavier tooling. |
| Mod power | A data-only behaviour menu / B scripts / C DLL plugins | **A, B later if needed** | Safe, simple, validates at load; covers every special card today. |
| Images | A bundled / B Scryfall only / C both | **C** | Bundled images keep 2.0 offline; Scryfall-by-ID makes new official sets cheap. Owner: switch official packs to Scryfall-by-default once proven. |
| Migration | A side-by-side rebuild, engine first / B in-place stepwise | **A** | Nothing ported twice; rules tested before UI exists; old app stays playable until parity. |

## 5. Solution layout

New solution `EternitiesMap2.sln` at repo root, alongside the untouched VB project (removed at the end, §14).

```
src/
  EternitiesMap.Core/        net10.0 class library. Game rules. No UI, no file I/O.
  EternitiesMap.Packs/       net10.0 class library. pack.json loading, validation, image resolution, Scryfall cache.
  EternitiesMap.App/         Avalonia app: views, view-models (CommunityToolkit.Mvvm).
  EternitiesMap.Desktop/     Desktop host (entry point, publish profiles win-x64, osx-arm64, osx-x64, linux-x64).
tools/
  PackConverter/             One-time console tool: 1.x resources → packs.
packs/                       Built-in packs shipped with the app (one folder per pack).
tests/
  EternitiesMap.Core.Tests/
  EternitiesMap.Packs.Tests/
  EternitiesMap.App.Tests/   Avalonia.Headless UI smoke tests.
```

Dependency direction: `Desktop → App → (Core, Packs)`, `Packs → Core` (for card definition types). Core depends on nothing.

## 6. Game model (Core)

### 6.1 Coordinates and geometry

The current plane is always at the origin; walking translates the whole map (same as 1.x). A cell is `(x, y)` with y up. Distance is Manhattan: `d(x,y) = |x| + |y|`.

- **Visible cells**: all cells with `d ≤ 3`. Count: for `y = 3..−3` the row has `2(3−|y|)+1` cells → 1+3+5+7+5+3+1 = **25**, matching 1.x's 25 slots.
- **Orthogonal neighbours** (`d = 1`): the four walk targets. After every move, any empty orthogonal neighbour is filled from the planar deck (1.x `PopulateBoard`).
- **Hellride targets**: the four diagonals `(±1, ±1)` (`d = 2`), legal only if that cell is empty and the deck is non-empty. Walking there draws a card into it first.
- **Finite mode** (1.x "Finite Mode", setting `Infiniteplane = false`): after every move, cards with `d > 3` return to the bottom of the deck and the deck is shuffled. If that returned any cards, empty orthogonal neighbours are filled again, so a small deck never leaves a neighbour empty while it holds cards (1.x filled only before the cull).
- **Distance reset** setting: cards with `d > 3` have counters reset.

Proof that translation keeps the walked-to card at the origin: walking to target `t = (tx, ty)` applies `(x, y) → (x − tx, y − ty)` to every card; the target maps to `(0, 0)`. Every pairwise offset is unchanged (both points shift by the same vector), so the map's shape is preserved.

### 6.2 State

```csharp
record CardDef(string Id /* "pca:aretopolis" */, string Name, CardKind Kind /* Plane|Phenomenon */,
               string? CounterName, IReadOnlyList<BehaviourDef> Behaviours, ImageRef Image);

class GameState {
  List<CardDef> Deck;                                   // index 0 = top
  List<CardDef> PhenomenonPool;                         // Classic mode only (§6.3)
  Dictionary<Coord, List<PlacedCard>> Map;              // usually 1 card per cell; 2 after Spatial Merging
  Dictionary<string, int> Counters;                     // by card id; survives per settings
  List<CardDef> PersistentPhenomena;                    // shown until next planeswalk
  TurnTracker? Turns;                                   // null when tracker skipped
  Pending? Pending;                                     // what the game is waiting for (§7)
  GameSettings Settings;
}
```

All randomness goes through an injected `IRandom` so tests can seed it.

**Shuffle** is Fisher–Yates: for `i = n−1 … 1`, swap `deck[i]` with `deck[j]`, `j` uniform in `[0, i]`. Proof of uniformity: position `n−1` receives each of the `n` cards with probability `1/n`; conditional on that, the remaining `n−1` positions are filled by the same procedure on `n−1` cards; by induction every one of the `n!` orderings has probability `1/n · 1/(n−1) · … · 1 = 1/n!`.

### 6.3 Phenomena (owner decision: both models, setting)

Global setting **Phenomena**: `Off` / `Classic (random chance)` (default) / `Official (in the deck)` / `On the map` (issue #62).

- **Classic** = 1.x behaviour. Phenomena from enabled packs go into `PhenomenonPool`, never the deck. On each walk, roll the normal-walk chance (default 0 %) or the hellride chance (default 25 %); on success pick one uniformly from the *eligible* pool **with replacement** (it stays in the pool). Eligible = its behaviour's deck requirement is met (bug §11.3). The phenomenon is resolved at the destination, then the walk completes as in 1.x `StdPhenomEvent`.
- **Official** = phenomena are shuffled into the planar deck; the chance sliders are hidden. Per the *Eternities Map* article (builder to verify the exact wording at https://magic.wizards.com/en/articles/archive/feature/eternities-map-2010-07-19-0): a phenomenon drawn for the cell being walked into (hellride) is encountered and resolved, goes to the bottom of the deck, and a plane is drawn for that cell; a phenomenon drawn to fill any other cell goes to the bottom and is replaced. Finite-mode culling never sees phenomena because they're never left on the map.
- **On the map** (`OnMap`, issue #62) = phenomena are shuffled into the planar deck as in Official, and a phenomenon drawn for the origin at the start goes to the bottom and is redrawn, but filling places phenomena on the map face up like planes, so players can see them coming and choose to walk into them. Walking into a cell holding a phenomenon (orthogonally), or a hellride draw that turns one up, encounters it with the normal flows; while it resolves it is held out (neither on the map nor in the deck). Afterwards it goes to the bottom of the deck and the top card takes its cell, through the same redraw chain as Official: a further phenomenon is encountered in turn, the chain is bounded by the deck size, and if no plane can be drawn the cell stays empty, the players stay on their current plane and a `Reminder` says "No plane could be drawn — the planeswalk is cancelled". A phenomenon is therefore never active (chaos and upkeep never run it); culling returns phenomena on the map to the deck like planes.
- Persistent phenomena (`persistUntilPlaneswalk`) behave the same in every mode.

### 6.4 Actions and events

The UI never mutates state. It calls actions on a `Game` object:

`NewGame(packs, options, players?)`, `BeginWalk()`, `CancelWalk()`, `WalkTo(Coord)`, `RollChaos()`, `Choose(choiceId)`, `AdjustCounter(cardId, delta)`, `NextTurn()`, `ExtraTurn(player?)`, `SetActivePlayer(player)`, `RemovePlayer(player)`, `Undo()`.

Each action returns a list of `GameEvent` records (e.g. `PlaneRevealed`, `Planeswalked(To, Hellride)`, `PhenomenonEncountered`, `CountersChanged`, `CountersReset`, `CardsReturned`, `ForcedPlaneswalk`, `Reminder(Source, Text, MustAcknowledge)`, `TurnAdvanced(Player, Extra)`; the full list of implemented event types is in the engine notes below). The UI turns events into toasts/dialogs and appends them to the log. Invalid actions (e.g. `WalkTo` a non-target) are rejected with a reason string, which the UI shows on disabled controls.

**Undo** (my call): before each action the engine pushes a snapshot of `GameState` (small: ≤ ~300 cards); `Undo()` pops it. Depth 20. The owner asked for undo of Next turn; making it general costs nothing extra and helps with misclicks. Undo of a Scryfall download or settings change is not undo's job.

## 7. Interaction flow

A single `Pending` value says what the game waits for; the status line text and the set of glowing targets are derived from it, never tracked separately.

| Pending | Status line | Glowing / enabled |
|---|---|---|
| `None` (idle) | "<player>'s turn — Planeswalk, roll Chaos, or Next turn (tap a card to see it larger)"; tracker off: "Planeswalk or roll Chaos (tap a card to see it larger)" | Walk, Chaos, Next turn (tracker on), counters, tap any card to zoom |
| `ChoosingWalkTarget` | "Planeswalk: tap a glowing plane (diagonals = hellride)"; with no hellride targets: "Planeswalk: tap a glowing plane" | the legal targets only; Cancel |
| `AcknowledgePhenomenon` | "Phenomenon: *name* — resolve it, then tap Continue"; merge: "*name*: both planes will be active — tap Continue" | Continue |
| `PickOne(cards, purpose)` | e.g. "Interplanar Tunnel: Choose the plane to put on top of the planar deck" | the offered cards |
| `RevealResolve(cards)` | e.g. "Pools of Becoming: resolve all 3 chaos abilities in any order, then tap Done"; one card: "…: resolve the revealed card's chaos ability, then tap Done" | Done |
| `ScryTop(card)` | "Stairs to Infinity: keep *card* on top or put it on the bottom?" | Top / Bottom buttons |

Merged planes are not a `Pending`: `State.Active.Count == 2` (a merge being acknowledged is `AcknowledgePhenomenon` with `Revealed` set).
A `Reminder` is a `GameEvent`, not a `Pending`: when `MustAcknowledge` is true (e.g. Mount Keralia damage) the UI shows a blocking dialog with OK; the status line keeps showing the current `Pending`/idle state.

Every pending state that the player can back out of has a visible Cancel. 1.x's Yes/No `MsgBox` confirmations become explicit buttons with the outcome on them ("Put on bottom", "Keep on top").

### Engine notes (Plan 1)

How the Plan 1 engine realises the table above:

- **Must-acknowledge reminders** are a `Reminder` event with `MustAcknowledge = true`. The UI shows the blocking dialog; the engine holds no `Pending` for it.
- **Merged planes** are not a `Pending`: they are simply `State.Active.Count == 2`. Chaos on merged planes runs each card in order; when one sets a `Pending`, the rest wait until it resolves (a completed planeswalk drops them).
- **Events** as implemented (`GameEvent` subtypes): `PlaneRevealed`, `Planeswalked(To, Hellride)`, `PhenomenonEncountered`, `CountersChanged`, `CountersReset`, `CardsReturned`, `DeckShuffled`, `DeckEmptied`, `ForcedPlaneswalk`, `Reminder(Source, Text, MustAcknowledge)`, `ChaosRolled(Card, Automated)`, `TurnAdvanced(Player, Extra)`, `PlayerRemoved`, `ExtraTurnGranted`, `ActivePlayerSet`, `CardMovedInDeck(Card, ToTop)`, `WalkCancelled`, `UndoPerformed(Description)`.
- **A hellride** is reported as `Planeswalked` with `Hellride = true`.
- **The UI re-reads `Game.State` after every action** (including undo); it must not cache sub-objects such as `State.Turns`, which undo may replace with a new instance.

## 8. Card packs

### 8.1 Locations

- Built-in packs: `<app dir>/packs/<packId>/`.
- User packs/mods: the OS user-data folder, `…/EternitiesMap/packs/<packId>/` (`%APPDATA%` on Windows, `~/Library/Application Support` on macOS, `~/.local/share` on Linux). The start menu has an "Open mods folder" button.
- A user pack with the same `id` as a built-in pack **replaces it whole**, even when none of its cards load; the pack then carries a warning that names the built-in it replaced. (My call: simplest rule, no merge semantics to validate.) The start menu labels it "overridden by user pack". Card-by-card merging can be added in a later `formatVersion` if modders ask.

### 8.2 `pack.json`

```json
{
  "formatVersion": 1,
  "id": "pca",
  "name": "Planechase Anthology",
  "description": "Official set",
  "defaultEnabled": true,
  "options": [
    { "id": "ixalanGame", "label": "Ixalan, the Binding Isle (Explorers of Ixalan game)", "default": false }
  ],
  "cards": [
    {
      "id": "aretopolis",
      "name": "Aretopolis",
      "kind": "plane",
      "image": "images/aretopolis.jpg",
      "scryfallId": "b6e4…",
      "counterName": "scroll",
      "behaviours": [
        { "type": "counterOnUpkeep", "amount": 1 },
        { "type": "counterOnChaos", "amount": 1 },
        { "type": "thresholdPlaneswalk", "count": "setting:aretopolisMax", "resetAfter": "setting:aretopolisReset" }
      ]
    },
    { "id": "chaotic-aether", "name": "Chaotic Aether", "kind": "phenomenon",
      "image": "images/chaotic-aether.jpg", "behaviours": [ { "type": "persistUntilPlaneswalk" } ] },
    { "id": "ixalan-binding-isle", "name": "Ixalan, the Binding Isle", "kind": "plane",
      "image": "images/ixalan-binding-isle.png", "requiresOption": "ixalanGame" }
  ]
}
```

Rules:
- Card ids are unique within a pack; globally a card is `packId:cardId`.
- `settings` (optional, top level): card-specific settings a pack declares, e.g. `{ "id": "aretopolisMax", "label": "Maximum scroll counters on Aretopolis", "type": "int", "default": 10, "min": 1, "max": 99 }` or `type: "bool"`. The start menu generates controls from them under the pack's entry; behaviours reference them as `"setting:<id>"` (resolved within the same pack). This keeps card names out of C# and lets mods add settings. (Builder-check item, my call.) The 1.x Aretopolis max/reset and Naar Isle reset settings move into the `pca` pack this way; only card-independent settings (finite mode, distance reset, pre-translate reset, reset on return, phenomenon mode and chances §6.3) remain global.
- `image` and/or `scryfallId` — at least one required.
- `options[].parent` (optional): id of another option in the same pack; a child option is off whenever an ancestor or the pack itself is off, and its checkbox is disabled in the Card sets UI while preserving its saved value. Unknown parents, self-parents and cycles produce a pack warning and are ignored.
- Every pack also gets the standard kind toggles `includePlanes` ("Include planes") and `includePhenomena` ("Include phenomena"), both default on, synthesized by the loader when the pack does not declare them. Their ids are reserved for kind filtering: a pack that declares one with a different label/default/parent gets the canonical toggle plus a pack warning. Cards of each kind are included only when the pack and that kind toggle (and any `requiresOption` chain) are on.
- `requiresOption`: card is included only if that pack option is on. Replaces 1.x's hard-coded ExpPC2019ixgame/throne/workshop/commander toggles.
- `status: "unsupported"` excludes a card (used for the not-yet-implemented cards so they stay in the data).
- Unknown behaviour `type`, bad parameters, missing image file, duplicate id → the **card** is skipped and the pack shows a warning in the start menu; a malformed `pack.json` skips the **pack**. Never a crash.
- `formatVersion` lets the format evolve; the loader rejects versions newer than it knows with a clear message.
- A folder skipped as a pack says why in the start menu when it looks like a mistake: a wrongly cased `pack.json`, a pack one level too deep, or `:` / `\\` in the folder name. Symbolic links and junctions are never followed; cloud-sync placeholders, which Windows also marks as reparse points, are ordinary files.
- **Image orientation**: plane cards are landscape. A portrait image is rotated 90° clockwise for display whether it comes from the pack or from Scryfall (Scryfall stores Planechase cards on their side), so packs treat their own images exactly as Scryfall treats its.

### 8.3 Start menu changes

The "Card Sets" tab is generated: one checkbox per pack, with its options indented under it, warnings shown inline. Enabled packs/options and all settings are saved to a `settings.json` in the user-data folder (1.x forgets settings on exit — my call to persist them).

### 8.4 Behaviour menu (2.0)

Each behaviour is a C# class in Core implementing a small interface (`OnChaos`, `OnUpkeep`, `OnEnterActive`, `OnLeaveActive`, `OnCounterChanged`, `OnDrawnAsPhenomenon`). Parameters come from JSON; values written `"setting:<name>"` read a pack-scoped setting declared by the same pack (see §8.2), not a global setting.

| Behaviour | Parameters | Replaces 1.x |
|---|---|---|
| `counterOnChaos` | amount | (new automation) |
| `counterOnUpkeep` | amount, `message` template e.g. "{card}: {counters} {counterName} — deals {counters} damage to {player}" | (new; e.g. Naar Isle, Mount Keralia) |
| `counterOnEnter` | amount, optional `message` template (Reminder after adding) | (new; e.g. Aretopolis) |
| `thresholdPlaneswalk` | count, resetAfter | flag 5 Aretopolis (max/reset settings) |
| `onLeaveReset` | enabled (true/false or `setting:…`, default true) | flag 6 Naar Isle reset |
| `onLeaveReminder` | message template, `onlyIfCounters`, `resetAfter` | flag 7 Mount Keralia damage |
| `chaosReminder` | message template | flag 5 Aretopolis chaos reminder |
| `chaosRevealResolve` | count | flag 9 Pools of Becoming (3), flag 257 Fertile Lands of Saulvinia (1) |
| `chaosScryTop` | count (1) | flag 11 Stairs to Infinity |
| `chaosPlaneswalkThenChaos` | message | Holodeck (flag 101/event 118) |
| `phenomenonPickToTop` | reveal (5): reveals until that many **planes** are found; phenomena met on the way go to the bottom, and only planes are offered | Interplanar Tunnel (26) |
| `phenomenonMergePlanes` | — | Spatial Merging (64) |
| `persistUntilPlaneswalk` | — | `PersistPhenomDisplay` list (9, 97, 98, 108, 172, 208, 220) |
| *(none, kind = phenomenon)* | — | standard phenomenon: show, acknowledge, planeswalk |
| *(none, kind = plane)* | — | plain plane; chaos button just zooms the card |

The converter (§10) also audits the pca and moc card text for upkeep/chaos/enter counter wording and adds the matching `counterOn*` behaviour — 1.x never automated these. Fan-set cards (Multiverse Expansion, Geekchase, etc.) keep manual counters; their images were not text-audited.

### 8.5 Room for scripting later

Behaviour entries are `{ "type": …, ...params }`. A future `"type": "script", "file": "x.lua"` can be added as one more behaviour class without changing existing packs. No other provision is made now.

## 9. Card images

Resolution order (my call, so the downloader actually gets exercised before phase 2):
- Setting **off**: local `image` → placeholder (card back + card name text).
- Setting **on**: cached Scryfall image → download (if `scryfallId`) → local `image` → placeholder.

- **Phase 1 (2.0)**: built-in official packs ship their current scans **and** carry `scryfallId`. Setting "Use Scryfall images when available" defaults **off**. When on, missing/preferred images are fetched from the Scryfall API (`/cards/{id}`, `image_uris.large`), cached in user-data `cache/scryfall/<id>.jpg`, at ≤ 10 requests/second, with a generic User-Agent, and a progress bar + per-card failure count in the start menu. Failures fall back to the local image or placeholder; never block a game.
- **Phase 2 (after proven, separate release)**: the setting defaults **on**, official packs drop bundled images, release download shrinks from ~300 MB to a few MB, README changes to "no internet needed after first run". Fan/mod packs always carry their own images.
- **Politeness and limits** (2.0.1): downloading is offered only while the setting is on. A 429 ends the run at once and nothing is requested again until Scryfall's `Retry-After` has passed (capped at 15 minutes; 60 seconds when it names none), across runs. Server errors (5xx) count as unreachable, and five in a row end the run. A failed save ends the run. Ids Scryfall refuses for good are not asked for again in the same process, and twenty refusals in a row end the run. The cache is trimmed to 512 MB after a download, oldest first, and the start menu can clear it.

## 10. PackConverter (one-time tool)

Reads the 1.x `Resources/` tree and the 1.x code's id ranges/flags (encoded as a table in the tool, not parsed from VB) and writes `packs/<packId>/pack.json` + images with readable filenames.

- Pack split mirrors 1.x checkboxes: `pca` (1–86), `moc` (254–278), `amonkhet-me` (87–91), `fiora-me` (92–96), `ixalan` (97–110), `geekchase` (111–140), `pc2019` (141–183), `pc2017` (184–223), `ixalan-me` (224–227), `kaladesh-me` (228–232), `extras-me` (233–239), `phenomena-me` (240–243), `tarkir-me` (244–248), `theros-me` (249–253).
- Card names and Scryfall ids: built as a reviewed mapping table (1.x number → set code + collector number → Scryfall id/name) using Scryfall set data. Non-Scryfall sets (Geekchase, Multiverse Expansion) get names typed from the card images.
- Cards 1.x deals as ordinary planes today (including option-gated ones like Steamflogger Workshop, Throne Room of Paliano, Skylight Tower, Ixalan the Binding Isle) ship as plain planes behind their `requiresOption`, so nothing playable is lost; their automation comes later. Only cards 1.x itself disables (Norn's Seedcore, Past Blast, the three Chambers, Glacial Prison, and Your God-Pharaoh Has Returned — the 7 cards recorded in `tools/PackConverter/reviewed-unsupported.json`) get `status: "unsupported"` — my call, following the "lose nothing" anti-goal.
- Output check: the tool fails unless every 1.x card id 1–278 is either in exactly one pack or listed as deliberately excluded (`c0` is the card back, not a card). A test enforces this.

## 11. 1.x bugs to fix (not port)

Found while reading the code; the new engine's tests cover each.

1. `If Deckstate = 1 Or 2 Then` (Shuffle, PopulateBoard) and `If CardStack(...) = 3 Or 2` (ReturnCard) are always true in VB (`(a = 1) Or 2` is non-zero), so those guards never guard.
2. Shuffle is a rejection-sampling scheme over rounded `Rnd() * n`; the end values have half the weight of the middle ones, so it is biased. Replaced by Fisher–Yates (§6.2).
3. `PickRandomPhenom` compares the random **index** to 26/64 instead of the **card id**, and its second branch (`Deckcounter < 2`) is unreachable, so the "don't draw Interplanar Tunnel / Spatial Merging when the deck is too small" guard never works. New rule: a phenomenon whose behaviour needs N cards is only eligible if the deck has ≥ N.
4. Mount Keralia's flag is set on card 0, which is the card back image; the real Mount Keralia never gets its damage reminder.
5. Holodeck's chaos handler checks flag 101, which is never assigned, so Holodeck chaos never fires.
6. Aretopolis's forced-planeswalk check is hard-coded `> 9` instead of using the "maximum scroll counters" setting.
7. With Multiverse phenomena off, the code clears flags of Ixalan cards 97–101 instead of 240–243.
8. Spatial Merging at distance 1 runs its draw/place inside the all-cards loop (up to 278 times).
9. README says the hellride phenomenon chance defaults to 50 %; code defaults to 25 %. 2.0 uses 25 % and fixes the README.

## 12. Game board screen

```
┌────────────────────────────────────────────────────────────────────┐
│ ▶ Alex   Sam   Jo   Priya              [Next turn] [Extra] [Undo]  │  player strip (hidden if no tracker)
├────────────────────────────────────────────────────────────────────┤
│ Planeswalk: tap a glowing plane (diagonals = hellride)   [Cancel]  │  status line
├───────────┬──────────────────────────────────────────┬─────────────┤
│           │                 ▢                        │ [Planeswalk]│
│ Persistent│              ▢  ▢  ▢                     │ [Chaos]     │
│ phenomena │           ▢  ◆  ▣  ◆  ▢                  │             │
│ (if any)  │        ▢  ▢  ▣  ■  ▣  ▢  ▢               │  Counters   │
│           │           ▢  ◆  ▣  ◆  ▢                  │  scroll: 7  │
│           │              ▢  ▢  ▢                     │  [ − ] [ + ]│
│           │                 ▢                        │ [Log] [Menu]│
└───────────┴──────────────────────────────────────────┴─────────────┘
 ■ current plane   ▣ walk target (glow)   ◆ hellride target (glow)
                                       toasts stack in the bottom-right corner
```

- **Scaling**: the diamond is a 7×7 grid with cell aspect = plane-card aspect `r = 88/63 ≈ 1.397` (landscape) and gap fraction `k = 0.04` (gap = k × cell width horizontally and k × cell height vertically, so 7w + 6kw across). Given the board area `W × H` inside the outer margin and panels/top bars, cell width `w = min(W, r·H) / (7 + 6k)` and height `h = w/r`; the grid is centred. UI sizes scale with `windowHeight / 1080`, while card text scales with the cell height (`h / 143`). Side panels collapse into a bottom bar when the window is narrower than it is tall.
- **Cards**: counter badge on the card shows "7 scroll" (`counterName` or "counters"); tap a card to zoom it (full-screen overlay, counters editable there); a merged cell shows both cards side-by-side, split.
- **Toasts**: 4–6 s, max 3 stacked, each also written to the Log panel (scrollable, newest first, cleared on New Game).
- **Zoom & pan**: `BoardViewport` supports pointer-anchored mouse-wheel/pinch zoom, drag pan, keyboard zoom (`+` / `-`) and pan (arrows while zoomed in), clipped board bounds, and a Reset view control/shortcut (issue `#68`).
- **Counter controls**: counter controls in the side panel and zoom overlay are shown only for cards that declare a counter (`CardDef.UsesCounters`) or currently hold counters (issue `#69`).
- **Disabled controls** show their reason as a tooltip (and on tap on touch screens).
- Look: dark theme, high contrast for a TV across the room; minimum touch target 48 px at 1080p-equivalent and never below 40 px. The start menu and error card scale as a whole above 1920×1080. Exact colours/visual style left to the builder.
- **Keyboard and assistive technology**: the shortcut table and the rules (no auto-repeat on action keys, nothing reachable behind an overlay, spoken card state) are in `docs/design-guide.md`.

## 13. Player tracker

- Start menu **Players** tab (not a separate New Game dialog): optional list of player names (2–12), reorderable with Up/Down buttons, "Random first player". Leaving the list empty disables tracker features and the board works like 1.x (manual counters).
- **Game start**: the starting plane is face up before turn 1, so the first player's turn starts at once: `TurnAdvanced` for them, then `OnUpkeep` of the starting plane. Without a tracker no upkeep runs.
- **Next turn**: advances to the next player, then fires `OnUpkeep` behaviours of the active plane(s) (merged planes: both), producing toasts.
- **Extra turn**: the chosen player (default current) takes the next turn; then order resumes from them.
- **Set active player**: tap a name → becomes active (no upkeep fired; it's a correction).
- **Remove player**: removes from order; if it was their turn, the next player becomes active and their turn (including upkeep) starts at once.
- **Undo** (§6.4) reverses any of these.

## 14. Platforms, build and release

- 2.0 publishes self-contained builds for win-x64, osx-arm64, osx-x64, linux-x64 as **zip archives only**, each with `packs/`, `LICENSE`, `THIRD-PARTY-NOTICES.txt` and `OFL.txt`.
- Mobile/browser later: Core and Packs stay free of direct file-system and threading assumptions — packs are read through an `IPackSource` interface (desktop implementation = folders), images through `IImageStore`. No other porting work now.
- CI: a GitHub Actions workflow runs `tools/contrast.py` and all tests on Linux, Windows and macOS for pull requests and for pushes to `master` and tags, and publishes each of the four targets on its native OS/architecture (`win-x64` on Windows, `osx-arm64` on macOS, `osx-x64` on `macos-26-intel`, `linux-x64` on Linux; macOS binaries are ad-hoc signed), verifies the publish layout, smoke-tests `--version`, starts the published app and requires it to stay up for 15 seconds without a crash report, uploads zipped artifacts and creates a checksummed GitHub release for `v*` tags. A published release is never overwritten (only a draft may be refilled). Pushes run CI on `master` and tags; other branches are covered by their pull request.
- The VB project, `EternitiesMap.sln` and `EternitiesMap/Resources/` are deleted only after the parity checklist (every 1.x setting and special card verified in 2.0) is ticked. Converter-produced packs reuse the same image bytes, so git stores no duplicate blobs.

## 15. Testing

- **Core**: both phenomenon modes (classic chance with seeded RNG and replacement; official in-deck encounter/replace),
  geometry (25 visible cells; walk targets; hellride legality; translation; finite-mode cull), Fisher–Yates with seeded RNG plus a chi-square smoke test, every behaviour, every bug in §11, turn tracker and undo.
- **Packs**: valid/invalid pack fixtures, overrides, option filtering, image resolution order, Scryfall client against a fake HTTP handler (no network in tests).
- **Converter**: all 278 ids accounted for.
- **App**: Avalonia.Headless layout tests cover 1280×720, 1920×1080, 3840×2160, 2560×1080, 3440×1440, 800×600, 1080×1920 and 768×1366 and assert all 25 cells are inside the window and non-overlapping; screenshot tests render the current views at 1280×720, 1920×1080, 3840×2160 and portrait 1080×1920; one test per Pending state asserts the status line and enabled controls.

## 16. Delivery order

1. Core + tests (geometry, deck, walking, settings, turns, undo).
2. Pack format + loader + converter → built-in packs; behaviours + tests.
3. Avalonia board, start menu, toasts/log/status, tracker.
4. Scryfall downloader (off by default).
5. Parity checklist, README update, remove VB project → release 2.0.
6. Later: Scryfall on by default (phase 2), unfinished cards, other game modes, scripting if needed, mobile/browser.

## 17. Left to the builder

Visual styling; exact toast timings; MVVM file organisation; the Scryfall mapping table contents (verified against images); exact wording of status lines and reminders beyond the examples; CI details.
