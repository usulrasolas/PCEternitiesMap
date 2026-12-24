# Contributing to Eternities Map

Thanks for helping improve Eternities Map! Below are a few guidelines to keep contributions smooth and easy to review.

## Did you find a bug? (Bug Report)

* Ensure the bug was not already reported by searching on GitHub under Issues.
* If you're unable to find an open issue addressing the problem, open a new one using the [bug report form](.github/ISSUE_TEMPLATE/bug_report.yml).
* Include a clear title, reproduction steps, expected behavior, app version (top of the **Credits** tab, or `EternitiesMap --version`), and screenshots if helpful.
* If the app showed an error card or closed unexpectedly, check `<user data>/EternitiesMap/logs/crash-*.txt` (`%APPDATA%\EternitiesMap\logs` on Windows, `~/Library/Application Support/EternitiesMap/logs` on macOS, `~/.local/share/EternitiesMap/logs` on Linux). The app log (`app.log`) is in the same folder. Both are local-only; feel free to attach or paste them. The app takes your home folder and user name out of both as it writes them, and the players' names out of crash reports, but please still read a report through before sharing it: it cannot know about anything else, such as the names of your own card-set folders.

## Do you have an enhancement/feature you want to suggest? (Feature Request)

We can't guarantee all requests will be possible or a high priority, but we want to make this as good as possible so all requests are encouraged!

* Ensure the request is not already open by searching on GitHub under Issues.
* Please use the [feature request template](.github/ISSUE_TEMPLATE/feature_request.md) and include as much information as possible.
* Pictures and/or step-by-step descriptions help greatly.

## Development & pull request checks

The 2.0 codebase (`EternitiesMap2.sln`) uses the **.NET 10 SDK** (pinned via `global.json`) and **Python 3** (standard library only for the contrast checker):

```bash
dotnet test EternitiesMap2.sln --configuration Release --filter "Category!=Network"
python3 tools/contrast.py
```

* **CI:** pull requests run the tests and contrast check on Linux, Windows and macOS, then publish all four targets and start each published app for 15 seconds. A branch without a pull request is not built.
* **UI changes:** Follow [docs/design-guide.md](docs/design-guide.md). Do not add new hex colour literals outside `src/EternitiesMap.App/Styles/Theme.axaml` (and the Fluent palette line in `src/EternitiesMap.App/App.axaml`), and verify contrast with `python3 tools/contrast.py`.
* **No card names or IDs in code:** Card data belongs in `packs/<packId>/pack.json`, not in `src/` or `tools/`. `NoCardNamesInSourceTests` enforces this automatically.
* **Card packs:** See the [pack format](docs/superpowers/specs/2026-12-19-avalonia-rework-design.md#82-packjson) in the design spec for adding or updating packs.

## Did you write a patch that fixes a bug? (Pull Request)

* Open a new GitHub pull request targeting `master`.
* Please keep to one pull request per bug/issue. Multiple atomic pull requests are preferred over one large one.
* Ensure the PR description clearly describes the problem, solution, and verification steps. Include the relevant issue number if applicable.
* Before submitting, please make sure code is readable and commented where necessary.

## Did you fix whitespace, format code, or make a purely cosmetic patch?

* Feel free to send this pull request with formatting changes clearly marked.
* These requests may be denied if they do not add to the readability, functionality, or robustness of the code.

## Do you intend to add a new feature or change an existing one?

* Suggest your change in the Issues section before starting large work.
* Use the issue tracker to confirm scope and receive feedback before submitting a pull request.

## Do you want to contribute to the documentation?

* Feel free to submit a pull request to any of our documentation, following the pull request guidelines above.
* Documentation is critical, so receive extra kudos from us!

Thanks for your interest! ❤️ ❤️ ❤️
