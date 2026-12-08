#!/usr/bin/env python3
"""Negative controls for the independent, streaming admission-denominator audit."""
import copy
import hashlib
import json
from pathlib import Path
import tempfile
import unittest

from audit_ownership import assertion_evidence, validate_review_hashes


class OwnershipAuditTests(unittest.TestCase):
    def test_review_hashes_cover_both_current_inputs(self):
        with tempfile.TemporaryDirectory() as temporary:
            folder = Path(temporary)
            ledger = {}
            for field, filename in (('comparisonProfilesSha256', 'comparison-profiles.json'),
                                    ('exclusionsSha256', 'exclusions.json')):
                content = json.dumps(dict(review=filename)).encode()
                (folder / filename).write_bytes(content)
                ledger[field] = hashlib.sha256(content).hexdigest()
            validate_review_hashes(ledger, folder)

    def test_stale_or_missing_review_references_are_rejected(self):
        with tempfile.TemporaryDirectory() as temporary:
            folder = Path(temporary)
            ledger = {}
            for field, filename in (('comparisonProfilesSha256', 'comparison-profiles.json'),
                                    ('exclusionsSha256', 'exclusions.json')):
                content = json.dumps(dict(review=filename)).encode()
                (folder / filename).write_bytes(content)
                ledger[field] = hashlib.sha256(content).hexdigest()
            for field in ledger:
                for mutation in ('missing', 'stale'):
                    changed = dict(ledger)
                    if mutation == 'missing': del changed[field]
                    else: changed[field] = '0' * 64
                    with self.subTest(field=field, mutation=mutation), self.assertRaises(ValueError):
                        validate_review_hashes(changed, folder)

    def setUp(self):
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.path = Path(folder.name) / 'events.jsonl'
        detail = dict(command='SELECT 1', expected='1', line=10)
        self.cases = [dict(id='case', occurrence=i, line=10,
                           commandSha256=hashlib.sha256(detail['command'].encode()).hexdigest(),
                           expectedSha256=hashlib.sha256(detail['expected'].encode()).hexdigest()) for i in (1, 2)]
        self.events = []
        for _ in self.cases:
            for kind in ('assertion-start', 'assertion-end'):
                self.events.append(dict(sequence=len(self.events) + 1, kind=kind, id='case',
                                        detail=json.dumps(detail), status='passed' if kind == 'assertion-end' else ''))
        self.events.append(dict(sequence=5, kind='complete', id='', detail='0', status='passed'))

    def check(self, cases=None, events=None, backend='native', digest=None):
        self.path.write_text(''.join(json.dumps(e) + '\n' for e in (self.events if events is None else events)))
        digest = digest or hashlib.sha256(self.path.read_bytes()).hexdigest()
        return assertion_evidence(self.path, backend, self.cases if cases is None else cases, digest)

    def test_complete_repeated_ids_keep_both_occurrences(self):
        self.assertEqual(self.check(), dict(discovered=2, executed=2, passed=2, excluded=0))

    def test_removed_ledger_case_cannot_hide_an_original_assertion(self):
        with self.assertRaises(ValueError):
            self.check(cases=self.cases[:1])

    def test_missing_execution_and_empty_ledger_are_rejected(self):
        with self.assertRaises(ValueError):
            self.check(cases=self.cases + [self.cases[0] | dict(occurrence=3)])
        with self.assertRaises(ValueError):
            self.check(cases=[])

    def test_changed_identity_order_and_original_goldens_are_rejected(self):
        for field, value in [('id', 'other'), ('occurrence', 2), ('line', 99), ('expectedSha256', '0' * 64)]:
            cases = copy.deepcopy(self.cases)
            cases[0][field] = value
            with self.subTest(field=field), self.assertRaises(ValueError):
                self.check(cases=cases)

    def test_backend_specific_golden_must_match_its_actual_receipt(self):
        cases = copy.deepcopy(self.cases)
        cases[0]['backendExpectedSha256'] = dict(native=cases[0]['expectedSha256'], puma='0' * 64)
        self.check(cases=cases)
        with self.assertRaises(ValueError):
            self.check(cases=cases, backend='puma')

    def test_exclusions_require_actual_native_pass_and_managed_exclusion(self):
        cases = copy.deepcopy(self.cases)
        cases[0].update(disposition='excluded', reason='Native private ABI')
        self.check(cases=cases)
        with self.assertRaises(ValueError):
            self.check(cases=cases, backend='puma')
        events = copy.deepcopy(self.events)
        events[1]['status'] = 'excluded'
        self.assertEqual(self.check(cases, events, 'puma')['excluded'], 1)
        with self.assertRaises(ValueError):
            self.check(cases, events, 'native')
        cases[0]['reason'] = ''
        with self.assertRaises(ValueError):
            self.check(cases, events, 'puma')

    def test_truncation_failures_sequence_and_hash_drift_are_rejected(self):
        mutations = [self.events[:-1], self.events + [self.events[-1]]]
        for index, key, value in [(1, 'status', 'failed'), (2, 'sequence', 2),
                                  (0, 'kind', 'transport-error'), (4, 'status', 'failed')]:
            events = copy.deepcopy(self.events)
            events[index][key] = value
            mutations.append(events)
        for events in mutations:
            with self.subTest(events=events), self.assertRaises(ValueError):
                self.check(events=events)
        with self.assertRaises(ValueError):
            self.check(digest='0' * 64)


if __name__ == '__main__':
    unittest.main()
