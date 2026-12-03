#!/usr/bin/env python3
"""Tests of tools/perf_report.py."""
import csv, json, tempfile, unittest
from pathlib import Path

import perf_report as report


def run_json(frame=1.0, **extra):
    result = {"path": "flintA", "scenario": "sprites", "sprites": 10000,
              "frameMs": {"median": frame, "p95": 1.5, "p99": 2.0},
              "mainThreadMs": {"median": 0.9, "p95": 1.0, "p99": 1.1},
              "renderThreadMs": {"median": 0.4, "p95": 0.5, "p99": 0.6},
              "gpuMs": {"median": None, "p95": None, "p99": None},
              "gcBytesPerFrame": 0, "drawCalls": 1, "peakMemoryMb": 120.5}
    result.update(extra)
    return {"device": "Mac14,10", "os": "macOS 15", "unity": "6000.3.7f1", "platform": "macos",
            "backend": "Mono", "burst": True, "gcCounterProven": True, "results": [result, {"path": "flintB", "sprites": 10, "unsupported": True}]}


class PerfReportTests(unittest.TestCase):
    def setUp(self):
        self.folder = tempfile.TemporaryDirectory()
        self.root = Path(self.folder.name)
        self.data = self.root / "results.csv"

    def tearDown(self):
        self.folder.cleanup()

    def add(self, frame, run, **extra):
        source = self.root / f"run{run}.json"
        source.write_text(json.dumps(run_json(frame, **extra)))
        return report.add(self.data, source, commit="abc1234", date="2026-12-03", run=run, evidence="Perf/evidence/x")

    def rows(self):
        with open(self.data, newline="") as file:
            return list(csv.DictReader(file))

    def test_add_appends_rows_and_leaves_unmeasured_values_empty(self):
        self.assertEqual(1, self.add(1.0, 1))
        self.add(1.1, 2)
        rows = self.rows()
        self.assertEqual(2, len(rows))
        self.assertEqual(report.COLUMNS, list(rows[0].keys()))
        self.assertEqual("1.0", rows[0]["median_ms"])
        self.assertEqual("", rows[0]["gpu_ms"])
        self.assertEqual("on", rows[0]["burst"])
        self.assertEqual("true", rows[0]["valid"])

    def test_a_development_player_is_an_environment_of_its_own(self):
        source = self.root / "dev.json"
        data = run_json()
        data["development"] = True
        source.write_text(json.dumps(data))
        report.add(self.data, source, commit="a", date="d", run=1, evidence="")
        self.assertEqual("Mono development", self.rows()[0]["backend"])
        # Its times are not those of the game that ships, so nothing is drawn from them.
        self.assertEqual([], report.charts(report.load(self.data), self.root / "charts"))

    def test_garbage_from_a_counter_that_was_not_proven_is_not_recorded(self):
        source = self.root / "blind.json"
        data = run_json()
        del data["gcCounterProven"]
        source.write_text(json.dumps(data))
        report.add(self.data, source, commit="a", date="d", run=1, evidence="")
        self.assertEqual("", self.rows()[0]["gc_bytes_per_frame"])

    def test_add_refuses_a_player_without_burst(self):
        source = self.root / "slow.json"
        data = run_json()
        data["burst"] = False
        source.write_text(json.dumps(data))
        with self.assertRaises(ValueError):
            report.add(self.data, source, commit="a", date="d", run=1, evidence="")

    def test_add_refuses_the_same_run_twice(self):
        self.add(1.0, 1)
        with self.assertRaises(ValueError):
            self.add(1.0, 1)

    def test_add_refuses_personal_text(self):
        source = self.root / "bad.json"
        data = run_json()
        data["device"] = "Someone's iPhone"
        source.write_text(json.dumps(data))
        with self.assertRaises(ValueError):
            report.add(self.data, source, commit="a", date="d", run=1, evidence="")

    def test_summary_takes_the_median_of_valid_runs_and_marks_noise(self):
        for run, frame in enumerate([1.0, 1.05, 1.02], 1):
            self.add(frame, run)
        one = report.summarize(report.load(self.data))[0]
        self.assertEqual(1.02, one["median_ms"])
        self.assertEqual(3, one["runs"])
        self.assertEqual([], one["flags"])
        self.add(1.6, 4)
        self.assertEqual(["noisy"], report.summarize(report.load(self.data))[0]["flags"])
        rows = self.rows()
        rows[3]["valid"] = "false"
        rows[3]["note"] = "charger pulled"
        report.write(self.data, rows)
        self.assertEqual([], report.summarize(report.load(self.data))[0]["flags"])

    def test_fewer_than_three_runs_are_marked(self):
        self.add(1.0, 1)
        self.assertEqual(["few runs"], report.summarize(report.load(self.data))[0]["flags"])

    def test_charts_are_deterministic_and_name_what_is_missing(self):
        self.add(1.0, 1)
        out = self.root / "charts"
        names = report.charts(report.load(self.data), out)
        self.assertTrue(names)
        first = {n: (out / n).read_text() for n in names}
        self.assertEqual(names, report.charts(report.load(self.data), out))
        self.assertEqual(first, {n: (out / n).read_text() for n in names})
        main = next(t for n, t in first.items() if "frame-log" in n and not n.endswith("-tr.svg"))
        for wanted in ("Mac14,10", "Mono", "abc1234", "2026-12-03", "C2", "not measured", "16.6 ms", "few runs"):
            self.assertIn(wanted, main)
        self.assertTrue(any(n.endswith("-tr.svg") for n in names))
        self.assertIn("ölçülmedi", next(t for n, t in first.items() if "frame-log" in n and n.endswith("-tr.svg")))

    def test_every_environment_gets_its_own_charts(self):
        self.add(1.0, 1)
        source = self.root / "phone.json"
        data = run_json()
        data.update(device="Pixel 6a", platform="android", backend="IL2CPP")
        source.write_text(json.dumps(data))
        report.add(self.data, source, commit="abc1234", date="2026-12-03", run=1, evidence="")
        names = report.charts(report.load(self.data), self.root / "charts")
        self.assertTrue(any(n.startswith("android-pixel-6a-il2cpp") for n in names))
        self.assertTrue(any(n.startswith("macos-mac14-10-mono") for n in names))


    def test_ratio_and_memory_charts_keep_the_baselines_in_sight(self):
        for path, frame in (("c1", 6.0), ("c2", 0.8), ("flintA", 1.0)):
            for count in (1000, 10000):
                source = self.root / f"{path}-{count}.json"
                data = run_json(frame, path=path, sprites=count)
                source.write_text(json.dumps(data))
                report.add(self.data, source, commit="abc1234", date="d", run=1, evidence="")
        out = self.root / "charts"
        names = report.charts(report.load(self.data), out)
        ratio = (out / next(n for n in names if n.endswith("-ratio.svg"))).read_text()
        for wanted in ("C1 / Flint A", "C2 / Flint A", "C2 / Flint B", "0.8", "6", "not measured", "above 1"):
            self.assertIn(wanted, ratio)
        memory = (out / next(n for n in names if n.endswith("-memory.svg"))).read_text()
        self.assertIn("120 MB", memory)
        self.assertNotIn(" ms", memory.split("<rect", 1)[1].split("Mac14,10")[0])
        table = report.table(report.load(self.data), "en")
        self.assertIn("| 10,000 | not measured | 6 | 0.8 | 1 | not measured |", table)
        self.assertIn("ölçülmedi", report.table(report.load(self.data), "tr"))


if __name__ == "__main__":
    unittest.main()
