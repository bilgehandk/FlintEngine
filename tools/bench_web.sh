#!/usr/bin/env bash
# Builds the Web benchmark page and measures every drawing path in headless Chrome on this computer, one browser
# process per path with an empty profile. Raw reports go to Perf/evidence/, rows to Perf/data/results.csv.
#   tools/bench_web.sh [runs=3]
# Frames are not tied to a display: the frame limit and vsync of the browser are switched off.
set -euo pipefail
cd "$(dirname "$0")/.."
RUNS="${1:-3}"
PORT="${FLINT_WEB_PORT:-8766}"
QUERY="${FLINT_WEB_QUERY:-}"
CHROME="${CHROME:-/Applications/Google Chrome.app/Contents/MacOS/Google Chrome}"
[ -x "$CHROME" ] || { echo "bench_web: Chrome not found; set CHROME"; exit 2; }
if [ -n "$(git status --porcelain -- Assets Packages ProjectSettings)" ]; then
  echo "bench_web: commit the code first, so that every number belongs to a commit"; exit 1
fi
COMMIT=$(git rev-parse --short HEAD)
DATE=$(date +%F)
VERSION=$(awk '/m_EditorVersion:/ {print $2}' ProjectSettings/ProjectVersion.txt)
UNITY="${UNITY_EDITOR:-/Applications/Unity/Hub/Editor/$VERSION/Unity.app/Contents/MacOS/Unity}"
WORK="$PWD/Artifacts/bench/web-$COMMIT"
EVIDENCE="Perf/evidence/$DATE-web-sprites-$COMMIT"
rm -rf "$WORK" Builds/BenchWeb
mkdir -p "$WORK/results"
"$UNITY" -batchmode -nographics -quit -projectPath "$PWD" -executeMethod Flint.Benchmarks.Editor.BenchmarkBuild.BuildWeb \
  -logFile "$WORK/build.log" || { grep -E 'error CS|benchmark build' "$WORK/build.log" | sort -u | head; exit 1; }
git checkout -q -- Assets/Benchmarks/Bench.unity ProjectSettings/ProjectSettings.asset

# Not idle asleep while measuring; a closed lid still sleeps.
caffeinate -i -w $$ &
SERVER=""
BROWSER=""
cleanup() { [ -n "$BROWSER" ] && kill "$BROWSER" 2>/dev/null; [ -n "$SERVER" ] && kill "$SERVER" 2>/dev/null; true; }
trap cleanup EXIT
python3 tools/serve_web.py Builds/BenchWeb --results "$WORK/results" --port "$PORT" > "$WORK/server.log" 2>&1 &
SERVER=$!

for run in $(seq 1 "$RUNS"); do
  for path in ${FLINT_WEB_PATHS:-c0 c1 c2 flintA flintC}; do
    profile=$(mktemp -d "$WORK/profile.XXXXXX")
    "$CHROME" --headless=new --use-angle=metal --enable-gpu --disable-frame-rate-limit --disable-gpu-vsync \
      --no-first-run --no-default-browser-check --mute-audio --window-size=1280,800 --user-data-dir="$profile" \
      --enable-logging=stderr --v=0 \
      "http://127.0.0.1:$PORT/index.html?flintBenchPaths=$path&flintBenchRun=$run$QUERY" > "$WORK/run$run-$path.log" 2>&1 &
    BROWSER=$!
    report="$WORK/results/run$run-$path.json"
    for _ in $(seq 1 600); do
      [ -s "$report" ] && break
      kill -0 "$BROWSER" 2>/dev/null || break
      sleep 1
    done
    kill "$BROWSER" 2>/dev/null || true
    wait "$BROWSER" 2>/dev/null || true
    BROWSER=""
    rm -rf "$profile"
    [ -s "$report" ] || { echo "bench_web: no report for $path, run $run"; grep -E 'FLINT_BENCH|rror' "$WORK/run$run-$path.log" | head -5; exit 3; }
    mkdir -p "$EVIDENCE"
    echo "run $run $path: $(pmset -g batt | head -1)" >> "$EVIDENCE/power.txt"
    cp "$report" "$EVIDENCE/"
    python3 tools/perf_report.py add "$EVIDENCE/run$run-$path.json" --commit "$COMMIT" --date "$DATE" --run "$run" --evidence "$EVIDENCE"
  done
done
python3 tools/perf_report.py charts
