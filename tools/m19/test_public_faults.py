"""Check provenance against the engine actually loaded by the public fault worker."""
from contextlib import contextmanager
import hashlib
import json
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

import public_faults


class PublicFaultProvenance(unittest.TestCase):
    @contextmanager
    def capture(self, configuration, rejected_seed=None):
        with tempfile.TemporaryDirectory(prefix='puma-public-fault-provenance-') as directory:
            root = Path(directory)

            def write(relative, data):
                path = root / relative
                path.parent.mkdir(parents=True, exist_ok=True)
                path.write_bytes(data)
                return path

            def document(relative, data):
                return write(relative, json.dumps(data).encode())

            source = write('vendor/sqlite/source/test/fuzz_malloc.test', b'original source')
            source_hash = hashlib.sha256(source.read_bytes()).hexdigest()
            worker = write(f'tests/PumaDB.SqliteParityTests/Worker/bin/{configuration}/net10.0/PumaDB.dll', b'loaded engine')
            engine_hash = hashlib.sha256(worker.read_bytes()).hexdigest()
            inputs = [dict(id=f'fuzzy_malloc-{family}-{seed}', seed=seed, prep=f'SETUP {family}', sql=f'SELECT {family}, {seed}')
                      for family in range(1, 4) for seed in range(40)]
            suite = root / 'suite'
            document('suite/public-seeds/fuzz-malloc-inputs.json', inputs)
            events = []

            def emit(kind, identity='', detail='', status=''):
                events.append(dict(sequence=len(events)+1, kind=kind, id=identity, detail=detail, status=status))

            # Real SQL execution is covered by the source owners. This synthetic
            # sequence exercises selection/fault joins, including a rejected seed.
            call = 0

            def selection(sql, code=0):
                nonlocal call
                call += 1
                emit('sql-start', detail=json.dumps(dict(call=call, connection='db', sql=sql)))
                emit('sql-end', detail=json.dumps(dict(call=call, connection='db', tclCode=code)))

            for family in range(1, 4):
                emit('adaptation', detail=public_faults.GENERATOR_START)
                selection(f'SETUP {family}')
                accepted = 0
                for seed in range(41 if rejected_seed is not None and family == 2 else 40):
                    sql = f'SELECT {family}, {seed}'
                    reject = family == 2 and seed == rejected_seed
                    selection(sql, int(reject))
                    if reject:
                        continue
                    for mode in ('persistent', 'transient'):
                        identity = f'fuzzy_malloc-{family}-{accepted}-oom-{mode}'
                        emit('fts-fault-block-start', identity)
                        emit('sql-start', identity, json.dumps(dict(sql=sql)))
                        emit('fts-fault-start', identity, 'oom 1')
                        emit('fts-fault-stop', identity, '1 1')
                        emit('fts-fault-start', identity, 'oom 2')
                        emit('fts-fault-stop', identity, '0 1')
                        emit('fts-fault-block-end', identity, '0')
                        emit('assertion-end', identity, status='passed')
                    accepted += 1
            emit('complete', status='passed')
            write('capture/test/fuzz_malloc.test/puma/events.jsonl',
                  b''.join(json.dumps(event).encode()+b'\n' for event in events))
            document('capture/report-0-of-1.json', dict(
                completed=True, configuration=configuration, engineSha256=engine_hash,
                runs=[dict(path='test/fuzz_malloc.test', sha256=source_hash, backends=[
                    dict(complete=True, failed=0, limit=None, protocolError=None)])]))
            native = write('artifacts/m19-public/fuzz-malloc-original/native.log', b'complete native reference')
            document('artifacts/m19-public/fuzz-malloc-original/report.json', dict(
                completed=True, observer=False, runs=[dict(
                    complete=True, errors=0, exitCode=0, limit=None, tests=240,
                    sourceSha256=source_hash, log=native.relative_to(root).as_posix(),
                    logSha256=hashlib.sha256(native.read_bytes()).hexdigest())]))
            def generate(counts):
                return {(family, seed): f'SELECT {family}, {seed}'
                        for family, count in enumerate(counts, 1) for seed in range(count)}

            with patch.multiple(public_faults, ROOT=root, SUITE=suite), patch.object(public_faults, 'generated_sql', side_effect=generate):
                yield root, root / 'capture', worker

    def test_isolated_worker_qualifies_without_a_source_build(self):
        for configuration in ('Release', 'Debug'):
            with self.subTest(configuration=configuration), self.capture(configuration) as (root, capture, worker):
                self.assertFalse((root/'src/PumaDB/bin').exists())
                result = public_faults.qualify(capture, configuration)
                self.assertEqual((result['originalInputs'], result['managedFaultBlocks'],
                                  result['positionsWithFault'], result['positionsWithoutFault']),
                                 (120, 240, 240, 240))

    def test_source_build_cannot_hide_a_stale_or_missing_worker_engine(self):
        for configuration in ('Release', 'Debug'):
            with self.subTest(configuration=configuration), self.capture(configuration) as (root, capture, worker):
                source_build = root/f'src/PumaDB/bin/{configuration}/net10.0/PumaDB.dll'
                source_build.parent.mkdir(parents=True)
                source_build.write_bytes(worker.read_bytes())
                worker.write_bytes(b'another engine')
                with self.assertRaisesRegex(AssertionError, 'Stale managed engine'):
                    public_faults.qualify(capture, configuration)
                worker.unlink()
                with self.assertRaises(FileNotFoundError):
                    public_faults.qualify(capture, configuration)

    def test_random_sql_acceptance_preserves_every_seed_and_both_fault_schedules(self):
        with self.capture('Release', rejected_seed=8) as (_, capture, _):
            result = public_faults.qualify(capture, 'Release')
            self.assertEqual(result['generatedCandidates'], [40, 41, 40])
            self.assertEqual(result['historicalInputDifferences'], 32)
            self.assertEqual(result['managedFaultBlocks'], 240)

    def test_sql_identity_cannot_drift_together_with_its_fault_blocks(self):
        with self.capture('Release') as (_, capture, _):
            trace = capture/'test/fuzz_malloc.test/puma/events.jsonl'
            trace.write_text(trace.read_text().replace('SELECT 2, 8', 'SELECT 2, 999'))
            with self.assertRaisesRegex(AssertionError, 'Original fuzzy candidate drift'):
                public_faults.qualify(capture, 'Release')

    def test_incomplete_or_misjoined_selections_are_rejected(self):
        mutations = ('missing-family', 'missing-selection-end', 'wrong-call',
                     'skipped-seed', 'repeated-seed', 'missing-fault-block',
                     'wrong-block-id', 'wrong-block-sql', 'failed-selection-scheduled',
                     'wrong-setup', 'missing-complete')
        for mutation in mutations:
            with self.subTest(mutation=mutation), self.capture('Release') as (_, capture, _):
                trace = capture/'test/fuzz_malloc.test/puma/events.jsonl'
                rows = [json.loads(line) for line in trace.read_text().splitlines()]
                start = next(i for i, row in enumerate(rows) if row['kind'] == 'sql-start'
                             and json.loads(row['detail'])['sql'] == 'SELECT 1, 0')
                block = next(i for i, row in enumerate(rows) if row['kind'] == 'fts-fault-block-start')
                if mutation == 'missing-family':
                    rows.pop(0)
                elif mutation == 'missing-selection-end':
                    rows.pop(start+1)
                elif mutation == 'wrong-call':
                    data = json.loads(rows[start+1]['detail']); data['call'] += 1
                    rows[start+1]['detail'] = json.dumps(data)
                elif mutation in ('skipped-seed', 'repeated-seed'):
                    target, replacement = ('SELECT 1, 0', 'SELECT 1, 1') if mutation == 'skipped-seed' else ('SELECT 1, 1', 'SELECT 1, 0')
                    for row in rows:
                        if row['kind'] == 'sql-start':
                            data = json.loads(row['detail'])
                            if data['sql'] == target:
                                data['sql'] = replacement; row['detail'] = json.dumps(data)
                elif mutation == 'missing-fault-block':
                    end = next(i for i in range(block, len(rows)) if rows[i]['kind'] == 'fts-fault-block-end')
                    del rows[block:end+1]
                elif mutation == 'wrong-block-id':
                    rows[block]['id'] = 'fuzzy_malloc-1-999-oom-persistent'
                elif mutation == 'wrong-block-sql':
                    rows[block+1]['detail'] = json.dumps(dict(sql='SELECT 99'))
                elif mutation == 'failed-selection-scheduled':
                    data = json.loads(rows[start+1]['detail']); data['tclCode'] = 1
                    rows[start+1]['detail'] = json.dumps(data)
                elif mutation == 'wrong-setup':
                    data = json.loads(rows[1]['detail']); data['sql'] = 'SETUP 99'
                    rows[1]['detail'] = json.dumps(data)
                else:
                    rows.pop()
                for sequence, row in enumerate(rows, 1):
                    row['sequence'] = sequence
                trace.write_text(''.join(json.dumps(row)+'\n' for row in rows))
                with self.assertRaises(AssertionError):
                    public_faults.qualify(capture, 'Release')

    def test_original_generator_retains_all_120_historical_inputs(self):
        rows = json.loads((public_faults.SUITE/'public-seeds/fuzz-malloc-inputs.json').read_text())
        counts = [max(row['seed'] for row in rows if row['id'].startswith(f'fuzzy_malloc-{family}-')) + 1
                  for family in range(1, 4)]
        original = public_faults.generated_sql(counts)
        self.assertEqual(len(rows), 120)
        for row in rows:
            family = int(row['id'].split('-')[1])
            self.assertEqual(original[family, row['seed']], row['sql'], row['id'])


if __name__ == '__main__':
    unittest.main()
