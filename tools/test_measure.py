#!/usr/bin/env python3
"""Tests for measure.py: the build size gate and the start-up timing."""
import json
import os
import sys
import tempfile
import unittest

import measure


class SizeTests(unittest.TestCase):
    def setUp(self):
        self.folder = tempfile.TemporaryDirectory()
        self.addCleanup(self.folder.cleanup)
        self.baselines = os.path.join(self.folder.name, "builds.json")

    def file(self, name, size):
        path = os.path.join(self.folder.name, name)
        os.makedirs(os.path.dirname(path), exist_ok=True)
        with open(path, "wb") as target:
            target.write(b"x" * size)
        return path

    def gate(self, platform, size, update=False):
        return measure.main(["size", platform, self.file(platform + ".bin", size), "--baselines", self.baselines]
                            + (["--update"] if update else []))

    def stored(self):
        with open(self.baselines) as source:
            return json.load(source)

    def test_size_of_a_file_and_of_a_folder(self):
        single = self.file("one.aab", 1000)
        self.file("app/a", 10)
        self.file("app/deep/b", 32)
        os.symlink(single, os.path.join(self.folder.name, "app", "link"))
        self.assertEqual(1000, measure.size_of(single))
        self.assertEqual(42, measure.size_of(os.path.join(self.folder.name, "app")), "links are not counted")

    def test_missing_or_empty_output_fails(self):
        self.assertEqual(1, measure.main(["size", "android", os.path.join(self.folder.name, "none"),
                                          "--baselines", self.baselines]))
        self.assertEqual(1, self.gate("android", 0))
        self.assertFalse(os.path.exists(self.baselines))

    def test_without_a_baseline_it_passes_and_records_nothing(self):
        self.assertEqual(0, self.gate("android", 1000))
        self.assertFalse(os.path.exists(self.baselines))

    def test_update_records_one_platform_and_keeps_the_others(self):
        self.assertEqual(0, self.gate("android", 1000, update=True))
        self.assertEqual(0, self.gate("ios", 2000, update=True))
        self.assertEqual({"android": {"bytes": 1000}, "ios": {"bytes": 2000}}, self.stored())

    def test_growth_of_more_than_ten_percent_fails(self):
        self.gate("android", 1000, update=True)
        self.assertEqual(0, self.gate("android", 1100))
        self.assertEqual(1, self.gate("android", 1101))
        self.assertEqual(0, self.gate("android", 500))
        self.assertEqual({"android": {"bytes": 1000}}, self.stored(), "checking never rewrites the baseline")


class StartupTests(unittest.TestCase):
    # A stand-in for a player: prints noise, then the marker, then keeps running like a game.
    def player(self, line, delay=0.0):
        code = f"import time,sys\nprint('noise')\ntime.sleep({delay})\nprint({line!r}, flush=True)\ntime.sleep(30)"
        return [sys.executable, "-u", "-c", code]

    def test_marker_gives_the_engine_time(self):
        self.assertEqual(1.25, measure.parse_marker("x FLINT_FIRST_SPRITES t=1.250 frame=7"))
        self.assertIsNone(measure.parse_marker("FLINT_FIRST_SPRITES t=abc"))
        self.assertIsNone(measure.parse_marker("something else"))

    def test_launch_measures_until_the_marker_and_stops_the_player(self):
        wall, engine = measure.launch(self.player("FLINT_FIRST_SPRITES t=0.500 frame=3", 0.2), timeout=10)
        self.assertEqual(0.5, engine)
        self.assertGreaterEqual(wall, 0.2)
        self.assertLess(wall, 10)

    def test_launch_without_a_marker_fails(self):
        with self.assertRaises(RuntimeError):
            measure.launch(self.player("no marker here"), timeout=1)
        with self.assertRaises(RuntimeError):
            measure.launch([sys.executable, "-c", "print('quits at once')"], timeout=5)

    def test_summary_is_the_median_of_all_launches(self):
        summary = measure.summarize([(3.0, 1.0), (1.0, 0.5), (2.0, 0.9)])
        self.assertEqual({"launches": 3, "wall_median_s": 2.0, "wall_max_s": 3.0, "engine_median_s": 0.9}, summary)


if __name__ == "__main__":
    unittest.main()
