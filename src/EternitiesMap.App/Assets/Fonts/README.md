# Embedded fonts

| File | Family | Use |
| --- | --- | --- |
| `Planewalker.ttf` | Planewalker | Title face (menu tabs, headings, player names) |
| `PlanewalkerDings.otf` | Planewalker Dings | Symbol font; the character `"` draws the planeswalker symbol |

Author: Neale Davidson, Pixel Sagas (http://www.pixelsagas.com).

These fonts are used under the Pixel Sagas freeware EULA (`Pixel Sagas Font License.txt`, verbatim), which allows
embedding in software. They are **not** covered by this project's GPLv3.

Written permission from the author to include the fonts in this repository and in release downloads has been
requested.

## Planeswalker and chaos symbols

The planeswalker and chaos symbols are trademarks of Wizards of the Coast LLC, traced from fan-wiki images and used under the Wizards of the Coast Fan Content Policy.

They are vector paths (`PlaneswalkerSymbol` and `ChaosSymbol` in `Styles/Theme.axaml`); no image file is shipped.
The Planewalker Dings font stays packaged (`SymbolFont`) but the Planeswalk button now uses the vector symbol.
