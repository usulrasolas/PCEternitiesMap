# 1.x card data table (`cards-1x.json`)

Reviewed data for the PackConverter: one entry per 1.x card number 1–278
(card 0 is the card back and is not listed) plus the metadata of the 14
built-in packs. Built once on 2026-12-20; the network (Scryfall) was used only
while building this table. Nothing reads Scryfall at build, test or run time.

## File layout

```json
{ "packs": [ { "id", "name", "description", "defaultEnabled", "options": [], "settings": [] } ],
  "cards": [ { "n", "pack", "id", "name", "kind", "scryfallId", "counterName",
               "requiresOption", "status", "behaviours": [ { "type", ...params } ],
               "source", "verified" } ] }
```

- `source` is the 1.x image, relative to the `EternitiesMap/` folder of the 1.x app.
- `id` is the slug of `name` (lowercase, non-alphanumerics → `-`, dashes collapsed and trimmed).
  No pack has two cards with the same slug, so no `-2` suffix was needed.
- `verified`: `scryfall+image` = name from Scryfall, confirmed on the 1.x image;
  `image` = name read off the 1.x image (for `moc`, then matched to Scryfall by exact name).
  No card is `scryfall` only.
- `images.sha256.json`: SHA-256 of every committed built-in pack image, keyed by
  `<packId>/images/<file>`; `ConverterTests.CommittedPackImages_MatchReviewedHashes` enforces it.
- Names use ASCII apostrophes (`'`) where the images print a curly one (`’`), and the
  Scryfall spelling "Aether" where the pca images print "Æther" (Chaotic Aether, The Aether Flues).
- Pack names/descriptions are adapted from 1.x labels: the start-menu checkbox
  labels (`MainMenu.Designer.vb`) with "(Default Off/On)" removed.

## Method per pack

| Pack | 1.x numbers | Method | Scryfall |
|---|---|---|---|
| `pca` | 1–86 | Alphabetical hypothesis (below), then **every** image's title bar viewed (86/86 match) | `opca` card `id` |
| `moc` | 254–278 | Every image's title bar transcribed, matched to `set:moc (type:plane or type:phenomenon)` by exact name, lowest collector number print | `moc` card `id` |
| `amonkhet-me`, `fiora-me`, `ixalan`, `geekchase`, `pc2019`, `pc2017`, `ixalan-me`, `kaladesh-me`, `extras-me`, `phenomena-me`, `tarkir-me`, `theros-me` | 87–253 | Every image's title bar and type line transcribed (fan sets) | none |

`kind`: Scryfall `type_line` for pca/moc; for the fan sets, the 1.x phenomenon lists,
cross-checked against the type line on every image (see anomaly 1).

### pca alphabetical hypothesis

Hypothesis: 1.x numbers 1–86 are the 86 `opca` cards (`https://api.scryfall.com/cards/search?q=set:opca&unique=prints`)
sorted by full English name with ordinal string comparison ("The …" under T).

Verification views (title bar crop of `Resources/cards/cN.jpg`), all **match**:

| 1.x | Expected (sorted Scryfall) | Read on image |
|---|---|---|
| c1 | Academy at Tolaria West | Academy at Tolaria West ✓ |
| c4 | Aretopolis | Aretopolis ✓ |
| c9 | Chaotic Aether | Chaotic Æther ✓ |
| c20 | Grand Ossuary | Grand Ossuary ✓ |
| c26 | Interplanar Tunnel | Interplanar Tunnel ✓ |
| c38 | Mirrored Depths | Mirrored Depths ✓ |
| c40 | Mount Keralia | Mount Keralia ✓ |
| c43 | Naar Isle | Naar Isle ✓ |
| c53 | Pools of Becoming | Pools of Becoming ✓ |
| c64 | Spatial Merging | Spatial Merging ✓ |
| c65 | Stairs to Infinity | Stairs to Infinity ✓ |
| c72 | The Aether Flues | The Æther Flues ✓ |
| c77 | The Hippodrome | The Hippodrome ✓ |
| c80 | Time Distortion | Time Distortion ✓ |
| c86 | Windriddle Palaces | Windriddle Palaces ✓ |

The hypothesis held on these 15, and the remaining 71 pca images were then viewed too:
all 86 match, so every pca card is `scryfall+image`. The eight pca phenomena
(9, 26, 39, 42, 52, 57, 64, 80) are exactly the 1.x pca phenomenon list.

## Names read from images vs Scryfall

- **From Scryfall, confirmed on the image (86):** 1–86 (pca).
- **Read from the image (192):** 87–253 (all fan sets) and 254–278 (moc, then matched to
  Scryfall; all 25 names matched an `moc` print exactly).

## Behaviours

### From 1.x flags (as specified)

| n | Card | Behaviours |
|---|---|---|
| 4 | Aretopolis | `thresholdPlaneswalk` (`count: setting:aretopolisMax`, `resetAfter: setting:aretopolisReset`), `chaosReminder` "Draw a card for each {counterName} counter on {card} ({counters})" |
| 43 | Naar Isle | `onLeaveReset` (`enabled: setting:naarReset`) |
| 40 | Mount Keralia | `onLeaveReminder` "{card} deals {counters} damage to each creature and each planeswalker" (1.x set this flag on card 0 by mistake) |
| 53 | Pools of Becoming | `chaosRevealResolve` count 3 |
| 65 | Stairs to Infinity | `chaosScryTop` count 1 |
| 118 | The Holodeck | `chaosPlaneswalkThenChaos` "Planeswalk, then treat any planar die result as chaos and resolve the new plane's chaos ability" |
| 257 | The Fertile Lands of Saulvinia | `chaosRevealResolve` count 1 |
| 26 | Interplanar Tunnel | `phenomenonPickToTop` reveal 5 |
| 64 | Spatial Merging | `phenomenonMergePlanes` |
| 9, 97, 98, 108, 172, 208, 220 | Chaotic Aether, Blessing of the Shapers, Bloodfast, Savage Instinct, Spatial Twining, Planar Flooding, Titan's Landing | `persistUntilPlaneswalk` |

### From card text (Scryfall `oracle_text`, pca and moc)

Every pca/moc oracle text containing "counter" was read. Current Oracle wording says
"Whenever chaos ensues" where the printed cards say "Whenever you roll {CHAOS}"; both were
treated as the chaos trigger. Only counters put **on the plane itself** count (counters put
on creatures/permanents, e.g. Bant, Edge of Malacol, Ten Wizards Mountain, Towashi, are not
plane counters and get no behaviour).

| n | Card | Added | Justifying sentence |
|---|---|---|---|
| 4 | Aretopolis | `counterOnEnter` 1, `counterOnUpkeep` 1 (message "{player} gains {counters} life ({card})"), counterName `scroll` | "When you planeswalk to Aretopolis and at the beginning of your upkeep, put a scroll counter on Aretopolis, then you gain life equal to the number of scroll counters on it." |
| 4 | Aretopolis | `counterOnChaos` 1 | "Whenever chaos ensues, put a scroll counter on Aretopolis, then draw cards equal to the number of scroll counters on it." |
| 43 | Naar Isle | `counterOnUpkeep` 1 (message "{card} deals {counters} damage to {player}"), counterName `flame` | "At the beginning of your upkeep, put a flame counter on Naar Isle, then Naar Isle deals damage to you equal to the number of flame counters on it." |
| 32 | Kilnspire District | `counterOnEnter` 1, counterName `charge` | "When you planeswalk to Kilnspire District and at the beginning of your first main phase, put a charge counter on Kilnspire District, then add {R} for each charge counter on it." |

Not automated in 2.0 (trigger timing not supported yet; candidate for a future
`counterOnEndStep` / main-phase behaviour):

- **32 Kilnspire District**: the counter "at the beginning of your first main phase"
  ("When you planeswalk to Kilnspire District and at the beginning of your first main phase,
  put a charge counter on Kilnspire District, …"). Only the planeswalk-to part is automated
  (`counterOnEnter` above).
- **40 Mount Keralia**: "At the beginning of your end step, put a pressure counter on Mount
  Keralia." It keeps `counterName` `pressure` and its `onLeaveReminder`, which fires only
  if counters were added by hand.

No moc plane puts a counter on itself.

## Options, settings, status

- `pc2019` options (all default off, as in 1.x): `ixalanGame` → 156, `monarch` → 176,
  `contraption` → 173, `commanderCards` → 145 and 170.
- `pca` settings: `aretopolisMax` (int 10, 1..99), `aretopolisReset` (bool true), `naarReset` (bool false).
- `status: "unsupported"`: 149 Glacial Prison, 164 Past Blast!, 166 Salivation Chamber,
  167 Digestion Chamber, 168 Eradication Chamber, 183 Your God-Pharaoh Has Returned,
  267 Norn's Seedcore — names checked on the images.
- The 1.x "Bosses (Marit Lage and Nicol Bolas)" toggle is not a card option and is not included.

## Anomalies

1. **164 Past Blast!** prints type line "Phenomenon" but is missing from the 1.x
   phenomenon list given for this table. 1.x `PhenomInitalize` does disable it with the
   other phenomena, so it is recorded as `kind: phenomenon` (it is unsupported anyway).
   The printed name includes the "!".
2. No 1.x number's image belongs to an unexpected set: every `cN` lives in the folder of
   its pack range, there is exactly one file per number, and no two card images are
   byte-identical.
3. Same name in different packs (allowed: ids are unique per pack): Esper (256 moc,
   193 pc2017), Ghirapur (258 moc, 195 pc2017, 229 kaladesh-me), Nyx (268 moc,
   162 pc2019, 206 pc2017, 251 theros-me), Meletis (204 pc2017, 250 theros-me),
   Queen's Bay (106 ixalan, 227 ixalan-me — different art).
4. Fan-set spellings kept as printed: 131 "Rivendel", 115 "The USS Enterprise 1701 D",
   138 "The T.A.R.D.I.S.", 140 "Washington DC, 2277", 120 "Illium".
5. Images c8, c24, c38, c70, c71 are 1341×938 while the other pca images are 1490×1080
   (cosmetic only).
6. No image was unreadable.

## Converter validation and output

`Converter.Run` validates the whole table before touching the output:

- numbers 1–278 appear once each; every `pack` matches its range; exactly the 14
  built-in packs are declared once each; only `pca` and `moc` have `defaultEnabled: true`;
  pack `name` and `description` are present, and pack/option/setting/card ids follow
  the character rules (ids unique per pack, options/settings ids unique per pack).
- option declarations have labels and boolean `default` values and valid parents;
  setting declarations have exact `bool`/`int` types, valid labels, whole-number or
  boolean defaults, `min <= max` and defaults inside the declared range.
- card `kind` is `plane` or `phenomenon`, optional `scryfallId` is a GUID,
  `requiresOption` references a declared option, behaviours are known and construct
  through `BehaviourRegistry.TryCreate`, and `setting:` references in setting-capable
  parameters are declared with the matching type (`int` for `thresholdPlaneswalk.count`,
  `bool` for the boolean setting parameters; free-text message parameters are not
  resolved).
- card `status` is only `null` or `"unsupported"`, and the unsupported cards are exactly
  the seven reviewed cards recorded in `tools/PackConverter/reviewed-unsupported.json`
  (checked by number, pack, id and name; swapping, renaming, adding or removing one is
  rejected).
- every `source` path is relative to the legacy root, inside it, contains no `:`
  (ADS/drive), `\` or control characters, and no source file or parent segment is a
  reparse point/symlink.

Output is built in a fresh staging directory next to the output root and swapped into
place only after validation and all writes succeed. The output root is therefore clean:
stale files inside generated pack folders and stale sibling folders inside the output
root are removed, while paths outside the output root are never touched. `Program`
prints `ERROR: ...` and exits 1 on unexpected failures (bad input file, JSON or IO).
