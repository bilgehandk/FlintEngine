#!/usr/bin/env bash
# Build size and start-up time of the sample game next to an empty Unity project with the same release settings.
#   tools/startup_size.sh [launches=7]
# Android app bundles (IL2CPP, size) and macOS Mono players (size and start-up). Players open a window briefly.
set -euo pipefail
cd "$(dirname "$0")/.."
LAUNCHES="${1:-7}"
if [ -n "$(git status --porcelain -- Assets Packages ProjectSettings tools)" ]; then
  echo "startup_size: commit the code first, so that every number belongs to a commit"; exit 1
fi
COMMIT=$(git rev-parse --short HEAD)
DATE=$(date +%F)
VERSION=$(awk '/m_EditorVersion:/ {print $2}' ProjectSettings/ProjectVersion.txt)
UNITY="${UNITY_EDITOR:-/Applications/Unity/Hub/Editor/$VERSION/Unity.app/Contents/MacOS/Unity}"
EMPTY="$PWD/Artifacts/empty-project"
WORK="$PWD/Artifacts/startup/$COMMIT"
OUT="Perf/evidence/$DATE-macos-startup-size-$COMMIT/results.txt"
mkdir -p "$WORK" "$(dirname "$OUT")"

# The empty project: Flint's project settings and Unity modules, none of its code or content.
rm -rf "$EMPTY"
mkdir -p "$EMPTY/Assets/Editor" "$EMPTY/Packages"
cp -R ProjectSettings "$EMPTY/"
rm -f "$EMPTY/ProjectSettings/EditorBuildSettings.asset"
python3 -c 'import json,sys; m=json.load(open("Packages/manifest.json"))
json.dump({"dependencies": {k: v for k, v in m["dependencies"].items() if k.startswith("com.unity.modules.")}}, open(sys.argv[1], "w"), indent=2)' "$EMPTY/Packages/manifest.json"
cp tools/empty-project/EmptyBuild.cs "$EMPTY/Assets/Editor/"
cp tools/empty-project/FirstFrame.cs "$EMPTY/Assets/"

unity() { # project, method, log
  "$UNITY" -batchmode -nographics -quit -projectPath "$1" -executeMethod "$2" -logFile "$WORK/$3.log" \
    || { grep -E 'error CS|Error' "$WORK/$3.log" | sort -u | head; exit 1; }
}
unity "$EMPTY" EmptyBuild.BuildAndroid empty-android
unity "$EMPTY" EmptyBuild.BuildMacOS empty-macos
tools/build.sh android > "$WORK/flint-android.txt"
rm -rf Builds/Startup
unity "$PWD" Flint.Benchmarks.Editor.BenchmarkBuild.BuildGameMacOS flint-macos
git checkout -q -- ProjectSettings

{
  echo "date $DATE, commit $COMMIT, Unity $VERSION, $(sysctl -n machdep.cpu.brand_string), macOS $(sw_vers -productVersion)"
  echo "settings: release, High stripping; Android IL2CPP ARM64 app bundle; macOS Mono"
  for pair in "empty android $EMPTY/Builds/Empty.aab" "flint-sample android $PWD/Builds/Android/Flint.aab" \
              "empty macos $EMPTY/Builds/Empty.app" "flint-sample macos $PWD/Builds/Startup/Flint.app"; do
    read -r name platform path <<< "$pair"
    echo "size $name $platform $(python3 -c 'import sys; sys.path.insert(0, "tools"); import measure; print(measure.size_of(sys.argv[1]))' "$path") bytes"
  done
} > "$OUT"
for pair in "empty $EMPTY/Builds/Empty.app" "flint-sample $PWD/Builds/Startup/Flint.app"; do
  read -r name app <<< "$pair"
  player=$(ls -d "$app"/Contents/MacOS/* | head -1)
  # The first launch after a build is the cold one; the file cache cannot be emptied without administrator rights.
  python3 tools/measure.py startup --launches "$LAUNCHES" -- "$player" -logFile - \
    | grep '^startup' | sed "s/^startup/startup $name/" >> "$OUT"
done
cat "$OUT"
