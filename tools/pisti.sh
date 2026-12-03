#!/usr/bin/env bash
# Builds the Pisti sample game as a macOS app you open with a double click, and optionally starts it.
#   tools/pisti.sh          build Builds/Pisti/Pisti.app
#   tools/pisti.sh open     build, then open it
#   tools/pisti.sh shots    write the pictures of the samples to Docs/src/assets (needs a GPU)
set -uo pipefail
cd "$(dirname "$0")/.."
VERSION=$(awk '/m_EditorVersion:/ {print $2}' ProjectSettings/ProjectVersion.txt)
UNITY="${UNITY_EDITOR:-/Applications/Unity/Hub/Editor/$VERSION/Unity.app/Contents/MacOS/Unity}"
mkdir -p Artifacts/build
if [ "${1:-}" = shots ]; then
  rm -rf Artifacts/pisti-shots
  FLINT_CAPTURE="$PWD/Artifacts/pisti-shots" "$UNITY" -batchmode -quit -projectPath "$PWD" \
    -executeMethod Game.Editor.PistiCapture.Run -logFile Artifacts/build/pisti-shots.log || { echo "pisti: capture failed"; exit 1; }
  cp Artifacts/pisti-shots/*.png Docs/src/assets/ && ls Docs/src/assets/pisti-*.png Docs/src/assets/dash-*.png Docs/src/assets/duel-*.png
  exit 0
fi
rm -rf Builds/Pisti/Pisti.app
"$UNITY" -batchmode -nographics -quit -projectPath "$PWD" \
  -executeMethod Game.Editor.PistiSetup.BuildMacOS -logFile Artifacts/build/pisti.log
CODE=$?
if [ $CODE -ne 0 ] || [ ! -d Builds/Pisti/Pisti.app ]; then
  echo "pisti: build failed (exit $CODE), see Artifacts/build/pisti.log"
  grep -E 'error CS|Error building' Artifacts/build/pisti.log | sort -u | head -20
  exit 1
fi
echo "pisti: Builds/Pisti/Pisti.app ($(du -sk Builds/Pisti/Pisti.app | cut -f1) KiB)"
[ "${1:-}" = open ] && open Builds/Pisti/Pisti.app
exit 0
