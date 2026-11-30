#!/usr/bin/env python3
"""Build size and start-up time (standard library only).

  measure.py size <platform> <file or folder> [--update]
      Compares the size with Perf/baselines/builds.json and fails when it grew by more than 10 %.
      --update records the size as the new baseline of that platform; do that deliberately.
  measure.py startup [--launches N] [--timeout S] -- <command that runs the player and prints its log>
      Launches the player N times, stops it at the FLINT_FIRST_SPRITES line and reports the times.
"""
import argparse
import json
import os
import queue
import re
import statistics
import subprocess
import sys
import threading
import time

ALLOWED_GROWTH = 0.10
BASELINES = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "Perf", "baselines", "builds.json")
# Logged by FlintHost when the first frame with sprites has been drawn.
MARKER = re.compile(r"FLINT_FIRST_SPRITES t=(\d+(?:\.\d+)?)")


def size_of(path):
    """Bytes of a file, or of all files below a folder; links are not counted."""
    if os.path.isfile(path):
        return os.path.getsize(path)
    total = 0
    for folder, _, files in os.walk(path):
        for name in files:
            file = os.path.join(folder, name)
            if not os.path.islink(file):
                total += os.path.getsize(file)
    return total


def check_size(platform, path, baselines, update):
    size = size_of(path) if os.path.exists(path) else 0
    if size == 0:
        print(f"size {platform}: {path} is missing or empty")
        return 1
    stored = {}
    if os.path.exists(baselines):
        with open(baselines) as source:
            stored = json.load(source)
    if update:
        stored[platform] = {"bytes": size}
        os.makedirs(os.path.dirname(os.path.abspath(baselines)), exist_ok=True)
        with open(baselines, "w") as target:
            json.dump(stored, target, indent=4, sort_keys=True)
            target.write("\n")
        print(f"size {platform}: recorded {size} bytes as the baseline")
        return 0
    if platform not in stored:
        print(f"size {platform}: {size} bytes; no baseline, nothing compared")
        return 0
    base = stored[platform]["bytes"]
    change = (size - base) / base
    # Whole bytes, so that exactly 10 % passes whatever floating point makes of 1.1.
    failed = (size - base) * 100 > base * round(ALLOWED_GROWTH * 100)
    print(f"size {platform}: {size} bytes, baseline {base}, {change:+.1%}" + (" FAIL: grew more than 10 %" if failed else ""))
    return 1 if failed else 0


def parse_marker(line):
    """Seconds since the engine started, from the marker line, or None."""
    match = MARKER.search(line)
    return float(match.group(1)) if match else None


def launch(command, timeout):
    """Runs the player once. Returns (seconds until the marker arrived, seconds the engine reports)."""
    started = time.monotonic()
    process = subprocess.Popen(command, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, errors="replace")
    lines = queue.Queue()

    def read():
        for line in process.stdout:
            lines.put((time.monotonic(), line))
        lines.put((time.monotonic(), None))

    reader = threading.Thread(target=read, daemon=True)
    reader.start()
    tail = []
    try:
        while True:
            left = started + timeout - time.monotonic()
            try:
                at, line = lines.get(timeout=max(left, 0.001))
            except queue.Empty:
                raise RuntimeError(f"no start-up marker within {timeout} s; last output:\n" + "".join(tail)) from None
            if line is None:
                raise RuntimeError("the player ended without a start-up marker; last output:\n" + "".join(tail))
            engine = parse_marker(line)
            if engine is not None:
                return at - started, engine
            tail = (tail + [line])[-15:]
    finally:
        process.kill()
        process.wait()
        reader.join(timeout=2)
        process.stdout.close()


def summarize(runs):
    walls = [wall for wall, _ in runs]
    return {
        "launches": len(runs),
        "wall_median_s": round(statistics.median(walls), 3),
        "wall_max_s": round(max(walls), 3),
        "engine_median_s": round(statistics.median(engine for _, engine in runs), 3),
    }


def main(argv):
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    commands = parser.add_subparsers(dest="mode", required=True)
    size = commands.add_parser("size")
    size.add_argument("platform")
    size.add_argument("path")
    size.add_argument("--baselines", default=BASELINES)
    size.add_argument("--update", action="store_true")
    startup = commands.add_parser("startup")
    startup.add_argument("--launches", type=int, default=5)
    startup.add_argument("--timeout", type=float, default=60)
    startup.add_argument("command", nargs="+")
    args = parser.parse_args(argv)

    if args.mode == "size":
        return check_size(args.platform, args.path, args.baselines, args.update)
    runs = []
    for number in range(1, args.launches + 1):
        try:
            wall, engine = launch(args.command, args.timeout)
        except RuntimeError as error:
            print(f"startup: launch {number}: {error}")
            return 1
        print(f"startup: launch {number}: {wall:.3f} s to the first sprites, engine {engine:.3f} s")
        runs.append((wall, engine))
    print("startup: " + json.dumps(summarize(runs)))
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
