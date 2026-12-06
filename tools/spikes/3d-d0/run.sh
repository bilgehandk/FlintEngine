#!/usr/bin/env bash
# The throwaway measurement of phase D0 of the 3D plan. It makes a project of its own under Artifacts/, so nothing
# of it reaches the engine.
#   tools/spikes/3d-d0/run.sh macos|web [--development]
# The macOS player opens a window; leave the machine alone while it runs. The Web page runs in headless Chrome.
set -euo pipefail
cd "$(dirname "$0")/../../.."
ROOT="$PWD"
TARGET="${1:-}"
case "$TARGET" in macos) METHOD=MacOS ;; web) METHOD=Web ;; *) echo "usage: $0 macos|web [--development]"; exit 64 ;; esac
FLAGS=()
KIND=release
if [ "${2:-}" = --development ]; then FLAGS=(-spikeDevelopment); KIND=development; fi
VERSION=$(awk '/m_EditorVersion:/ {print $2}' ProjectSettings/ProjectVersion.txt)
UNITY="${UNITY_EDITOR:-/Applications/Unity/Hub/Editor/$VERSION/Unity.app/Contents/MacOS/Unity}"
PROJECT="$ROOT/Artifacts/spike-3d/project"
OUT="$ROOT/Artifacts/spike-3d/$TARGET-$KIND"
mkdir -p "$PROJECT/Packages" "$PROJECT/ProjectSettings" "$OUT"
rm -rf "$PROJECT/Assets" "$PROJECT/Build"
cp -R tools/spikes/3d-d0/Assets "$PROJECT/Assets"
cp ProjectSettings/ProjectVersion.txt "$PROJECT/ProjectSettings/"
cat > "$PROJECT/Packages/manifest.json" <<EOF
{
  "dependencies": {
    "com.bilgehandk.flint.core": "file:$ROOT/Packages/com.bilgehandk.flint.core",
    "com.bilgehandk.flint.host": "file:$ROOT/Packages/com.bilgehandk.flint.host",
    "com.unity.modules.imageconversion": "1.0.0",
    "com.unity.modules.unitywebrequest": "1.0.0"
  }
}
EOF
"$UNITY" -batchmode -nographics -quit -projectPath "$PROJECT" -executeMethod "SpikeBuild.$METHOD" \
  ${FLAGS[@]+"${FLAGS[@]}"} -logFile "$OUT/build.log" || { grep -E 'error|rror CS' "$OUT/build.log" | sort -u | head; exit 1; }

rm -f "$OUT"/run1-d0.json
if [ "$TARGET" = macos ]; then
  PLAYER=$(ls -d "$PROJECT"/Build/macOS/Spike.app/Contents/MacOS/* | head -1)
  caffeinate -i "$PLAYER" -spikeOut "$OUT/run1-d0.json" -logFile "$OUT/player.log" > /dev/null
else
  CHROME="${CHROME:-/Applications/Google Chrome.app/Contents/MacOS/Google Chrome}"
  PORT="${FLINT_WEB_PORT:-8767}"
  SERVER=""
  BROWSER=""
  PROFILE=$(mktemp -d "$OUT/profile.XXXXXX")
  cleanup() {
    [ -n "$BROWSER" ] && { kill "$BROWSER" 2>/dev/null; wait "$BROWSER" 2>/dev/null; }
    [ -n "$SERVER" ] && { kill "$SERVER" 2>/dev/null; wait "$SERVER" 2>/dev/null; }
    rm -rf "$PROFILE" 2>/dev/null
    true
  }
  trap cleanup EXIT
  python3 tools/serve_web.py "$PROJECT/Build/Web" --results "$OUT" --port "$PORT" > "$OUT/server.log" 2>&1 &
  SERVER=$!
  "$CHROME" --headless=new --use-angle=metal --enable-gpu --disable-frame-rate-limit --disable-gpu-vsync \
    --no-first-run --no-default-browser-check --mute-audio --window-size=1280,800 --user-data-dir="$PROFILE" \
    --enable-logging=stderr --v=0 "http://127.0.0.1:$PORT/index.html" > "$OUT/player.log" 2>&1 &
  BROWSER=$!
  for _ in $(seq 1 600); do
    [ -s "$OUT/run1-d0.json" ] && break
    kill -0 "$BROWSER" 2>/dev/null || break
    sleep 1
  done
fi
[ -s "$OUT/run1-d0.json" ] || { echo "spike: no report"; grep -E 'FLINT_SPIKE|Exception|rror' "$OUT/player.log" | head -20; exit 3; }
python3 -c 'import json,sys; [print(f"{k}: {v}") for k, v in json.load(open(sys.argv[1]))["results"][0].items()]' "$OUT/run1-d0.json"
