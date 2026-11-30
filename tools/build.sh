#!/usr/bin/env bash
# Builds one platform and smoke-checks the output.
#   tools/build.sh <android|ios|ios-simulator|macos|windows|web>
# android also fails when the bundle grew by more than 10 % (tools/measure.py).
set -uo pipefail
cd "$(dirname "$0")/.."
VERSION=$(awk '/m_EditorVersion:/ {print $2}' ProjectSettings/ProjectVersion.txt)
UNITY="${UNITY_EDITOR:-/Applications/Unity/Hub/Editor/$VERSION/Unity.app/Contents/MacOS/Unity}"
case "${1:-}" in
  android) METHOD=BuildAndroid; OUTPUT=Builds/Android/Flint.aab ;;
  ios)     METHOD=BuildIOS;     OUTPUT=Builds/iOS/Unity-iPhone.xcodeproj/project.pbxproj ;;
  ios-simulator) METHOD=BuildIOSSimulator; OUTPUT=Builds/iOSSimulator/Unity-iPhone.xcodeproj/project.pbxproj ;;
  macos)   METHOD=BuildMacOS;   OUTPUT=Builds/macOS/Flint.app ;;
  windows) METHOD=BuildWindows; OUTPUT=Builds/Windows/Flint.exe ;;
  web)     METHOD=BuildWeb;     OUTPUT=Builds/Web/index.html ;;
  *) echo "usage: $0 <android|ios|ios-simulator|macos|windows|web>"; exit 64 ;;
esac
mkdir -p Artifacts/build
rm -rf "$OUTPUT"
START=$(date +%s)
"$UNITY" -batchmode -nographics -quit -projectPath "$PWD" \
  -executeMethod "Flint.Tools.BuildScript.$METHOD" -logFile "Artifacts/build/$1.log"
CODE=$?
echo "build $1: exit=$CODE seconds=$(( $(date +%s) - START ))"
if [ $CODE -ne 0 ]; then
  grep -E 'Flint build|error CS|Error building' "Artifacts/build/$1.log" | sort -u | head -20
  exit $CODE
fi
if [ ! -s "$OUTPUT" ] && [ ! -d "$OUTPUT" ]; then
  echo "build $1: expected output $OUTPUT is missing or empty"; exit 4
fi
SIZE_PATH="Builds/$(echo "$OUTPUT" | cut -d/ -f2)"
[ "$1" = android ] && SIZE_PATH="$OUTPUT"
echo "build $1: size=$(du -sk "$SIZE_PATH" | cut -f1) KiB ($SIZE_PATH)"
if [ "$1" = android ]; then
  python3 tools/measure.py size android "$OUTPUT"
fi
