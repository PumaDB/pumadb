"""Failure controls for M19.13 campaign, companion and source reconciliation."""
import copy
import gzip
import hashlib
import json
from pathlib import Path
import os
import subprocess
import tempfile
import unittest
from unittest.mock import patch

from admission import ROOT, STATE
from qualify_campaign import trace
from run_native_campaign import validate_events
import jni_fts
import qualify_companions
import reconcile_corpus


class CampaignTraceContracts(unittest.TestCase):
    def setUp(self):
        temporary = tempfile.TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        self.folder = Path(temporary.name)
        self.events = [
            dict(kind='assertion-start', id='literal-{a}', detail='body', status=''),
            dict(kind='assertion-end', id='literal-{a}', detail='body', status='passed'),
            dict(kind='campaign-cleanup', id='', detail=json.dumps(dict.fromkeys(
                ('files', 'connections', 'statements', 'blobs', 'backups', 'btrees'), 0)), status=''),
            dict(kind='complete', id='', detail='', status='passed')]
        for i, event in enumerate(self.events, 1): event['sequence'] = i

    def check(self, events):
        path = self.folder / 'events.jsonl.gz'
        with gzip.open(path, 'wt') as output:
            for event in events: output.write(json.dumps(event) + '\n')
        return trace(path)

    def test_literal_identity_is_hashed_without_template_expansion(self):
        result = self.check(self.events)
        expected = hashlib.sha256(json.dumps([('literal-{a}', 1, 'passed')]).encode()).hexdigest()
        self.assertEqual(result['assertionIdentitiesSha256'], expected)
        self.assertEqual(result['passed'], 1)

    def test_missing_duplicate_failed_and_unpaired_events_are_rejected(self):
        mutations = [self.events[:-1], self.events[1:], self.events + [self.events[-1]]]
        for index, field, value in [(1, 'status', 'failed'), (1, 'id', 'different'),
                                    (1, 'sequence', 3), (3, 'status', 'failed'),
                                    (2, 'kind', 'unsupported')]:
            events = copy.deepcopy(self.events); events[index][field] = value; mutations.append(events)
        for events in mutations:
            with self.subTest(events=events), self.assertRaises(AssertionError): self.check(events)

    def test_every_real_resource_must_be_zero(self):
        for resource in ('files', 'connections', 'statements', 'blobs', 'backups', 'btrees'):
            events = copy.deepcopy(self.events)
            cleanup = json.loads(events[2]['detail']); cleanup[resource] = 1
            events[2]['detail'] = json.dumps(cleanup)
            with self.subTest(resource=resource), self.assertRaises(AssertionError): self.check(events)

    def test_original_parent_stops_on_first_failed_or_leaking_dispatch(self):
        from host import fixture, environment
        native = fixture(ROOT / 'artifacts/native/m19-testfixture')
        self.assertTrue(native.is_file(), 'Build the pinned native testfixture before contract tests')
        for argument in ('failure', 'leak'):
            child = self.folder / (argument + '.py')
            child.write_text('raise SystemExit(7)' if argument == 'failure' else 'print("passed 1 1")')
            events_path = self.folder / (argument + '.jsonl')
            import sys
            command = ' '.join('{' + value + '}' for value in [Path(sys.executable).as_posix(), child.as_posix()])
            completed = subprocess.run([str(native), str(ROOT / 'tools/m19/campaign_native.tcl'),
                str(ROOT), 'soak', str(events_path)], cwd=self.folder,
                env=environment(native.parent) | {'M19_CAMPAIGN_DISPATCH': command}, capture_output=True, timeout=20)
            self.assertNotEqual(completed.returncode, 0)
            events = [json.loads(line) for line in events_path.read_text().splitlines()]
            self.assertEqual([row['detail'] for row in events if row['kind'] == 'child-start'], ['1 fuzz.test'],
                json.dumps(events) + completed.stderr.decode(errors='replace'))
            self.assertTrue(any(row['kind'] == 'failure' for row in events))
            self.assertTrue(validate_events('soak', events))


class ReconciliationLedgerContracts(unittest.TestCase):
    def test_frozen_join_is_reproducible(self):
        self.assertEqual(reconcile_corpus.generate(), json.loads((STATE / 'corpus-reconciliation.json').read_text()))

    def test_missing_ledger_duplicate_owner_stale_hash_and_missing_support_fail(self):
        original = Path.read_text
        target = STATE / 'support-reviews.json'
        document = json.loads(target.read_text())
        mutations = []
        duplicate = copy.deepcopy(document); duplicate['files'].append(duplicate['files'][0]); mutations.append(duplicate)
        missing = copy.deepcopy(document); missing['files'].pop(); mutations.append(missing)
        stale = copy.deepcopy(document); stale['files'][0]['sourceSha256'] = '0' * 64; mutations.append(stale)
        for mutation in mutations:
            def read(path, *args, **kwargs):
                return json.dumps(mutation) if path == target else original(path, *args, **kwargs)
            with self.subTest(mutation=mutation['files'][0]['path']), patch.object(Path, 'read_text', read), self.assertRaises(AssertionError):
                reconcile_corpus.generate()
        with patch.object(reconcile_corpus, 'LEDGERS', reconcile_corpus.LEDGERS + ('missing-ledger-control',)), self.assertRaises(AssertionError):
            reconcile_corpus.generate()

    def test_new_unguarded_script_cannot_disappear_into_support(self):
        original = Path.read_text
        path = STATE / 'corpus.json'
        corpus = json.loads(path.read_text())
        # Existing bytes with an unowned test identity exercise the join
        # without creating or changing any frozen upstream source.
        record = dict(path='test/unowned-control.test', sha256='0' * 64)
        corpus['sqlite']['files'].append(record)
        def read(file, *args, **kwargs):
            return json.dumps(corpus) if file == path else original(file, *args, **kwargs)
        original_sha = reconcile_corpus.sha
        def digest(file):
            return '0' * 64 if file.name == 'unowned-control.test' else original_sha(file)
        with patch.object(Path, 'read_text', read), patch.object(reconcile_corpus, 'sha', digest), self.assertRaises(AssertionError):
            reconcile_corpus.generate()

    def test_original_jni_query_extraction_is_complete_and_reproducible(self):
        expected = json.loads((STATE / 'jni-fts.json').read_text())
        self.assertEqual(jni_fts.generate(), expected)
        original = Path.read_text
        source = ROOT / 'vendor/sqlite/source' / jni_fts.SOURCE
        def read(path, *args, **kwargs):
            body = original(path, *args, **kwargs)
            if path == source:
                body = body.replace('private static void test2(){',
                    'private static void test2(){\n do_execsql_test(db, unknown_dynamic_sql);', 1)
            return body
        with patch.object(Path, 'read_text', read), self.assertRaises(AssertionError): jni_fts.generate()


class CompanionQualificationContracts(unittest.TestCase):
    def test_incomplete_or_missing_mode_sql_report_is_rejected(self):
        with tempfile.TemporaryDirectory() as temporary:
            folder = Path(temporary)
            for report in [dict(complete=False), dict(complete=True, runs=[]),
                           dict(complete=True, runs=[dict(mode='NORMAL'), dict(mode='NORMAL')])]:
                (folder / 'report.json').write_text(json.dumps(report))
                with self.subTest(report=report), self.assertRaises(AssertionError): qualify_companions.sql(folder)

    def test_incomplete_or_original448_changed_tcl_report_is_rejected(self):
        with tempfile.TemporaryDirectory() as temporary:
            folder = Path(temporary)
            for report in [dict(complete=False), dict(complete=True, original448Changed=True)]:
                (folder / 'report.json').write_text(json.dumps(report))
                with self.subTest(report=report), self.assertRaises(AssertionError): qualify_companions.tcl(folder)

    def test_sql_original_stage_and_cold_open_contract_is_enforced(self):
        # A complete synthetic receipt exercises the verifier independently of
        # any exploratory execution directory. First prove the fixture passes,
        # then damage each claim without changing the underlying observations.
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary); folder = root / 'companion'; folder.mkdir()
            script = folder / 'workload.sql'; script.write_text('SELECT 1;\n')
            def digest(path): return hashlib.sha256(path.read_bytes()).hexdigest()
            binary_hashes = {}
            for key, relative in [('engineSha256', 'companion/bin/PumaDB.dll'),
                                  ('workerSha256', 'companion/bin/PumaDB.SqliteParityWorker.dll'),
                                  ('nativeSha256', qualify_companions.native_library(root).relative_to(root))]:
                binary = root / relative; binary.parent.mkdir(parents=True, exist_ok=True)
                binary.write_bytes(key.encode()); binary_hashes[key] = digest(binary)
            (folder / 'capture.json').write_text(json.dumps(dict(
                scriptSha256=digest(script), stages=['one'], coldOpens=1)))
            sql_hash = digest(script)
            coverage_hash = hashlib.sha256((sql_hash + '\n').encode()).hexdigest()
            document = dict(complete=True, runs=[])
            for mode in ('NORMAL', 'FULL'):
                records = folder / mode / 'control' / 'records.jsonl.gz'
                records.parent.mkdir(parents=True)
                with gzip.open(records, 'wt') as stream:
                    for record in [dict(kind='stage', name='one', ordinal=1),
                                   dict(kind='sql', ordinal=1, line=1, rows=1,
                                        sqlSha256=sql_hash, resultSha256='a' * 64)]:
                        stream.write(json.dumps(record) + '\n')
                document['runs'].append(dict(mode=mode, source='control', complete=True,
                    clean=True, exitCode=0, stopped=None, fatal=None, minimumFreeFraction=.50,
                    script=str(script), sourceSha256=digest(script), recordsSha256=digest(records),
                    coverageSha256=coverage_hash, stages=1, processed=1, statements=1, rows=1,
                    opens=1, nativeMs=1, managedMs=2, diagnosticSlowdown=2, **binary_hashes))
            path = folder / 'report.json'; path.write_text(json.dumps(document))
            with patch.object(qualify_companions, 'ROOT', root):
                self.assertTrue(qualify_companions.sql(folder)['complete'])
                for field in ('stages', 'statements', 'rows', 'opens'):
                    changed = copy.deepcopy(document); changed['runs'][0][field] += 1
                    path.write_text(json.dumps(changed))
                    with self.subTest(field=field), self.assertRaises(AssertionError):
                        qualify_companions.sql(folder)

    def test_duplicate_tcl_source_cannot_replace_a_missing_workload(self):
        with tempfile.TemporaryDirectory() as temporary:
            folder = Path(temporary)
            document = dict(complete=True, original448Changed=False,
                sources=[dict(path='test/speed3.test'), dict(path='test/speed3.test')])
            (folder / 'report.json').write_text(json.dumps(document))
            with self.assertRaisesRegex(AssertionError, 'Missing/duplicate Tcl workload'):
                qualify_companions.tcl(folder)


if __name__ == '__main__': unittest.main()
