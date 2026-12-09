#!/usr/bin/env bash
# Proves that Flint installs into an empty project: makes one, adds only the five packages, creates a new game with
# Flint's own menu, plays it headless and builds a macOS player.
#   tools/install_check.sh          the packages of the working tree
#   tools/install_check.sh --git    the packages of the last commit, fetched by Git URL as a user would
#   tools/install_check.sh --openupm 0.1.2   only com.bilgehandk.flint.tools from OpenUPM, as a user would; the rest must follow
# The play step needs a GPU; it leaves a picture of the new game in Artifacts/install/project/new-game.png.
set -uo pipefail
cd "$(dirname "$0")/.."
ROOT="$PWD"
VERSION=$(awk '/m_EditorVersion:/ {print $2}' ProjectSettings/ProjectVersion.txt)
UNITY="${UNITY_EDITOR:-/Applications/Unity/Hub/Editor/$VERSION/Unity.app/Contents/MacOS/Unity}"
OUT="$ROOT/Artifacts/install"
PROJECT="$OUT/project"
rm -rf "$OUT"
mkdir -p "$OUT"

step() { # name, arguments for Unity
  local name=$1
  shift
  if ! "$UNITY" -batchmode -logFile "$OUT/$name.log" "$@"; then
    echo "install: $name failed, see Artifacts/install/$name.log"
    grep -E 'error CS|error:|Exception' "$OUT/$name.log" | sort -u | head -20
    exit 1
  fi
  echo "install: $name ok"
}

MODE="${1:-}"
OPENUPM_VERSION="${2:-}"
url() {
  if [ "$MODE" = --openupm ]; then echo "$OPENUPM_VERSION"; return; fi
  if [ "$MODE" = --git ]; then echo "git+file://$ROOT?path=/Packages/$1"; else echo "file:$ROOT/Packages/$1"; fi
}

empty_project() { # name
  step "create-$1" -quit -nographics -createProject "$OUT/$1"
  if [ "$MODE" = --openupm ]; then
    [ -n "$OPENUPM_VERSION" ] || { echo "install: --openupm needs a version"; exit 1; }
    cat > "$OUT/$1/Packages/manifest.json" <<JSON
{
  "scopedRegistries": [ { "name": "OpenUPM", "url": "https://package.openupm.com", "scopes": ["com.bilgehandk"] } ],
  "dependencies": {
    "com.bilgehandk.flint.tools": "$OPENUPM_VERSION"
  }
}
JSON
  else
  cat > "$OUT/$1/Packages/manifest.json" <<JSON
{
  "dependencies": {
    "com.bilgehandk.flint.core": "$(url com.bilgehandk.flint.core)",
    "com.bilgehandk.flint.core3d": "$(url com.bilgehandk.flint.core3d)",
    "com.bilgehandk.flint.host": "$(url com.bilgehandk.flint.host)",
    "com.bilgehandk.flint.host3d": "$(url com.bilgehandk.flint.host3d)",
    "com.bilgehandk.flint.tools": "$(url com.bilgehandk.flint.tools)"
  }
}
JSON
  fi
  rm -f "$OUT/$1/Packages/packages-lock.json"
  mkdir -p "$OUT/$1/Assets/Editor"
  cp tools/InstallCheck.cs.txt "$OUT/$1/Assets/Editor/InstallCheck.cs"
  # Only the check itself reads the vertex memory to take its picture; a game needs no unsafe code.
  echo "-unsafe" > "$OUT/$1/Assets/csc.rsp"
}

# The way a script does it: files, then the scene, then playing and building it.
empty_project project
step files -quit -nographics -projectPath "$PROJECT" -executeMethod Flint.Tools.NewGame.Prepare
step scene -quit -nographics -projectPath "$PROJECT" -executeMethod Flint.Tools.NewGame.Finish
step play -quit -projectPath "$PROJECT" -executeMethod InstallCheck.Play
step build -quit -projectPath "$PROJECT" -executeMethod InstallCheck.Build

# The way a person does it: the menu item alone.
empty_project menu
# Unity's templates may allow only the Input System; the new game then says what to switch.
sed -i.old 's/activeInputHandler: .*/activeInputHandler: 1/' "$OUT/menu/ProjectSettings/ProjectSettings.asset"
step menu -nographics -projectPath "$OUT/menu" -executeMethod InstallCheck.Menu

if ! grep -q 'Active Input Handling to Both' "$OUT/menu.log"; then
  echo "install: the switched off Input Manager was not reported"
  exit 1
fi
grep -h '^FLINT_INSTALL' "$OUT/play.log" "$OUT/build.log" "$OUT/menu.log" | sort -u
