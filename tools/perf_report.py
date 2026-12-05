#!/usr/bin/env python3
"""Keeps the measured performance data and draws it. Standard library only.

    perf_report.py add run.json --commit abc1234 --date 2026-12-03 --run 1 --evidence Perf/evidence/...
    perf_report.py charts
    perf_report.py table [--language tr]

Raw data is Perf/data/results.csv: rows are never removed; a bad one gets valid=false and a note.
Charts go to Docs/src/assets/perf/ and are the same bytes for the same data.
"""
import argparse, csv, html, json, math, re, statistics, sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
DATA = ROOT / "Perf" / "data" / "results.csv"
CHARTS = ROOT / "Docs" / "src" / "assets" / "perf"

COLUMNS = ["date", "commit", "device", "os", "unity_version", "backend", "burst", "platform", "path", "scenario",
           "sprites", "run", "median_ms", "p95_ms", "p99_ms", "main_thread_ms", "render_thread_ms", "gpu_ms",
           "gc_bytes_per_frame", "draw_calls", "peak_memory_mb", "evidence_dir", "valid", "note"]
VALUES = ["median_ms", "p95_ms", "p99_ms", "main_thread_ms", "render_thread_ms", "gpu_ms",
          "gc_bytes_per_frame", "draw_calls", "peak_memory_mb"]
KEY = ["platform", "device", "os", "unity_version", "backend", "burst", "commit", "scenario", "path", "sprites"]
NOISE = 0.10

# Every comparison names all of them, measured or not. Okabe-Ito colours, and a shape and dash of their own.
PATHS = [("c0", "C0 naive SpriteRenderer", "#d55e00", "circle", "2 4"),
         ("c1", "C1 optimized Unity", "#e69f00", "square", "8 4"),
         ("c2", "C2 hand written job + mesh", "#009e73", "diamond", "2 2"),
         ("flintA", "Flint A (mesh)", "#0072b2", "triangle", ""),
         ("flintB", "Flint B (instancing)", "#cc79a7", "cross", "12 3 2 3"),
         ("flintC", "Flint C (24 B records)", "#d4a017", "triangle", "6 2 2 2"),
         ("godotNodes", "Godot C# Sprite2D nodes", "#56b4e9", "circle", "1 3"),
         ("godotMulti", "Godot C# hand written MultiMesh", "#000000", "square", "10 3 2 3")]

WORDS = {
    "en": {"frame-log": "Frame time by sprite count (log scale)", "frame-linear": "Frame time by sprite count (linear scale)",
           "threads": "Main thread, render thread and GPU time", "percentiles": "Frame time: median, p95 and p99",
           "missing": "not measured", "sprites": "sprites", "median": "median frame time (ms)", "few runs": "few runs",
           "noisy": "noisy", "main": "main thread", "render": "render thread", "gpu": "GPU", "desktop": "Desktop result, not a phone.",
           "overlap": "The threads work at the same time: the bars are not added up.",
           "memory": "Peak memory of the process", "ratio": "Frame time compared with Flint", "above": "above 1: Flint is faster; below 1: Flint is slower",
           "frame-table": "Median frame time (ms)", "main-table": "Main thread time (ms)"},
    "tr": {"frame-log": "Sprite sayısına göre kare süresi (log ölçek)", "frame-linear": "Sprite sayısına göre kare süresi (doğrusal ölçek)",
           "threads": "Ana thread, render thread ve GPU süresi", "percentiles": "Kare süresi: medyan, p95 ve p99",
           "missing": "ölçülmedi", "sprites": "sprite", "median": "medyan kare süresi (ms)", "few runs": "az çalıştırma",
           "noisy": "gürültülü", "main": "ana thread", "render": "render thread", "gpu": "GPU", "desktop": "Masaüstü sonucu, telefon değil.",
           "overlap": "Thread'ler aynı anda çalışır: çubuklar toplanmaz.",
           "memory": "Sürecin tepe belleği", "ratio": "Flint'e göre kare süresi", "above": "1'in üstü: Flint daha hızlı; 1'in altı: Flint daha yavaş",
           "frame-table": "Medyan kare süresi (ms)", "main-table": "Ana thread süresi (ms)"},
}

# Device names that carry a person's name must never reach the public data.
PERSONAL = re.compile(r"['’]s\b|\b(iphone|ipad) (of|von|de)\b|@|/Users/", re.IGNORECASE)


def load(path):
    if not Path(path).exists():
        return []
    with open(path, newline="", encoding="utf-8") as file:
        return list(csv.DictReader(file))


def write(path, rows):
    Path(path).parent.mkdir(parents=True, exist_ok=True)
    with open(path, "w", newline="", encoding="utf-8") as file:
        writer = csv.DictWriter(file, COLUMNS, lineterminator="\n")
        writer.writeheader()
        writer.writerows(rows)


def is_godot(engine):
    """The engine column holds a Unity version, or the name and version of another engine."""
    return str(engine).startswith("Godot")


def add(data, source, commit, date, run, evidence):
    """Appends the results of one player run; returns how many rows were added."""
    report = json.loads(Path(source).read_text(encoding="utf-8"))
    for name in ("device", "os"):
        if PERSONAL.search(str(report.get(name, ""))):
            raise ValueError(f"'{name}' looks personal; write the model, not the owner's name for the device")
    godot = is_godot(report["unity"])
    if not godot and not report["burst"] and report["platform"] != "web":
        raise ValueError("this player ran without Burst: something is wrong with the build")
    backend = report["backend"] + (" development" if report.get("development") else "")
    rows = load(data)
    seen = {tuple(row[k] for k in KEY + ["run"]) for row in rows}

    def text(value):
        return "" if value is None else str(value)

    added = 0
    for result in report["results"]:
        if result.get("unsupported"):
            continue

        def stat(name, which="median"):
            return text((result.get(name) or {}).get(which))

        row = {"date": date, "commit": commit, "device": report["device"], "os": report["os"],
               "unity_version": report["unity"], "backend": backend, "burst": "n/a" if godot else "on" if report["burst"] else "off",
               "platform": report["platform"], "path": result["path"], "scenario": result.get("scenario", "sprites"),
               "sprites": text(result["sprites"]), "run": text(run),
               "median_ms": stat("frameMs"), "p95_ms": stat("frameMs", "p95"), "p99_ms": stat("frameMs", "p99"),
               "main_thread_ms": stat("mainThreadMs"), "render_thread_ms": stat("renderThreadMs"), "gpu_ms": stat("gpuMs"),
               "gc_bytes_per_frame": text(result.get("gcBytesPerFrame")) if report.get("gcCounterProven") else "", "draw_calls": text(result.get("drawCalls")),
               "peak_memory_mb": text(result.get("peakMemoryMb")), "evidence_dir": evidence, "valid": "true", "note": ""}
        key = tuple(row[k] for k in KEY + ["run"])
        if key in seen:
            raise ValueError(f"run {run} of {row['path']} {row['sprites']} on {row['device']} is already recorded")
        seen.add(key)
        rows.append(row)
        added += 1
    write(data, rows)
    return added


def summarize(rows):
    """One entry per measured case: the median over its valid runs, with what makes it doubtful."""
    groups = {}
    order = {}
    for number, row in enumerate(rows):
        if row["valid"] == "true":
            key = tuple(row[k] for k in KEY)
            groups.setdefault(key, []).append(row)
            order[key] = number
    result = []
    for key, runs in sorted(groups.items()):
        entry = dict(zip(KEY, key))
        entry["sprites"] = int(entry["sprites"])
        for name in VALUES:
            values = [float(r[name]) for r in runs if r[name] != ""]
            entry[name] = round(statistics.median(values), 4) if values else None
        frames = [float(r["median_ms"]) for r in runs if r["median_ms"] != ""]
        flags = []
        if len(runs) < 3:
            flags.append("few runs")
        elif entry["median_ms"] and (max(frames) - min(frames)) / entry["median_ms"] > NOISE:
            flags.append("noisy")
        entry.update(runs=len(runs), flags=flags, date=max(r["date"] for r in runs), recorded=order[key],
                     evidence_dir=runs[-1]["evidence_dir"])
        result.append(entry)
    return result


def slug(*parts):
    return "-".join(re.sub(r"[^a-z0-9]+", "-", p.lower()).strip("-") for p in parts)


def esc(value):
    return html.escape(str(value), quote=True)


class Svg:
    def __init__(self, width, height, title):
        self.width, self.height = width, height
        self.parts = [f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {width} {height}" width="{width}" height="{height}" '
                      f'role="img" aria-label="{esc(title)}" font-family="system-ui, sans-serif" font-size="12">',
                      f'<rect width="{width}" height="{height}" fill="#ffffff"/>']

    def text(self, x, y, value, size=12, anchor="start", color="#1b1d24", weight="normal"):
        self.parts.append(f'<text x="{x:.1f}" y="{y:.1f}" font-size="{size}" text-anchor="{anchor}" fill="{color}" '
                          f'font-weight="{weight}">{esc(value)}</text>')

    def line(self, x1, y1, x2, y2, color="#d0d3da", width=1, dash=""):
        dashes = f' stroke-dasharray="{dash}"' if dash else ""
        self.parts.append(f'<line x1="{x1:.1f}" y1="{y1:.1f}" x2="{x2:.1f}" y2="{y2:.1f}" stroke="{color}" stroke-width="{width}"{dashes}/>')

    def rect(self, x, y, w, h, color):
        self.parts.append(f'<rect x="{x:.1f}" y="{y:.1f}" width="{w:.1f}" height="{h:.1f}" fill="{color}"/>')

    def mark(self, x, y, shape, color):
        if shape == "circle":
            self.parts.append(f'<circle cx="{x:.1f}" cy="{y:.1f}" r="4.5" fill="{color}"/>')
        elif shape == "square":
            self.rect(x - 4, y - 4, 8, 8, color)
        elif shape == "cross":
            self.line(x - 5, y - 5, x + 5, y + 5, color, 2.5)
            self.line(x - 5, y + 5, x + 5, y - 5, color, 2.5)
        else:
            points = [(x, y - 6), (x + 6, y), (x, y + 6), (x - 6, y)] if shape == "diamond" else [(x, y - 6), (x + 6, y + 5), (x - 6, y + 5)]
            joined = " ".join(f"{a:.1f},{b:.1f}" for a, b in points)
            self.parts.append(f'<polygon points="{joined}" fill="{color}"/>')

    def done(self):
        return "\n".join(self.parts + ["</svg>"]) + "\n"


def environment(entries, words):
    unity = [e for e in entries if not is_godot(e["unity_version"])]
    others = [e for e in entries if is_godot(e["unity_version"])]

    def commits(of):
        return ", ".join(sorted({e["commit"] for e in of}))

    one = (unity or others)[0]
    parts = [one["device"], one["os"]]
    if unity:
        parts += [f"Unity {one['unity_version']}", one["backend"], f"Burst {one['burst']}",
                  max(e["date"] for e in entries), f"commit {commits(unity)}"]
    else:
        parts += [one["unity_version"], one["backend"], max(e["date"] for e in entries), f"commit {commits(others)}"]
    if unity and others:
        parts += [others[0]["unity_version"], others[0]["backend"], f"commit {commits(others)}"]
    line = " · ".join(parts)
    flags = sorted({f for e in entries for f in e["flags"]})
    note = ", ".join(words[f] for f in flags)
    phone = one["platform"] in ("android", "ios")
    return line, " ".join(x for x in (note and f"⚠ {note}.", "" if phone else words["desktop"]) if x)


def frame_chart(entries, words, log, title):
    svg = Svg(900, 520, title)
    left, right, top, bottom = 70, 650, 60, 420
    counts = sorted({e["sprites"] for e in entries})
    highest = max([e["median_ms"] for e in entries] + [16.6])
    lowest = min([e["median_ms"] for e in entries] + [8.0])
    low = 10 ** math.floor(math.log10(max(lowest, 0.01))) if log else 0
    high = 10 ** math.ceil(math.log10(highest)) if log else highest * 1.1

    def x(count):
        return left + 40 + (counts.index(count) * (right - left - 80) / max(len(counts) - 1, 1))

    def y(value):
        share = (math.log10(value) - math.log10(low)) / (math.log10(high) - math.log10(low)) if log else (value - low) / (high - low)
        return bottom - share * (bottom - top)

    svg.text(left, 26, title, 17, weight="bold")
    ticks = [10 ** p for p in range(int(math.log10(low)), int(math.log10(high)) + 1)] if log else [high * i / 5 for i in range(6)]
    for tick in ticks:
        svg.line(left, y(tick), right, y(tick))
        svg.text(left - 8, y(tick) + 4, f"{tick:.3g}", anchor="end", color="#5a5f6b")
    for limit, name in ((16.6, "16.6 ms (60 FPS)"), (8.0, "8 ms")):
        svg.line(left, y(limit), right, y(limit), "#8a1c1c", 1, "6 3")
        svg.text(right - 4, y(limit) - 4, name, 11, "end", "#8a1c1c")
    for count in counts:
        svg.text(x(count), bottom + 18, f"{count:,}", anchor="middle", color="#5a5f6b")
    svg.text((left + right) / 2, bottom + 38, words["sprites"], anchor="middle")
    svg.text(left, top - 10, words["median"], 11, color="#5a5f6b")
    for index, (key, name, color, shape, dash) in enumerate(PATHS):
        points = sorted((e["sprites"], e["median_ms"]) for e in entries if e["path"] == key)
        for (a, b), (c, d) in zip(points, points[1:]):
            svg.line(x(a), y(b), x(c), y(d), color, 2, dash)
        for count, value in points:
            svg.mark(x(count), y(value), shape, color)
        row = top + 10 + index * 40
        svg.line(665, row, 695, row, color, 2, dash)
        svg.mark(680, row, shape, color)
        svg.text(702, row + 4, name, 11)
        last = f"{points[-1][1]:.3g} ms @ {points[-1][0]:,}" if points else words["missing"]
        svg.text(702, row + 19, last, 11, color="#5a5f6b")
    line, note = environment(entries, words)
    svg.text(left, 480, line, 11, color="#5a5f6b")
    svg.text(left, 498, note, 11, color="#8a1c1c")
    return svg.done()


def bar_chart(entries, words, title, series, footnote="", unit="ms"):
    """Grouped bars at the largest sprite count every measured path has."""
    paths = [p for p in PATHS if any(e["path"] == p[0] for e in entries)]
    shared = set.intersection(*({e["sprites"] for e in entries if e["path"] == p[0]} for p in paths))
    count = max(shared) if shared else max(e["sprites"] for e in entries)
    height = 140 + len(PATHS) * (len(series) * 16 + 18)
    svg = Svg(900, height, title)
    svg.text(40, 26, f"{title} — {count:,} {words['sprites']}", 17, weight="bold")
    at_count = {e["path"]: e for e in entries if e["sprites"] == count}
    highest = max([e[name] or 0 for e in at_count.values() for name, _ in series] + [0.001])
    shades = ["#1b4f72", "#5d9bc7", "#bcd7ea"]
    for index, (_, label) in enumerate(series):
        svg.rect(300 + index * 140, 40, 12, 12, shades[index])
        svg.text(316 + index * 140, 51, label, 11)
    row = 76
    for key, name, *_ in PATHS:
        svg.text(40, row + 12, name, 11)
        entry = at_count.get(key)
        for index, (field, _) in enumerate(series):
            value = entry[field] if entry else None
            if value is None:
                svg.text(302, row + 11, words["missing"], 11, color="#8a1c1c")
            else:
                svg.rect(300, row, 480 * value / highest, 13, shades[index])
                svg.text(306 + 480 * value / highest, row + 11, f"{value:.3g} {unit}", 11)
            row += 16
        row += 18
    line, note = environment(entries, words)
    if footnote:
        svg.text(40, height - 46, footnote, 11)
    svg.text(40, height - 28, line, 11, color="#5a5f6b")
    svg.text(40, height - 10, note, 11, color="#8a1c1c")
    return svg.done()


# Frame time of a baseline divided by Flint's: where the advantage appears, and where it is not there.
RATIOS = [("c1", "flintA", "C1 / Flint A", "#e69f00", "square", "8 4"),
          ("c2", "flintA", "C2 / Flint A", "#009e73", "diamond", "2 2"),
          ("c2", "flintB", "C2 / Flint B", "#cc79a7", "cross", "12 3 2 3"),
         ("godotNodes", "flintA", "Godot nodes / Flint A", "#56b4e9", "circle", "1 3"),
         ("godotMulti", "flintA", "Godot MultiMesh / Flint A", "#000000", "square", "10 3 2 3")]


def ratio_chart(entries, words, title):
    svg = Svg(900, 520, title)
    left, right, top, bottom = 70, 650, 60, 420
    counts = sorted({e["sprites"] for e in entries})
    value = {(e["path"], e["sprites"]): e["median_ms"] for e in entries}
    lines = [(name, color, shape, dash, [(c, value[a, c] / value[b, c]) for c in counts if (a, c) in value and value.get((b, c))])
             for a, b, name, color, shape, dash in RATIOS]
    every = [v for line in lines for _, v in line[4]] + [0.5, 2.0]
    low, high = math.log10(min(every) / 1.2), math.log10(max(every) * 1.2)

    def x(count):
        return left + 40 + (counts.index(count) * (right - left - 80) / max(len(counts) - 1, 1))

    def y(ratio):
        return bottom - (math.log10(ratio) - low) / (high - low) * (bottom - top)

    svg.text(left, 26, title, 17, weight="bold")
    for tick in (0.1, 0.5, 1, 2, 5, 10, 20, 50, 100):
        if low <= math.log10(tick) <= high:
            svg.line(left, y(tick), right, y(tick), "#8a1c1c" if tick == 1 else "#d0d3da")
            svg.text(left - 8, y(tick) + 4, f"{tick:g}×", anchor="end", color="#5a5f6b")
    for count in counts:
        svg.text(x(count), bottom + 18, f"{count:,}", anchor="middle", color="#5a5f6b")
    svg.text((left + right) / 2, bottom + 38, words["sprites"], anchor="middle")
    svg.text(left, top - 10, words["above"], 11, color="#5a5f6b")
    for index, (name, color, shape, dash, points) in enumerate(lines):
        for (a, b), (c, d) in zip(points, points[1:]):
            svg.line(x(a), y(b), x(c), y(d), color, 2, dash)
        for count, ratio in points:
            svg.mark(x(count), y(ratio), shape, color)
        row = top + 10 + index * 40
        svg.line(665, row, 695, row, color, 2, dash)
        svg.mark(680, row, shape, color)
        svg.text(702, row + 4, name, 11)
        last = f"{points[-1][1]:.2g}× @ {points[-1][0]:,}" if points else words["missing"]
        svg.text(702, row + 19, last, 11, color="#5a5f6b")
    line, note = environment(entries, words)
    svg.text(left, 480, line, 11, color="#5a5f6b")
    svg.text(left, 498, note, 11, color="#8a1c1c")
    return svg.done()


def environments(rows):
    """
    The measured cases of every environment and scenario, each engine from its newest commit only. Godot is compared
    in the environment of the Unity release player of the same machine, where there is one.
    """
    groups = {}
    for entry in summarize(rows):
        if entry["median_ms"] is not None:
            key = (entry["platform"], entry["device"], entry["backend"], entry["scenario"])
            groups.setdefault(key, []).append(entry)
    for key in [k for k, e in groups.items() if is_godot(e[0]["unity_version"]) and not k[2].endswith(" development")]:
        hosts = [k for k, e in groups.items() if (k[0], k[1], k[3]) == (key[0], key[1], key[3])
                 and not is_godot(e[0]["unity_version"]) and not k[2].endswith(" development")]
        for host in hosts:
            groups[host] += [e for e in groups[key] if is_godot(e["unity_version"])]
        if hosts:
            del groups[key]
    for key, entries in sorted(groups.items()):
        # Older rows stay in the data.
        newest = {}
        # Rows are only ever appended: of two commits of one day, the one recorded later is the newer.
        for entry in sorted(entries, key=lambda e: (e["date"], e["recorded"])):
            newest[is_godot(entry["unity_version"])] = entry["commit"]
        yield key, [e for e in entries if e["commit"] == newest[is_godot(e["unity_version"])]]


def table(rows, language):
    """Markdown tables of every environment, so that no number is copied by hand."""
    words = WORDS[language]
    out = []
    for (_, _, _, scenario), entries in environments(rows):
        line, note = environment(entries, words)
        out += [f"### {scenario}", "", line, note, ""]
        for field, heading in (("median_ms", words["frame-table"]), ("main_thread_ms", words["main-table"])):
            out += [heading, "", "| " + " | ".join([words["sprites"]] + [p[1] for p in PATHS]) + " |", "|---" * (len(PATHS) + 1) + "|"]
            for count in sorted({e["sprites"] for e in entries}):
                cells = [f"{count:,}"]
                for path, *_ in PATHS:
                    one = next((e for e in entries if e["path"] == path and e["sprites"] == count), None)
                    if one is None or one[field] is None:
                        cells.append(words["missing"])
                    else:
                        cells.append(f"{one[field]:.3g}" + (" ⚠" if "noisy" in one["flags"] else ""))
                out.append("| " + " | ".join(cells) + " |")
            out.append("")
    return "\n".join(out)


def charts(rows, out):
    """Draws every environment and scenario in both languages; returns the file names."""
    Path(out).mkdir(parents=True, exist_ok=True)
    names = []
    for (platform, device, backend, scenario), entries in environments(rows):
        # A development player is measured for its garbage; its times are not those of the game that ships.
        if backend.endswith(" development"):
            continue
        stem = slug(platform, device, backend) + ("" if scenario == "sprites" else "-" + slug(scenario))
        for language, words in WORDS.items():
            suffix = "" if language == "en" else "-" + language
            drawings = {
                "frame-log": frame_chart(entries, words, True, words["frame-log"]),
                "frame-linear": frame_chart(entries, words, False, words["frame-linear"]),
                "threads": bar_chart(entries, words, words["threads"],
                                     [("main_thread_ms", words["main"]), ("render_thread_ms", words["render"]), ("gpu_ms", words["gpu"])],
                                     words["overlap"]),
                "percentiles": bar_chart(entries, words, words["percentiles"],
                                         [("median_ms", "median"), ("p95_ms", "p95"), ("p99_ms", "p99")]),
                "ratio": ratio_chart(entries, words, words["ratio"]),
                "memory": bar_chart(entries, words, words["memory"], [("peak_memory_mb", "MB")], unit="MB"),
            }
            for kind, drawing in drawings.items():
                name = f"{stem}-{kind}{suffix}.svg"
                (Path(out) / name).write_text(drawing, encoding="utf-8")
                names.append(name)
    return names


def main(arguments=None):
    parser = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    commands = parser.add_subparsers(dest="command", required=True)
    adding = commands.add_parser("add")
    adding.add_argument("source")
    for name in ("--commit", "--date"):
        adding.add_argument(name, required=True)
    adding.add_argument("--run", type=int, required=True)
    adding.add_argument("--evidence", default="")
    commands.add_parser("charts")
    commands.add_parser("table").add_argument("--language", choices=sorted(WORDS), default="en")
    options = parser.parse_args(arguments)
    try:
        if options.command == "add":
            print(f"perf report: {add(DATA, options.source, options.commit, options.date, options.run, options.evidence)} rows added")
        elif options.command == "table":
            print(table(load(DATA), options.language))
        else:
            print(f"perf report: {len(charts(load(DATA), CHARTS))} charts in {CHARTS.relative_to(ROOT)}")
    except ValueError as error:
        print(f"perf report: {error}")
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
