# Plan 4 of 5 — Scryfall Images (download, cache, use)

> **Status:** implemented. The download rules were tightened after the 2.0 review (stop on the first 429 and honour `Retry-After` across runs, stop on a failed save, remember refused ids, 512 MB cache cap); spec §9 has the current rules. The error contract and test names below describe the original plan.

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Cards that carry a `scryfallId` can show Scryfall's high-resolution image: downloaded once, cached on disk, used when the player turns on "Use Scryfall images when available" (default off), with progress and failure counts in the start menu — and the game never waits for, or breaks because of, the network.

**Architecture:** Pure, testable pieces in `EternitiesMap.Packs/Images/` (a Scryfall client over an injected `HttpMessageHandler`, a disk cache, a resolver that applies spec §9's order, a downloader that fetches missing images with a rate limit and reports progress). The App's `ImageCache` asks the resolver; when the downloader stores a new image it raises a change notification so the board swaps the picture in place.

**Tech Stack:** .NET 10 BCL only (`HttpClient`, `System.Text.Json`, `TimeProvider`; the rate gate is a small hand-written min-interval gate), existing Avalonia app. No new packages.

**Spec:** `docs/superpowers/specs/2026-12-19-avalonia-rework-design.md` §9 (phase 1). Phase 2 (default on, drop bundled images) is out of scope.

## Global Constraints

- Resolution order (spec §9): setting **off** → local pack image → placeholder. Setting **on** → cached Scryfall image → local pack image → placeholder; missing Scryfall images are *queued for download*, never awaited during rendering.
- Default `UserSettings.UseScryfallImages = false` (already in Plan 2).
- API: `GET https://api.scryfall.com/cards/{id}`; image URL = `image_uris.large`, or `card_faces[0].image_uris.large` when `image_uris` is absent. Headers on every request: `User-Agent: EternitiesMap/2.0`, `Accept: application/json` (API) / `Accept: image/*` (image). API calls ≤ 10 per second (minimum 100 ms between API requests). Image downloads use the same gate.
- Security: `scryfallId` must parse as a GUID before use (mods are untrusted text); the image URL returned by the API must be `https` on host `cards.scryfall.io` — anything else is refused. Downloaded bytes must start with a JPEG (`FF D8 FF`) or PNG (`89 50 4E 47`) signature and be ≤ 5 MB.
- Cache: `AppPaths.ScryfallCache()/<id-lowercase>.jpg|.png` (extension from signature); atomic write (temp file + `File.Move(overwrite:true)`); corrupt or partial files are never left under the final name.
- Timeouts: 20 s per request; offline/DNS/HTTP errors count as failures, never throw to the UI.
- No network in automated tests (fake handler); one opt-in live smoke test tagged `Category=Network`, excluded from CI (`--filter Category!=Network`).
- No card names/ids in `src/` (Plan 2 guard).

## Review Focus

1. **Offline or Scryfall down** (no network, DNS failure, HTTP 429/500, slow responses): the game starts and plays immediately with bundled images; the start menu shows "Scryfall couldn't be reached — using bundled images" and a failure count; nothing hangs the UI. → Task 4 `Download_Offline_AllFail_NoThrow`, Task 5 `StartMenu_DownloadOffline_ShowsMessage`, Task 4 `Download_429_BacksOffAndCountsFailure`.
2. **A malicious or broken mod** (`scryfallId` "../../etc/passwd", a non-GUID, an API response pointing at another host, an HTML error page instead of an image, a 50 MB file): refused, counted as failure, no file written outside the cache, no oversized read. → Task 1 `Client_*Refused*`, Task 2 `Cache_RejectsNonImage`, `Cache_RejectsOversize`.
3. **Interrupted download** (app closed / cancelled mid-file, disk full): no partial file under the final name; the next run retries. → Task 2 `Cache_FailedWrite_LeavesNoFinalFile`, Task 4 `Download_Cancel_StopsAndKeepsCompleted`.
4. **Toggling the setting mid-session or between games**: turning it on shows cached Scryfall images at the next game (and starts downloading the deck's missing ones); turning it off goes back to bundled images; no stale mix in one board. → Task 5 `MainWindow_ImageCacheKeyedOnSetting`.
5. **Image arrives while on the board**: the cell shows the new picture without the player doing anything and without disturbing an open overlay or zoom. → Task 5 `Board_ImageChanged_RefreshesTilesOnly`.

---

### Task 1: Scryfall client

**Files:**
- Create: `src/EternitiesMap.Packs/Images/ScryfallClient.cs`, `src/EternitiesMap.Packs/Images/RequestGate.cs`
- Test: `tests/EternitiesMap.Packs.Tests/Images/ScryfallClientTests.cs`, `tests/EternitiesMap.Packs.Tests/TestSupport/FakeHttpHandler.cs`

**Interfaces:**
- Produces:
  ```csharp
  namespace EternitiesMap.Packs.Images;
  public sealed class RequestGate(TimeSpan minInterval, TimeProvider time) {   // serialises callers so consecutive requests start ≥ minInterval apart
      public Task WaitAsync(CancellationToken ct);
  }
  public sealed record FetchResult(byte[]? Bytes, string? Error);             // exactly one non-null
  public sealed class ScryfallClient(HttpMessageHandler handler, RequestGate gate) {
      public Task<FetchResult> FetchImageAsync(string scryfallId, CancellationToken ct);   // never throws except OperationCanceledException
  }
  ```
  Error texts (exact): non-GUID id → `invalid Scryfall id`; non-2xx API → `Scryfall returned <code>`; 429 → `Scryfall asked us to slow down` (and the gate pauses 1 s extra before the next request); no image URL in JSON → `no image available`; URL not https `cards.scryfall.io` → `unexpected image host`; image too large (Content-Length > 5 MB or more than 5 MB read) → `image too large`; bad signature → `not an image`; network exception/timeout → `Scryfall couldn't be reached`.

- [ ] **Step 1: Failing tests** with `FakeHttpHandler` (scripted responses per URL, records request headers and times via a fake `TimeProvider`): `Client_ValidCard_ReturnsJpegBytes`; `Client_UsesCardFacesWhenNoImageUris`; `Client_SendsUserAgentAndAccept`; `Client_NonGuidId_Refused` (no request made); `Client_ForeignImageHost_Refused`; `Client_HtmlInsteadOfImage_Refused`; `Client_Oversize_Refused` (both Content-Length and streamed); `Client_404_Error`; `Client_429_BackoffApplied`; `Client_NetworkException_Unreachable`; `Gate_EnforcesMinInterval` (three calls → start times ≥ 100 ms apart on the fake clock).
- [ ] **Step 2–4:** RED → implement (`HttpClient` created once over the handler with `Timeout = 20 s`; read the body with a bounded buffer) → GREEN.
- [ ] **Step 5: Commit** `"Packs: Scryfall client with rate gate and safety checks"`.

---

### Task 2: Disk cache

**Files:**
- Create: `src/EternitiesMap.Packs/Images/ScryfallDiskCache.cs`
- Test: `tests/EternitiesMap.Packs.Tests/Images/ScryfallDiskCacheTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  public sealed class ScryfallDiskCache(string directory) {
      public string? PathFor(string scryfallId);                 // existing cached file (.jpg or .png) or null; non-GUID → null
      public string? Store(string scryfallId, byte[] bytes);     // validates signature + size, atomic write, returns final path; null if rejected or IO failed
  }
  ```
- [ ] **Step 1: Failing tests:** `Cache_StoreThenPathFor`; `Cache_PngGetsPngExtension`; `Cache_RejectsNonImage`; `Cache_RejectsOversize`; `Cache_NonGuid_Null_NoFile`; `Cache_FailedWrite_LeavesNoFinalFile` (directory made read-only, or inject a failing writer — skip the read-only variant when running as root and use the injected one); `Cache_Overwrite_Atomic` (store twice; one final file).
- [ ] **Step 2–4:** RED → implement → GREEN. **Step 5: Commit** `"Packs: Scryfall disk cache"`.

---

### Task 3: Image resolver (spec §9 order)

**Files:**
- Create: `src/EternitiesMap.Packs/Images/ImageResolver.cs`
- Test: `tests/EternitiesMap.Packs.Tests/Images/ImageResolverTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  public sealed record ResolvedImage(string? Path, bool FromScryfall, bool WantsDownload);   // Path null → placeholder
  public sealed class ImageResolver(LocalImageResolver local, ScryfallDiskCache cache) {
      public ResolvedImage Resolve(CardDef card, bool useScryfall);
      // off: local → null. on: cached → (local, WantsDownload: card has a GUID scryfallId and no cached file) → (null, WantsDownload as above)
  }
  ```
- [ ] **Step 1: Failing tests:** `Off_UsesLocal`; `Off_NeverWantsDownload`; `On_CachedWins`; `On_NotCached_FallsBackToLocal_WantsDownload`; `On_NoScryfallId_LocalOnly`; `On_NothingAvailable_NullPath`.
- [ ] **Step 2–4:** RED → implement → GREEN. **Step 5: Commit** `"Packs: image resolver with Scryfall preference"`.

---

### Task 4: Downloader

**Files:**
- Create: `src/EternitiesMap.Packs/Images/ScryfallDownloader.cs`
- Test: `tests/EternitiesMap.Packs.Tests/Images/ScryfallDownloaderTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  public sealed record DownloadProgress(int Done, int Total, int Failed, string? LastError);
  public sealed record DownloadSummary(int Downloaded, int AlreadyCached, int Failed, bool Cancelled, string? Message);
  public sealed class ScryfallDownloader(ScryfallClient client, ScryfallDiskCache cache) {
      public event Action<string /*scryfallId*/>? ImageStored;
      public Task<DownloadSummary> DownloadMissingAsync(IEnumerable<CardDef> cards, IProgress<DownloadProgress>? progress, CancellationToken ct);
  }
  ```
  Rules: distinct GUID scryfallIds only; skip already cached; sequential (the gate spaces them); after 5 consecutive `Scryfall couldn't be reached` failures, stop early with `Message = "Scryfall couldn't be reached — using bundled images"` (remaining count as failed); cancellation returns `Cancelled = true` with completed files kept; never throws (except a caller-cancelled token is reported as Cancelled, not thrown).
- [ ] **Step 1: Failing tests:** `Download_FetchesOnlyMissing_RaisesImageStored`; `Download_ReportsProgress` (Done increments to Total); `Download_Offline_AllFail_NoThrow` (stops after 5, Message exact); `Download_429_BacksOffAndCountsFailure`; `Download_Cancel_StopsAndKeepsCompleted`; `Download_DuplicateIds_FetchedOnce`.
- [ ] **Step 2–4:** RED → implement → GREEN. **Step 5: Commit** `"Packs: Scryfall downloader"`.
- [ ] **Step 6: Live smoke (manual, opt-in):** `ScryfallLiveTests.Live_DownloadsOneKnownCard` tagged `[Trait("Category","Network")]` — downloads one pca card into a temp dir; run once locally with `dotnet test tests/EternitiesMap.Packs.Tests --filter Category=Network` and paste output into the report. Update `.github/workflows/ci.yml` test command to `dotnet test EternitiesMap2.sln --configuration Release --filter "Category!=Network"`.

---

### Task 5: App integration

**Files:**
- Modify: `src/EternitiesMap.App/Services/ImageCache.cs` (use `ImageResolver`; `useScryfall` flag; `event Action<string /*cardId*/>? ImageChanged`; `Invalidate(scryfallId)` drops cached bitmaps of cards with that id and raises `ImageChanged` for each), `src/EternitiesMap.App/Services/IImageSource.cs` (add the event), `src/EternitiesMap.App/ViewModels/MainWindowViewModel.cs` (cache keyed on `(catalog, useScryfall)`; on game start with the setting on, start `DownloadMissingAsync` for the deck in the background with a `CancellationTokenSource` cancelled on leaving the board/closing; `ImageStored` → `cache.Invalidate` marshalled to the UI thread), `src/EternitiesMap.App/ViewModels/BoardViewModel.cs` (on `ImageChanged` refresh only the affected cells' tiles and an open zoom/overlay showing that card), `src/EternitiesMap.App/ViewModels/StartMenuViewModel.cs` + `Views/StartMenuView.axaml` (Card sets tab top: CheckBox "Use Scryfall images when available (downloads high-resolution images; needs internet once)"; Button "Download images now" with a ProgressBar, text "<done> / <total> · <failed> failed", Cancel button; message line for `DownloadSummary.Message`), `src/EternitiesMap.App/App.axaml.cs` (composition: one `HttpClientHandler`, `RequestGate(100 ms, TimeProvider.System)`, client, disk cache at `AppPaths.ScryfallCache()`)
- Test: `tests/EternitiesMap.App.Tests/ViewModels/ScryfallIntegrationTests.cs`

**Interfaces:** consumes Tasks 1–4. "Download images now" downloads for all cards in **enabled** packs (assembled deck + their phenomena) — not every pack.

- [ ] **Step 1: Failing tests** (fake handler, temp cache dir, fake clock): `StartMenu_ToggleScryfall_Saves`; `StartMenu_DownloadNow_ShowsProgressAndSummary`; `StartMenu_DownloadOffline_ShowsMessage`; `StartMenu_DownloadCancel`; `MainWindow_ImageCacheKeyedOnSetting` (same catalog, setting flipped → different cache; old one disposed); `Game_WithScryfallOn_StartsBackgroundDownload_GameStartsImmediately` (fake handler that blocks until released: `ShowGame` returns and the board is shown before the download completes); `Board_ImageChanged_RefreshesTilesOnly` (open zoom stays open; the changed cell's image object differs afterwards; other cells' image objects unchanged); `LeavingBoard_CancelsBackgroundDownload`.
- [ ] **Step 2–4:** RED → implement → GREEN (full suite, 0 warnings).
- [ ] **Step 5: Screenshots:** add `start-menu-scryfall_1920x1080.png` to the screenshot harness (Card sets tab with the new controls). Run the Screenshots category.
- [ ] **Step 6: Commit** `"App: Scryfall image option, background download, live tile refresh"`.
