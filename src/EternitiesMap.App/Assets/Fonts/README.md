# Embedded fonts

| File | Family | Use |
| --- | --- | --- |
| `Planewalker.ttf` | Planewalker | Title face (menu tabs, headings, player names) |
| `PlanewalkerDings.otf` | Planewalker Dings | Symbol font; the character `"` draws the planeswalker symbol |
| `NotoSansJP-Regular.otf` | Noto Sans JP | Fallback for Japanese text (© 2014-2021 Adobe; unmodified, from github.com/notofonts/noto-cjk) |

Author: Neale Davidson, Pixel Sagas (http://www.pixelsagas.com).

Original copyright notices (preserved from the fonts):

- Planewalker © (Neale Davidson). 2011. All Rights Reserved
- Planewalker Dings © (Neale Davidson). 2011-2014. All Rights Reserved

These fonts are released under the **SIL Open Font License 1.1** (`OFL.txt`, verbatim). They are
**not** covered by this project's GPLv3; they remain separately licensed under the OFL.

Pixel Sagas has confirmed that Planewalker and Planewalker Dings may be included in this public
repository and in release downloads under the OFL without separate written permission. See the
current Pixel Sagas licensing policy: https://www.pixelsagas.com/?page_id=8484

## Planeswalker and chaos symbols

The planeswalker and chaos symbols are trademarks of Wizards of the Coast LLC, traced from fan-wiki images and used under the Wizards of the Coast Fan Content Policy.

They are vector paths (`PlaneswalkerSymbol` and `ChaosSymbol` in `Styles/Theme.axaml`); no image file is shipped.
The Planewalker Dings font stays packaged (`SymbolFont`) but the Planeswalk button now uses the vector symbol.
