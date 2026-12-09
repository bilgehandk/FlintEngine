---
status: proposed
---

# Flint is a narrow engine inside Unity, not a general replacement

Flint serves games with very many 2D sprites, and card, board and puzzle games; Unity keeps the window, input, sound,
GPU access and builds. We considered growing toward feature parity with Unity or Godot (lights, physics, custom
shaders, networking) and rejected it: one maintainer cannot keep that surface tested, and each addition weakens the
one-stream, no-garbage design that makes Flint worth using.
