#!/usr/bin/env python3
"""Audit and report fresh paired 448-scenario inventories without pooling hosts."""
import argparse
import collections
import csv
import hashlib
import importlib.util
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
THRESHOLDS = (1, 1.2, 1.6, 2, 5)
PLATFORMS = ('macos', 'windows', 'linux')
NAMES = {'macos': 'macOS arm64', 'windows': 'Windows x64', 'linux': 'Ubuntu 24 x64 VM'}
spec = importlib.util.spec_from_file_location('baseline_report', ROOT / 'tools/report-m15-baseline.py')
base = importlib.util.module_from_spec(spec)
spec.loader.exec_module(base)


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def path(name):
    return ROOT / name.replace('\\', '/')


def counts(rows):
    return {str(t): sum(max(row['slowdown']) < t for row in rows) for t in THRESHOLDS}


def pair(values, signed=False):
    return ' / '.join(format(v, '+.1f' if signed else '.3f') for v in values)


def raw_rows(manifest, role=None):
    rows = {}
    for run in manifest['runs']:
        if role is not None and run['role'] != role:
            continue
        for entry in run['reports']:
            file = path(entry['path'])
            assert sha(file) == entry['sha256'], file
            data = json.loads(file.read_text())
            for row in data['measurements']:
                key = (entry['family'], base.identity(row), run['repeat'])
                assert key not in rows, key
                rows[key] = row
    return rows


def common(row):
    return (row['family'] in ('sql', 'm6-execution', 'm7-dml', 'm7-dml-long') or
            row['family'] == 'queries' and row['scenario'] in (
                'scan / execute', 'covering_range / execute', 'expression_index / execute',
                'partial_index / execute', 'join / execute'))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--prefix', required=True)
    parser.add_argument('--historical-prefix', default='m18-final')
    parser.add_argument('--macos-control-prefix', help='Separate matched M18/current confirmation; never pooled into 448.')
    parser.add_argument('--windows-control-prefix', help='Separate matched common-workload confirmation; never pooled into 448.')
    args = parser.parse_args()
    inventory = json.loads((ROOT / 'benchmarks/results/m18-planning-inventory.json').read_text())
    groups = {(r['family'], r['scenario']): r['group'] for r in inventory['measurements']}
    assert len(groups) == 448
    source_proofs, harness_proofs = [], []
    report = dict(kind='fresh-full448-three-platform-inventory', population=448, platforms={},
        rule='Five cumulative counts; both unrounded independent ratios must be strictly below the threshold. '
             'Slowdown = managed median / native median. Hosts are independent; Windows HAS_MOVED remains '
             'unavailable in the 448 denominator. Historical drift is observational, not a matched engine comparison.')
    lines = ['# Fresh 448-scenario three-platform performance inventory', '', report['rule'], '',
        'The current M19 C143 engine is measured against pinned SQLite 3.54.0 with the established '
        'fixtures, warmups, sample counts, result checks and untiered .NET runtime policy. '
        'Each host completes two independent runs in opposite family order. '
        'No production source, native library or timed benchmark implementation was changed for this run.', '',
        '| Platform | Measured / population | <1× | <1.2× | <1.6× | <2× | <5× |',
        '| --- | ---: | ---: | ---: | ---: | ---: | ---: |']
    details, historical_lines = [], []
    for platform in PLATFORMS:
        prefix = args.prefix + '-' + platform
        summary_path = ROOT / 'benchmarks/results' / (prefix + '-summary.json')
        summary = json.loads(summary_path.read_text())
        manifest_path = path(summary['manifest'])
        assert sha(manifest_path) == summary['manifestSha256']
        manifest = json.loads(manifest_path.read_text())
        assert manifest['completedUtc'] and manifest['independentRuns'] == 2 and manifest['only'] is None
        proof = manifest['provenance']
        assert proof['engineSha256'] == summary['engineSha256']
        assert proof['environment']['tieredCompilation'] == '0'
        assert proof['environment']['sdk'] == '10.0.401'
        assert 'Microsoft.NETCore.App 10.0.12' in proof['environment']['dotnet']
        assert len(manifest['runs']) == 46
        current_raw = raw_rows(manifest)
        rows = summary['measurements']
        keys = {(r['family'], r['scenario']) for r in rows}
        assert len(keys) == len(rows)
        missing = set(groups) - keys
        assert missing == ({('m2-vfs', 'canonical_path_has_moved')} if platform == 'windows' else set())
        assert not keys - set(groups)
        assert len(rows) + len(summary['unavailable']) == 448
        source_proofs.append(proof['sourceFiles'])
        harness_proofs.append({r['family']: r['harnessSha256'] for r in manifest['runs']})
        historical_path = ROOT / 'benchmarks/results' / (args.historical_prefix + '-' + platform + '-full-summary.json')
        historical = json.loads(historical_path.read_text())
        old_manifest_path = path(historical['manifest'])
        assert sha(old_manifest_path) == historical['manifestSha256']
        old_raw = raw_rows(json.loads(old_manifest_path.read_text()), role='current')
        assert current_raw.keys() == old_raw.keys(), platform
        # Reject silently altered work, SQL, result expectations or native plans.
        # Managed plans may legitimately change as the engine develops.
        checked_fields = ('operationsPerRepeat', 'operations', 'sql', 'checksum', 'stateChecksum',
            'expectedHash', 'expectedRows', 'metadataHash', 'nativePlan', 'contract', 'timedOperation')
        for key, row in current_raw.items():
            previous = old_raw[key]
            for field in checked_fields:
                assert row.get(field) == previous.get(field), (platform, key, field)
        old_by_key = {(r['family'], r['scenario']): r for r in historical['measurements']}
        for row in rows:
            key = row['family'], row['scenario']
            old = old_by_key[key]
            for index in range(2):
                sample = current_raw[row['family'], base.identity(row), index + 1]
                assert row['slowdown'][index] == sample['slowdown']
                assert row['managedMedianMs'][index] == sample['managed']['elapsedMs']
                assert row['nativeMedianMs'][index] == sample['native']['elapsedMs']
            row.update(group=groups[key], historicalSlowdown=old['slowdown'],
                historicalManagedMs=old['managedMs'], historicalNativeMs=old['nativeMs'])
            for field, current, previous in (
                    ('managedChangePercent', row['managedMedianMs'], old['managedMs']),
                    ('nativeChangePercent', row['nativeMedianMs'], old['nativeMs']),
                    ('slowdownChangePercent', row['slowdown'], old['slowdown'])):
                row[field] = [100 * (a / b - 1) for a, b in zip(current, previous)]
        after, before = counts(rows), counts(historical['measurements'])
        for t in THRESHOLDS:
            assert after[str(t)] == summary['thresholdCounts'][f'below{t:.1f}x']
        by_group = {group: dict(population=sum(g == group for g in groups.values()),
            measured=sum(r['group'] == group for r in rows),
            counts=counts([r for r in rows if r['group'] == group])) for group in dict.fromkeys(groups.values())}
        limit = 30 if platform == 'linux' else 10
        flags = [r for r in rows if min(r['managedChangePercent']) > limit or min(r['slowdownChangePercent']) > limit]
        common_rows = [r for r in rows if common(r)]
        common_flags = [r for r in flags if common(r)]
        movements = {str(t): dict(
            gained=[r['family'] + ' :: ' + r['scenario'] for r in rows if max(r['historicalSlowdown']) >= t > max(r['slowdown'])],
            lost=[r['family'] + ' :: ' + r['scenario'] for r in rows if max(r['historicalSlowdown']) < t <= max(r['slowdown'])])
            for t in THRESHOLDS}
        csv_path = ROOT / 'benchmarks/results' / (prefix + '-times.csv')
        with csv_path.open('w', newline='') as stream:
            writer = csv.writer(stream)
            writer.writerow(['group', 'family', 'scenario', 'run', 'native_ms', 'managed_ms', 'slowdown',
                'historical_native_ms', 'historical_managed_ms', 'historical_slowdown',
                'managed_drift_percent', 'native_drift_percent', 'ratio_drift_percent'])
            for row in rows:
                for i in range(2):
                    writer.writerow([row['group'], row['family'], row['scenario'], i + 1,
                        row['nativeMedianMs'][i], row['managedMedianMs'][i], row['slowdown'][i],
                        row['historicalNativeMs'][i], row['historicalManagedMs'][i], row['historicalSlowdown'][i],
                        row['managedChangePercent'][i], row['nativeChangePercent'][i], row['slowdownChangePercent'][i]])
        entry = dict(measured=len(rows), population=448, unavailable=summary['unavailable'],
            engineSha256=summary['engineSha256'], measuredFromUtc=summary['measuredFromUtc'], measuredToUtc=summary['measuredToUtc'],
            environment=proof['environment'], sqliteSourceId=proof['sqlite']['sourceId'],
            summarySha256=sha(summary_path), manifestSha256=sha(manifest_path),
            historicalSummarySha256=sha(historical_path), historicalCounts=before, counts=after,
            groups=by_group, movements=movements, historicalDriftThresholdPercent=limit,
            historicalDriftFlags=flags, commonHistoricalDriftFlags=common_flags,
            goalShortfall={'below1.2x': max(0, 241 - after['1.2']), 'below1.6x': max(0, 361 - after['1.6'])},
            csv=dict(path=csv_path.relative_to(ROOT).as_posix(), sha256=sha(csv_path)), measurements=rows)
        report['platforms'][platform] = entry
        lines.append('| ' + NAMES[platform] + f' | {len(rows)} / 448 | ' + ' | '.join(str(after[str(t)]) for t in THRESHOLDS) + ' |')
        historical_lines.append('| ' + NAMES[platform] + ' | ' + ' | '.join(f'{after[str(t)] - before[str(t)]:+d}' for t in THRESHOLDS) + ' |')
        details += ['', '## ' + NAMES[platform], '',
            f'[{len(rows)} scenarios with both ratios and timings](performance-{prefix}-scenarios.md); '
            f'[absolute times and historical changes as CSV](../../benchmarks/results/{prefix}-times.csv).', '',
            f'Measured {entry["measuredFromUtc"]} through {entry["measuredToUtc"]}. '
            f'Engine SHA-256 `{entry["engineSha256"]}`. '
            f'Missing {entry["goalShortfall"]["below1.2x"]} / {entry["goalShortfall"]["below1.6x"]} passes '
            'to reach 241 below 1.2× / 361 below 1.6×.', '',
            '| Group | Population | <1× | <1.2× | <1.6× | <2× | <5× |',
            '| --- | ---: | ---: | ---: | ---: | ---: | ---: |']
        for name, group in by_group.items():
            details.append('| ' + name + f' | {group["population"]} | ' + ' | '.join(str(group['counts'][str(t)]) for t in THRESHOLDS) + ' |')
        details += ['', '### Common reads and writes', '',
            'Paired ratios for every common SQL, indexed-write and selected query control. '
            'Historical changes compare dated sweeps; they do not isolate an engine change.', '',
            '| Scenario | Slowdown × | Historical slowdown × | Managed time change % | Ratio change % |',
            '| --- | ---: | ---: | ---: | ---: |']
        for row in common_rows:
            details.append('| ' + row['family'] + ' :: ' + row['scenario'] + ' | ' + pair(row['slowdown']) + ' | ' +
                pair(row['historicalSlowdown']) + ' | ' + pair(row['managedChangePercent'], True) + ' | ' +
                pair(row['slowdownChangePercent'], True) + ' |')
        details += ['', '### Largest remaining slowdowns', '',
            '| Scenario | Slowdown × | Comparison caveat |', '| --- | ---: | --- |']
        for row in sorted(rows, key=lambda r: max(r['slowdown']), reverse=True)[:12]:
            details.append('| ' + row['family'] + ' :: ' + row['scenario'] + ' | ' + pair(row['slowdown']) + ' | ' + (row['comparisonCaveat'] or '—') + ' |')
        details += ['', '### Historical slowdown flags', '',
            f'{len(flags)} scenarios exceed +{limit}% in both raw managed observations or both native-ratio observations; '
            f'{len(common_flags)} are common controls. These are investigation targets, not matched-comparison findings. '
            'All flags remain visible, including cases where only the native denominator changed.', '',
            '| Scenario | Current slowdown × | Managed time change % | Native time change % | Ratio change % |',
            '| --- | ---: | ---: | ---: | ---: |']
        for row in flags:
            details.append('| ' + row['family'] + ' :: ' + row['scenario'] + ' | ' + pair(row['slowdown']) + ' | ' +
                ' | '.join(pair(row[k], True) for k in ('managedChangePercent', 'nativeChangePercent', 'slowdownChangePercent')) + ' |')
    assert all(p == source_proofs[0] for p in source_proofs), 'Production sources differ between platforms'
    assert all(p == harness_proofs[0] for p in harness_proofs), 'Timed harnesses differ between platforms'
    assert len({p['sqliteSourceId'] for p in report['platforms'].values()}) == 1
    report['sourceFiles'] = source_proofs[0]
    report['harnesses'] = harness_proofs[0]
    report['verified'] = dict(sameProductionSources=True, sameHarnesses=True,
        unchangedHistoricalIdentitiesAndCheckedWork=True, rawReportHashes=True, independentRuns=2)
    matched_lines = []
    for platform, control_prefix in (('macos', args.macos_control_prefix), ('windows', args.windows_control_prefix)):
        if not control_prefix:
            continue
        matched_path = ROOT / 'benchmarks/results' / (control_prefix + '-summary.json')
        matched = json.loads(matched_path.read_text())
        matched_manifest_path = path(matched['manifest'])
        assert sha(matched_manifest_path) == matched['manifestSha256']
        matched_manifest = json.loads(matched_manifest_path.read_text())
        assert matched_manifest['completedUtc'] and matched_manifest['configuration']['repeats'] == 2
        assert matched_manifest['configuration'].get('runtime', 'untiered') == 'untiered'
        assert matched['currentEngineSha256'] == report['platforms'][platform]['engineSha256']
        historical_control = json.loads((ROOT / 'benchmarks/results' /
            (args.historical_prefix + '-' + platform + '-full-summary.json')).read_text())
        assert matched['baselineEngineSha256'] == historical_control['currentEngineSha256']
        for role in ('baseline', 'current'):
            raw_rows(matched_manifest, role)
        flags = [r for r in matched['measurements'] if
            min(r['managedChangePercent']) > 10 or min(r['slowdownChangePercent']) > 10]
        protected_flags = [r for r in flags if common(r)]
        report[platform + 'MatchedControl'] = dict(prefix=control_prefix, scenarios=matched['scenarios'],
            summarySha256=sha(matched_path), baselineEngineSha256=matched['baselineEngineSha256'],
            currentEngineSha256=matched['currentEngineSha256'], baselineCounts=matched['baselineThresholdCounts'],
            counts=matched['thresholdCounts'], repeated10PercentFlags=flags,
            protectedCommonFlags=protected_flags)
        matched_lines += ['', '## Matched ' + NAMES[platform] + ' follow-up', '',
            f'A separate {matched["scenarios"]}-scenario AB/BA comparison reruns archived M18 and current M19 '
            'with identical harness bytes and native libraries. It does not replace either observation '
            'in the 448-scenario inventory. '
            f'[All matched timings and ratios](performance-{control_prefix}-scenarios.md).', '',
            f'**{len(flags)} repeated >10% flags remain; {len(protected_flags)} are in the protected '
            'common SQL/read/write controls measured in this follow-up.** The original historical flags remain in the full-inventory '
            'details; use this matched history to assess their reproducibility.', '',
            '| Matched flag | Current slowdown × | Managed time change % | Ratio change % |',
            '| --- | ---: | ---: | ---: |']
        for row in flags:
            matched_lines.append('| ' + row['family'] + ' :: ' + row['scenario'] + ' | ' +
                pair(row['slowdown']) + ' | ' + pair(row['managedChangePercent'], True) + ' | ' +
                pair(row['slowdownChangePercent'], True) + ' |')
        if not flags:
            matched_lines.append('| No repeated >10% flag | — | — | — |')
    representative = (
        ('Prepared point lookup', 'sql', 'prepared_primary_key_lookup / NORMAL'),
        ('Batched insert, WAL/NORMAL', 'sql', 'batched_insert / NORMAL'),
        ('Batched insert, WAL/FULL', 'sql', 'batched_insert / FULL'),
        ('Single insert commit, WAL/NORMAL', 'sql', 'single_insert_commits / NORMAL'),
        ('Single insert commit, WAL/FULL', 'sql', 'single_insert_commits / FULL'),
        ('Indexed update, same rowid', 'm7-dml-long', 'indexed_update_same_rowid / NORMAL'),
        ('Indexed update, interior pages', 'm7-dml-long', 'indexed_update_interior_pages / NORMAL'),
        ('Update with unaffected index', 'm7-dml-long', 'update_with_unaffected_index / NORMAL'),
        ('SQL scan', 'queries', 'scan / execute'),
        ('Covering index range', 'queries', 'covering_range / execute'),
        ('SQL join', 'queries', 'join / execute'),
        ('Scalar callback scan', 'api', 'scalar_callback_scan'),
        ('FTS5 term', 'extensions', 'fts5 / term / memory / one batch transaction'),
        ('FTS5 insert', 'extensions', 'fts5 / insert / memory / one batch transaction'),
        ('RTREE point', 'extensions', 'rtree / point / memory / one batch transaction'))
    representative_lines = ['', '## Selected usage scenarios', '',
        'Native slowdown ratios, run 1 / run 2, from the original full inventory. '
        'Indexed-update rows use the retained long-batch controls; SQL reads/inserts use their original batches. '
        'The table uses the same untiered runtime policy as all 448 rows.', '',
        '| Scenario | macOS × | Windows × | Ubuntu VM × |', '| --- | ---: | ---: | ---: |']
    for label, family, scenario in representative:
        values = []
        for platform in PLATFORMS:
            row = next(r for r in report['platforms'][platform]['measurements']
                if (r['family'], r['scenario']) == (family, scenario))
            values.append(pair(row['slowdown']))
        representative_lines.append('| ' + label + ' | ' + ' | '.join(values) + ' |')
    lines += ['', 'Windows measures 447 cases: SQLite win32 does not implement `SQLITE_FCNTL_HAS_MOVED`. '
        'Its unavailable control stays in the 448 denominator and never counts as passing.', '',
        *representative_lines, '',
        '## Change from the previous complete M18 inventory', '',
        'Net change in cumulative passing counts. These are separate dated full sweeps; timing drift '
        'and implementation effects cannot be separated by this table. Supplemental matched '
        'comparisons are reported separately when available.', '',
        '| Platform | <1× | <1.2× | <1.6× | <2× | <5× |', '| --- | ---: | ---: | ---: | ---: | ---: |',
        *historical_lines, *matched_lines, '', '## Reproduction and evidence', '',
        'The source manifests, setup corrections and per-host build receipts are retained under '
        '`artifacts/full448-20261024/`. Both remote hosts use isolated `~/pumadb/artifacts/full448-20261024/c2/` '
        'directories. Their established native SQLite references were hash-verified before being copied. '
        'The Windows and Ubuntu production-source maps exactly match macOS C143; all six timed harness DLLs '
        'are byte-identical across hosts. SDK 10.0.401, runtime 10.0.12, Release and '
        '`DOTNET_TieredCompilation=0` are retained. Full parity suites and default-runtime/async controls '
        'were not rerun by this performance-only request.', '',
        'Run `python3 tools/run-m15-baseline.py --prefix <new-prefix> --archive <verified-frozen-archive> --reuse-archive`, '
        'then `python3 tools/report-m15-baseline.py --prefix <new-prefix>`. The runner verifies '
        'the engine, source and native hashes before and after timing and refuses to overwrite raw evidence. '
        'The platform report verifies every original identity and its operations, SQL, expected results, '
        'contract and native plan against the prior inventory where those fields exist. '
        'Full per-scenario paired times, samples, allocations and comparison caveats remain in the raw reports.', '',
        f'[Machine-readable platform report](../../benchmarks/results/{args.prefix}-platforms.json).']
    output = ROOT / 'benchmarks/results' / (args.prefix + '-platforms.json')
    output.write_text(json.dumps(report, indent=2) + '\n')
    (ROOT / 'docs/performance' / ('performance-' + args.prefix + '-platforms.md')).write_text('\n'.join(lines + details) + '\n')
    print(json.dumps({p: {k: v[k] for k in ('measured', 'counts', 'historicalCounts', 'goalShortfall')} for p, v in report['platforms'].items()}, indent=2))


if __name__ == '__main__':
    main()
