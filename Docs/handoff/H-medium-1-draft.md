# Medium article 1: draft (English)

Status: draft for you to edit and post. I do not post to Medium. Every number below is copied from the README and `Perf/evidence`; re-check against the repo on the day you publish.

**Title:** Why SpriteRenderer is slow, and how I got 1,000,000 sprites into one frame of 5.8 ms
**Subtitle:** A data-oriented 2D renderer inside Unity 6: 24 bytes a sprite, one draw call, no garbage per frame. With the measurements, the fair-reading notes and where it does not help.
**Tags:** Unity, GameDev, CSharp, Performance, GameDevelopment
**Canonical link:** https://github.com/bilgehandk/FlintEngine
**Lead image/video:** `brag-output-2026-12-06-192129/brag-odyssey.mp4` (44 s) or its poster `brag.jpg`

---

## The claim, with its limits first

On an Apple M2 Pro (macOS Mono player), Flint draws 1,000,000 moving sprites in 5.82 ms a frame. A Burst job and mesh that I wrote by hand for the same scene needs 23.2 ms. A hand-written Godot `MultiMesh` in C# needs 7.49 ms.

That is about 4x against the hand-written Unity path and 1.3x against Godot. The baselines are good ones, not the best possible; someone who writes the same technique by hand would close much of the gap. It is one computer, with all sprites visible. Windows and Android are not measured yet. I say this first because the numbers are only worth something if you can see how they were made.

## Why the stock path is slow

Fifty thousand moving sprites take 31.5 ms in my optimized-Unity baseline (C1) and 0.40 ms with Flint, in the same macOS player (README table, commit `b3e3f31`). The usual explanation is the per-object work around the draw: one component, one transform and one renderer per sprite, each updated and culled one by one.

(Edit here: add one sentence from your own profiling of where the 31.5 ms goes. I did not measure that split, so I do not state it. Note: `Docs/.../rendering.html` still quotes an older 34 ms / 0.70 ms pair for 50k; use the README numbers, and consider updating that page.)

## What Flint does instead

Sprites are plain data. Each frame, `SpriteRenderQueue.Prepare` does five things over arrays, not objects:

1. Interpolation: entities with a snapshot are placed between it and their current position.
2. Culling: the bounding box after rotation, scale and pivot must overlap the camera rectangle.
3. A 48-bit key: sorting layer above Y depth.
4. A stable radix sort (six 8-bit digits; digits shared by every key are skipped).
5. Writing quads: 4 vertices each, or a single record where the device allows it.

Small scenes do all of it in one Burst job. From 8,192 sprites on, the same steps are split into Burst jobs over every core, and the result is the same to the byte.

## 24 bytes a sprite

Four vertices of a sprite are 96 bytes. Where the device can read buffers in a vertex shader, Flint sends one 24-byte record instead (position, scale in half precision, rotation, color, sprite) and the vertex shader builds the corners. A test compares both ways and allows one step of a color channel at an edge.

On macOS (Metal) the job threads copy the records straight into GPU memory, into one of four buffers in turn. A test with a single buffer showed torn frames, which is why there are four. Other platforms, iPhone included, copy through `GraphicsBuffer.SetData` until the same check has been done there.

## One draw call

A batch is a run of consecutive quads, in draw order, that share a chunk and an atlas page. Each batch is one draw call, and the sort order is never changed to save draws. Sprites of two atlas pages that alternate in draw order cost one draw each, so keep things that interleave on the same atlas. Tiles, sprites and text can share one draw.

## Zero garbage

In a development player, Flint's sprite paths allocate 0 B a frame at every count up to a million.

## The table

Median frame time in ms, three runs, Apple M2 Pro, macOS 15.6.1, Unity 6000.3.7f1, Mono player, Burst on, Godot 4.7.2 .NET release export, 2026-12-06, commit `b3e3f31`.

| Sprites | C2: hand-written Unity job + mesh | Godot C# `MultiMesh` | Flint |
|---|---|---|---|
| 10,000 | 0.20 | 0.42 | 0.20 |
| 100,000 | 1.59 | 0.83 | 0.50 |
| 1,000,000 | 23.2 | 7.49 | 5.82 |

Flint is level with the best of the others or ahead at every measured count from 5,000 up, while it also culls and sorts every frame. Under about 0.5 ms Godot's own floor (0.39 ms for one sprite) leaves little to compare. On a mixed game scene at 1,000,000 sprites: Unity 22.6, Godot 8.17, Flint 5.70.

## Where it does not help

- It does not make a Unity game start faster or smaller: next to an empty project the sample adds 2.5 MB to the Android bundle and 0.1 s to a macOS start.
- Frames with sliced or masked sprites stay on one thread, and the vertex path (Web, custom shaders) sends 96 bytes a sprite.
- Phones: on an iPhone, Lucky Hands (a card game built on Flint) was measured at 60 frames of which 15 were drawn, because the draw is skipped when nothing changes. Android and Windows are not measured.

## Reproduce it

```bash
tools/test.sh all
tools/bench.sh macos 3
```

The raw data is in `Perf/data/results.csv`; every table row links to a folder under `Perf/evidence`.

## Closing

(Your voice: why you built it, what you want people to try, and that the project is MIT. If asked whether AI helped build it, answer plainly and point to the tests and the evidence folders.)

Repo: https://github.com/bilgehandk/FlintEngine
