#!/usr/bin/env python3
"""Tests for check_packages.py: a good release passes and each kind of drift is named."""
import json
import pathlib
import tempfile
import unittest

import check_packages


def make(root, version="0.1.1", dependency="0.1.1", files=True, tag_field=True):
    for name, deps in (("core", {}), ("host", {"com.bilgehandk.flint.core": dependency})):
        folder = root / "Packages" / f"com.bilgehandk.flint.{name}"
        folder.mkdir(parents=True)
        manifest = {"name": folder.name, "version": version, "dependencies": deps}
        if tag_field:
            manifest.update(author={"name": "a"}, documentationUrl="u", changelogUrl="u", licensesUrl="u")
        (folder / "package.json").write_text(json.dumps(manifest))
        if files:
            for needed in check_packages.NEEDED:
                (folder / needed).write_text(f"## [{version}]" if needed == "CHANGELOG.md" else "x")
                (folder / (needed + ".meta")).write_text("x")


class CheckPackagesTests(unittest.TestCase):
    def check(self, tag=None, **options):
        with tempfile.TemporaryDirectory() as folder:
            root = pathlib.Path(folder)
            make(root, **options)
            return check_packages.problems(root, tag)

    def test_a_consistent_release_passes(self):
        self.assertEqual([], self.check())

    def test_a_matching_tag_passes_and_a_wrong_one_is_named(self):
        self.assertEqual([], self.check("v0.1.1"))
        self.assertTrue(any("does not match" in p for p in self.check("v0.2.0")))

    def test_a_dependency_on_another_version_is_named(self):
        self.assertTrue(any("depends on" in p for p in self.check(dependency="0.1.0")))

    def test_missing_files_and_fields_are_named(self):
        problems = self.check(files=False, tag_field=False)
        self.assertTrue(any("missing README.md" in p for p in problems))
        self.assertTrue(any("no author" in p for p in problems))

    def test_no_packages_is_a_problem(self):
        with tempfile.TemporaryDirectory() as folder:
            (pathlib.Path(folder) / "Packages").mkdir()
            self.assertEqual(["no Flint packages found"], check_packages.problems(pathlib.Path(folder)))


if __name__ == "__main__":
    unittest.main()
