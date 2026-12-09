# Flint

A data-oriented 2D mini engine that runs inside Unity.

## Language

**Core**:
The part of Flint that holds game state and rules and knows nothing about Unity scenes.
_Avoid_: Runtime, kernel

**Host**:
The part of Flint that connects the Core to Unity: input, sound and drawing.
_Avoid_: Wrapper, bridge

**Studio**:
Flint's own editor, usable inside the Unity Editor or as its own application.
_Avoid_: Editor (that is Unity's)

**Record path**:
Drawing where each sprite reaches the GPU as one small record.
_Avoid_: Compact path, instancing

**Mesh path**:
Drawing where each sprite reaches the GPU as four vertices; used where the Record path cannot run.
_Avoid_: Fallback renderer

**Baseline**:
A hand-written Unity or Godot solution of the same scene that Flint is measured against.
_Avoid_: Competitor

**Measured platform**:
A platform with timing evidence in the repository. A platform that only builds or runs is not measured.
_Avoid_: Supported platform
