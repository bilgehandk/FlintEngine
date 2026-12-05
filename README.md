<p align="center">
  <img src="Docs/images/logo.png" alt="Flint logo" width="180">
</p>

<h1 align="center">Flint</h1>

<p align="center">
  <strong>A small, fast game engine on top of Unity 6, for 2D games and for card, board and puzzle games in 3D.</strong>
</p>

<p align="center">
  <strong>English</strong> · <a href="README.tr.md">Türkçe</a><br>
  <a href="https://bilgehandk.github.io/FlintEngine/">Documentation</a> ·
  <a href="https://bilgehandk.github.io/FlintEngine/sample-game.html">Sample game</a> ·
  <a href="https://bilgehandk.github.io/FlintEngine/studio.html">Editor</a> ·
  <a href="https://bilgehandk.github.io/FlintEngine/roadmap.html">Roadmap</a>
</p>

## Performance

**Measured on a desktop only; phone measurements are pending.** On an Apple M2 Pro (macOS Mono player), the largest measured number of moving sprites that fits in **8.3 ms** (120 FPS) is **500,000 with Flint**, 200,000 with a Burst job and mesh written by hand for this one scene (C2), and 10,000 with optimized SpriteRenderers (C1). A hand-written Godot `MultiMesh` reaches **1,000,000**.

So on this machine Flint is far ahead of SpriteRenderer setups (11 to 48 times from 5,000 sprites up). Against hand-written Unity code it is **behind at 10,000 and 25,000** sprites, **level at 5,000 and 50,000** and **ahead from 100,000** (a third less from 200,000), while it also culls and sorts every frame. Against **Godot 4.7.2 with C#** it is 14 to 33 times ahead of one `Sprite2D` node per sprite from 25,000 up, but **a hand-written Godot `MultiMesh` beats it from 100,000 sprites, by about two times from 200,000** ([details](#against-godot)).

Large scenes are prepared on every core; at 50,000 sprites that took the preparation in the editor from 0.57 to 0.20 ms ([how](https://bilgehandk.github.io/FlintEngine/rendering.html#cores)).

<p align="center">
  <img src="Docs/src/assets/perf/macos-mac14-10-mono-frame-log.svg" alt="Median frame time by sprite count for C0, C1, C2, Flint A and Flint B, log scale" width="760">
</p>
<p align="center">
  <img src="Docs/src/assets/perf/macos-mac14-10-mono-threads.svg" alt="Main thread, render thread and GPU time at 100,000 sprites" width="760">
</p>

Evidence: [`Perf/evidence/2026-12-06-macos-sprites-7bc2ba7`](Perf/evidence/2026-12-06-macos-sprites-7bc2ba7) · raw data: [`Perf/data/results.csv`](Perf/data/results.csv)

Median frame time in milliseconds, three runs, Apple M2 Pro, macOS 15.6.1, Unity 6000.3.7f1, Mono player, Burst on, commit `7bc2ba7`. ⚠ marks runs that differ by more than 10%. One SpriteRenderer per sprite was not run beyond 100,000.

| Sprites | C1: optimized Unity | C2: hand-written job + mesh | Flint A (mesh) | Flint B (instancing) |
|---|---|---|---|---|
| 1,000 | 0.60 | 0.14 ⚠ | 0.20 | 0.11 |
| 5,000 | 2.20 | 0.20 | 0.20 ⚠ | 0.20 |
| 10,000 | 4.41 | 0.20 | 0.30 ⚠ | 0.30 |
| 50,000 | 31.8 | 0.70 | 0.70 ⚠ | 0.71 |
| 100,000 | 71.4 | 1.79 | 1.50 ⚠ | 1.40 |
| 200,000 | not measured | 4.40 | 2.90 | 2.70 |
| 500,000 | not measured | 10.9 ⚠ | 7.41 | 7.20 |
| 1,000,000 | not measured | 25.0 ⚠ | 15.7 | 14.9 |
| Mixed game scene | not measured | not measured | not measured | not measured |
| Any phone | not measured | not measured | not measured | not measured |

<a id="against-godot"></a>**Against Godot (C#)**

The same scene, from the same random generator, in a Godot 4.7.2 release export (.NET 9, Mobile renderer, Metal), measured on the same Mac the same day, three runs, same commit.

| Sprites | Godot: one `Sprite2D` node each | Godot: hand-written `MultiMesh`, filled on every core | Flint A (mesh) |
|---|---|---|---|
| 1,000 | 0.41 | 0.41 ⚠ | 0.20 |
| 5,000 | 0.77 | 0.41 ⚠ | 0.20 ⚠ |
| 10,000 | 1.60 | 0.44 ⚠ | 0.30 ⚠ |
| 25,000 | 6.88 | 0.52 ⚠ | 0.50 ⚠ |
| 50,000 | 18.6 | 0.89 ⚠ | 0.70 ⚠ |
| 100,000 | 49.4 | 1.28 ⚠ | 1.50 ⚠ |
| 200,000 | not measured | 1.32 ⚠ | 2.90 |
| 500,000 | not measured | 4.05 ⚠ | 7.41 |
| 1,000,000 | not measured | 7.94 ⚠ | 15.7 |

- **Godot's hand-written `MultiMesh` is faster than Flint from 100,000 sprites up:** 15% at 100,000 and about twice from 200,000. It sends 48 bytes a sprite to the GPU each frame where Flint's mesh path sends 96; that is the likely cause, not yet a proven one. It neither culls nor sorts.
- Up to 50,000 Flint is level or ahead, but a Godot scene with one sprite already takes 0.39 ms here, so differences near that say little.
- Godot's nodes are far behind Flint (14 to 33 times from 25,000) and ahead of Unity's SpriteRenderers.
- This replaces the measurement of the day before, which found a floor of 1.7 ms and could give no verdict; it was taken while other programs were busy. One of today's three `MultiMesh` runs still sat near 6.9 ms from 10,000 sprites up; the median leaves it out and the mark shows it.

Evidence: [`Perf/evidence/2026-12-06-macos-sprites-godot-7bc2ba7`](Perf/evidence/2026-12-06-macos-sprites-godot-7bc2ba7)

Garbage: every Unity and Flint path allocated 0 B a frame in this benchmark, measured in a development player ([evidence](Perf/evidence/2026-12-05-macos-sprites-development-187d797)).

Flint does not shrink or speed up the start of a Unity game: next to an empty project the sample adds 2.5 MB to the Android bundle and 0.1 s to a macOS start ([evidence](Perf/evidence/2026-12-03-macos-startup-size-058d554)).

**Reproduce it**

```bash
tools/test.sh all
```

```bash
tools/bench.sh macos 3
```

```bash
tools/startup_size.sh
```

```bash
tools/bench_godot.sh measure 3
```

The benchmark script builds the player, runs every path in its own process, adds rows to the data file and redraws the charts. The Godot script downloads nothing: its header lists the files it expects.

> **Limitations**
> - No phone, tablet or Windows measurement, and no usable Web timing. These numbers say nothing about phones.
> - Godot: frame times only; memory, phones and its other exports are not measured.
> - One computer, Unity `6000.3.7f1`, a Mono player (not IL2CPP), the Built-in render pipeline (no URP variant of C1 yet), vSync off, a 1280×720 window.
> - Only moving sprites, all of them visible. A mixed game scene, phone start-up, heat and battery are not measured.
> - Many medians under 2 ms fall on steps of about 0.1–0.2 ms. The cause is not established, so differences that small mean little.
> - There are no device photos or Profiler captures yet; the evidence is the raw reports and player log lines.

[All numbers and the method](https://bilgehandk.github.io/FlintEngine/performance.html#comparison)

<p align="center">
  <img src="Docs/src/assets/game-run.gif" alt="Ember Run, the sample game, on a wide screen" width="560">
  <img src="Docs/src/assets/game-phone.gif" alt="The same game on an upright phone" width="146">
</p>

## What is Flint?

Unity opens the window, reads input, plays sound, talks to the GPU and builds your app. **Everything else is Flint:** your game objects, movement, collision, animation, UI and the preparation of every frame.

Use it if you make 2D, card or board games with many things on screen and want to know exactly what your code costs.

- **Fast on a desktop:** 50,000 moving sprites take about 0.7 ms per frame on an Apple M2 Pro; see [Performance](#performance) for what that is compared with.
- **No garbage:** the game loop allocates 0 bytes per frame, and tests check it.
- **Tested:** more than 1,000 tests, including performance tests that fail on a slowdown.
- **Documented:** flowcharts and interactive demos, in English and Turkish.

> **Status: early.** Tested on one computer (Apple M2 Pro) and in the iOS Simulator. It has not been measured on a phone. The Web build runs in headless Chrome (3.38 MB with Brotli) but has no trusted timing yet; Windows has not been tried.

## Add it to your own project

In *Window → Package Manager → + → Add package from git URL*, add these five in order, then choose *Flint → New 2D Game* and press **Play**.

```text
https://github.com/bilgehandk/FlintEngine.git?path=/Packages/com.studio.flint.core
https://github.com/bilgehandk/FlintEngine.git?path=/Packages/com.studio.flint.core3d
https://github.com/bilgehandk/FlintEngine.git?path=/Packages/com.studio.flint.host
https://github.com/bilgehandk/FlintEngine.git?path=/Packages/com.studio.flint.host3d
https://github.com/bilgehandk/FlintEngine.git?path=/Packages/com.studio.flint.tools
```

[Details](https://bilgehandk.github.io/FlintEngine/getting-started.html#install) · [Coming from Unity](https://bilgehandk.github.io/FlintEngine/from-unity.html)

## Try it in three steps

You need Unity `6000.3.7f1`.

1. Clone the repository.

   ```bash
   git clone https://github.com/bilgehandk/FlintEngine.git
   ```

2. Open the folder in Unity Hub.
3. Open `Assets/Game/Scenes/Arcade.unity` and press **Play**.

Walk with the arrows or WASD (or drag), dash with Space or a tap, pause with Return.

## A taste of the code

```csharp
using var world = new World(entityCapacity: 1000);
var positions = world.Register<Position2D>(1000);
var velocities = world.Register<Velocity2D>(1000);

var entity = world.CreateEntity();
positions.Add(entity, new Position2D { Value = new float2(0, 0) });
velocities.Add(entity, new Velocity2D { Value = new float2(60, 0) });

// Moves every entity in one Burst compiled job.
new IntegrateVelocityJob
{
    Positions = positions.View(),
    Velocities = velocities.View(),
    DeltaTime = 1f / 60,
}.Run();
```

Coming from Unity? Scripts can be written like a `MonoBehaviour` (`Start`, `Update`, `Instantiate`, `OnTriggerEnter2D`):
see [Behaviours](https://bilgehandk.github.io/FlintEngine/behaviours.html) and try **Flint → Play Ember Run (Behaviours)**.
Scenes can be [put together in the Unity editor](https://bilgehandk.github.io/FlintEngine/authoring.html): **Flint → Play Gems**.

Text uses [TrueType fonts compiled into the atlas](https://bilgehandk.github.io/FlintEngine/text.html), Turkish letters included (Noto Sans, SIL OFL 1.1).

## What is inside

| Area | What you get |
|---|---|
| Game objects | Entities and components, command buffer, deterministic fixed time step, replay |
| Drawing | One Burst job for culling and sorting, pixel-perfect camera, bitmap text |
| Input | Keyboard, mouse, touch, gamepad (not yet tried on a real pad), gestures |
| Game feel | Sprite animation, tweens, Burst particles, sound effects and music, menus and HUD |
| World | Box and circle collision, tile levels |
| Content | Atlas packer, JSON scenes compiled to binary, prefabs, saving |
| Editor | **Flint Studio**: scenes and tiles, move, rotate and scale handles, keyframe timelines, resizable panels, console, prefabs, tables, sheet slicing, templates, device screen previews, UI designer, animation and effect editors |
| Cards and match three | Dragging, undo, fanned hands, two sided cards, [match three rules](https://bilgehandk.github.io/FlintEngine/genres.html) |
| 3D | For card, board and puzzle games ([plan](https://bilgehandk.github.io/FlintEngine/decisions.html#round-37)). [Core, drawing, model files, picking and a Studio view](https://bilgehandk.github.io/FlintEngine/three-d.html) are there, with [3D timelines](https://bilgehandk.github.io/FlintEngine/three-d.html#timelines), 3D prefabs and a [match three sample](https://bilgehandk.github.io/FlintEngine/sample-game.html#jewels-3d). [Measured](https://bilgehandk.github.io/FlintEngine/performance.html#three-d) in macOS and Web players on one Mac; not on a phone or Windows |
| Building | Command line builds with a size check |

## Flint Studio, the editor

A window inside Unity (*Flint → Studio*) **or an application of its own** for macOS and Windows: place sprites, paint tiles, edit values and press play. Unity builds the application once; after that it is needed only to build games ([how](https://bilgehandk.github.io/FlintEngine/studio-app.html)). The Windows application has never been run on Windows.

```bash
tools/studio_app.sh macos
```

```bash
tools/studio_app.sh open
```

<p align="center">
  <img src="Docs/src/assets/studio-app.png" alt="Flint Studio running as a macOS application" width="720">
</p>

<p align="center">
  <img src="Docs/src/assets/studio-timeline.png" alt="The animation timeline in Flint Studio" width="720">
</p>

It starts on your recent projects, and what you need is a right click or a few letters away: a menu in the scene, a searchable list of components and of shortcuts (⌘/), renaming with F2, and a note for what just happened. Scenes open in tabs and panels can be moved; entities are copied and pasted; renaming an asset changes what refers to it, and a deleted one can be brought back; a script page reads and changes the C# of the game. It is [still behind Godot and Unity](https://bilgehandk.github.io/FlintEngine/studio.html#compare) in floating windows, code completion, debugging scripts and more.

<p align="center">
  <img src="Docs/src/assets/studio-start.png" alt="The start screen with recent projects" width="356">
  <img src="Docs/src/assets/studio-scene-menu.png" alt="The menu of the scene view" width="356">
</p>

<p align="center">
  <img src="Docs/src/assets/studio-components.png" alt="Adding a component by typing" width="356">
  <img src="Docs/src/assets/studio-shortcuts.png" alt="The searchable list of shortcuts" width="356">
</p>

<p align="center">
  <img src="Docs/src/assets/studio-tabs.png" alt="Scenes in tabs" width="356">
  <img src="Docs/src/assets/studio-scripts.png" alt="The script page" width="356">
</p>

Curves between keys, parents and prefabs, a sound mixer and an input map are edited in the same place:

<p align="center">
  <img src="Docs/src/assets/studio-curve.png" alt="A curve between two keys" width="356">
  <img src="Docs/src/assets/studio-prefab.png" alt="A child entity and a prefab copy" width="356">
</p>

<p align="center">
  <img src="Docs/src/assets/studio-mixer.png" alt="The sound mixer" width="356">
  <img src="Docs/src/assets/studio-input.png" alt="The input map" width="356">
</p>

See any phone or desktop screen, check atlases and performance budgets, and design menus:

<p align="center">
  <img src="Docs/src/assets/studio-performance.png" alt="Performance tab on a desktop screen" width="356">
  <img src="Docs/src/assets/ui-designer.png" alt="UI designer" width="356">
</p>

The first 3D drawing, for card and board games (made in code):

<p align="center">
  <img src="Docs/src/assets/three-d-table.png" alt="A 3D card table with shadows" width="720">
</p>

The match three sample with its board in 3D, in the iOS Simulator:

<p align="center">
  <img src="Docs/src/assets/jewels-3d.png" alt="Jewels in 3D" width="236">
</p>

It starts you off with layouts for common genres:

<p align="center">
  <img src="Docs/src/assets/template-platformer.png" alt="Platformer template" width="236">
  <img src="Docs/src/assets/template-rpg.png" alt="RPG room template" width="236">
  <img src="Docs/src/assets/template-cards.png" alt="Card table template" width="236">
</p>

The templates are level layouts with placeholder art, not finished game rules.

## Editor microbenchmarks

Medians on an Apple M2 Pro with Burst on, measured in the Unity editor, not in a player. [Method and all numbers](https://bilgehandk.github.io/FlintEngine/performance.html#measurements).

| What is measured | Time | Budget |
|---|---|---|
| Move 100,000 entities | 0.14 ms | 0.5 ms |
| Create and destroy 10,000 entities | 0.78 ms | 4 ms |
| Prepare 50,000 Y sorted sprites for drawing | 0.41 ms | 4 ms |
| Collision of 5,000 moving bodies | 0.53 ms | 2 ms |
| Animate 100,000 sprites | 0.50 ms | 1 ms |
| Move 100,000 particles and make sprites of them | 0.42 ms | 2 ms |

## Run the tests

```bash
tools/test.sh all
```

## Folders

```
Packages/com.studio.flint.core    the engine (no Unity scene code)
Packages/com.studio.flint.core3d  3D for boards and cards (meshes, camera, model files)
Packages/com.studio.flint.host    the layer that talks to Unity
Packages/com.studio.flint.host3d  draws the 3D under the sprites
Packages/com.studio.flint.tools   editor, content compiler, builds
Assets/Game                       sample game
Docs/src                          documentation sources
tools/                            test, build, documentation and screenshot scripts
```

## Join in

Questions, bug reports and pull requests are welcome. Read [Contributing](CONTRIBUTING.md) first. If Flint is useful to you, a ⭐ helps others find it.

License: [MIT](LICENSE)
