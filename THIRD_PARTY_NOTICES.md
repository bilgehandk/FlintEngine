# Third-party notices

Flint itself is under the [MIT license](LICENSE). What follows is every third-party work that is in this repository or that a build of it contains.

## In this repository

| Work | Where | License |
|---|---|---|
| Noto Sans Regular (Latin, Greek, Cyrillic), copyright 2022 The Noto Project Authors | `Packages/com.bilgehandk.flint.tools/Fonts/NotoSans-Regular.ttf` | SIL Open Font License 1.1, text in `Packages/com.bilgehandk.flint.tools/Fonts/OFL.txt`. Keep that file next to the font. |

The sample games' sounds are synthesized in code (`Assets/Game/Audio/theme.wav` by `tools/arcade_music.py`; the two short effects `pickup.wav` and `burst.wav` were synthesized the same way, but the script that made them was not kept) and their pictures are drawn for this project. No third-party recording or picture is used, so they carry the MIT license of the repository.

## Not in this repository

- **Unity packages** (Burst, Mathematics, Collections, the Test Framework, uGUI and others) are fetched by the Unity Package Manager under their own licenses. Nothing of them is copied here. A game built with Unity is also bound by the Unity terms of the license its maker holds.
- **Godot 4 (.NET)**, used only to measure the comparison in `Perf/`, is downloaded on the machine that measures and is never committed or shipped. Godot is under the MIT license.

If you add a font, sound, picture or code that is not your own, add a line here with its license in the same change.
