"""Fail-closed controls for the unsampled savepoint6 admission lane."""
import copy
import json
import tempfile
import unittest
from pathlib import Path

from admission import event_chunks, reconcile_savepoint_streams
from test_admission import fixture


class StreamingAdmission(unittest.TestCase):
    def write(self, folder, name, events):
        path = folder / name
        path.write_text(''.join(json.dumps(dict(item, sequence=i)) + '\n'
                                for i, item in enumerate(events, 1)))
        return path

    def test_real_completion_sequences_and_sql_calls_are_required(self):
        with tempfile.TemporaryDirectory() as directory:
            folder = Path(directory)
            valid = self.write(folder, 'valid', fixture())
            self.assertEqual(len(list(event_chunks(valid))), 1)
            invalid = [fixture()[:-1], fixture() + fixture(),
                       fixture()[:-1] + [dict(fixture()[-1], status='failed')]]
            repeat = fixture()[:-1] + fixture()
            invalid.append(repeat)  # SQL call 2 is reused across assertions.
            for i, events in enumerate(invalid):
                with self.assertRaises(ValueError):
                    list(event_chunks(self.write(folder, str(i), events)))
            skipped = valid.read_text().replace('"sequence": 3', '"sequence": 4')
            bad = folder / 'sequence'; bad.write_text(skipped)
            with self.assertRaises(ValueError): list(event_chunks(bad))

    def test_every_original_iteration_and_permutation_is_required(self):
        names = ['savepoint6-1.1', 'savepoint6-1.2']
        for mode in ('normal', 'tempdb', 'nosync', 'smallcache'):
            names.append('savepoint6-' + mode + '.setup')
            names.extend(f'savepoint6-{mode}.{i}.{part}' for i in range(1000) for part in (1, 2))
        events = []
        for call, name in enumerate(names, 1):
            for item in copy.deepcopy(fixture()[:-1]):
                item['id'] = name
                detail = json.loads(item['detail'])
                if 'call' in detail: detail['call'] = call
                item['detail'] = json.dumps(detail)
                events.append(item)
        events.append(fixture()[-1])
        with tempfile.TemporaryDirectory() as directory:
            folder = Path(directory)
            full = self.write(folder, 'full', events)
            self.assertEqual(len(reconcile_savepoint_streams(full, full, (), ('/native', '/puma'))), 8006)
            truncated = self.write(folder, 'truncated', events[:-7] + [events[-1]])
            with self.assertRaisesRegex(ValueError, 'complete savepoint'):
                reconcile_savepoint_streams(truncated, truncated, (), ('/native', '/puma'))
            with self.assertRaises(ValueError):
                reconcile_savepoint_streams(full, truncated, (), ('/native', '/puma'))
            changed = copy.deepcopy(events)
            changed[2]['detail'] = changed[2]['detail'].replace('"Value": "1"', '"Value": "2"')
            wrong = self.write(folder, 'wrong', changed)
            with self.assertRaisesRegex(ValueError, 'trace mismatch'):
                reconcile_savepoint_streams(full, wrong, (), ('/native', '/puma'))


if __name__ == '__main__': unittest.main()
