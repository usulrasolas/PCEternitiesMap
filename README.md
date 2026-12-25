# Eternities Map

A free, open-source companion app for the **Blind Eternities Map** variant of Magic: The Gathering Planechase. It runs the map on a TV or monitor so the table does not need a second table of cards.

The current release is **Eternities Map 2.0**, a cross-platform .NET 10 / C# / Avalonia desktop app. The original 1.x VB.NET WinForms app is still kept under `EternitiesMap/` until 2.0 real-machine verification is complete; it is not part of `EternitiesMap2.sln` and will be removed in Plan 5.

## Download

Download the latest **Eternities Map 2.0** release from [GitHub Releases](https://github.com/usulrasolas/PCEternitiesMap/releases/latest) (release notes are also kept in [`docs/release-notes/`](docs/release-notes/)):

| Platform | Architecture | Archive |
|---|---|---|
| Windows | x64 | `EternitiesMap-win-x64.zip` |
| macOS | Apple silicon | `EternitiesMap-osx-arm64.zip` |
| macOS | Intel | `EternitiesMap-osx-x64.zip` |
| Linux | x64 | `EternitiesMap-linux-x64.zip` |

Each archive is self-contained (no .NET install required), works offline with the bundled packs and images, and contains `packs/` plus the licence and notice files. Verify your download against `SHA256SUMS.txt` on the release page.

**Verification and signing status:** 2.0.0 has been smoke-tested on real Windows and Linux machines; real-machine macOS verification is still in progress (CI tests and publishes both macOS architectures). Release binaries are not code-signed or notarized (macOS binaries are ad-hoc signed only), so the operating system will ask before the first launch:

- **Windows:** SmartScreen may show "Windows protected your PC". Choose **More info**, then **Run anyway**.
- **macOS** (steps not yet confirmed on a real Mac): the download is a plain executable, not an `.app` bundle, and Gatekeeper blocks it on first launch. Either open **System Settings → Privacy & Security** and choose **Open Anyway** after the first attempt, or clear the download flag in Terminal from the unzipped folder and start it there:

  ```bash
  xattr -dr com.apple.quarantine .
  ```

  ```bash
  ./EternitiesMap
  ```

## Features

- English, Spanish, German, French and Japanese interface (the translations are not checked by a native speaker; see [translations](docs/translations.md)).
- Scalable 25-cell Eternities Map board that fits any window (720p to 4K, ultrawide, portrait), with mouse-wheel/pinch zoom, drag pan, keyboard zoom (`+` / `-`) and pan (arrow keys while zoomed in), and a Reset view control/shortcut (`R`). The start menu scales up on screens larger than 1080p.
- Card packs loaded at runtime from `packs/` and the user mods folder; no card names or images are baked into code.
- Per-pack **Include planes** / **Include phenomena** toggles, nested pack options, and pack-declared (pack-scoped) settings.
- Classic, Official (in-deck) and On-the-map phenomena modes; the classic default is a 25% hellride phenomenon chance (0% on a normal walk).
- Toasts, event log, status line, glowing legal targets, must-acknowledge reminders, and undo.
- Named counters with automatic upkeep/chaos/enter/threshold behaviours where packs declare them.
- Optional 2–12 player turn tracker with upkeep triggers, extra turns, active-player overrides, and player removal.
- Bundled card images, plus an opt-in Scryfall high-resolution image downloader/cache (the game never waits for the network).
- 12 themed error cards bundled with the app: 10 are wired into the UI: `NoPlanes`, `Unhandled`, `CriticalLogic`, `MajorLogic`, `MinorLogic`, `ExpectedException` (the last session may not have closed properly), and four stand-ins (`InvalidPlane`, `InvalidPhenomenon`, `CriticalPlanar`, `CriticalPhenomenon`) that take the place of a card whose behaviour failed, so the game can go on without it; the other 2 are data/gallery-only for now. Local crash reports are written under the user data folder.

## Run from source, build and test

Source builds require the [.NET 10 SDK](https://dotnet.microsoft.com/download) and Python 3 (standard library only) for the contrast check. Regenerating the starfield asset with `tools/gen-starfield.py` additionally requires [Pillow](https://python-pillow.org/) (`pip install pillow`).

```bash
dotnet test EternitiesMap2.sln --configuration Release --filter "Category!=Network"
python tools/contrast.py
dotnet run --project src/EternitiesMap.Desktop
```

Release publish profiles (`win-x64`, `osx-arm64`, `osx-x64`, `linux-x64`) are under `src/EternitiesMap.Desktop/Properties/PublishProfiles/`:

```bash
dotnet publish src/EternitiesMap.Desktop -c Release -p:PublishProfile=win-x64
```

The publish output contains the app, the `packs/` folder, and the licence/notice files (`LICENSE`, `THIRD-PARTY-NOTICES.txt`, `OFL.txt`).

## Card packs and mods

Built-in packs live in `packs/<packId>/`; user packs/mods live in the app-data `EternitiesMap/packs/` folder (opened by **Open mods folder** in the start menu). A user pack with the same `id` as a built-in pack replaces it whole (the Card sets tab warns if such a pack loads no cards).

A pack is a folder with `pack.json` and its images. Every pack automatically gets the standard `includePlanes` and `includePhenomena` options (both default on); packs can declare options, nested `parent` options, settings, and cards with behaviours. See the [pack format in the design spec](docs/superpowers/specs/2026-12-19-avalonia-rework-design.md#82-packjson) and the built-in packs for examples.

Things that trip up new packs, all reported on the Card sets tab rather than silently ignored:

- `pack.json` must sit directly inside the pack's folder and be named in lower case. A pack one level too deep (an unzipped archive with a wrapper folder) or a `Pack.json` is skipped with a message saying so.
- Image paths are case-sensitive on every operating system.
- Symbolic links and junctions are not followed.
- **Image orientation:** plane cards are landscape. A portrait image (taller than wide) is turned 90° clockwise when shown, for a pack's own images and for Scryfall's alike, because Scryfall stores Planechase cards on their side. Supply portrait images rotated the way Scryfall does, or simply supply them landscape.

## Images

Bundled images are used by default and the app works offline. Turning on **Use Scryfall images when available** makes the app prefer cached images from Scryfall, download missing ones in the background at a polite rate, and cache them under the app-data `EternitiesMap/cache/scryfall/` folder. Failures fall back to the bundled image or the card-back placeholder. Downloading is only offered while the setting is on, stops as soon as Scryfall asks the app to slow down, and keeps the cache under 512 MB (oldest images are removed first); **Clear downloaded images** on the Card sets tab empties it.

## Settings, mods and logs

Data is stored in the platform's user application-data folder (`%APPDATA%\EternitiesMap` on Windows, `~/Library/Application Support/EternitiesMap` on macOS, `~/.local/share/EternitiesMap` on Linux):

- `settings.json` — game settings, pack enable/option/setting choices, Scryfall image preference
- `packs/` — user mods
- `cache/scryfall/` — downloaded Scryfall images
- `logs/` — local crash reports (`crash-*.txt`) and the app log (`logs/app.log`, at most about 256 KB, plus one older `app.log.1`); nothing is sent automatically. Your home folder and user name are taken out of both as they are written, and the players' names out of crash reports

If the app has to close because of an error it could not recover from, it says so in a message box and names the report it saved.

## Documentation

- [Design guide](docs/design-guide.md) — Blind Eternities theme tokens and contrast rules
- [Error cards](docs/error-cards.md) — error card copy and crash report notes
- [2.0 parity checklist](docs/parity-checklist.md) — 1.x features/settings mapped to 2.0 code and tests
- [2.0 rework design spec](docs/superpowers/specs/2026-12-19-avalonia-rework-design.md)
- Implementation plans: [Core](docs/superpowers/plans/2026-12-19-plan-1-core-engine.md), [Packs](docs/superpowers/plans/2026-12-20-plan-2-packs.md), [Avalonia app](docs/superpowers/plans/2026-12-20-plan-3-avalonia-app.md), [Scryfall images](docs/superpowers/plans/2026-12-20-plan-4-scryfall-images.md), [Release and legacy removal](docs/superpowers/plans/2026-12-22-plan-5-release-and-legacy-removal.md)

## License and credits

This project's code is licensed under the GNU GPL v3 — see [LICENSE](LICENSE). The card images under `packs/` are not covered by that licence: official cards belong to Wizards of the Coast, and the fan-made sets belong to their creators and are included with their permission. The embedded Planewalker and Planewalker Dings fonts remain separately licensed under the SIL Open Font License 1.1 ([`OFL.txt`](src/EternitiesMap.App/Assets/Fonts/OFL.txt)). Eternities Map is unofficial Fan Content permitted under the Fan Content Policy. Not approved/endorsed by Wizards. Portions of the materials used are property of Wizards of the Coast. ©Wizards of the Coast LLC. Third-party library/font notices are in [`THIRD-PARTY-NOTICES.txt`](THIRD-PARTY-NOTICES.txt); card-set credits, font licences, and symbol provenance are listed in [`src/EternitiesMap.App/Assets/credits.txt`](src/EternitiesMap.App/Assets/credits.txt) and [`docs/design-guide.md`](docs/design-guide.md).
