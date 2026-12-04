#!/usr/bin/env python3
"""Fails when line coverage of a Flint assembly drops below its threshold.

The Unity Code Coverage package reports line and method coverage only; it has no branch metric.
"""
import pathlib
import sys
import xml.etree.ElementTree as ET

THRESHOLDS = {"Flint.Core": 98.0, "Flint.Core3D": 98.0, "Flint.Host3D": 95.0, "Flint.Host": 95.0, "Flint.Tools": 79.0, "Flint.Studio.Model": 99.0, "Flint.Studio": 86.0}

reports = list(pathlib.Path(sys.argv[1]).rglob("Summary.xml"))
if not reports:
    sys.exit("coverage: no Summary.xml found")
root = ET.parse(max(reports, key=lambda p: p.stat().st_mtime)).getroot()
found = {}
for assembly in root.iter("Assembly"):
    found[assembly.get("name")] = float(assembly.get("coverage") or 0)
failed = False
for name, minimum in THRESHOLDS.items():
    value = found.get(name)
    ok = value is not None and value >= minimum
    failed |= not ok
    print(f"coverage: {name} {value if value is not None else 'missing'}% (minimum {minimum}%) {'OK' if ok else 'FAIL'}")
sys.exit(1 if failed else 0)
