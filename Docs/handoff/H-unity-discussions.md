# Unity Discussions post (draft, English)

Where: discussions.unity.com. Pick the category that fits "I made a tool/framework" (a Showcase or Made-with-Unity style category; check the category descriptions and the pinned rules before posting; I could not verify the current names).

Heads-up for new accounts: Discourse forums often limit a new user's first posts to 1 image and 2 links. So: the first post has the cover image and two links (repo, video). The other images go in replies, one or two per reply. If an image is refused, upload it later in an edit once the account has a few days of history.

Do not ask friends for likes. Answer questions yourself, in your own words. If someone asks whether AI helped build it, say so plainly and point to the tests and `Perf/evidence`.

---

## Title

Flint: a data-oriented 2D sprite engine for Unity 6 (1M moving sprites in 5.82 ms on an M2 Pro)

## Post 1 (images: cover only; links: repo, video)

Hi all,

I built **Flint**, a small MIT-licensed engine that runs inside Unity 6. It keeps sprites as plain data (no GameObject per sprite) and draws them in one draw call with Burst jobs.

Numbers first, with their limits. Apple M2 Pro, macOS Mono player, Burst on, median of three runs, 1,000,000 moving sprites:

| | ms per frame |
|---|---|
| Flint | 5.82 |
| Godot C# hand-written `MultiMesh` | 7.49 |
| Unity, hand-written Burst job + mesh | 23.2 |

So about 4x faster than my hand-written Unity job + mesh, and 1.3x faster than Godot. The baselines are good ones, not the best possible; someone who writes the same technique by hand would close much of the gap. One computer, all sprites visible, Windows and Android not measured. In a development player the sprite paths allocate 0 B per frame.

What it does each frame: interpolate, cull, radix sort by layer and Y, and write quads, all in Burst jobs (spread over all cores in big scenes). On macOS (Metal) it sends one 24-byte record per sprite and the job threads write them straight into GPU memory; other platforms use the mesh path (96 bytes) or `GraphicsBuffer.SetData`.

It also has an editor (Flint Studio) that works inside and outside Unity, and two small card games built on it with no Canvas.

Repo and docs (English and Turkish): https://github.com/bilgehandk/FlintEngine
44 s video: https://youtu.be/LJgge6YsgLY

Questions I would like your view on: what would make you trust a number like this, and which platform should I measure next (Android or Windows)?

**[IMAGE: medium/cover/cover-medium-1400x788.png]**

## Reply 1 (the benchmark; 2 images)

Here are the charts behind the table. The first is frame time by sprite count (log scale), the second is the same data as "how much faster Flint is".

**[IMAGE: medium/charts/frame-log.png]**
**[IMAGE: medium/charts/ratio.png]**

Method and raw data: every row links to a folder under `Perf/evidence`, and `tools/bench.sh macos 3` reproduces it. Where my numbers are noisy they are marked on the chart.

## Reply 2 (what it is used for; 2 images)

Two small games run on it, recorded live:

**[IMAGE: medium/recordings/pisti-live.gif]**
**[IMAGE: medium/recordings/lucky-hands-live.gif]**

Pisti is a card game (drag a card to the table), Lucky Hands is a poker roguelike. Both draw everything with sprites, no Unity Canvas, which is where I hit the layer and animation problems that Flint's sorting now handles.

## Reply 3 (the editor; 2 images)

Flint Studio edits scenes in the Unity Editor or as its own app. This is adding an entity and a sprite, and the Performance panel showing draw calls against a budget:

**[IMAGE: medium/recordings/studio-live-edit.gif]**
**[IMAGE: medium/stills/studio-performance-panel.png]**

## Reply 4 (honest limits, no image)

What it does not do:

- It does not make a Unity game start faster or smaller (the sample adds 2.5 MB to an Android bundle, 0.1 s to a macOS start).
- Frames with sliced or masked sprites use one thread, and the web and custom-shader path sends 96 bytes per sprite.
- Phones: on an iPhone, Lucky Hands ran 60 frames of which 15 were drawn (it skips the draw when nothing changes). Android and Windows are not measured. If you run `tools/bench.sh` there, I would love your numbers.

Music in the video: "Odyssey" by John Tasoulas, CC BY 3.0.
