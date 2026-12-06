#!/usr/bin/env python3
"""Repository rules that need no Unity license."""
import pathlib
import re
import sys

ROOT = pathlib.Path(__file__).resolve().parent.parent
RULES = [
    ("tests must not be ignored", "Packages", re.compile(r"\[\s*(Ignore|Explicit)\b"), lambda p: True),
    ("Core must not use engine namespaces or LINQ", "Packages/com.bilgehandk.flint.core/Runtime",
     re.compile(r"\bUnityEngine\b|\bUnityEditor\b|\busing\s+System\.Linq\b"), lambda p: True),
    ("Core3D must not use engine namespaces or LINQ", "Packages/com.bilgehandk.flint.core3d/Runtime",
     re.compile(r"\bUnityEngine\b|\bUnityEditor\b|\busing\s+System\.Linq\b"), lambda p: True),
    ("3D is instanced mesh drawing: no physics, per entity renderers or Animator", "Packages",
     re.compile(r"\b(Physics\.|Rigidbody\b|MeshRenderer\b|MeshFilter\b|Animator\b)"),
     lambda p: any(part.endswith("3d") for part in p.parts)),
    ("2D games do not compile 3D code: the flat core and host know nothing of space", "Packages",
     re.compile(r"\busing\s+Flint\.(Core3D|Host3D)\b"),
     lambda p: p.parts[p.parts.index("Packages") + 1] in ("com.bilgehandk.flint.core", "com.bilgehandk.flint.host") and "Runtime" in p.parts),
    ("forbidden API in runtime code", "Packages",
     re.compile(r"\b(Camera\.main|FindObjectOfType|FindObjectsOfType)\b|\busing\s+System\.Linq\b"), lambda p: "Runtime" in p.parts),
]

failures = []
for title, folder, pattern, applies in RULES:
    for path in sorted((ROOT / folder).rglob("*.cs")):
        if not applies(path):
            continue
        for number, line in enumerate(path.read_text().split("\n"), 1):
            if pattern.search(line):
                failures.append(f"{path.relative_to(ROOT)}:{number}: {title}: {line.strip()}")

# Nor may their assemblies refer to the 3D ones.
for name in ("com.bilgehandk.flint.core", "com.bilgehandk.flint.host"):
    for path in sorted((ROOT / "Packages" / name / "Runtime").rglob("*.asmdef")):
        if re.search(r"Flint\.(Core3D|Host3D)", path.read_text()):
            failures.append(f"{path.relative_to(ROOT)}: a flat assembly must not refer to a 3D one")

# The editor knows Handheld, desktop and Web players do not: unguarded, they fail to build while every test passes.
for path in sorted((ROOT / "Packages").rglob("*.cs")):
    if "Runtime" not in path.parts:
        continue
    guards = []
    for number, line in enumerate(path.read_text().split("\n"), 1):
        code = line.strip()
        if code.startswith("#if"):
            guards.append(code)
        elif code.startswith(("#else", "#elif")) and guards:
            guards[-1] = code
        elif code.startswith("#endif") and guards:
            guards.pop()
        elif "Handheld." in code and not code.startswith("//") and not any("UNITY_IOS" in g or "UNITY_ANDROID" in g for g in guards):
            failures.append(f"{path.relative_to(ROOT)}:{number}: Handheld outside a phone #if breaks desktop players: {code}")

for failure in failures:
    print(failure)
print(f"rules: {len(failures)} violation(s)")
sys.exit(1 if failures else 0)
