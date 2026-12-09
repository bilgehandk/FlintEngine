#!/usr/bin/env python3
"""Checks that the five Flint packages can be released together.

One version for all five (ADR 0002), dependencies on each other pinned to that version, and the files a package
needs when it is installed from a registry: README, license, changelog. Also checks that the changelog names the
version and that a release tag, when given, matches.
    python3 tools/check_packages.py [v0.1.1]
"""
import json
import pathlib
import sys

ROOT = pathlib.Path(__file__).resolve().parent.parent
PREFIX = "com.bilgehandk.flint."
NEEDED = ("README.md", "LICENSE.md", "CHANGELOG.md")


def problems(root, tag=None):
    found = []
    packages = sorted(p for p in (root / "Packages").iterdir() if p.name.startswith(PREFIX) and (p / "package.json").exists())
    if not packages:
        return ["no Flint packages found"]
    manifests = {p.name: json.loads((p / "package.json").read_text(encoding="utf-8")) for p in packages}
    versions = {m["version"] for m in manifests.values()}
    if len(versions) != 1:
        found.append(f"packages have different versions: {sorted(versions)}")
    version = sorted(versions)[0]
    if tag is not None and tag != "v" + version:
        found.append(f"tag {tag} does not match package version {version}")
    for folder in packages:
        manifest = manifests[folder.name]
        if manifest["name"] != folder.name:
            found.append(f"{folder.name}: package.json name is {manifest['name']}")
        for dependency, wanted in manifest.get("dependencies", {}).items():
            if dependency.startswith(PREFIX) and wanted != version:
                found.append(f"{folder.name}: depends on {dependency} {wanted}, not {version}")
        for needed in NEEDED:
            if not (folder / needed).exists():
                found.append(f"{folder.name}: missing {needed}")
            elif not (folder / (needed + ".meta")).exists():
                found.append(f"{folder.name}: missing {needed}.meta (a registry package ignores files without one)")
        for field in ("author", "documentationUrl", "changelogUrl", "licensesUrl"):
            if field not in manifest:
                found.append(f"{folder.name}: package.json has no {field}")
        log = folder / "CHANGELOG.md"
        if log.exists() and f"## [{version}]" not in log.read_text(encoding="utf-8"):
            found.append(f"{folder.name}: CHANGELOG.md has no entry for {version}")
    return found


if __name__ == "__main__":
    result = problems(ROOT, sys.argv[1] if len(sys.argv) > 1 else None)
    for line in result:
        print("packages:", line)
    print(f"packages: {len(result)} problem(s)")
    sys.exit(1 if result else 0)
