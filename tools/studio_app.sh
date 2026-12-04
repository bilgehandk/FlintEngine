#!/usr/bin/env bash
# Flint Studio as an application of its own.
#   tools/studio_app.sh macos      builds Builds/Studio/macOS/Flint Studio.app
#   tools/studio_app.sh windows    builds Builds/Studio/Windows/Flint Studio.exe (needs the Windows Mono module)
#   tools/studio_app.sh open [project]   opens the macOS application, on this repository unless told otherwise
#   tools/studio_app.sh selftest [--build]   the built macOS application tries itself on a copy of this repository;
#                                  with --build it also has Unity build the game of a new project, and starts that game
# FLINT_STUDIO_OUT=folder builds and tries the application there instead of in Builds/Studio.
# Unity builds the application once; running it needs no Unity.
set -uo pipefail
cd "$(dirname "$0")/.."
ROOT="$PWD"
VERSION=$(awk '/m_EditorVersion:/ {print $2}' ProjectSettings/ProjectVersion.txt)
UNITY="${UNITY_EDITOR:-/Applications/Unity/Hub/Editor/$VERSION/Unity.app/Contents/MacOS/Unity}"
OUTPUT="${FLINT_STUDIO_OUT:-Builds/Studio}"
case "$OUTPUT" in /*) ;; *) OUTPUT="$ROOT/$OUTPUT" ;; esac
APP="$OUTPUT/macOS/Flint Studio.app"

build() { # name, method, build target, output
  mkdir -p Artifacts/build
  "$UNITY" -batchmode -quit -projectPath "$ROOT" -buildTarget "$3" \
    -executeMethod "Flint.Studio.StudioAppBuild.$2" -logFile "Artifacts/build/studio-$1.log"
  local code=$?
  if [ $code -ne 0 ] || [ ! -e "$4" ]; then
    echo "studio app $1: failed (exit $code)"
    grep -E 'Flint build|error CS|Error building' "Artifacts/build/studio-$1.log" | sort -u | head -20
    exit 1
  fi
  echo "studio app $1: $4 ($(du -sh "$(dirname "$4")" | cut -f1))"
}

case "${1:-}" in
  macos) build macos BuildMacOS OSXUniversal "$APP" ;;
  windows) build windows BuildWindows Win64 "$OUTPUT/Windows/Flint Studio.exe" ;;
  open) open -n "$APP" --args -project "${2:-$ROOT}" ;;
  selftest)
    OUT="$ROOT/Artifacts/studio-app"
    BUILD=""
    LIMIT=180
    if [ "${2:-}" = --build ]; then BUILD=1; LIMIT=900; fi
    rm -rf "$OUT"
    mkdir -p "$OUT/project"
    cp -R Assets Packages ProjectSettings "$OUT/project/"
    "$APP/Contents/MacOS/$(ls "$APP/Contents/MacOS" | head -1)" -project "$OUT/project" -flintStudioSelfTest "$OUT/report" \
      ${BUILD:+-flintStudioSelfTestBuild} -logFile "$OUT/player.log" &
    PID=$!
    for _ in $(seq 1 $LIMIT); do kill -0 $PID 2>/dev/null || break; sleep 1; done
    if kill -0 $PID 2>/dev/null; then kill $PID; echo "selftest: the application did not finish"; fi
    wait $PID
    CODE=$?
    cat "$OUT/report/report.txt" 2>/dev/null || tail -30 "$OUT/player.log"
    if [ $CODE -eq 0 ] && [ -n "$BUILD" ]; then
      # The game that was built must start, draw for a while and log no exception.
      GAME="$OUT/report/new-project/Builds/macOS/Game.app"
      "$GAME/Contents/MacOS/$(ls "$GAME/Contents/MacOS" | head -1)" -logFile "$OUT/game.log" &
      GAME_PID=$!
      sleep 8
      if kill -0 $GAME_PID 2>/dev/null; then kill $GAME_PID; echo "ok   the built game runs"; else echo "FAIL the built game ended"; CODE=1; fi
      wait $GAME_PID 2>/dev/null
      if grep -E 'Exception|error' "$OUT/game.log" | head -5 | grep .; then CODE=1; fi
    fi
    echo "selftest: exit $CODE"
    exit $CODE ;;
  *) echo "usage: $0 <macos|windows|open [project]|selftest>"; exit 64 ;;
esac
