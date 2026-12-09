# Flint Core

The engine itself: entities and component storage, command buffer, fixed timestep, collision, animation, UI, content formats. It has no Unity scene code, so most of it is tested without Unity.

Part of [Flint](https://github.com/bilgehandk/FlintEngine), a data-oriented 2D mini game engine that runs inside Unity 6.

## Install

With [OpenUPM](https://openupm.com): `openupm add com.bilgehandk.flint.core`, or add the OpenUPM scoped registry
(`https://package.openupm.com`, scope `com.bilgehandk`) in *Project Settings > Package Manager*.

Packages `core`, `core3d`, `host`, `host3d` and `tools` share one version; install all of them, or just `tools`
to start a new game with *Flint > New 2D Game*.

## Where it has been measured

Apple M2 Pro (macOS) and one iPhone 16e. Android and Windows have not been measured. The numbers, the method and
the limits are on the [documentation site](https://bilgehandk.github.io/FlintEngine/performance.html).

## Documentation

[bilgehandk.github.io/FlintEngine](https://bilgehandk.github.io/FlintEngine/) (English and Turkish). MIT licensed.
