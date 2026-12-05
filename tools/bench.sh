#!/usr/bin/env bash
# Builds the macOS benchmark player and measures every drawing path, each in a process of its own so that peak memory
# belongs to that path. Raw results and a log summary go to Perf/evidence/, rows to Perf/data/results.csv.
#   tools/bench.sh macos|macos-il2cpp [runs=3] [--development]
# FLINT_BENCH_SCENARIO=mixed measures the mixed scene instead of the moving sprites.
# The player opens a window; leave the machine alone while it runs.
set -euo pipefail
cd "$(dirname "$0")/.."
case "${1:-}" in
  macos)        METHOD=BuildMacOS;       NAME=macos ;;
  macos-il2cpp) METHOD=BuildMacOSIl2cpp; NAME=macos-il2cpp ;;
  *) echo "usage: $0 macos|macos-il2cpp [runs] [--development]"; exit 64 ;;
esac
RUNS="${2:-3}"
FLAGS=()
SUFFIX=""
if [ "${3:-}" = --development ]; then FLAGS=(-flintDevelopment); SUFFIX="-development"; fi
if [ -n "$(git status --porcelain -- Assets Packages ProjectSettings)" ]; then
  echo "bench: commit the code first, so that every number belongs to a commit"; exit 1
fi
COMMIT=$(git rev-parse --short HEAD)
SCENARIO="${FLINT_BENCH_SCENARIO:-sprites}"
case "$SCENARIO" in
  sprites) PATHS="c0 c1 c2 flintA flintB flintC" ;;
  # C0 and the first instancing prototype add nothing to the question the mixed scene asks.
  mixed)   PATHS="c1 c2 flintA flintC" ;;
  *) echo "bench: there is no scenario $SCENARIO"; exit 64 ;;
esac
DATE=$(date +%F)
VERSION=$(awk '/m_EditorVersion:/ {print $2}' ProjectSettings/ProjectVersion.txt)
UNITY="${UNITY_EDITOR:-/Applications/Unity/Hub/Editor/$VERSION/Unity.app/Contents/MacOS/Unity}"
WORK="$PWD/Artifacts/bench/$NAME-$SCENARIO-$COMMIT$SUFFIX"
EVIDENCE="Perf/evidence/$DATE-$NAME-$SCENARIO$SUFFIX-$COMMIT"
mkdir -p "$WORK" "$EVIDENCE"
rm -rf Builds/Bench
"$UNITY" -batchmode -nographics -quit -projectPath "$PWD" -executeMethod "Flint.Benchmarks.Editor.BenchmarkBuild.$METHOD" \
  ${FLAGS[@]+"${FLAGS[@]}"} -logFile "$WORK/build.log" || { grep -E 'error CS|benchmark build' "$WORK/build.log" | sort -u | head; exit 1; }
# The generated scene gets new ids on every build.
git checkout -q -- Assets/Benchmarks/Bench.unity ProjectSettings/ProjectSettings.asset
PLAYER=$(ls -d Builds/Bench/FlintBench.app/Contents/MacOS/* | head -1)
# One SpriteRenderer per sprite takes the better part of a second a frame beyond 100,000: only the other paths go on.
SMALL=1000,5000,10000,25000,50000,100000
LARGE=$SMALL,200000,500000,1000000
for run in $(seq 1 "$RUNS"); do
  for path in $PATHS; do
    case "$path" in c0|c1) COUNTS=$SMALL ;; *) COUNTS=$LARGE ;; esac
    "$PLAYER" -flintBenchPaths "$path" -flintBenchCounts "$COUNTS" -flintBenchScenario "$SCENARIO" -flintBenchRun "$run" -flintBenchOut "$WORK/run$run-$path.json" \
      -logFile "$WORK/run$run-$path.log" > /dev/null
    cp "$WORK/run$run-$path.json" "$EVIDENCE/"
    # Only the result lines: the rest of a player log names folders of this computer.
    grep -E '^FLINT_BENCH (c0|c1|c2|flintA|flintB|flintC) ' "$WORK/run$run-$path.log" > "$EVIDENCE/run$run-$path.txt"
    python3 tools/perf_report.py add "$EVIDENCE/run$run-$path.json" --commit "$COMMIT" --date "$DATE" --run "$run" --evidence "$EVIDENCE"
  done
done
python3 tools/perf_report.py charts
