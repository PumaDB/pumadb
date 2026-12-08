#!/usr/bin/env python3
"""Verify M15 before/after evidence and enumerate gains, residuals and regressions."""
import argparse
import collections
import importlib.util
import json
import math
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location('baseline_report', ROOT / 'tools/report-m15-baseline.py')
base = importlib.util.module_from_spec(spec)
spec.loader.exec_module(base)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--prefix', required=True)
    parser.add_argument('--no-doc', action='store_true')
    parser.add_argument('--allow-plan-changes', action='store_true', help='Record intentional managed plan changes while still verifying native plans and result contracts.')
    parser.add_argument('--title',default='M15.1–M15.4 performance scenario inventory')
    parser.add_argument('--overview',default='performance-m15-foundations.md')
    args = parser.parse_args()
    path = ROOT / 'benchmarks/results' / (args.prefix + '-manifest.json')
    manifest = json.loads(path.read_text())
    assert not manifest.get('invalidated'), 'Invalid timing receipt: ' + str(manifest.get('invalidated'))
    assert manifest.get('completedUtc') and manifest['configuration']['repeats'] == 2
    data = {}
    hashes = {}
    reports = []
    for run in manifest['runs']:
        proof = manifest['provenance'][run['role']]
        assert run['engineSha256'] == proof['engineSha256']
        family = run['family']
        assert hashes.setdefault(family, run['harnessSha256']) == run['harnessSha256']
        for report in run['reports']:
            source = ROOT / report['path']
            assert base.digest(source) == report['sha256'], source
            loaded = json.loads(source.read_text())
            assert loaded.get('managedAssemblySha256', proof['engineSha256']) == proof['engineSha256'], source
            source_id = loaded.get('nativeSourceId', loaded.get('sqliteSourceId', loaded.get('sourceId')))
            assert source_id is None or source_id == proof['sqlite']['sourceId'], source
            rows = {base.identity(row): row for row in loaded['measurements']}
            assert len(rows) == len(loaded['measurements'])
            key = (report['family'], run['role'], run['repeat'])
            assert key not in data
            data[key] = rows
            reports.append(report)
    output = []
    families = list(dict.fromkeys(key[0] for key in data))
    for family in families:
        original = data[family, 'baseline', 1]
        for role in ('baseline', 'current'):
            for repeat in (1, 2):
                assert original.keys() == data[family, role, repeat].keys(), (family, role, repeat)
        for key, first in original.items():
            before = [data[family, 'baseline', repeat][key] for repeat in (1, 2)]
            after = [data[family, 'current', repeat][key] for repeat in (1, 2)]
            for row in before + after:
                assert row.get('status', 'measured') == 'measured' and row.get('error') is None
                assert row['native']['elapsedMs'] > 0 and row['managed']['elapsedMs'] > 0
                assert math.isclose(row['slowdown'], row['managed']['elapsedMs'] / row['native']['elapsedMs'], rel_tol=1e-9)
                for check in ('checksum', 'stateChecksum', 'expectedHash', 'expectedRows', 'metadataHash',
                              'operationsPerRepeat', 'operations', 'sql', 'nativePlan', 'managedPlan',
                              'contract', 'timedOperation', 'encodedLengthCounts', 'parameterNames', 'columnNames'):
                    if check in first and not (check=='managedPlan' and args.allow_plan_changes):
                        assert row[check] == first[check], (family, key, check)
            ratios = [row['slowdown'] for row in after]
            changes = [100 * (c['managed']['elapsedMs'] / b['managed']['elapsedMs'] - 1) for b, c in zip(before, after)]
            ratio_changes = [100 * (c['slowdown'] / b['slowdown'] - 1) for b, c in zip(before, after)]
            status = 'below-target' if max(ratios) < 1.2 else 'above-target' if min(ratios) >= 1.2 else 'crosses-target'
            output.append(dict(family=family, scenario=base.label(first), identity=dict(zip(base.IDENTITY, key)),
                status=status, slowdown=ratios, baselineSlowdown=[r['slowdown'] for r in before],
                managedChangePercent=changes, slowdownChangePercent=ratio_changes,
                nativeChangePercent=[100 * (c['native']['elapsedMs'] / b['native']['elapsedMs'] - 1) for b, c in zip(before, after)],
                baselineManagedMs=[r['managed']['elapsedMs'] for r in before],
                baselineNativeMs=[r['native']['elapsedMs'] for r in before],
                managedMs=[r['managed']['elapsedMs'] for r in after], nativeMs=[r['native']['elapsedMs'] for r in after],
                operationsPerRepeat=first.get('operationsPerRepeat', first.get('operations', 1)),
                baselineAllocatedBytesPerOperation=[base.allocation(r) for r in before],
                allocatedBytesPerOperation=[base.allocation(r) for r in after],
                managedRegressionBothPairs=min(changes) > 10,
                slowdownRegressionBothPairs=min(ratio_changes) > 10,
                comparisonCaveat=base.caveat(family, first),
                managedPlansBefore=[r.get('managedPlan') for r in before],managedPlansAfter=[r.get('managedPlan') for r in after],
                diagnostics=[{k: r[k] for k in ('transactionLatencyDiagnostic', 'checkpoint') if k in r} for r in after],
                native=[r['native'] for r in after], managed=[r['managed'] for r in after]))
    counts = dict(collections.Counter(r['status'] for r in output))
    baseline_counts = dict(collections.Counter('below-target' if max(r['baselineSlowdown']) < 1.2 else
        'above-target' if min(r['baselineSlowdown']) >= 1.2 else 'crosses-target' for r in output))
    regressions = [r for r in output if r['managedRegressionBothPairs'] or r['slowdownRegressionBothPairs']]
    unavailable = manifest.get('unavailable', [])
    population = len(output) + len(unavailable)
    summary = dict(kind='m15-foundations-before-after', schemaVersion=1,
        manifest=str(path.relative_to(ROOT)), manifestSha256=base.digest(path),
        baselineEngineSha256=manifest['provenance']['baseline']['engineSha256'],
        currentEngineSha256=manifest['provenance']['current']['engineSha256'],
        measuredFromUtc=manifest['startedUtc'], measuredToUtc=manifest['completedUtc'],
        scenarios=len(output), populationCount=population, unavailable=unavailable,
        rawReports=len(reports), counts=counts, baselineCounts=baseline_counts,
        thresholdCounts=base.threshold_counts(output),
        baselineThresholdCounts=base.threshold_counts(output, 'baselineSlowdown'),
        thresholdCountRule=base.THRESHOLD_COUNT_RULE,
        regressionRule='Investigate >10% deterioration in managed time OR native slowdown in BOTH independent pairs; flags are not automatically waived.',
        target='Strictly below 1.2x in both runs. Includes all labelled diagnostic/ownership controls; no frequency weighting.',
        regressions=[dict(family=r['family'], scenario=r['scenario'], managedChangePercent=r['managedChangePercent'], slowdownChangePercent=r['slowdownChangePercent']) for r in regressions],
        measurements=output)
    (ROOT / 'benchmarks/results' / (args.prefix + '-summary.json')).write_text(json.dumps(summary, indent=2) + '\n')
    if not args.no_doc:
        lines = ['# '+args.title, '',
            f'Generated by `python3 tools/report-m15-foundations.py --prefix {args.prefix}`.',
            f'**{len(output)} scenarios; two reversed before/after pairs; {len(reports)} hashed reports.**',
            f'See [implementation, qualification and residual targets]({args.overview}).', '',
            *(['Unavailable, retained in the denominator: ' + '; '.join(unavailable) + '.'] if unavailable else []),
            'Each pair is run 1 / run 2. Slowdown = managed median / native median.',
            'Managed change compares the same frozen harness before/after; positive means slower.',
            ('Metadata, checksums, row counts and native plans are verified; intentional managed plan changes are retained in the summary.'
             if args.allow_plan_changes else 'All metadata, checksums, row counts and query plans supplied by the harnesses are verified.'),
            'Original fixture sizes, fast controls, owned/caller-buffer variants and FULL policies remain.', '',
            '| Cumulative threshold | Before | Current |',
            '| --- | ---: | ---: |',
            *[f"| <{threshold:.1f}× | {summary['baselineThresholdCounts'][f'below{threshold:.1f}x']} / {population} | {summary['thresholdCounts'][f'below{threshold:.1f}x']} / {population} |"
              for threshold in base.THRESHOLDS], '',
            'Both unrounded paired ratios must be strictly below the threshold. Counts overlap: every',
            'scenario below 1.2× also counts below 1.6× and 2.0×. Diagnostic/ownership controls are included;',
            'there is no weighting by production frequency.', '',
            '| Family | Cases | Below / crossing / above 1.2× | Managed-time / ratio flags |',
            '| --- | ---: | ---: | ---: |']
        for family in families:
            rows = [r for r in output if r['family'] == family]
            c = collections.Counter(r['status'] for r in rows)
            lines.append(f"| {family} | {len(rows)} | {c['below-target']} / {c['crosses-target']} / {c['above-target']} | {sum(r['managedRegressionBothPairs'] for r in rows)} / {sum(r['slowdownRegressionBothPairs'] for r in rows)} |")
        for family in families:
            lines += ['', '## ' + family, '',
                '| Scenario | Before slowdown × | Current slowdown × | Managed change % | Managed ms | Native ms | Operations / repeat | B / operation | Status / flags |',
                '| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | --- |']
            notes = set()
            for row in (r for r in output if r['family'] == family):
                flag = ('; time >10%' if row['managedRegressionBothPairs'] else '') + ('; ratio >10%' if row['slowdownRegressionBothPairs'] else '')
                lines.append(f"| {row['scenario']} | {base.paired(row['baselineSlowdown'])} | {base.paired(row['slowdown'])} | {base.paired(row['managedChangePercent'], 1)} | {base.paired(row['managedMs'])} | {base.paired(row['nativeMs'])} | {row['operationsPerRepeat']} | {base.paired(row['allocatedBytesPerOperation'], 1)} | {row['status']}{flag} |")
                if row['comparisonCaveat']:
                    notes.add(row['comparisonCaveat'])
            for note in sorted(notes):
                lines += ['', note + '.']
        (ROOT / 'docs/performance' / ('performance-' + args.prefix + '-scenarios.md')).write_text('\n'.join(lines) + '\n')
    print(json.dumps({k: summary[k] for k in ('scenarios', 'rawReports', 'counts', 'thresholdCounts',
        'baselineThresholdCounts', 'thresholdCountRule', 'regressions')}, indent=2))


if __name__ == '__main__':
    main()
