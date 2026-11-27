#!/usr/bin/env python3
"""Tests for perf_gate.py: which results may be measured again in a fresh editor, and which fail at once."""
import os
import tempfile
import unittest
from xml.sax.saxutils import escape, quoteattr

import perf_gate

# The messages of PerfBaseline.Judge as NUnit reports them.
REGRESSED = ("x: median 1.8567 ms regressed more than 10 % against the baseline 1.5428 ms.\n"
             "  Expected: null\n  But was:  \"x: median 1.8567 ms regressed more than 10 % against the baseline\"")
OVER_BUDGET = "x: median 4.2000 ms exceeds the budget of 4.0000 ms."
BROKEN = "  Expected: 3\n  But was:  4"


class PerfGateTests(unittest.TestCase):
    def setUp(self):
        self.folder = tempfile.TemporaryDirectory()
        self.addCleanup(self.folder.cleanup)
        self.count = 0

    def result(self, cases, suite=""):
        """Writes a result file; cases maps a test name to "Passed", "Skipped" or a failure message."""
        body = []
        for name, outcome in cases.items():
            if outcome in ("Passed", "Skipped"):
                body.append(f"<test-case fullname={quoteattr(name)} result=\"{outcome}\" />")
            else:
                body.append(f"<test-case fullname={quoteattr(name)} result=\"Failed\">"
                            f"<failure><message>{escape(outcome)}</message></failure></test-case>")
        failed = sum(1 for o in cases.values() if o not in ("Passed", "Skipped"))
        self.count += 1
        path = os.path.join(self.folder.name, f"{self.count}.xml")
        with open(path, "w", encoding="utf-8") as file:
            file.write(f"<test-run total=\"{len(cases)}\" failed=\"{failed}\">"
                       f"<test-suite result=\"{'Failed' if failed else 'Passed'}\" site=\"Child\">{''.join(body)}"
                       f"</test-suite>{suite}</test-run>")
        return path

    def verdict(self, *paths):
        return perf_gate.evaluate(list(paths))[0]

    def test_green_first_launch_passes(self):
        self.assertEqual(perf_gate.PASS, self.verdict(self.result({"A": "Passed", "P": "Passed"})))

    def test_regression_asks_for_another_launch(self):
        self.assertEqual(perf_gate.RETRY, self.verdict(self.result({"A": "Passed", "P": REGRESSED})))

    def test_regression_passes_when_a_later_launch_is_within_the_limit(self):
        slow = self.result({"P": REGRESSED})
        fast = self.result({"P": "Passed"})
        self.assertEqual(perf_gate.PASS, self.verdict(slow, fast))

    def test_regression_in_every_launch_fails_after_the_third(self):
        runs = [self.result({"P": REGRESSED}) for _ in range(3)]
        self.assertEqual(perf_gate.RETRY, self.verdict(*runs[:2]))
        self.assertEqual(perf_gate.FAIL, self.verdict(*runs))

    def test_a_fourth_launch_is_never_accepted(self):
        runs = [self.result({"P": REGRESSED}) for _ in range(3)] + [self.result({"P": "Passed"})]
        self.assertEqual(perf_gate.FAIL, self.verdict(*runs))

    def test_each_benchmark_needs_one_passing_launch_of_its_own(self):
        first = self.result({"P": REGRESSED, "Q": "Passed"})
        second = self.result({"P": "Passed", "Q": REGRESSED})
        self.assertEqual(perf_gate.PASS, self.verdict(first, second))
        still = self.result({"P": REGRESSED, "Q": REGRESSED})
        self.assertEqual(perf_gate.RETRY, self.verdict(still, second))

    def test_budget_failure_is_not_measured_again(self):
        self.assertEqual(perf_gate.FAIL, self.verdict(self.result({"P": OVER_BUDGET})))

    def test_other_failure_is_not_measured_again(self):
        self.assertEqual(perf_gate.FAIL, self.verdict(self.result({"A": BROKEN, "P": REGRESSED})))

    def test_failure_in_a_later_launch_fails_even_if_it_passed_before(self):
        first = self.result({"A": "Passed", "P": REGRESSED})
        second = self.result({"A": BROKEN, "P": "Passed"})
        self.assertEqual(perf_gate.FAIL, self.verdict(first, second))

    def test_budget_failure_in_a_later_launch_fails(self):
        first = self.result({"P": REGRESSED, "Q": "Passed"})
        second = self.result({"P": "Passed", "Q": OVER_BUDGET})
        self.assertEqual(perf_gate.FAIL, self.verdict(first, second))

    def test_skipped_or_missing_benchmark_does_not_count_as_passed(self):
        slow = self.result({"P": REGRESSED})
        self.assertEqual(perf_gate.RETRY, self.verdict(slow, self.result({"P": "Skipped"})))
        self.assertEqual(perf_gate.RETRY, self.verdict(slow, self.result({"A": "Passed"})))

    def test_fixture_failure_outside_a_test_case_fails(self):
        broken = "<test-suite result=\"Failed\" site=\"TearDown\" fullname=\"F\" />"
        self.assertEqual(perf_gate.FAIL, self.verdict(self.result({"A": "Passed"}, suite=broken)))

    def test_empty_run_fails(self):
        self.assertEqual(perf_gate.FAIL, self.verdict(self.result({})))
        self.assertEqual(perf_gate.FAIL, self.verdict(self.result({"P": REGRESSED}), self.result({})))

    def test_messages_name_the_launch_that_passed(self):
        verdict, messages = perf_gate.evaluate([self.result({"P": REGRESSED}), self.result({"P": "Passed"})])
        self.assertEqual(perf_gate.PASS, verdict)
        self.assertIn("P: within the limit in launch 2", "\n".join(messages))

    def test_exit_codes(self):
        self.assertEqual(0, perf_gate.main([self.result({"A": "Passed"})]))
        self.assertEqual(3, perf_gate.main([self.result({"P": REGRESSED})]))
        self.assertEqual(1, perf_gate.main([self.result({"P": OVER_BUDGET})]))
        self.assertEqual(2, perf_gate.main([]))


if __name__ == "__main__":
    unittest.main()
