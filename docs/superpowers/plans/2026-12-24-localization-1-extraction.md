# Localization PR 1 (String Extraction) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Every player-facing interface string comes from a `.resx` file, with no visible change to the English app.

**Architecture:** One neutral resource file per project that emits player text (App, Core, Packs), each with an MSBuild-generated strongly typed class. Logic that compared English text is changed to compare ids, flags or enums first. A `language` setting picks `CurrentUICulture` at start-up.

**Tech Stack:** .NET 10, C#, Avalonia 12.2.2, `.resx`, xUnit, Avalonia.Headless.

**Spec:** `docs/superpowers/specs/2026-12-24-localization-design.md`

## Global Constraints
- English text stays byte-identical. Existing tests that assert English pass with their assertions unchanged.
- `TreatWarningsAsErrors` is on; `EternitiesMap.Core` references no other project.
- Set only UI culture. Parsing, saved files, logs and timestamps stay `InvariantCulture`.
- English on purpose (do not extract): error cards and `ErrorCardView`, error-notice *details* text (`StandIns.Details`, the major-logic strings, the start-up notice texts in `App.axaml.cs`, `CrashReporter`'s fallback details), crash reports, app log, pack-author warnings and load failures, `ManifestReader`/behaviour-parameter errors, `StartupFailure`, the GitHub report link, exception messages no player sees.
- Keys are `Area_Name` (`Board_Chaos`, `Event_PlaneswalkedTo`). Placeholders are numbered `{0}`, `{1}`.
- No sentence is assembled from translated fragments.
- No card names or ids in `src/`.
- `Strings`, `CoreStrings`, `PackStrings` are public (XAML `x:Static` needs it).

## Review Focus
1. `settings.json` `language` is unknown, malformed or not a string → English, the app starts; only a non-string adds the existing "Some settings were reset" warning.
2. A player name containing braces (`{0}`, `{x}`) → shown literally, no `FormatException`.
3. Developer or CI machine with a non-English OS language → all tests still pass.
4. Text produced on a background thread (the Scryfall download) → same language as the UI.
5. A card whose `counterName` is literally `counter` or `counters` → treated as unnamed, as today.

## File Structure
| File | Responsibility |
|---|---|
| `src/EternitiesMap.App/Strings/Strings.resx` | UI text |
| `src/EternitiesMap.Core/Strings/CoreStrings.resx` | refusal reasons, prompts, reminders built by the engine |
| `src/EternitiesMap.Packs/Strings/PackStrings.resx` | deck, settings and download messages |
| `src/EternitiesMap.App/Presentation/Plural.cs` | plural choice |
| `src/EternitiesMap.App/Services/UiLanguage.cs` | resolve and apply the UI culture |
| `tests/EternitiesMap.App.Tests/Localization/` | resource and XAML guard tests |

---

### Task 1: Resource infrastructure and test culture pin

**Files:** Create the three `.resx` files, `Presentation/Plural.cs`, `tests/EternitiesMap.App.Tests/Localization/{ResourceFilesTests,PluralTests}.cs`, and a `TestCulture.cs` in each of the three test projects. Modify the three `src` `.csproj` files.

**Interfaces — Produces:**
- `EternitiesMap.App.Strings`, `EternitiesMap.Core.CoreStrings`, `EternitiesMap.Packs.PackStrings`
- `Plural.Format(int n, string one, string other, params object[] args) : string` — picks `one` when `n == 1`, or `n <= 1` if the UI language is `fr`; `{0}` is `n`, extra args start at `{1}`.

- [ ] **Step 1:** Write `PluralTests` with `CurrentUICulture` set and restored: `(1,"en")→one`, `(0,"en")→other`, `(0,"fr")→one`, `(2,"fr")→other`.
- [ ] **Step 2:** Write `ResourceFilesTests.EveryTranslationMatchesEnglish`: for every `*.resx` family under `src/*/Strings/`, each sibling `*.<lang>.resx` has the same key set and, per key, the same set of `{n}` placeholders; values are non-empty; every English value passes `CompositeFormat.Parse`. Put the comparison in a helper and test it against an inline bad pair (missing key, missing `{1}`) so it is proven before any translation exists.
- [ ] **Step 3:** Run `dotnet test tests/EternitiesMap.App.Tests --filter FullyQualifiedName~Localization`. Expected: build failure (no `Plural`).
- [ ] **Step 4:** Add the resources. Each csproj entry (adjust namespace and class name):

```xml
<EmbeddedResource Update="Strings\Strings.resx">
  <Generator>MSBuild:Compile</Generator>
  <StronglyTypedLanguage>CSharp</StronglyTypedLanguage>
  <StronglyTypedNamespace>EternitiesMap.App</StronglyTypedNamespace>
  <StronglyTypedClassName>Strings</StronglyTypedClassName>
  <StronglyTypedFileName>$(IntermediateOutputPath)Strings.g.cs</StronglyTypedFileName>
  <PublicClass>true</PublicClass>
</EmbeddedResource>
```

- [ ] **Step 5:** `TestCulture.cs`: a `[ModuleInitializer]` setting `CultureInfo.DefaultThreadCurrentUICulture` and `CurrentUICulture` to `en`.
- [ ] **Step 6:** Run `dotnet test EternitiesMap2.sln -c Release --filter "Category!=Network"`. Expected: PASS.
- [ ] **Step 7:** Commit `Localization: resource files, plural helper, English test culture`.

### Task 2: Remove logic that depends on English text

**Files:** Modify `ViewModels/{OverlayViewModel,BoardViewModel,CounterPanelItem}.cs`, `Views/{OverlayView.axaml.cs,BoardView.axaml}`, `Packs/Images/{ScryfallClient,ScryfallDownloader}.cs`. Test in the matching existing test files.

**Interfaces — Produces:**
- `OverlayButton(string Id, string Label, ICommand Command, string? Parameter = null)`; ids `leave`, `stay`, `close`, `undo`, `continue`, `done`, `top`, `bottom`
- `CounterPanelItem(..., bool IsNamed, ...)` replacing the `"counters"` comparison
- `ScryfallError(ScryfallErrorKind Kind, int? Status = null)` with `Message`; kinds `Unreachable`, `RateLimited`, `HttpStatus`, `UnexpectedHost`, `TooLarge`, `CouldNotSave` plus one per remaining client message

- [ ] **Step 1:** Write tests: `FocusAndDefaultButtons_DoNotDependOnLabels` (build a `ConfirmOverlay` and a `ZoomOverlay` with labels replaced by `"x"`; Stay and Close are still the default buttons); `PlaneswalkSymbol_HiddenWhileChoosing_WhateverTheLabel`; `ServerErrorStatus_CountsAsUnreachable` (`HttpStatus` 503 true, 404 false); `CounterNamedCounters_IsUnnamed` for `counter` and `counters`.
- [ ] **Step 2:** Run them. Expected: FAIL to compile.
- [ ] **Step 3:** Implement. Zoom-card buttons in `FocusKey` are told apart by `ReferenceEquals(button.Command, zoom.CardDetailsCommand / zoom.Counter.Plus / .Minus)`. The symbol's `IsVisible` binds to `!IsChoosingWalkTarget` of the board view model.
- [ ] **Step 4:** Run the full test command. Expected: PASS.
- [ ] **Step 5:** Commit `Localization: stop comparing display text`.

### Task 3: Extract XAML text

**Files:** Modify `Views/{StartMenuView,BoardView,OverlayView,MainWindow,LogDrawer,TrackerStrip}.axaml`, `Views/TrackerStrip.axaml.cs`, `ViewModels/StartMenuViewModel.cs` (`TabNames`), `App/Strings/Strings.resx`. Test `Localization/XamlLiteralTests.cs`.

**Interfaces — Consumes:** `Strings` (Task 1). **Produces:** `StartMenuViewModel.TabNames` as an expression-bodied property over `Strings`.

- [ ] **Step 1:** Write `XamlLiteralTests.ViewsContainNoLiteralText`: parse every `.axaml` under `src/EternitiesMap.App/{Views,Controls}`; fail on an attribute `Text`, `Content`, `Header`, `PlaceholderText`, `ToolTip.Tip`, `Title` (or a `Run`'s `Text`) whose value is not a `{…}` extension and contains a letter. Allow-list: `ErrorCardView.axaml` (error cards stay English) and `"Eternities Map"`.
- [ ] **Step 2:** Run it. Expected: FAIL listing each literal.
- [ ] **Step 3:** Replace each with `{x:Static app:Strings.Key}` (`xmlns:app="using:EternitiesMap.App"`), including the tracker context menu in code-behind.
- [ ] **Step 4:** Run the full test command and `python3 tools/contrast.py`. Expected: PASS.
- [ ] **Step 5:** Commit `Localization: view text from resources`.

### Task 4: Extract App C# text

**Files:** Modify `Presentation/{EventText,StatusText,DeckPreview}.cs`, `ViewModels/{BoardViewModel,CellViewModel,OverlayViewModel,CounterPanelItem,StartMenuViewModel,PlayerSetupViewModel,PackItemViewModel,PackOptionItemViewModel,PackSettingItemViewModel,ErrorNoticeViewModel}.cs`, `Services/AppServices.cs`, `Strings.resx`.

**Interfaces — Consumes:** `Strings`, `Plural.Format`. Public `const string` messages (`AcknowledgeFirst`, `AnswerFirst`, `LeaveQuestion`, `InvalidMessage`) become `static string` properties.

- [ ] **Step 1:** Add tests: `PlayerNameWithBraces_IsShownLiterally` (`EventText.For(new TurnAdvanced("{0}{x}", false))` contains `{0}{x}`); `HellrideToTwoPlanes_UsesWholeSentenceKey`.
- [ ] **Step 2:** Run them. Expected: the braces test passes and guards the refactor; keep both.
- [ ] **Step 3:** Move every player-facing literal in the listed files to keys. Counts use `_One`/`_Other` pairs through `Plural.Format`. `"A and B"` uses key `Common_And` = `{0} and {1}`. Named and unnamed counter sentences get separate keys.
- [ ] **Step 4:** Run the full test command. Expected: PASS with no edited assertions.
- [ ] **Step 5:** Commit `Localization: view model and presentation text from resources`.

### Task 5: Extract Core and Packs text

**Files:** Modify `Core/Game.cs`, `Core/Engine/{WalkEngine,PhenomenonEngine,BehaviourContext}.cs`, `Core/Behaviours/Builtin/{ThresholdPlaneswalk,OnLeaveReminder,OnLeaveReset,PhenomenonPickToTop}.cs`, `Packs/DeckAssembler.cs`, `Packs/Settings/JsonUserSettingsStore.cs`, `Packs/Images/{ScryfallClient,ScryfallDownloader}.cs`, the two `.resx` files.

**Interfaces — Consumes:** `CoreStrings`, `PackStrings`, `ScryfallError` (Task 2). `const` fields become `static` properties; `GameSetupException` messages for player names are extracted, card-definition ones are not.

- [ ] **Step 1:** Add `ReasonsComeFromResources`: a refused `Game` action's `Reason` equals `CoreStrings.<key>`; `ScryfallError(Unreachable).Message` equals `PackStrings.<key>` when read inside `Task.Run`.
- [ ] **Step 2:** Run. Expected: FAIL to compile.
- [ ] **Step 3:** Move the strings. `ForcedMessage` gets `Forced_Named` and `Forced_Unnamed`; the `"counters"` and `"the active player"` fallbacks get their own keys.
- [ ] **Step 4:** Run the full test command. Expected: PASS.
- [ ] **Step 5:** Commit `Localization: engine and pack messages from resources`.

### Task 6: Language setting

**Files:** Create `Services/UiLanguage.cs`, `tests/EternitiesMap.App.Tests/Localization/UiLanguageTests.cs`. Modify `Packs/Settings/{UserSettings,JsonUserSettingsStore}.cs`, `App/App.axaml.cs`, `tests/EternitiesMap.Packs.Tests/UserSettingsTests.cs`.

**Interfaces — Produces:**
- `UserSettings.Language : string` (default `""`), JSON key `language`
- `UiLanguage.Supported : IReadOnlyList<string>` = `["en"]` (PR 2 onward extends it)
- `UiLanguage.Resolve(string setting, CultureInfo os) : CultureInfo` — a supported setting, else the OS two-letter language if supported, else `en`
- `UiLanguage.Apply(CultureInfo)` — sets `DefaultThreadCurrentUICulture` and `CurrentUICulture` only

- [ ] **Step 1:** Write tests: `Resolve("", de-DE)→en`, `Resolve("zz", en-US)→en`, `Resolve("!!", ja-JP)→en`, `Resolve("en", fr-FR)→en`; `Apply` leaves `CurrentCulture` unchanged; settings round-trip `language`; `"language": 5` loads defaults for that field with the field warning.
- [ ] **Step 2:** Run. Expected: FAIL to compile.
- [ ] **Step 3:** Implement. In `App.OnFrameworkInitializationCompleted`, call `UiLanguage.Apply` right after `AppServices.Load` and before any view model or window is created.
- [ ] **Step 4:** Run the full test command, then `dotnet publish src/EternitiesMap.Desktop -c Release -p:PublishProfile=linux-x64` and run the published binary with `--version`. Expected: PASS and a version line.
- [ ] **Step 5:** Commit `Localization: language setting`.
