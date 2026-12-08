#!/usr/bin/env python3
"""Negative controls for source-selection coverage, independent of test totals."""
import copy
import unittest
from audit_query_schema import candidates, reconcile


class SourceSelectionTests(unittest.TestCase):
    def setUp(self):
        self.expected = {"test/query.test", "test/collate2.test"}
        self.evidence = {"test/query.test": ["admission"]}
        self.reviews = [dict(path="test/collate2.test", status="open", tasks=["M19.3"],
                             reason="Original later collation sections have no owners.")]

    def test_complete_accounting_can_keep_work_open(self):
        self.assertEqual(len(reconcile(self.expected, self.evidence, self.reviews)), 1)

    def test_removed_review_cannot_hide_a_source(self):
        with self.assertRaisesRegex(ValueError, "Unaccounted candidate"):
            reconcile(self.expected, self.evidence, [])

    def test_removed_ownership_cannot_hide_a_source(self):
        with self.assertRaisesRegex(ValueError, "Unaccounted candidate"):
            reconcile(self.expected, {}, self.reviews)

    def test_duplicate_review_is_rejected(self):
        with self.assertRaisesRegex(ValueError, "Duplicate"):
            reconcile(self.expected, self.evidence, self.reviews * 2)

    def test_new_upstream_source_requires_accounting(self):
        with self.assertRaisesRegex(ValueError, "Unaccounted candidate"):
            reconcile(self.expected | {"test/whereNew.test"}, self.evidence, self.reviews)

    def test_current_work_cannot_be_labeled_later(self):
        reviews = copy.deepcopy(self.reviews)
        reviews[0]["status"] = "later"
        with self.assertRaisesRegex(ValueError, "Invalid later"):
            reconcile(self.expected, self.evidence, reviews)

    def test_exclusion_requires_guard(self):
        reviews = copy.deepcopy(self.reviews)
        reviews[0]["status"] = "excluded-profile"
        with self.assertRaisesRegex(ValueError, "lacks a source guard"):
            reconcile(self.expected, self.evidence, reviews)

    def test_historical_completion_requires_population(self):
        reviews = copy.deepcopy(self.reviews)
        reviews[0].update(status="historical-complete", historicalOwners=["owner"])
        with self.assertRaisesRegex(ValueError, "lacks original population"):
            reconcile(self.expected, self.evidence, reviews)

    def test_unknown_disposition_is_rejected(self):
        reviews = copy.deepcopy(self.reviews)
        reviews[0]["status"] = "passed-by-filename"
        with self.assertRaisesRegex(ValueError, "Unknown"):
            reconcile(self.expected, self.evidence, reviews)

    def test_evidence_does_not_erase_open_review(self):
        evidence = dict(self.evidence, **{"test/collate2.test": ["manual-equivalents"]})
        self.assertEqual(reconcile(self.expected, evidence, self.reviews)["test/collate2.test"]["status"], "open")

    def test_explicit_families_override_coarse_router(self):
        inventory = {"sqliteScripts": [
            dict(path="test/collate2.test", reviewTask="M19.6"),
            dict(path="test/savepoint2.test", reviewTask="M19.10"),
            dict(path="test/select1.test", reviewTask="M19.3"),
            dict(path="test/func.test", reviewTask="M19.5")]}
        scopes = {"records": [dict(path="test/shell1.test", retainedTasks=["M19.3", "M19.6"])]}
        self.assertEqual(candidates(inventory, scopes),
                         {"test/collate2.test", "test/savepoint2.test", "test/select1.test", "test/shell1.test"})


if __name__ == "__main__":
    unittest.main()
