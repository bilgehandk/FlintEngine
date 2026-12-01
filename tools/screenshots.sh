#!/usr/bin/env bash
# Takes the pictures of the documentation and writes them to Docs/src/assets (needs a GPU and ffmpeg).
set -euo pipefail
cd "$(dirname "$0")/.."
ROOT="$PWD"
VERSION=$(awk '/m_EditorVersion:/ {print $2}' ProjectSettings/ProjectVersion.txt)
UNITY="${UNITY_EDITOR:-/Applications/Unity/Hub/Editor/$VERSION/Unity.app/Contents/MacOS/Unity}"
command -v ffmpeg >/dev/null || { echo "ffmpeg is needed for the GIFs"; exit 1; }
SHOTS="$ROOT/Artifacts/capture"
OUT="$ROOT/Docs/src/assets"
rm -rf "$SHOTS"
FLINT_CAPTURE="$SHOTS" "$UNITY" -batchmode -quit -projectPath "$ROOT" -executeMethod Game.Editor.DocsCapture.Run \
  -logFile "$ROOT/Artifacts/capture.log"
cp "$SHOTS"/*.png "$OUT/"
for name in run phone; do
  # One palette for the whole clip keeps the pixel art sharp and the file small.
  ffmpeg -v error -y -framerate 12.5 -i "$SHOTS/$name/%03d.png" \
    -vf "split[a][b];[a]palettegen=max_colors=64[p];[b][p]paletteuse=dither=none" -loop 0 "$OUT/game-$name.gif"
done
ls -l "$OUT"/game-* "$OUT"/template-*
