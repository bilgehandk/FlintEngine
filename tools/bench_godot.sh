#!/usr/bin/env bash
# Measures the benchmark scene in Godot with C# (Perf/godot), as tools/bench.sh does for Unity.
#   tools/bench_godot.sh check          builds and runs briefly in the editor, with a picture of each path; no numbers
#   tools/bench_godot.sh measure [runs] exports a release player, measures and records it
# FLINT_BENCH_SCENARIO=mixed measures the mixed scene instead of the moving sprites.
# Nothing is downloaded here. FLINT_GODOT (default Artifacts/godot) must already hold:
#   editor/Godot_mono.app              the .NET editor
#   templates/macos.zip                from the .NET export templates of the same version
#   packages/*.nupkg                   the .NET runtime pack a self contained export needs
set -euo pipefail
cd "$(dirname "$0")/.."
ROOT="$PWD"
KIT="${FLINT_GODOT:-$ROOT/Artifacts/godot}"
EDITOR="$KIT/editor/Godot_mono.app"
GODOT="$EDITOR/Contents/MacOS/Godot"
[ -x "$GODOT" ] || { echo "bench godot: no editor at $EDITOR"; exit 1; }
MODE="${1:-}"
SCENARIO="${FLINT_BENCH_SCENARIO:-sprites}"
case "$MODE" in check|measure) ;; *) echo "usage: $0 check | measure [runs]"; exit 64 ;; esac

WORK="$KIT/work"
PROJECT="$WORK/project"
rm -rf "$PROJECT" "$WORK/player" "$WORK/macos-arm64.zip"
mkdir -p "$PROJECT" "$WORK/home" "$WORK/player" "$KIT/nuget" "$KIT/packages"
# Godot keeps its settings next to the editor with this marker, away from those of any other Godot.
touch "$KIT/editor/._sc_"
cp Perf/godot/*.godot Perf/godot/*.tscn Perf/godot/*.csproj Perf/godot/*.cs "$PROJECT/"
# The same random numbers, statistics and report as the Unity benchmark.
cp Packages/com.bilgehandk.flint.core/Runtime/FlintRandom.cs Assets/Benchmarks/Runtime/SampleStats.cs \
  Assets/Benchmarks/Runtime/BenchReport.cs "$PROJECT/"
# The official template holds universal binaries only, and the one runtime pack is for Apple silicon: cut that half out.
mkdir -p "$WORK/template"
rm -rf "$WORK/template"/*
unzip -q "$KIT/templates/macos.zip" -d "$WORK/template"
for kind in release debug; do
  BIN="$WORK/template/macos_template.app/Contents/MacOS/godot_macos_$kind"
  lipo "$BIN.universal" -thin arm64 -output "$BIN.arm64"
  rm "$BIN.universal"
done
(cd "$WORK/template" && zip -qr ../macos-arm64.zip macos_template.app)
# Only the two local folders: restoring can never fetch anything.
cat > "$PROJECT/nuget.config" <<XML
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="godot" value="$EDITOR/Contents/Resources/GodotSharp/Tools/nupkgs" />
    <add key="runtime" value="$KIT/packages" />
  </packageSources>
</configuration>
XML
cat > "$PROJECT/export_presets.cfg" <<CFG
[preset.0]
name="macOS"
platform="macOS"
runnable=true
export_filter="all_resources"
include_filter=""
exclude_filter=""
export_path=""

[preset.0.options]
custom_template/release="$WORK/macos-arm64.zip"
custom_template/debug="$WORK/macos-arm64.zip"
binary_format/architecture="arm64"
application/bundle_identifier="dev.flint.bench.godot"
codesign/codesign=1
dotnet/include_scripts_content=false
CFG

export HOME="$WORK/home" NUGET_PACKAGES="$KIT/nuget" DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
export PATH="/usr/local/share/dotnet:$PATH"
# The export refuses to compile any C# without a solution file.
(cd "$PROJECT" && dotnet new sln -n FlintBenchGodot > "$WORK/sln.log" && dotnet sln FlintBenchGodot.sln add FlintBenchGodot.csproj >> "$WORK/sln.log") \
  || { cat "$WORK/sln.log"; exit 1; }
(cd "$PROJECT" && dotnet build FlintBenchGodot.csproj -c Debug -v quiet > "$WORK/build.log" 2>&1) || { grep -E 'error' "$WORK/build.log" | sort -u | head -20; exit 1; }
"$GODOT" --headless --path "$PROJECT" --import > "$WORK/import.log" 2>&1 || { tail -20 "$WORK/import.log"; exit 1; }

if [ "$MODE" = check ]; then
  mkdir -p "$WORK/shots"
  "$GODOT" --path "$PROJECT" -- -flintBenchSettle 1 -flintBenchWarmup 10 -flintBenchFrames 30 -flintBenchCounts 1000,25000 \
    -flintBenchScenario "$SCENARIO" -flintBenchShots "$WORK/shots" -flintBenchOut "$WORK/check.json" 2>&1 | tee "$WORK/check.log" | grep -E 'FLINT_BENCH|ERROR' || true
  grep -q 'FLINT_BENCH wrote' "$WORK/check.log" || { tail -30 "$WORK/check.log"; exit 1; }
  exit 0
fi

RUNS="${2:-3}"
if [ -n "$(git status --porcelain -- Assets Packages ProjectSettings Perf/godot)" ]; then
  echo "bench godot: commit the code first, so that every number belongs to a commit"; exit 1
fi
COMMIT=$(git rev-parse --short HEAD)
DATE=$(date +%F)
EVIDENCE="Perf/evidence/$DATE-macos-$SCENARIO-godot-$COMMIT"
"$GODOT" --headless --path "$PROJECT" --export-release macOS "$WORK/player/FlintBenchGodot.app" > "$WORK/export.log" 2>&1 \
  || { grep -iE 'error' "$WORK/export.log" | sort -u | head -20; exit 1; }
# A failed C# publish only warns: without this the player starts with no code in it.
if grep -q 'ERROR: ' "$WORK/export.log"; then grep 'ERROR: ' "$WORK/export.log" | sort -u | head -20; exit 1; fi
# A player without its C# crashes the moment it starts: never launch one.
[ -n "$(find "$WORK/player" -name FlintBenchGodot.dll)" ] || { echo "bench godot: the player holds no C# code"; exit 1; }
PLAYER=$(find "$WORK/player/FlintBenchGodot.app/Contents/MacOS" -type f -perm +111 | head -1)
[ -x "$PLAYER" ] || { echo "bench godot: the export made no player"; tail -30 "$WORK/export.log"; exit 1; }
mkdir -p "$EVIDENCE"
SMALL=1000,5000,10000,25000,50000,100000
LARGE=$SMALL,200000,500000,1000000
for run in $(seq 1 "$RUNS"); do
  # Each run starts with the other path.
  if [ $((run % 2)) = 1 ]; then ORDER="godotNodes godotMulti"; else ORDER="godotMulti godotNodes"; fi
  for path in $ORDER; do
    if [ "$path" = godotNodes ]; then COUNTS=$SMALL; else COUNTS=$LARGE; fi
    "$PLAYER" -- -flintBenchPaths "$path" -flintBenchCounts "$COUNTS" -flintBenchScenario "$SCENARIO" -flintBenchRun "$run" -flintBenchOut "$WORK/run$run-$path.json" > "$WORK/run$run-$path.log" 2>&1 \
      || { tail -20 "$WORK/run$run-$path.log"; exit 1; }
    cp "$WORK/run$run-$path.json" "$EVIDENCE/"
    grep -E "^FLINT_BENCH $path " "$WORK/run$run-$path.log" > "$EVIDENCE/run$run-$path.txt"
    python3 tools/perf_report.py add "$EVIDENCE/run$run-$path.json" --commit "$COMMIT" --date "$DATE" --run "$run" --evidence "$EVIDENCE"
  done
  # What a frame costs this player with next to nothing to draw. Kept as evidence, not as a row.
  "$PLAYER" -- -flintBenchPaths godotMulti -flintBenchCounts 1 -flintBenchRun "$run" \
    -flintBenchOut "$PWD/$EVIDENCE/floor$run-one-sprite.json" > "$WORK/floor$run.log" 2>&1 || { tail -20 "$WORK/floor$run.log"; exit 1; }
done
python3 tools/perf_report.py charts
