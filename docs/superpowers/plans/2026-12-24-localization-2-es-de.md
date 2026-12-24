# Localization PR 2 (Spanish and German) Implementation Plan

**Spec:** `docs/superpowers/specs/2026-12-19-avalonia-rework-design.md`, `docs/superpowers/specs/2026-12-24-localization-design.md`

## Global Constraints
- English interface text stays byte-identical.
- Crash reports, app log and pack-author warnings stay English; error cards are not translated.
- Every translation file carries `ReviewStatus = NotCheckedByNativeSpeaker`.
- Informal address (tú, du). "Hellride" stays English.
- Test first for every behaviour change.

## Review Focus
1. A player name appears in a crash report under any UI language → replaced.
2. A language is changed with players already typed in → the list and order survive.
3. A mod pack with a malformed or partial `strings` block → English for what is missing, a warning for what is wrong, never a failed load.
4. A translated pack message with different `{placeholders}` → English used.
5. A saved language this build does not have → system language, else English, and the picker shows it without erasing it.

## Tasks
1. **Reports stay English.** `BoardViewModel.Describe` lists "Recent events" built from `GameEvent`s (type, card ids, quoted player names; "refused" without its text); `undo:` is a fixed word. `IUserSettingsStore.WarningIn(CultureInfo)` gives the settings warning in any language; the log uses English, the banner the chosen language.
2. **Gaps.** Standard option labels translated at display time; `CardDef.HasNamedCounter` used everywhere; `NeutralLanguage=en`; translator comments; file sizes formatted for the UI language.
3. **Pack strings.** Optional `strings.<lang>` block in `pack.json` (`name`, `description`, `options`, `settings`, `counters`, `messages` keyed by the English template), applied at load with English fallback.
4. **Translations.** `.es.resx` and `.de.resx` for App, Core and Packs; pack strings for built-in packs; glossary and leftover tests.
5. **Picker.** Settings tab: system default, English, Español, Deutsch, with "(Not Checked by Native Speaker)"; changing it reloads packs and rebuilds the start menu, keeping players and tab.
6. **Docs.** `docs/translations.md`, release note.
