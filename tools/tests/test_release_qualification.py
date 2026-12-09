from argparse import ArgumentTypeError
from pathlib import Path
import sys
from tempfile import TemporaryDirectory
import unittest
import xml.etree.ElementTree as ET

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from release_hosts import windows_directory
from verify_release import read_trx, required_parity_cases


class ReleaseQualificationTests(unittest.TestCase):
    def test_windows_staging_directory_is_one_home_relative_name(self):
        self.assertEqual("PumaDB-Release-Verification", windows_directory("PumaDB-Release-Verification"))
        for name in ("../previous-run", "C:/Windows", "a/b", "run 1"):
            with self.subTest(name=name), self.assertRaises(ArgumentTypeError):
                windows_directory(name)

    def run_receipt(self, cases, expected=None, required=()):
        root = ET.Element("TestRun")
        results = ET.SubElement(root, "Results")
        for name, status, reason in cases:
            row = ET.SubElement(results, "UnitTestResult", testName=name, outcome=status)
            if reason:
                ET.SubElement(ET.SubElement(row, "Output"), "Message").text = reason
        with TemporaryDirectory() as directory:
            path = Path(directory) / "suite.trx"
            ET.ElementTree(root).write(path)
            return read_trx(path, expected, required)

    def test_required_tests_must_pass_exactly_once(self):
        required = required_parity_cases()
        cases = [(name, "Passed", None) for name in sorted(required)]
        self.assertEqual([], self.run_receipt(cases, required=required)["unmetRequiredCases"])
        self.assertEqual([cases[0][0]], self.run_receipt(cases[1:], required=required)["unmetRequiredCases"])
        self.assertEqual([cases[0][0]], self.run_receipt(cases + [cases[0]], required=required)["unmetRequiredCases"])

    def test_skip_keeps_its_reason_and_cannot_satisfy_a_required_case(self):
        result = self.run_receipt([("crash", "NotExecuted", "Unavailable fixture")], ["crash"], ["crash"])
        self.assertEqual(0, result["passed"])
        self.assertEqual([{"name": "crash", "reason": "Unavailable fixture"}], result["skipped"])
        self.assertEqual(["crash"], result["unmetRequiredCases"])
        with self.assertRaisesRegex(ValueError, "Missing skip reason for crash"):
            self.run_receipt([("crash", "NotExecuted", None)])

    def test_public_selection_rejects_an_equal_count_with_wrong_names(self):
        with self.assertRaisesRegex(ValueError, "missing.*two.*extra.*one"):
            self.run_receipt([("one", "Passed", None), ("one", "Passed", None)], ["one", "two"])
