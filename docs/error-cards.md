# Error cards

The 12 error cards were designed by usulrasolas in [PCEternitiesErrorCards](https://github.com/usulrasolas/PCEternitiesErrorCards) (GPL-3.0).
The app bundles all 12 texts in `src/EternitiesMap.App/Assets/error-cards.json` and draws them itself (`Controls/ErrorCardView`); artwork is not bundled yet.
**10 of the 12 are wired to runtime situations** (below); the other 2 are data/gallery-only: they load into `ErrorCards.All` and appear in the error-card gallery test/screenshot, but nothing in the app triggers them yet.

## Where they appear

| Card | Wired by | When |
|---|---|---|
| An Empty World (`no-planes`) | `ErrorCards.NoPlanes` in `StartMenuViewModel` | New Game with no usable cards enabled |
| Something Has Gone Wrong (`unhandled-exception`) | `ErrorCards.Unhandled` in `CrashReporter` | An error on the UI thread: the app keeps running; OK, Copy report, Report on GitHub, Open log folder, Quit |
| The End of Everything (`critical-logic`) | `ErrorCards.CriticalLogic` in `App` startup | On the next start after a crash that closed the app |
| Multiverse Degradation Detected (`major-logic`) | `ErrorCards.MajorLogic` in `BoardViewModel.Run` and `StartMenuViewModel.NewGame` | New Game failed with a bug (nothing was started), or a game action threw inside the engine with no card to blame. The engine put its state back, so the details say the action was cancelled and play can go on; same buttons as above. A failure after the engine acted (announcing or drawing the result) is still "Something Has Gone Wrong" |
| Minor Universal Correction (`minor-logic`) | `ErrorCards.MinorLogic` in `BoardViewModel` | A game event the app has no text for. No card over the window: a warning toast carrying the card's name, and a "Crash reports" button in the Log |
| Betwixt The Aether Itself (`invalid-plane`), A Tree Falls, and Leaves No Trace (`invalid-phenomenon`) | `StandIns` from `BoardViewModel.Run` and `StartMenuViewModel` | The first card in a game whose own behaviour threw. See *Stand-in cards* below |
| The Place That Should Have Never Been (`critical-planar`), A ‘Minor’ Hole in Space-Time (`critical-phenomenon`) | `StandIns`, as above | Any later card in the same game whose behaviour threw: the details say to end the game |
| Hang On, This Could Get Rough (`expected-exception`) | `ErrorCards.ExpectedException` in `App` startup | The last session left its marker behind and no crash report: it may not have closed properly. See *Sessions that did not close* below |
| The other 2 (`unknown-plane`, `unknown-phenomenon`) | — | Data/gallery-only: bundled and testable (`ErrorCards.Get`, `ErrorCards.All`) but not triggered by the app yet. |

`ErrorCards.Get` never throws. An id that is not bundled, or a card file that cannot be read, gives a plain built-in fallback card that keeps the id asked for; the reason is in `ErrorCards.LoadError` and in crash reports.

### Stand-in cards

When a card's own behaviour throws (`BehaviourFailedException`, which names the card and the hook), the engine:

1. puts the game back as it was before the action, as for any failed action;
2. switches that card off for the rest of the game (`Game.Quarantined`): it stays where it is, in the deck or on the map, but none of its behaviours run. Undo does not bring it back, because the bug would come back with it.

The app then draws the card as an error card, in its cell and when zoomed, and shows the same error card as the notice, with the report. The first card to fail in a game gets `invalid-plane` or `invalid-phenomenon` (by the card's kind) and the game can go on: the same action now works. Any later card gets `critical-planar` or `critical-phenomenon`, and the notice says to end the game. A card keeps the stand-in it was given.

The stand-in's rules text is shown for the players to read; the app does not carry it out. A switched-off card is drawn as its stand-in everywhere a card is drawn: its map cell, the zoom, and the overlays for a phenomenon, a reveal, a pick or a scry. Rolling chaos on one says it has no chaos ability of its own.

A card that fails while a game is starting is switched off and the start is tried again, up to 3 such cards; the game then opens with the notice over it, naming every card that was switched off (the shuffle decides whether any of them is on the map yet). After that New Game gives up with "Multiverse Degradation Detected".

A failure with no card to blame (the engine itself) is still `major-logic`, and switches nothing off.

### Sessions that did not close

Crash reports exist only for what the crash handlers saw. A stack overflow, a fault in the graphics driver, the process being killed, or the system ending the app at shutdown leave none. `SessionMarker` catches those: a file `logs/session-<pid>.lock` (start time and version) is written when the app starts and removed when it closes properly: when the window closes, on Quit, and when the system asks the process to end (a logout or shutdown). At the next start, a marker whose process is gone belongs to a session that never reached its own closing code.

- One file per process, so two windows open at once do not report each other; a marker whose process is still running is left alone.
- A fatal crash report from the last session takes precedence: it gets "The End of Everything" with the report, as before, and the marker is just cleared.
- With only the marker, the app shows "Hang On, This Could Get Rough" (`expected-exception`, severity `notice`) and says the app *may* not have closed properly and did not record a crash. It is not known to be a fault: a forced quit looks the same. The notice has an Open log folder button and nothing to copy. The app log gets a line either way.

### Severity

Each card in `error-cards.json` has a `severity`; a card that states none, or one the app doesn't know, is `degraded` (an unknown value is noted in `ErrorCards.LoadError`).

| Severity | Meaning | Cards |
|---|---|---|
| `notice` | Expected, not a bug; nothing to report | `no-planes`, `expected-exception` |
| `recovered` | A bug the app absorbed; play goes on | `minor-logic`, `unknown-plane`, `unknown-phenomenon`, `invalid-phenomenon` |
| `degraded` | A bug that may affect this game | `major-logic`, `unhandled-exception`, `invalid-plane` |
| `fatal` | End the game or restart | `critical-logic`, `critical-planar`, `critical-phenomenon` |

`CrashReporter.Raise(cardId, exception, details)` is the one way an exception becomes a card: it writes the report (which names the card and its severity), shows the card, and offers Quit from `degraded` up. It never throws: a failure while showing the card gets a report of its own. 

While a card raised this way is still up, a further error does not replace it. The first error is the one closest to the cause, and its report is the one the buttons copy, so it stays; later ones are counted on it ("+2 more errors since this one (latest: …)"). The first 5 of them get a report of their own; the rest are counted, get a line in the app log, and the card says that not all have reports. The report of the card on screen is also kept out of the folder's tidying-up, so its Copy button always has its file. A later error that is more severe than the card on screen takes its place, since it may need Quit, and says how many came before it.

Three things make `Raise` give up, leaving the exception unhandled so that the app closes with a fatal report and the next start explains it:

- **The failure came from laying out or drawing the window** (told from the stack). Avalonia throws such an exception once and then stops painting the window, so a card would be set but never seen. On the way out the desktop host shows its own message box with the report.
- **3 errors within 2 seconds while a card is up**: a fast loop.
- **More than 10 errors on one card, however slowly**: a loop whose every round takes seconds, or a card nobody can dismiss.

An error from a dispatcher job is also seen a second time, later, as its task's unobserved exception. That second coming is recognised and not reported again.

Two cases deliberately show no card over the window:

- A game that cannot be set up (`GameSetupException`: settings out of range, duplicate or invalid cards, bad player names) shows its reason in the start menu banner. Any other exception while starting a game is a bug and gets the "Multiverse Degradation Detected" card and a report: no game was started and the player is still on the start menu.
- A game event the app has no text for (`minor-logic`) shows a warning toast, writes one non-fatal report per event type per board, and the events after it are still announced.

## Crash reports

Written to `<user data>/EternitiesMap/logs/crash-*.txt` (Linux `~/.local/share`, Windows/macOS the roaming app-data folder); the newest 20 are kept.
Each holds: version and git commit, time (UTC, and the local time with its UTC offset), whether the app closed, the error card the error stands under (also when only a toast named it, or no window was up to show it), OS and runtime, the enabled card sets and any that failed to load, the saved settings,
and during a game the map, deck, pending step, players and the last 30 messages, then the newest lines of the app log, then the full exception with inner exceptions.
Reports are local only: nothing is sent anywhere unless the player copies one into a bug report.

### Format 2

The header starts with three lines that format 1 did not have (`CrashLog`):

| Line | What it is |
|---|---|
| `Report-Format: 2` | First line after the title. Raised when the layout changes in a way a reader has to care about. |
| `Session: 1a2b3c4d` | Eight hex characters made once per run of the app: reports with the same session came from the same run. |
| `Fingerprint: 1a2b3c4d` | Eight hex characters that stand for "this bug" (`ErrorFingerprint`). |

The other header lines are as before, `Error card (shown, or only named): …` included. The body has three sections, in this order: `===== State =====`, `===== Recent log =====` (the newest 50 lines of the app log, oldest first), `===== Exception =====`.

The fingerprint is the first 8 hex characters of the SHA-256 of: the full type name of the root-cause exception, then its top 5 stack frames as `Namespace.Type.Method`. An `AggregateException` (its first inner exception), a `TargetInvocationException`, a `TypeInitializationException` and the engine's `BehaviourFailedException` are unwrapped to what they wrap. File paths, line numbers, parameter lists, the message and the numbers the compiler gives lambdas and async methods are left out, so the same bug usually gives the same fingerprint on every machine. Not always: the runtime can fold small methods into their callers as code warms up, which changes the frames, and the same fault reached by two routes has two stacks. Treat a matching code as strong evidence of the same bug, and a different code as no evidence either way. An exception that was never thrown has no frames and is fingerprinted by its type alone.

The player sees it as "Error code 1a2b3c4d" under the error card, next to where the report was saved, and **Report on GitHub** puts it at the front of the issue title (`[1a2b3c4d] Card name: details`), so reports of one bug can be found by searching for the code.

### What is taken out

Reports and the app log are redacted when they are written (`Redactor`), not when they are copied: the file on disk is already the text that is safe to paste.

| Taken out | Becomes | How |
|---|---|---|
| The home / profile folder | `~` | With either path separator, with backslashes doubled as JSON writes them, and percent-encoded as a URL writes it; case is ignored on Windows |
| The OS user name, and the profile folder's own name when it differs | `<user>` | Where it is a path segment or a whole word, never inside a longer word or a dotted name (a user called `core` must not turn `EternitiesMap.Core.Game` into nonsense). Also percent-encoded. Skipped when it is shorter than 3 characters or a word like `user`, `admin`, `root`, `home`, which would mangle the text and hide nothing |
| The players' names (reports only) | `Player 1`, `Player 2`, … | Whole words, any case, longest name first, never inside a dotted name; a name of one Latin letter or digit is skipped. Everyone who played in this run and every name typed on the start menu counts, not only the game on screen. The number is the order the reporter first saw the name in, and stays with that player for the rest of the run |

This covers the State section, the recent log and the exception text. The header is the app's own wording and is not touched.

The same cleaning is applied to what the error notice shows: the details under the card (an exception message), which also become the title of the GitHub issue, and the path the report was saved to. The on-screen text is what gets screenshotted.

What can remain, and the report says so in its "Please review this report" line: the names of the player's own card-set folders (a folder called after a person is not known to be a name), a player name of one Latin letter, unusual spellings of a path (a Windows short name such as `ANNIKA~1`, a name joined to other text as in `annika_backup`), and the time zone (the UTC offset on the `Time:` line). A report left by a version before format 2 is not redacted at all. A player name that is also an ordinary word ("Map") is replaced wherever that word stands, which can make a report read oddly but loses nothing a reader needs.

The three replacements are done one after another and independently. If one fails (in practice: a two-second limit on each, which only absurd input reaches), the others still apply, that section starts with a line `REDACTION INCOMPLETE: could not take out the …`, and the report's review line changes to say that part of it could not be cleaned. On screen, details that could not be cleaned are replaced by "The details are in the crash report."

### App log

`<user data>/EternitiesMap/logs/app.log` (`AppLog`): one line per event, each stamped with the UTC time. At about 256 KB it is renamed `app.log.1`, replacing the one before, and a new `app.log` is started, so there are never more than two files. Lines are redacted for the home folder and user name as they are written. Writing is best effort: a line that can't be written to disk is dropped without a word, and still reaches the next crash report from memory.

What feeds it: the app starting (version and session), whether the app draws on the GPU and with which renderer (one `Graphics:` line when the window is first drawn), the start-up warnings (settings that couldn't be read, card sets that failed to load or loaded with warnings), the image cache's warnings, the warnings from each reload of the card sets in the start menu, a line when the previous session did not close properly, and one line for every crash report written (fatal or not, the card, the fingerprint, the file name).

### Reporting

Bugs are reported with the issue form `.github/ISSUE_TEMPLATE/bug_report.yml`. Its fields have fixed ids (`what-happened`, `steps`, `version`, `os`, `error-card`, `error-code`, `card-sets`, `report`), and GitHub fills a field from a query parameter of the same name. **Report on GitHub** on an error card opens the form with the title, `version`, `os`, `error-card` and `error-code` filled in (`ErrorNoticeViewModel.IssueUri`). The report itself is never put in the link, which would be far too long: the player pastes it into the `report` field with **Copy report**. The form applies the `bug` label itself. Renaming a field id breaks the link's prefill, which `ErrorNoticeTests` checks against the form on disk.

## Copy edits (app copy vs. errorset.mse-set)

Card names are unchanged except the opening quote in “A ‘Minor’ Hole in Space-Time”. Mirror these in the set file if you agree.

### An Unknown Place

*text*

- before: When you planeswalk to An Unknown Place or at the beginning of your upkeep, roll the planar die once for free with no additional cost and no additional cost for other rolls this turn. This is a minor error, please make a note of it in case you encounter more errors.
- after: When you planeswalk to An Unknown Place or at the beginning of your upkeep, roll the planar die once for free. Other planar die rolls cost nothing this turn. This is a minor error. Please make a note of it in case you encounter more errors.

### Betwixt The Aether Itself

*text*

- before: All planar dice results besides {chaos} result in you planeswalking away from this plane. Please make note of what you were doing before this error occurred as this may be helpful if you encounter more errors. Please consider reporting this to the developers.
- after: Any planar die result other than {chaos} makes you planeswalk away from this plane. Please note what you were doing before this error occurred; it may help if you encounter more errors. Please consider reporting this to the developers.

### The Place That Should Have Never Been

*text*

- before: The existence of this plane proves the multiverse is broken. You should report this to the developers and end this game of Planechase Blind Eternities Map.
- after: The existence of this plane proves the multiverse is broken. Please report this to the developers and end this game of Blind Eternities Map.

### Somewhere, Something Happened

*flavor*

- before: “Sometimes you can’t be sure of what happened, just that it did happen. But then once you figure out what happened, you can’t prove if it ever happened at all. This contradiction seems fundamental all travelers paths within the multiverse.”
- after: “Sometimes you can’t be sure what happened, only that it did. But once you figure out what happened, you can’t prove it ever happened at all. This contradiction seems fundamental to every traveler’s path through the multiverse.”

### A Tree Falls, and Leaves No Trace

*typeLine*

- before: Phenomenon
- after: Phenomenon — Error

*text*

- before: An invalid or non-enabled phenomenon was invoked. This hasn’t broken the multiverse but it may be having issues. Make a note of this error for use with future errors.
- after: An invalid or disabled phenomenon was invoked. This hasn’t broken the multiverse, but it may be having issues. Make a note of this error in case more follow.

*flavor*

- before: When the fog cleared, we knew there was one less tree than before. Not a sign of disturbance to mark where it once was, not a leaf left behind, or blade of grass where it should not have been.
- after: When the fog cleared, we knew there was one less tree than before. Not a sign of disturbance marked where it once stood: not a leaf left behind, nor a blade of grass out of place.

### Minor Universal Correction

*text*

- before: A minor error has occurred and been corrected. If more errors occur, please report this and subsequent errors to the developers. More; repeated errors might indicate it’s not as fixed as we think it is.
- after: A minor error has occurred and been corrected. If more errors occur, please report this one and the ones that follow to the developers. Repeated errors might mean it isn’t as fixed as we think.

### Multiverse Degradation Detected

*text*

- before: There has been a major error that may impact this game. We are trying to fix this error. Any information about what was happening before and after you encountered this, and any other errors that occurred might help us fix it. Please consider reporting this!
- after: A major error has occurred that may affect this game. Anything you can tell us about what happened before and after it, and about any other errors you saw, will help us fix it. Please consider reporting this!

### The End of Everything

*text*

- before: We’ve encountered an Unhandled Exception. This will likely break the game. Please consider reporting what you were doing before you encountered this error, and any other errors you have encountered. Please end your game and restart this program fully.
- after: We’ve encountered an unhandled exception. This will likely break the game. Please consider reporting what you were doing before this error and any other errors you encountered. Please end your game and fully restart the program.

### Something Has Gone Wrong

*text*

- before: We’re not sure what happened, but things appear broken. You probably shouldn’t continue this game, but instead take notes about what you were doing and the state of the game and send them to the developers so they can investigate this unhandled exception.
- after: We’re not sure what happened, but things appear broken. You probably shouldn’t continue this game. Instead, note what you were doing and the state of the game, and send it to the developers so they can investigate this unhandled exception.

### Hang On, This Could Get Rough

*text*

- before: There’s some regular, unplanned, turbulence in the multiverse. This shouldn’t effect play or cause more errors. Too much...
- after: There’s some regular, unplanned turbulence in the multiverse. This shouldn’t affect play or cause more errors. Too much...

### An Empty World

*text*

- before: A multiverse with no planes isn’t a real multiverse at all. Please start a new game of Blind Eternities with at least one card set enabled. Or play in this void, if you really want to.
- after: A multiverse with no planes isn’t a real multiverse at all. Please start a new game of Blind Eternities Map with at least one card set enabled.
- note: the closing “Or play in this void, if you really want to.” was dropped. This is an error, not a playable state: New Game refuses to start without planes.

### A ‘Minor’ Hole in Space-Time

*name*

- before: A ’Minor’ Hole in Space-Time
- after: A ‘Minor’ Hole in Space-Time

*text*

- before: A phenomenon has just damaged the multiverse. We recommend making note of what you were doing right before you encountered this, as well as any other errors you have encountered them and report them to the developers. You should also restart your Planechase Blind Eternities Map game to avoid more unpredictable/uncaught errors.
- after: A phenomenon has just damaged the multiverse. Please note what you were doing right before this happened and any other errors you’ve encountered, and report them to the developers. You should also restart Blind Eternities Map to avoid more unpredictable errors.
