# Translations

| Language | Code | Status |
|---|---|---|
| English | `en` | source |
| Spanish | `es` | **Not Checked by Native Speaker** |
| German | `de` | **Not Checked by Native Speaker** |
| French | `fr` | **Not Checked by Native Speaker** |
| Japanese | `ja` | **Not Checked by Native Speaker** |

## What is translated
The interface: menus, buttons, status line, messages, settings and screen-reader names, and the labels and reminder
messages of the built-in card packs. **Not** translated: card names and rules text (they are images), the error cards,
crash reports, the app log and pack-author warnings.

## Glossary
| English | German | Spanish | French | Japanese | Source |
|---|---|---|---| --- |---|
| Plane | Welt | Plano | plan | 次元 | printed cards |
| Phenomenon | Phänomen | Fenómeno | phénomène | 現象 | printed cards |
| Planeswalk | weltenwandern | caminar por los planos | se transplaner | プレインズウォーク | printed cards |
| Chaos | Chaos | caos | chaos | カオス | printed cards |
| Planar deck | Weltendeck | mazo planar | deck planaire | 次元デッキ | printed cards |
| Planar die | Weltenwürfel | dado planar | dé planaire | 次元ダイス | printed cards |
| Counter | Marke | contador | marqueur | カウンター | printed cards |
| The map (of the table) | Spielfeld | mapa | plateau | マップ | ours: "Karte" and "carte" already mean card |
| Contraption | Gerät | Aparato | appareil | からくり (not confirmed on a card) | printed card (Steamflogger Boss) |
| Hellride | Hellride | hellride | hellride | ヘルライド | ours: no printed term found |

"Printed cards" means the Planechase and March of the Machine printings in that language on Scryfall.
German and Spanish address the player informally (du, tú); French uses vous, as the French cards do; Japanese uses
です/ます in messages and short nouns on buttons. Japanese text is drawn with the bundled Noto Sans JP.

French puts a non-breaking space before `: ; ? !` and inside « ». Avoid "de" before a `{0}` that holds a name: it
would need to become "d'" before a vowel.

Where space is tight the wording is shorter than the glossary: the Spanish button reads "Caminar".

## How to review a language
1. Read the three files: `src/EternitiesMap.App/Strings.<code>.resx`, `src/EternitiesMap.Core/CoreStrings.<code>.resx`
   and `src/EternitiesMap.Packs/PackStrings.<code>.resx`. The English file beside each has comments that say what
   `{0}`, `{1}` stand for.
2. Read the pack strings in `tools/PackConverter/data/cards-1x.json` (`strings.<code>` under each pack), and run the
   converter to rewrite `packs/*/pack.json`.
3. When you have checked everything, set `ReviewStatus` to `Reviewed` in the three `.resx` files and update the table
   above. The app then drops the "Not Checked by Native Speaker" note.
4. Run `dotnet test EternitiesMap2.sln -c Release --filter "Category!=Network"`. It checks keys, placeholders, game
   terms and that the text fits on screen.

## Translating a card pack of your own
Add an optional block to `pack.json`. Anything left out stays English.

```json
"strings": {
  "es": {
    "name": "…", "description": "…",
    "options": { "<option id>": "…" }, "settings": { "<setting id>": "…" },
    "counters": { "<English counter name>": "…" },
    "messages": { "<English message>": "… with the same {placeholders} …" }
  }
}
```
