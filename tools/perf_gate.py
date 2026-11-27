#!/usr/bin/env python3
"""Judges the EditMode results of up to three separate editor launches.

The two benchmarks of managed (non-Burst) code run about 15-25 % slower in some editor processes than in others,
for the whole life of the process. A benchmark therefore passes the 10 % regression gate when at least one launch
is within the limit, which is the same as comparing the fastest median with the limit. Nothing else gets a second
chance: a broken budget, any other failure and an empty run fail at once.

Usage: perf_gate.py launch1.xml [launch2.xml [launch3.xml]]
Exit code: 0 passed, 1 failed, 3 measure again in a fresh editor, 2 wrong usage.
"""
import re
import sys
import xml.etree.ElementTree as ET

PASS, FAIL, RETRY = 0, 1, 3
MAX_LAUNCHES = 3

# The message of PerfBaseline.Judge for a regression; TestSupportTests keeps the two in step.
REGRESSION = re.compile(r"^[^\n]*: median [\d.,]+ ms regressed more than [^\n]{1,8} against the baseline ")


def evaluate(paths):
    """Returns (verdict, messages) for the result files of the launches so far, oldest first."""
    if len(paths) > MAX_LAUNCHES:
        return FAIL, [f"perf gate: {len(paths)} launches given, at most {MAX_LAUNCHES} count"]
    messages, regressed, passed, broken = [], set(), {}, False
    for launch, path in enumerate(paths, 1):
        root = ET.parse(path).getroot()
        if int(root.get("total", 0)) == 0:
            broken = True
            messages.append(f"perf gate: launch {launch} ran no tests")
        for suite in root.iter("test-suite"):
            # "Child" only repeats a failed test case; anything else failed outside the tests.
            if suite.get("result") == "Failed" and suite.get("site", "Child") != "Child":
                broken = True
                messages.append(f"perf gate: launch {launch}: {suite.get('fullname')} failed in {suite.get('site')}")
        for case in root.iter("test-case"):
            name, result = case.get("fullname"), case.get("result")
            if result == "Passed":
                passed.setdefault(name, launch)
            elif result == "Failed":
                if REGRESSION.match((case.findtext("./failure/message") or "").strip()):
                    regressed.add(name)
                else:
                    broken = True
                    messages.append(f"perf gate: launch {launch}: {name} failed and is not measured again")

    outstanding = sorted(regressed - passed.keys())
    for name in sorted(regressed & passed.keys()):
        messages.append(f"perf gate: {name}: within the limit in launch {passed[name]}")
    for name in outstanding:
        messages.append(f"perf gate: {name}: regressed in every launch so far ({len(paths)} of {MAX_LAUNCHES})")

    if broken:
        return FAIL, messages
    if not outstanding:
        return PASS, messages
    return (RETRY if len(paths) < MAX_LAUNCHES else FAIL), messages


def main(paths):
    if not paths:
        print(__doc__, file=sys.stderr)
        return 2
    verdict, messages = evaluate(paths)
    for message in messages:
        print(message)
    return verdict


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
