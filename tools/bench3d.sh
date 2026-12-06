#!/usr/bin/env bash
# Measures the 3D stage in a player: 1,000 and 5,000 turning meshes, CPU time of a frame's work, draw calls, and with
# --development the frames that allocate. It makes a project of its own under Artifacts/. Raw results go to
# Perf/evidence/.
#   tools/bench3d.sh macos|web [--development]
# The macOS player opens a window; leave the machine alone while it runs. The Web page runs in headless Chrome.
set -euo pipefail
cd "$(dirname "$0")/.."
ROOT="$PWD"
TARGET="${1:-}"
case "$TARGET" in macos) METHOD=MacOS ;; web) METHOD=Web ;; *) echo "usage: $0 macos|web [--development]"; exit 64 ;; esac
FLAGS=()
KIND=release
if [ "${2:-}" = --development ]; then FLAGS=(-benchDevelopment); KIND=development; fi
if [ -n "$(git status --porcelain -- Packages Assets ProjectSettings tools/bench3d tools/bench3d.sh)" ]; then
  echo "bench3d: commit the code first, so that every number belongs to a commit"; exit 1
fi
COMMIT=$(git rev-parse --short HEAD)
VERSION=$(awk '/m_EditorVersion:/ {print $2}' ProjectSettings/ProjectVersion.txt)
UNITY="${UNITY_EDITOR:-/Applications/Unity/Hub/Editor/$VERSION/Unity.app/Contents/MacOS/Unity}"
PROJECT="$ROOT/Artifacts/bench3d/project"
OUT="$ROOT/Artifacts/bench3d/$TARGET-$KIND"
EVIDENCE="Perf/evidence/$(date +%F)-$TARGET-3d-$KIND-$COMMIT"
mkdir -p "$PROJECT/Packages" "$PROJECT/ProjectSettings" "$OUT"
rm -rf "$PROJECT/Assets" "$PROJECT/Build"
cp -R tools/bench3d/Assets "$PROJECT/Assets"
mkdir -p "$PROJECT/Assets/Resources"
for model in Assets/Game/Source/jewel3d-*.glb; do cp "$model" "$PROJECT/Assets/Resources/$(basename "$model" .glb).bytes"; done
cat > "$PROJECT/Assets/Bench3D.asmdef" <<ASM
{ "name": "Bench3D", "references": ["Flint.Core", "Flint.Core3D", "Flint.Host", "Flint.Host3D", "Unity.Burst", "Unity.Mathematics"], "allowUnsafeCode": true }
ASM
cat > "$PROJECT/Assets/Editor/Bench3D.Editor.asmdef" <<ASM
{ "name": "Bench3D.Editor", "references": ["Bench3D"], "includePlatforms": ["Editor"] }
ASM
cp ProjectSettings/ProjectVersion.txt "$PROJECT/ProjectSettings/"
cat > "$PROJECT/Packages/manifest.json" <<MANIFEST
{
  "dependencies": {
    "com.bilgehandk.flint.core": "file:$ROOT/Packages/com.bilgehandk.flint.core",
    "com.bilgehandk.flint.core3d": "file:$ROOT/Packages/com.bilgehandk.flint.core3d",
    "com.bilgehandk.flint.host": "file:$ROOT/Packages/com.bilgehandk.flint.host",
    "com.bilgehandk.flint.host3d": "file:$ROOT/Packages/com.bilgehandk.flint.host3d",
    "com.unity.modules.imageconversion": "1.0.0",
    "com.unity.modules.unitywebrequest": "1.0.0"
  }
}
MANIFEST
"$UNITY" -batchmode -nographics -quit -projectPath "$PROJECT" -executeMethod "Bench3DBuild.$METHOD" \
  ${FLAGS[@]+"${FLAGS[@]}"} -logFile "$OUT/build.log" || { grep -E 'error CS|Error building' "$OUT/build.log" | sort -u | head; exit 1; }

rm -f "$OUT/run1-mesh.json"
if [ "$TARGET" = macos ]; then
  PLAYER=$(ls -d "$PROJECT"/Build/macOS/Bench3D.app/Contents/MacOS/* | head -1)
  caffeinate -i "$PLAYER" -benchOut "$OUT/run1-mesh.json" -logFile "$OUT/player.log" > /dev/null
else
  CHROME="${CHROME:-/Applications/Google Chrome.app/Contents/MacOS/Google Chrome}"
  PORT="${FLINT_WEB_PORT:-8768}"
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
    "http://127.0.0.1:$PORT/index.html" > "$OUT/player.log" 2>&1 &
  BROWSER=$!
  for _ in $(seq 1 600); do
    [ -s "$OUT/run1-mesh.json" ] && break
    kill -0 "$BROWSER" 2>/dev/null || break
    sleep 1
  done
fi
[ -s "$OUT/run1-mesh.json" ] || { echo "bench3d: no report"; grep -E 'Exception|rror' "$OUT/player.log" | head -20; exit 3; }
mkdir -p "$EVIDENCE"
cp "$OUT/run1-mesh.json" "$EVIDENCE/"
python3 -c 'import json,sys; [print(r) for r in json.load(open(sys.argv[1]))["results"]]' "$OUT/run1-mesh.json"
echo "bench3d: $EVIDENCE"
