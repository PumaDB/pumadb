#!/usr/bin/env python3
"""Historical M19.10 skip-census selection, retained for receipt verification.

M19.14 ports the Tcl bridge to Windows and Linux. New qualifications must execute
the original-source owners; this old blanket skip launcher is no longer valid.
"""
from collections import defaultdict
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
STATE = ROOT / 'tests/PumaDB.SqliteParityTests/UpstreamM19'


def names():
    admission = json.loads((STATE / 'admission.json').read_text(encoding='utf-8'))
    result = [c['managedTest'] for f in admission['files'] for c in f['cases']]
    storage = json.loads((STATE / 'storage-schedules.json').read_text(encoding='utf-8'))
    result += [p['managedTest'] for f in storage['files'] for c in f['cases'] for p in c['parameters']]
    if len(result) != len(set(result)):
        raise ValueError('Duplicate source-case identities')
    return result


def cohorts(population, maximum):
    leaves = []

    def split(prefix, items):
        if len(items) <= maximum:
            leaves.append((prefix, items))
            return
        children = defaultdict(list)
        for value in items:
            if len(value) == len(prefix):
                raise ValueError('A case name is a prefix of another case name')
            children[value[len(prefix)]].append(value)
        for character, child in sorted(children.items()):
            split(prefix + character, child)

    # Never use a prefix broad enough to match unrelated test fixtures.
    for prefix in ('M19Source[', 'M19Storage['):
        split(prefix, [n for n in population if n.startswith(prefix)])
    if sum(len(group) for _, group in leaves) != len(population):
        raise ValueError('Unexpected source-case name format')
    for prefix, group in leaves:
        if any(c in prefix for c in '&|=()'):
            raise ValueError('Prefix needs VSTest escaping: ' + prefix)
        yield 'Name~' + prefix, group


def main():
    raise SystemExit('Retired by the M19.14 Tcl port. Build the host testfixture and execute the parity suite; blanket platform skips are not qualification.')


if __name__ == '__main__':
    main()
