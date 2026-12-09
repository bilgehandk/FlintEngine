# Changelog

All notable changes to the Flint packages. The five packages share one version number.

## [0.1.2] - 2026-12-09

### Added
- README, license and changelog inside every package, so they show in the Package Manager and on OpenUPM.
- Package metadata (author, documentation, changelog and license links).
- `tools/check_packages.py`, which fails the build when the five packages drift apart in version or lack these files.

### Fixed
- The CI coverage step left out `Flint.Core3D` and `Flint.Host3D`, which the coverage gate requires.
- The "Coming from Unity" page said text input and path finding did not exist.

## [0.1.1] - 2026-12-06

### Changed
- The packages are now named `com.bilgehandk.flint.*` (they were `com.studio.flint.*`, which was a placeholder).
  If you installed 0.1.0 by Git URL, remove the old names and add the new ones.
- First release on OpenUPM.

## [0.1.0] - 2026-12-06

- First tag. Never published on a registry.
