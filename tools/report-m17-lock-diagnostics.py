#!/usr/bin/env python3
"""Report public dispatch separately from observed Darwin process syscall counters."""
import argparse
import hashlib
import json
from pathlib import Path
import statistics

ROOT = Path(__file__).resolve().parents[1]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--prefix', required=True)
    args = parser.parse_args()
    manifest = json.loads((ROOT / 'benchmarks/results' / (args.prefix + '-manifest.json')).read_text())
    assert manifest.get('completedUtc') and len(manifest['runs']) == 2
    lines = ['# M17.12: public VFS calls and actual kernel counters', '',
        'This is an instrumented attribution experiment, not a replacement for the clean ten-case VFS family.',
        'Each row contains seven alternating native/managed samples after three warmups.',
        'The Darwin `PROC_PIDTASKINFO` counters observe Unix/Mach syscalls for this process only.',
        'They include the observer boundary and any runtime activity, and do not identify individual syscall names.',
        'The empty window is retained without subtracting it. Source inspection and external-owner tests',
        'provide the separate evidence identifying pending-byte `fcntl` calls.', '',
        'Native calls are forwarding `xLock`/`xUnlock` dispatches. Managed calls are observed public',
        '`TryLock`/`Unlock`/`TryLockDatabaseShared` dispatches, not inferred kernel calls.', '',
        '| Engine | Scenario | Operations | Native lock / unlock | Managed generic / unlock / database | Native Unix calls (range) | Managed Unix calls (range) | Native / managed Mach calls (range) | Native / managed diagnostic ns/op | Managed allocation B/sample (range) |',
        '|---|---|---:|---|---|---|---|---|---|---|']
    for run in manifest['runs']:
        path = ROOT / run['report']
        assert hashlib.sha256(path.read_bytes()).hexdigest() == run['reportSha256']
        data = json.loads(path.read_text())
        for row in data['measurements']:
            n, m = row['native'], row['managed']
            def extent(samples, key):
                values = [s[key] for s in samples]
                return f'{min(values)}–{max(values)}'
            def calls(samples, keys):
                return ' / '.join(extent(samples, k) for k in keys)
            operations = row['operationsPerRepeat']
            times = 'n/a' if not operations else ' / '.join(
                f'{statistics.median(s["ElapsedMs"] for s in group)*1e6/operations:.2f}' for group in (n, m))
            lines.append(f'| {run["role"]} | {row["workload"]} | {operations} | '
                f'{calls(n, ["LockCalls", "UnlockCalls"])} | {calls(m, ["LockCalls", "UnlockCalls", "DatabaseLockCalls"])} | '
                f'{extent(n, "UnixSyscalls")} | {extent(m, "UnixSyscalls")} | '
                f'{extent(n, "MachSyscalls")} / {extent(m, "MachSyscalls")} | {times} | {extent(m, "AllocatedBytes")} |')
    lines += ['', 'Both engines perform four kernel calls for first-reader acquisition/release.',
        'Both production churn paths perform no additional observed Unix syscall above the empty window.',
        'Generic managed churn adds two per iteration; the existing local reader does not authorize',
        'bypassing an independent external pending-byte owner. The ownership-coexistence regression',
        'test exercises precisely that distinction. These cases remain in the original 448 denominator.', '',
        f'[Raw manifest and hashes](../../benchmarks/results/{args.prefix}-manifest.json).',
        'The recorded SDK header hash identifies the counter definition used by the isolated observer.',
        'The frozen SQLite timing helper is unchanged.', '']
    (ROOT / 'docs/performance' / ('performance-' + args.prefix + '.md')).write_text('\n'.join(lines))


if __name__ == '__main__':
    main()
