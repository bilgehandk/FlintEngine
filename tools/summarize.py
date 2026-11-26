#!/usr/bin/env python3
"""Prints a summary of an NUnit result file and exits non-zero on any failure."""
import sys
import xml.etree.ElementTree as ET

name, path = sys.argv[1], sys.argv[2]
root = ET.parse(path).getroot()
counts = {k: int(root.get(k, 0)) for k in ("total", "passed", "failed", "inconclusive", "skipped")}
print(f"{name}: " + ", ".join(f"{k}={v}" for k, v in counts.items()) + f", duration={float(root.get('duration', 0)):.1f}s")
shown = 0
for case in root.iter("test-case"):
    if case.get("result") == "Failed" and shown < 30:
        message = (case.findtext("./failure/message") or "").strip().replace("\n", " ")
        print(f"  FAIL {case.get('fullname')}: {message[:220]}")
        shown += 1
    for line in (case.findtext("output") or "").splitlines():
        if line.startswith("FLINT_PERF"):
            print("  " + line)
sys.exit(1 if counts["failed"] or counts["total"] == 0 else 0)
