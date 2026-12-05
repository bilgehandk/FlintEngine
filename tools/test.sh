#!/usr/bin/env bash
# Runs Flint tests in batch mode.
#   tools/test.sh [editmode|playmode|noburst|coverage|all]
# editmode may launch the editor up to three times: see tools/perf_gate.py.
set -uo pipefail
cd "$(dirname "$0")/.."
ROOT="$PWD"
VERSION=$(awk '/m_EditorVersion:/ {print $2}' ProjectSettings/ProjectVersion.txt)
UNITY="${UNITY_EDITOR:-/Applications/Unity/Hub/Editor/$VERSION/Unity.app/Contents/MacOS/Unity}"
OUT="$ROOT/Artifacts/tests"
mkdir -p "$OUT"
FAILED=0

launch() { # name platform [extra args...]; GRAPHICS=1 keeps the GPU device (pixel tests need it)
  local name="$1" platform="$2"; shift 2
  local graphics=-nographics
  [ "${GRAPHICS:-0}" = 1 ] && graphics=
  rm -f "$OUT/$name.xml"
  "$UNITY" -batchmode $graphics -projectPath "$ROOT" -runTests -testPlatform "$platform" \
    -testResults "$OUT/$name.xml" -logFile "$OUT/$name.log" "$@"
  local code=$?
  if [ ! -f "$OUT/$name.xml" ]; then
    echo "$name: no results (exit $code). Compiler errors:"
    grep -E 'error CS' "$OUT/$name.log" | sort -u | head -40
    FAILED=1
    return 1
  fi
}

run() { # like launch, and the run fails on any failed test
  launch "$@" || return
  python3 tools/summarize.py "$1" "$OUT/$1.xml" || FAILED=1
}

# A benchmark that regressed gets another fresh editor, three in all; every other failure stops here.
run_perf_gated() {
  local results=() name verdict n
  rm -f "$OUT"/editmode-launch*
  for n in 1 2 3; do
    name=editmode
    [ "$n" -gt 1 ] && name="editmode-launch$n"
    # Synchronous Burst compilation: otherwise the first measurements time the Mono fallback.
    launch "$name" EditMode --burst-force-sync-compilation || return
    python3 tools/summarize.py "$name" "$OUT/$name.xml" || true
    results+=("$OUT/$name.xml")
    python3 tools/perf_gate.py "${results[@]}"
    verdict=$?
    [ "$verdict" = 3 ] || break
    echo "perf gate: measuring again in a fresh editor"
  done
  [ "$verdict" = 0 ] || FAILED=1
}

case "${1:-all}" in
  editmode) run_perf_gated ;;
  # PlayMode keeps the graphics device so that the pixel tests draw for real.
  # The editor preview draws with the GPU too.
  playmode) GRAPHICS=1 run playmode PlayMode
            GRAPHICS=1 run studio-render EditMode -testFilter "Flint.Studio.Tests;Flint.Benchmarks.Tests.BenchPixelTests;Flint.Host.EditorTests.SpriteInstanceRendererTests" ;;
  noburst)  run noburst EditMode --burst-disable-compilation ;;
  coverage)
    # Both platforms write into one folder so that the report merges them (Host.Update only runs in PlayMode).
    rm -rf "$ROOT/Artifacts/coverage"
    for platform in EditMode PlayMode; do
      # Both with a graphics device: the editor window tests run in EditMode.
      GRAPHICS=1 run "coverage-$platform" "$platform" -enableCodeCoverage -coverageResultsPath "$ROOT/Artifacts/coverage" \
        -coverageOptions "generateAdditionalMetrics;generateHtmlReport;assemblyFilters:+Flint.Core,+Flint.Core3D,+Flint.Host,+Flint.Host3D,+Flint.Tools,+Flint.Studio.Model,+Flint.Studio" \
        -debugCodeOptimization --burst-disable-compilation
    done
    python3 tools/coverage_gate.py Artifacts/coverage || FAILED=1 ;;
  all)
    for mode in editmode playmode noburst coverage; do "$0" "$mode" || FAILED=1; done ;;
  *) echo "usage: $0 [editmode|playmode|noburst|coverage|all]"; exit 2 ;;
esac
exit $FAILED
