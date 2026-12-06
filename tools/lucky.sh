#!/usr/bin/env bash
# Builds the Lucky Hands sample game as a macOS app you open with a double click, and optionally starts it.
#   tools/lucky.sh          build Builds/Lucky/Lucky.app
#   tools/lucky.sh open     build, then open it
#   tools/lucky.sh art      draw the jokers and signs again in Blender (needs Blender)
#   tools/lucky.sh shots    write the pictures of the game to Docs/src/assets (needs a GPU)
set -uo pipefail
cd "$(dirname "$0")/.."
if [ "${1:-}" = art ]; then
  BLENDER="${BLENDER:-/Applications/Blender.app/Contents/MacOS/Blender}"
  "$BLENDER" --background --python tools/lucky_art.py
  exit $?
fi
VERSION=$(awk '/m_EditorVersion:/ {print $2}' ProjectSettings/ProjectVersion.txt)
UNITY="${UNITY_EDITOR:-/Applications/Unity/Hub/Editor/$VERSION/Unity.app/Contents/MacOS/Unity}"
mkdir -p Artifacts/build
if [ "${1:-}" = shots ]; then
  rm -rf Artifacts/lucky-shots
  FLINT_CAPTURE="$PWD/Artifacts/lucky-shots" "$UNITY" -batchmode -quit -projectPath "$PWD" \
    -executeMethod Game.Editor.LuckyCapture.Run -logFile Artifacts/build/lucky-shots.log || { echo "lucky: capture failed"; exit 1; }
  cp Artifacts/lucky-shots/*.png Docs/src/assets/ && ls Docs/src/assets/lucky-*.png
  exit 0
fi
rm -rf Builds/Lucky/Lucky.app
"$UNITY" -batchmode -nographics -quit -projectPath "$PWD" \
  -executeMethod Game.Editor.LuckySetup.BuildMacOS -logFile Artifacts/build/lucky.log
CODE=$?
if [ $CODE -ne 0 ] || [ ! -d Builds/Lucky/Lucky.app ]; then
  echo "lucky: build failed (exit $CODE), see Artifacts/build/lucky.log"
  grep -E 'error CS|Error building' Artifacts/build/lucky.log | sort -u | head -20
  exit 1
fi
echo "lucky: Builds/Lucky/Lucky.app ($(du -sk Builds/Lucky/Lucky.app | cut -f1) KiB)"
[ "${1:-}" = open ] && open Builds/Lucky/Lucky.app
exit 0
