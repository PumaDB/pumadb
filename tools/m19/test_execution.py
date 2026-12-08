#!/usr/bin/env python3
"""Negative controls for complete-run ownership and skip accounting."""
import collections
from pathlib import Path
import tempfile
import unittest
import xml.etree.ElementTree as ET

from audit_execution import NS, audit, expected_owners


class ExecutionAuditTests(unittest.TestCase):
    def setUp(self):
        self.folder = tempfile.TemporaryDirectory()
        self.addCleanup(self.folder.cleanup)
        self.path = Path(self.folder.name) / 'results.trx'
        self.admission = {'files': [{'cases': [
            {'managedTest': 'source'}, {'managedTest': 'excluded', 'disposition': 'excluded', 'reason': 'Reviewed exclusion'}]}]}
        self.manual = {'files': [{'cases': [{'parameters': [{'managedTest': 'manual'}]}]}]}
        self.expected = expected_owners(self.admission, self.manual)
        self.rows = [('source', 'Passed'), ('excluded', 'NotExecuted'), ('manual', 'Passed')]

    def write(self, rows=None, summary=True, counters=None):
        rows = self.rows if rows is None else rows
        root = ET.Element(NS + 'TestRun')
        results = ET.SubElement(root, NS + 'Results')
        for name, outcome in rows:
            result = ET.SubElement(results, NS + 'UnitTestResult', testName=name, outcome=outcome)
            if outcome == 'NotExecuted':
                output = ET.SubElement(result, NS + 'Output')
                error = ET.SubElement(output, NS + 'ErrorInfo')
                ET.SubElement(error, NS + 'Message').text = 'Reviewed exclusion'
        if summary:
            counts = collections.Counter(outcome for _, outcome in rows)
            result = ET.SubElement(root, NS + 'ResultSummary', outcome='Completed')
            values = dict(total=str(len(rows)), passed=str(counts['Passed']), failed=str(counts['Failed']),
                          executed=str(len(rows) - counts['NotExecuted']), notExecuted='0')
            values.update(counters or {})
            ET.SubElement(result, NS + 'Counters', **values)
        ET.ElementTree(root).write(self.path, encoding='utf-8', xml_declaration=True)
        return audit(self.path, self.expected)

    def test_complete_run_preserves_retained_and_excluded_owners(self):
        result = self.write(self.rows + [('unrelated-skip', 'NotExecuted')])
        self.assertTrue(result['complete'])
        self.assertEqual((result['passedOwners'], result['excludedOwners']), (2, 1))
        self.assertEqual(result['testRunCounts']['notExecuted'], 2)
        self.assertEqual(result['skippedTests'][0]['reason'], 'Reviewed exclusion')

    def test_missing_parameter_is_not_passing_coverage(self):
        result = self.write(self.rows[:-1])
        self.assertFalse(result['complete'])
        self.assertEqual(result['missingOwners'], ['manual'])

    def test_retained_owner_cannot_be_skipped(self):
        self.assertFalse(self.write([('source', 'NotExecuted'), *self.rows[1:]])['complete'])

    def test_excluded_owner_cannot_be_counted_as_passing(self):
        result = self.write([self.rows[0], ('excluded', 'Passed'), self.rows[2]])
        self.assertFalse(result['complete'])
        self.assertEqual(result['passedOwners'], 2)

    def test_retries_and_duplicate_discovery_are_rejected(self):
        result = self.write(self.rows + [self.rows[0]])
        self.assertFalse(result['complete'])
        self.assertEqual(result['duplicateOwners'], ['source'])

    def test_unowned_original_and_manual_executions_are_rejected(self):
        for name in ('M19Source[test/a.test:extra:1]', 'M19Equivalent[extra:Normal]', 'SQLiteM19SeekScan[extra]'):
            with self.subTest(name=name):
                result = self.write(self.rows + [(name, 'Passed')])
                self.assertFalse(result['complete'])
                self.assertEqual(result['orphanedOwners'], [name])

    def test_exclusions_require_named_reasons_in_ledger_and_results(self):
        self.admission['files'][0]['cases'][1]['reason'] = ' '
        with self.assertRaises(ValueError):
            expected_owners(self.admission, self.manual)
        self.write()
        tree = ET.parse(self.path)
        tree.find('.//' + NS + 'Message').text = ' '
        tree.write(self.path, encoding='utf-8', xml_declaration=True)
        self.assertFalse(audit(self.path, self.expected)['complete'])

    def test_failure_outside_owned_cohort_still_blocks_completion(self):
        self.assertFalse(self.write(self.rows + [('legacy', 'Failed')])['complete'])

    def test_incomplete_outcome_is_rejected(self):
        self.assertFalse(self.write(self.rows + [('worker', 'Timeout')])['complete'])

    def test_missing_summary_or_changed_counters_is_rejected(self):
        self.assertFalse(self.write(summary=False)['complete'])
        self.assertFalse(self.write(counters={'total': '4'})['complete'])
        self.assertFalse(self.write(counters={'executed': '3'})['complete'])

    def test_truncated_xml_cannot_qualify(self):
        self.path.write_text('<TestRun><Results>')
        with self.assertRaises(ET.ParseError):
            audit(self.path, self.expected)

    def test_duplicate_ledger_owners_are_rejected(self):
        self.manual['files'][0]['cases'][0]['parameters'][0]['managedTest'] = 'source'
        with self.assertRaises(ValueError):
            expected_owners(self.admission, self.manual)

    def test_pending_assertion_cannot_be_admitted(self):
        self.admission['files'][0]['cases'][0]['disposition'] = 'pending'
        with self.assertRaises(ValueError):
            expected_owners(self.admission, self.manual)

    def test_unowned_manual_parameters_are_rejected(self):
        self.manual['files'][0]['cases'][0]['parameters'] = []
        with self.assertRaises(ValueError):
            expected_owners(self.admission, self.manual)

    def test_empty_ledger_is_not_a_complete_run(self):
        with self.assertRaises(ValueError):
            expected_owners({'files': []}, {'files': []})


if __name__ == '__main__':
    unittest.main()
