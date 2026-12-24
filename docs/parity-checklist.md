# 2.0 parity checklist

This checklist maps the 1.x behaviour and settings that 2.0 must preserve to the code and tests that
verify them. It is the gate for removing the legacy VB.NET project (Plan 5); the legacy project is kept
until a release has been cut and checked against this list.

## Global settings

- [x] Persistent map / finite mode (`CullDistantPlanes`) — `GameSettings.CullDistantPlanes`, `WalkEngine.Cull`; `WalkTests.Cull_RemovesDistanceOver3_ConservesCards`, `WalkTests.CullOff_KeepsDistantPlanes`.
- [x] Distance reset beyond view — `WalkEngine.CompleteWalk` step 5; `WalkTests.DistanceReset_ResetsCountersBeyond3`.
- [x] Reset counters when leaving the active plane — `PreTranslateReset`; `CounterTests.PreTranslateReset_ResetsLeavingPlane`.
- [x] Reset counters when returned to the deck — `ResetOnReturn`; `CounterTests.ResetOnReturn_*`.
- [x] Phenomena Off / Classic / Official / On the map — `PhenomenonEngine`, `WalkEngine.Fill`; `PhenomenonTests.*`, `PhenomenonOnMapTests.*`.
- [x] Classic normal-walk and hellride chances (defaults 0% / 25%) — `GameSettings`; `PhenomenonTests.Classic_*`.
- [x] Scryfall images opt-in (default off) with local fallback — `UserSettings.UseScryfallImages`, `ImageResolver`, `ImageCache`; `ImageResolverTests.*`, `ImageCacheTests.*`, `ScryfallIntegrationTests.*`.
- [x] Settings persist in `settings.json` and survive save failures — `JsonUserSettingsStore`, `AppServices`; `UserSettingsTests.*`, `AppServicesTests.*`, `StartMenuViewModelTests.*`.

## Pack settings and options

- [x] Aretopolis max/reset settings — `packs/pca/pack.json` (`aretopolisMax`, `aretopolisReset`); `PackLoaderTests.*`, `BuiltInPacksTests.*`.
- [x] Naar Isle reset setting — `packs/pca/pack.json` (`naarReset`); `BuiltInPacksTests.BuiltInPacks_SpecialCardsHaveBehaviours`.
- [x] Planechase 2019 sub-options (`ixalanGame`, `monarch`, `contraption`, `commanderCards`) — `packs/pc2019/pack.json`; `BuiltInPacksTests.BuiltInPacks_Pc2019Options_AreTopLevelAndOffWhilePackOff`.
- [x] Per-pack **Include planes** / **Include phenomena** toggles (default on) — `StandardPackOptions`, `DeckAssembler`; `DeckAssemblerTests.*`, `BuiltInPacksTests.BuiltInPacks_EveryPack_HasKindOptionsDefaultOn`.
- [x] Nested pack options with parent cascade and preserved saved values — `PackLoader.ValidateOptionParents`, `ResolvedPackSettings`, `PackOptionItemViewModel`; `PackLoaderTests.Option_*`, `DeckAssemblerTests.Assemble_ParentOffChildOn_*`, `StartMenuViewTests.StartMenuView_CardSetsTab_OptionsRenderDepthFirst`.
- [x] User mod packs override built-ins whole; malformed packs/cards never crash — `PackCatalog`, `PackLoader`; `PackCatalogTests.*`, `PackLoaderTests.*`, `FolderPackSourceTests.*`.

## Card sets and special behaviours

- [x] All 14 built-in packs and 278 cards accounted for (7 intentionally unsupported) — `packs/`, `tools/PackConverter/data/cards-1x.json`; `BuiltInPacksTests.*`, `ConverterTests.Converter_AllCardsAccountedFor`.
- [x] Converter output matches committed packs and images — `ConverterTests.Converter_MatchesCommittedBuiltInPacks`, `ConverterTests.Converter_CopiesSourceImageBytes`, `ConverterTests.CommittedPackImages_MatchReviewedHashes`.
- [x] Aretopolis counters/reminder/threshold — `counterOnEnter`, `counterOnUpkeep`, `counterOnChaos`, `chaosReminder`, `thresholdPlaneswalk`; `CounterBehaviourTests.*`, `BuiltInPacksTests.BuiltInPacks_PcaSpecialCards_HaveCompleteBehavioursAndSettings`.
- [x] Kilnspire District enter counters — `counterOnEnter`; `CounterBehaviourTests.*`.
- [x] Pools of Becoming / The Fertile Lands of Saulvinia reveal-resolve — `chaosRevealResolve`; `ChaosPickTests.*`.
- [x] Stairs to Infinity top/bottom choice — `chaosScryTop`; `ChaosPickTests.*`.
- [x] The Holodeck planeswalk-then-chaos — `chaosPlaneswalkThenChaos`; `ChaosPickTests.*`, `MergedChaosTests.*`.
- [x] Mount Keralia leave reminder/reset — `onLeaveReminder`; `CounterBehaviourTests.*`.
- [x] Naar Isle upkeep counters and leave reset — `counterOnUpkeep`, `onLeaveReset`; `CounterBehaviourTests.*`.
- [x] Interplanar Tunnel pick-to-top — `phenomenonPickToTop`; `PhenomenonTests.PickToTop_*`.
- [x] Spatial Merging merge-two-planes — `phenomenonMergePlanes`; `PhenomenonTests.Official_Merge_*`, `PhenomenonOnMapTests.OnMap_MergeOnTheMap_*`.
- [x] Persistent phenomena in every mode — `persistUntilPlaneswalk`; `PhenomenonTests.Persist_*`, `PhenomenonTests.Official_RedrawChain_*`, `BuiltInPacksTests.BuiltInPacks_PersistentPhenomena_AreExactlyTheReviewedCards`.
- [x] 1.x bugs fixed rather than ported (shuffle bias, phenomenon eligibility, deck guards, Mount Keralia flag, Holodeck flag, Aretopolis threshold setting, Multiverse flags, Spatial Merging loop, 25% default) — spec §11; covered by Core/Packs tests.

## Board, feedback and tracker

- [x] 25-cell scalable board at 720p–4K, ultrawide and portrait — `BoardLayout`, `DiamondPanel`; `BoardLayoutTests.*`, `BoardViewTests.Board_AllCellsInsideWindow_NoOverlap`.
- [x] Zoom/pan/reset with pointer-anchored zoom, drag pan, clipping and reset control/shortcut — `BoardViewport`, `BoardView`; `BoardViewTests.Board_WheelZoom_*`, `BoardViewTests.Board_Drag*`, `BoardViewTests.Board_ResetControlAndShortcut_*`.
- [x] Tap/click card to zoom; merged cells side by side; counters editable in side panel/zoom overlay — `BoardViewModel`, `OverlayView`, `CardView`; `BoardViewModelTests.*`, `BoardViewTests.*`.
- [x] Counter controls only for counter cards (or cards holding counters) — `CardDef.UsesCounters`, `BoardViewModel.ShowsCounters`; `CounterTests.CardDef_UsesCounters_*`, `BoardViewModelTests.BoardVm_MergedPlanes_MixedCards_OnlyCounterCardHasItem`.
- [x] Toasts max 3, log newest first, status line, disabled reasons, must-acknowledge modal queue — `ToastsViewModel`, `StatusText`, `EventText`, `BoardViewModel`; `ToastsViewModelTests.*`, `StatusTextTests.*`, `EventTextTests.*`, `BoardViewModelTests.*`, `BoardViewTests.*`.
- [x] Keyboard/remote play: Planeswalk/Cancel, Chaos, Next turn, Undo, Reset, Log, Menu, arrow walk targets, zoom/counter editing and tracker actions — `BoardView`, `CardView`, `TrackerStrip`; `BoardViewTests.Board_Keyboard_*`, `BoardViewTests.Board_CardView_*`, `BoardViewTests.Board_TrackerKeyboard_*`, `BoardViewTests.Board_Arrow*`, `BoardViewTests.Board_ZoomOverlay_*`.
- [x] Player tracker 2–12 players, Next turn upkeep, Extra turn, Set active, Remove player, Random first player, Undo — `TurnTracker`, `Game`, `TrackerViewModel`, `PlayerSetupViewModel`; `TurnTests.*`, `StartMenuViewModelTests.*`, `BoardViewModelTests.Tracker_*`.
- [x] Undo covers walks, choices, counters, turns and tracker actions (depth 20, no-op actions don't consume slots) — `Game.Undo`; `UndoTests.*`.
- [x] Error cards and local crash reports — 12 error cards bundled, 10 wired at runtime (`NoPlanes` in `StartMenuViewModel`, `Unhandled` in `CrashReporter`, `CriticalLogic` on next start after a crash, `ExpectedException` on next start after a session that left only its marker (`SessionMarker`), `MajorLogic` and `MinorLogic` in `BoardViewModel`, and the four stand-in cards for a card whose behaviour failed, `StandIns` / `Game.Quarantined`) and 2 data/gallery-only — `ErrorCards`, `ErrorCardView`, `CrashReporter`, `CrashLog`; `ErrorCardsTests.*`, `CrashLogTests.*`, `CrashReporterTests.*`, `StartMenuViewTests.MainWindow_ErrorCard_*`, `ScreenshotTests.ErrorCards_Gallery`.

## Release readiness

- [x] 2.0 README and design/error-card docs updated — `README.md`, `docs/`.
- [x] Embedded fonts under SIL OFL 1.1 with original copyright notices and full canonical OFL text (SHA-256 of the resource and canonical body, all sections/conditions/disclaimer, embedded copy matches the repository file and is wired into publish) — `src/EternitiesMap.App/Assets/Fonts/OFL.txt`, `EmbeddedFontTests.EmbeddedFontLicense_*`.
- [x] Publish output includes packs, `LICENSE`, `THIRD-PARTY-NOTICES.txt`, `OFL.txt` (byte-compared with the repo source files) and no PDBs — `src/EternitiesMap.Desktop/EternitiesMap.Desktop.csproj`, CI publish job (`Verify publish layout`).
- [x] CI tests on pinned stable runners (`ubuntu-26.04`/`windows-2025`/`macos-26`, plus `macos-26-intel` for `osx-x64`) with SHA-pinned actions and SDK pinned by `global.json`, publishes each RID on its native OS/architecture (macOS ad-hoc signed; release signing/notarization remains manual and is not verified by CI), verifies the publish layout including `LICENSE`/`THIRD-PARTY-NOTICES.txt`/`OFL.txt` byte comparisons, smoke-tests `--version` for the exact tag-derived version (tag `v<version>` publishes with `-p:Version=<version>`; output must match or carry `+commit` metadata) or non-empty output for non-tags, and creates an idempotent checksummed GitHub release for `v*` tags after verifying the exact four expected zips (pre-release for tags containing `-`) — `.github/workflows/ci.yml`, `global.json`.
- [x] Cut the 2.0 release tag — `v2.0.0`, 2026-12-22 (Plan 5 Task 2).
- [ ] Verify the downloadable zips on real Windows/macOS/Linux machines, then remove the legacy VB project and `EternitiesMap.sln` (Plan 5 Tasks 3–4). Windows and Linux are done; macOS is open.
