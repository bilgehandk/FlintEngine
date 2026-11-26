#!/usr/bin/env bash
# Runs Flint tests in batch mode.
#   tools/test.sh [editmode|playmode|noburst|coverage|all]
set -uo pipefail
cd "$(dirname "$0")/.."
ROOT="$PWD"
VERSION=$(awk '/m_EditorVersion:/ {print $2}' ProjectSettings/ProjectVersion.txt)
UNITY="${UNITY_EDITOR:-/Applications/Unity/Hub/Editor/$VERSION/Unity.app/Contents/MacOS/Unity}"
OUT="$ROOT/Artifacts/tests"
mkdir -p "$OUT"
FAILED=0

run() { # name platform [extra args...]
  local name="$1" platform="$2"; shift 2
  rm -f "$OUT/$name.xml"
  "$UNITY" -batchmode -nographics -projectPath "$ROOT" -runTests -testPlatform "$platform" \
    -testResults "$OUT/$name.xml" -logFile "$OUT/$name.log" "$@"
  local code=$?
  if [ ! -f "$OUT/$name.xml" ]; then
    echo "$name: no results (exit $code). Compiler errors:"
    grep -E 'error CS' "$OUT/$name.log" | sort -u | head -40
    FAILED=1
    return
  fi
  python3 tools/summarize.py "$name" "$OUT/$name.xml" || FAILED=1
}

case "${1:-all}" in
  # Synchronous Burst compilation: otherwise the first measurements time the Mono fallback.
  editmode) run editmode EditMode --burst-force-sync-compilation ;;
  playmode) run playmode PlayMode ;;
  noburst)  run noburst EditMode --burst-disable-compilation ;;
  coverage)
    # Both platforms write into one folder so that the report merges them (Host.Update only runs in PlayMode).
    rm -rf "$ROOT/Artifacts/coverage"
    for platform in EditMode PlayMode; do
      run "coverage-$platform" "$platform" -enableCodeCoverage -coverageResultsPath "$ROOT/Artifacts/coverage" \
        -coverageOptions "generateAdditionalMetrics;generateHtmlReport;assemblyFilters:+Flint.Core,+Flint.Host,+Flint.Tools" \
        -debugCodeOptimization --burst-disable-compilation
    done
    python3 tools/coverage_gate.py Artifacts/coverage || FAILED=1 ;;
  all)
    for mode in editmode playmode noburst coverage; do "$0" "$mode" || FAILED=1; done ;;
  *) echo "usage: $0 [editmode|playmode|noburst|coverage|all]"; exit 2 ;;
esac
exit $FAILED
