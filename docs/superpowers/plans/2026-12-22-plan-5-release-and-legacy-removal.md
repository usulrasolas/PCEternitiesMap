# Plan 5 of 5 — 2.0 Release Cut, Real-Machine Verification, and Legacy VB.NET Removal

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Cut the **Eternities Map 2.0** release from verified CI artifacts, confirm the downloaded zips work on real Windows, macOS, and Linux machines, and then remove the legacy 1.x VB.NET WinForms project (`EternitiesMap/` and `EternitiesMap.sln`).

**Architecture:** No new runtime features. `.github/workflows/ci.yml` already builds, tests, publishes each target RID on its native OS/architecture, verifies the publish layout and `--version`, generates `SHA256SUMS.txt`, and creates/updates the GitHub release on `v*` tags. Legacy removal happens only in a follow-up PR **after** the 2.0 release zips are verified on real hardware.

**Tech Stack:** .NET 10 SDK (pinned by `global.json`), GitHub Actions (`.github/workflows/ci.yml`), `gh` CLI, Python 3 (`tools/contrast.py`).

**Spec:** `docs/superpowers/specs/2026-12-19-avalonia-rework-design.md` (§5, §14, §16 step 5).

**Gate:** `docs/parity-checklist.md` — every pre-release item must be checked before cutting the release, and real-machine verification (Task 3) must pass before deleting the legacy project (Task 4).

**Plan series:** 1 Core engine → 2 Packs, loader, converter, built-in packs → 3 Avalonia app → 4 Scryfall images → 5 parity checklist, release builds, real-machine verification, VB removal (this).

## Global Constraints

- **Do not remove `EternitiesMap/` or `EternitiesMap.sln` until Task 3 passes on real Windows, macOS, and Linux machines.**
- Keep `tools/PackConverter/data/` (`cards-1x.json`, `images.sha256.json`, `reviewed-unsupported.json`) and `tools/PackConverter/reviewed-unsupported.json` unless you intentionally retire `ConverterTests`: `tests/EternitiesMap.Packs.Tests/ConverterTests.cs` already uses `FakeLegacyRoot()` and does **not** depend on `EternitiesMap/Resources/`, so removing `EternitiesMap/` will not break `dotnet test`.
- Release code signing and notarization (Windows Authenticode, Apple Developer ID + notarization) require release credentials/secrets and are **not** automated by CI. macOS binaries are ad-hoc signed in CI only.
- All release downloads are zip archives (`EternitiesMap-win-x64.zip`, `EternitiesMap-osx-arm64.zip`, `EternitiesMap-osx-x64.zip`, `EternitiesMap-linux-x64.zip`) accompanied by `SHA256SUMS.txt`.

---

### Task 1: Pre-release readiness gate

- [ ] Confirm `origin/master` CI is green across all 3 test runners (`ubuntu-26.04`, `windows-2025`, `macos-26`) and all 4 native publish jobs (`win-x64`, `osx-arm64`, `osx-x64`, `linux-x64`).
- [ ] Confirm every pre-release box in `docs/parity-checklist.md` is checked (only the final Plan 5 release/removal line remains unchecked).
- [ ] Verify documentation and legal files are current: `README.md`, `CONTRIBUTING.md`, `docs/design-guide.md`, `docs/error-cards.md`, `LICENSE`, `THIRD-PARTY-NOTICES.txt`, `src/EternitiesMap.App/Assets/Fonts/OFL.txt`, `src/EternitiesMap.App/Assets/credits.txt`.
- [ ] Run local sanity checks on `master`:
  ```bash
  dotnet test EternitiesMap2.sln --configuration Release --filter "Category!=Network"
  python3 tools/contrast.py
  ```
- [ ] Write the release notes as `docs/release-notes/v<version>.md` before tagging: CI publishes that file as the release description (a pre-release tag such as `v2.0.1-rc.1` uses `v2.0.1.md`), and only falls back to `--generate-notes` when it is missing.

---

### Task 2: Cut a release candidate (optional) and the `v2.0.0` tag

How `.github/workflows/ci.yml` handles `v*` tags:
- Strips the leading `v` and passes `-p:Version=<version>` to `dotnet publish` (overriding `Directory.Build.props`'s `<VersionSuffix>preview</VersionSuffix>`).
- Verifies publish layout (`packs/` with 14 built-in packs, byte-identical `LICENSE`, `THIRD-PARTY-NOTICES.txt`, `OFL.txt`, and zero `.pdb` files).
- Ad-hoc signs macOS binaries (`codesign --force --sign -`).
- Smoke-tests `EternitiesMap --version` (or `EternitiesMap.exe --version`) and requires the output to match `<version>` (optionally followed by `+<commit>`).
- Starts the published app and requires it to stay up for 15 seconds without writing a crash report.
- Verifies the exact four zip artifacts exist, writes `SHA256SUMS.txt`, and creates the GitHub release. An existing **draft** release is refilled; an already **published** release is never overwritten (builds are not reproducible), so a rebuild needs a new tag.
- Tags containing `-` (for example `v2.0.0-rc.1`) are automatically published with `--prerelease`.

- [ ] *(Optional dry-run)* Tag and push a prerelease candidate:
  ```bash
  git tag -a v2.0.0-rc.1 -m "Eternities Map 2.0.0-rc.1"
  git push origin v2.0.0-rc.1
  ```
  Verify the workflow completes the `release` job and creates a prerelease containing all 4 zips and `SHA256SUMS.txt`.
- [x] Once ready for the final release (after any fixes from the RC), tag and push `v2.0.0` (done 2026-12-22, tag at `6b562f5`; **do not tag again**):
  ```bash
  git tag -a v2.0.0 -m "Eternities Map 2.0.0"
  git push origin v2.0.0
  ```
- [x] Wait for the `CI` workflow on `v2.0.0` to turn green, including `release`.
- [x] Verify the GitHub release page lists exactly:
  - `EternitiesMap-win-x64.zip`
  - `EternitiesMap-osx-arm64.zip`
  - `EternitiesMap-osx-x64.zip`
  - `EternitiesMap-linux-x64.zip`
  - `SHA256SUMS.txt`

---

### Task 3: Real-machine verification on Windows, macOS, and Linux

Run this checklist on each available target machine (`win-x64`, `osx-arm64` and/or `osx-x64`, `linux-x64`).

**Archive & CLI checks (per OS):**
- [ ] Verify checksum against `SHA256SUMS.txt` (`sha256sum -c` on Linux, `shasum -a 256 -c` on macOS, `Get-FileHash -Algorithm SHA256` on Windows).
- [ ] Unzip and confirm contents include the executable, `packs/` (14 pack folders with `pack.json`), `LICENSE`, `THIRD-PARTY-NOTICES.txt`, `OFL.txt`, and no `.pdb` files.
- [ ] Confirm `--version` prints `2.0.0+<commit>` (or the RC version if verifying an RC).
- [ ] *(macOS)* Note ad-hoc signature status (`codesign -dv ./EternitiesMap`) and document expected Gatekeeper prompt if unsigned/un-notarized (or complete manual Developer ID signing + notarization if release credentials are available).
- [ ] *(Windows)* Note expected SmartScreen prompt if Authenticode signing is not performed manually.

**Interactive smoke test (per OS):**
- [ ] Launch offline (no internet required). Confirm starfield backdrop, fonts (Planewalker headings, Inter body text), and vector planeswalker/chaos symbols render crisply.
- [ ] Start menu **Card sets** tab: toggle a pack off/on, toggle **Include planes** / **Include phenomena**, verify Planechase 2019 nested options disable when their parent or pack is off while preserving saved values, and test **Open mods folder**.
- [ ] Disable all packs and click **New Game**: confirm the **An Empty World** (`NoPlanes`) error card appears cleanly and dismisses back to the menu.
- [ ] Re-enable default packs, add 2–4 players in **Players**, and start a game.
- [ ] Confirm board scaling, mouse-wheel/pinch zoom, drag pan, and **Reset view** control/shortcut.
- [ ] Test **Planeswalk** (including a hellride diagonal), **Chaos**, **Counters** (controls shown only on counter-using cards or cards holding counters), **Next turn** upkeep triggers, **Extra turn**, **Log**, and **Undo**.
- [ ] Confirm **Use Scryfall images when available** defaults off; optionally enable it on one machine to verify background downloading, cache population under `<user data>/EternitiesMap/cache/scryfall/`, and graceful offline/failure fallback.
- [ ] Restart the app and confirm `settings.json` persisted your choices.

---

### Task 4: Remove the legacy 1.x VB.NET project (follow-up PR after Task 3)

Create a dedicated branch and PR (e.g. `chore/remove-legacy-vb`) only after Task 3 is signed off.

- [ ] Remove legacy files and solution:
  ```bash
  git rm -r EternitiesMap/
  git rm EternitiesMap.sln
  ```
- [ ] Confirm `tools/PackConverter/data/` and `tools/PackConverter/reviewed-unsupported.json` remain intact (or explicitly update `ConverterTests` only if intentionally retiring converter checks).
- [ ] Remove obsolete `EternitiesMap/obj/...` entries from `.gitignore`.
- [x] Update `Directory.Build.props` for post-2.0 development (done early: `2.0.1` with `preview`, so development builds sort above the released 2.0.0).
- [ ] Update docs to remove legacy-retained wording:
  - `README.md`: update the intro paragraph to reflect that 2.0 is the only app in the repository (legacy 1.x remains in git history / tags).
  - `docs/parity-checklist.md`: check off the final release-readiness item.
  - `docs/superpowers/specs/2026-12-19-avalonia-rework-design.md`: update §5 and §14 notes to reflect legacy removal completion.
- [ ] Run full verification and open the PR:
  ```bash
  dotnet test EternitiesMap2.sln --configuration Release --filter "Category!=Network"
  python3 tools/contrast.py
  ```
- [ ] Confirm CI passes all 3 test runners and all 4 publish jobs on the removal PR before merging.
