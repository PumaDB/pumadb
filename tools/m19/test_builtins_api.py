#!/usr/bin/env python3
"""Negative controls for source-selection coverage, independent of test totals."""
import copy
import unittest
from audit_builtins_api import candidates, reconcile, compile_options, require_mixed_complete


class SourceSelectionTests(unittest.TestCase):
    def test_standalone_c_regressions_require_review_regardless_of_inventory_route(self):
        inventory = dict(sqliteScripts=[], sqliteSupportingFiles=[
            dict(path="test/c/snprintf1.c", reviewTask="M19.3"),
            dict(path="test/c/changeblob1.c", reviewTask="M19.3"),
            dict(path="test/c/malloc1.c", reviewTask="M19.6"),
            dict(path="test/threadtest1.c", reviewTask="M19.10")])
        expected = {"test/c/snprintf1.c", "test/c/changeblob1.c", "test/c/malloc1.c"}
        self.assertEqual(candidates(inventory, {"records": []}), expected)
        with self.assertRaisesRegex(ValueError, "Unaccounted candidate"):
            reconcile(expected, {}, [])

    def test_mixed_current_routes_prevent_completion(self):
        source = dict(path="test/shell1.test", assertions=[
            dict(id="1.0", disposition="routed", milestone="M19.6")])
        with self.assertRaisesRegex(ValueError, "Mixed source still has current work"):
            require_mixed_complete(dict(files=[source]))
        source["assertions"][0]["milestone"] = "M19.10"
        require_mixed_complete(dict(files=[source]))

    def test_all_native_profile_receipt_formats_keep_whole_option_names(self):
        for options in [["THREADSAFE=1", "ENABLE_MEMORY_MANAGEMENT"], [["THREADSAFE=1"], ["ENABLE_MEMORY_MANAGEMENT"]]]:
            self.assertEqual(compile_options({"compileOptions": options}), {"THREADSAFE", "ENABLE_MEMORY_MANAGEMENT"})

    def setUp(self):
        self.expected = {"test/func.test", "test/collate2.test"}
        self.evidence = {"test/func.test": ["admission"]}
        self.reviews = [dict(path="test/collate2.test", status="open", tasks=["M19.6"],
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
            reconcile(self.expected | {"test/capiNew.test"}, self.evidence, self.reviews)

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

    def test_equivalent_cannot_hide_unresolved_remainder(self):
        reviews = copy.deepcopy(self.reviews)
        reviews[0].update(status="reviewed-equivalent", currentOwners=[{"path": "owner.cs"}],
            remaining=[dict(scope="callbacks", reason="Still unported", tasks=["M19.6"])])
        with self.assertRaisesRegex(ValueError, "still belongs"):
            reconcile(self.expected, self.evidence, reviews)

    def test_equivalent_requires_owners_and_whole_source_remainder(self):
        reviews = copy.deepcopy(self.reviews)
        reviews[0]["status"] = "reviewed-equivalent"
        with self.assertRaisesRegex(ValueError, "lacks actual owners"):
            reconcile(self.expected, self.evidence, reviews)
        reviews[0]["currentOwners"] = [{"path": "owner.cs"}]
        with self.assertRaisesRegex(ValueError, "whole-source remainder"):
            reconcile(self.expected, self.evidence, reviews)

    def test_contract_exclusion_cannot_hide_retained_sql(self):
        reviews = copy.deepcopy(self.reviews)
        reviews[0].update(status="excluded-contract", tasks=[], boundary="native allocator",
                          independentRetainedAssertions=["ordinary SQL"])
        with self.assertRaisesRegex(ValueError, "hides retained assertions"):
            reconcile(self.expected, self.evidence, reviews)

    def test_evidence_does_not_erase_open_review(self):
        evidence = dict(self.evidence, **{"test/collate2.test": ["manual-equivalents"]})
        self.assertEqual(reconcile(self.expected, evidence, self.reviews)["test/collate2.test"]["status"], "open")

    def test_prior_query_routes_cannot_disappear(self):
        inventory = {"sqliteScripts": [dict(path="test/e_uri.test", reviewTask="M19.3")]}
        queries = {"files": [dict(path="test/e_uri.test", tasks=["M19.6"])]}
        self.assertEqual(candidates(inventory, {"records": []}, queries), {"test/e_uri.test"})

    def test_explicit_families_override_coarse_router(self):
        inventory = {"sqliteScripts": [
            dict(path="test/collate2.test", reviewTask="M19.3"),
            dict(path="test/backup2.test", reviewTask="M19.10"),
            dict(path="test/select1.test", reviewTask="M19.3"),
            dict(path="test/func.test", reviewTask="M19.5"),
            dict(path="test/capi3.test", reviewTask="M19.6")]}
        scopes = {"records": [dict(path="test/shell1.test", retainedTasks=["M19.3", "M19.6"])]}
        self.assertEqual(candidates(inventory, scopes),
                         {"test/collate2.test", "test/backup2.test", "test/func.test", "test/capi3.test", "test/shell1.test"})


if __name__ == "__main__":
    unittest.main()
