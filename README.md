<p align="center">
  <img src="Docs/images/logo.png" alt="Flint logo" width="180">
</p>

<h1 align="center">Flint</h1>

<p align="center">
  <strong>A small, fast, 2D-only game engine that runs on top of Unity 6.</strong>
</p>

<p align="center">
  <strong>English</strong> · <a href="README.tr.md">Türkçe</a><br>
  <a href="https://bilgehandk.github.io/FlintEngine/">Documentation</a> ·
  <a href="https://bilgehandk.github.io/FlintEngine/sample-game.html">Sample game</a> ·
  <a href="https://bilgehandk.github.io/FlintEngine/studio.html">Editor</a> ·
  <a href="https://bilgehandk.github.io/FlintEngine/roadmap.html">Roadmap</a>
</p>

<p align="center">
  <img src="Docs/src/assets/game-run.gif" alt="Ember Run, the sample game, on a wide screen" width="560">
  <img src="Docs/src/assets/game-phone.gif" alt="The same game on an upright phone" width="146">
</p>

## What is Flint?

Unity opens the window, reads input, plays sound, talks to the GPU and builds your app. **Everything else is Flint:** your game objects, movement, collision, animation, UI and the preparation of every frame.

Use it if you make 2D games with many things on screen and want to know exactly what your code costs.

- **Fast on a desktop:** 50,000 moving sprites take about 1 ms per frame on an Apple M2 Pro (macOS Mono player). Measured on a desktop only; phone measurements are pending.
- **No garbage:** the game loop allocates 0 bytes per frame, and tests check it.
- **Tested:** more than 1,000 tests, including performance tests that fail on a slowdown.
- **Documented:** flowcharts and interactive demos, in English and Turkish.

> **Status: early.** Tested on one computer (Apple M2 Pro) and in the iOS Simulator. It has not been measured on a phone, and the Web and Windows builds have not been tried.

## Add it to your own project

In *Window → Package Manager → + → Add package from git URL*, add these three in order, then choose *Flint → New 2D Game* and press **Play**.

```text
https://github.com/bilgehandk/FlintEngine.git?path=/Packages/com.studio.flint.core
https://github.com/bilgehandk/FlintEngine.git?path=/Packages/com.studio.flint.host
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
| Editor | **Flint Studio**: scenes and tiles, templates, device screen previews, atlas and performance tabs, UI designer, animation and effect editors |
| Building | Command line builds with a size check |

## Flint Studio, the editor

A window inside Unity (*Flint → Studio*): place sprites, paint tiles, edit values and press play.

<p align="center">
  <img src="Docs/src/assets/studio.png" alt="Flint Studio" width="720">
</p>

See any phone or desktop screen, check atlases and performance budgets, and design menus:

<p align="center">
  <img src="Docs/src/assets/studio-performance.png" alt="Performance tab with a phone screen frame" width="356">
  <img src="Docs/src/assets/ui-designer.png" alt="UI designer" width="356">
</p>

It starts you off with layouts for common genres:

<p align="center">
  <img src="Docs/src/assets/template-platformer.png" alt="Platformer template" width="236">
  <img src="Docs/src/assets/template-rpg.png" alt="RPG room template" width="236">
  <img src="Docs/src/assets/template-cards.png" alt="Card table template" width="236">
</p>

The templates are level layouts with placeholder art, not finished game rules.

## Performance

Medians on an Apple M2 Pro with Burst on, measured in the Unity editor unless noted. There are no phone measurements yet. [Method and all numbers](https://bilgehandk.github.io/FlintEngine/performance.html).

| What is measured | Time | Budget |
|---|---|---|
| Move 100,000 entities | 0.14 ms | 0.5 ms |
| Create and destroy 10,000 entities | 0.78 ms | 4 ms |
| Prepare 50,000 sprites for drawing | 0.82 ms | 4 ms |
| Collision of 5,000 moving bodies | 0.53 ms | 2 ms |
| Animate 100,000 sprites | 0.50 ms | 1 ms |
| Move 100,000 particles and make sprites of them | 0.42 ms | 2 ms |
| 50,000 moving sprites, whole frame (macOS player) | 1.0 ms | 4 ms |
| The same scene, naive setup (a GameObject + SpriteRenderer per sprite; not optimized Unity) | 35 ms | — |

## Run the tests

```bash
tools/test.sh all
```

## Folders

```
Packages/com.studio.flint.core    the engine (no Unity scene code)
Packages/com.studio.flint.host    the layer that talks to Unity
Packages/com.studio.flint.tools   editor, content compiler, builds
Assets/Game                       sample game
Docs/src                          documentation sources
tools/                            test, build, documentation and screenshot scripts
```

## Join in

Questions, bug reports and pull requests are welcome. Read [Contributing](CONTRIBUTING.md) first. If Flint is useful to you, a ⭐ helps others find it.

License: [MIT](LICENSE)
