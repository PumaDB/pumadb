#!/usr/bin/env python3
"""Retain the M18.4–M18.7 primary losses and separate qualification histories."""
import hashlib
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
RESULTS = ROOT / 'benchmarks/results'
PREFIX = 'm18-r13-'

# Human assessments never change a threshold result or remove a timing flag.
NOTES = {
    'm1-codecs-values :: text_utf16le_short_to_utf8': 'Managed +1.0/−0.1%; the repeated ratio increase comes from faster native timing. Conversion source is unchanged. The 1× loss remains.',
    'm1-codecs-values :: text_utf16be_to_utf8': 'Managed +1.5/+2.0%; a small crossing of 1.2× with unchanged conversion source. No restored pass claimed.',
    'm1-codecs-values :: text_utf16be_short_to_utf8': 'Managed improves in both observations; native timing moves one ratio above 1×. This historical protected identity remains in the ledger.',
    'm1-codecs-values :: decimal_whitespace_utf8': 'Opposite-signed managed changes, unchanged numeric-conversion source. Preserve the 1.2× loss.',
    'm2-vfs :: already_held_shared_lock': 'Managed +0.2/−0.0%; borderline 2× crossing. Lock code and ownership contract are unchanged.',
    'm2-vfs :: database_already_held_shared_lock': 'Opposite-signed changes with unchanged lock code. Retain both samples and the loss; no lock performance gain is claimed.',
    'm3-pager :: batch_16_pages / FULL / conservative-psow-0': 'Managed −0.3/+2.3%; both ratios are just above 1×. No pager, sync or padding change; retain the protected loss.',
    'm3-pager :: growing_wal_3000_commits / FULL / conservative-psow-0': 'One-process FULL-I/O outlier (+281% managed), with +2.6% in the other process. Native and managed FULL histories are variable; pager/VFS sources and durability are unchanged. All three lost thresholds remain.',
    'm5-prepare :: table_query_24_indexes / held_read / string': 'One-process +8.0%, other +0.7%; preparation source is unchanged in this batch. Retain the lost 1.2× pass.',
    'm6-execution :: prepared_narrow_scan_unordered': 'One-process +30.8%, other −5.7%; scan source unchanged. Separate common scan has −1.1/+7.7%, not a repeated increase; no restored pass claimed.',
    'm7-dml :: strict_checked_generated_unique_insert / NORMAL': 'Opposite-signed changes with unchanged DML implementation. The 1.2× loss remains.',
    'm7-dml :: foreign_key_parent_lookup_insert / NORMAL': 'Managed −2.6/+2.9%; one ratio reaches 1.003×. Foreign-key implementation is unchanged; retain this protected identity and its loss.',
    'm7-dml :: indexed_update_moving_rowids / NORMAL': 'Managed +6.5/−0.5%, not repeated. Indexed common-write controls remain separate and show no repeated >5% flag.',
    'queries :: scan / prepare': 'Managed +13.7/+1.0%, not repeated; preparation source unchanged. The 1.6× loss is retained.',
    'queries :: sort_top100 / execute': 'Managed +6.0/+0.2%; separate common top-100 control has no repeated >5% flag. Preserve the 2× loss.',
    'builtins :: date_format / prepare': 'Managed +1.5/−9.2%; native movement causes the crossing. No date/preparation implementation change.',
    'api :: format_helper': 'Managed +0.7/+2.3%; small native-relative crossing with unchanged helper code. The lost pass remains.',
    'api :: scalar_callback_scan': 'Managed improves in both primary observations. The register-borrowing pilot was withdrawn; original callback code remains. Native timing causes the crossing.',
    'api :: multiple_window_callbacks': 'Repeated +6.0/+13.5%; complete-family follow-up +8.2/+6.9%. Allocation and callback/window sources are unchanged after the pilot rollback. Retain this smaller non-common timing watchpoint; it is not declared fixed or attributed to a proven JIT cause.',
    'extensions :: rtree / insert / memory / one batch transaction': 'One-process +15.2%, other +1.5%. The retained change is ordinary read traversal; insertion/split policy is unchanged. Preserve the 2× loss and surrounding extension controls.',
    'extensions :: fts4 / update-changing / memory / one batch transaction': 'Managed +3.9/−0.5%, crossing 1× in one observation. Keep the protected identity; common/default and identical controls separately expose timing-state variation.',
    'extensions :: fts5 / wal-update-commits / WAL/FULL / one commit per operation': 'Managed +8.1/−6.6%; FULL durability unchanged. Retain the 1.6× loss and the native samples.',
    'fts-lookup :: rare-small': 'Short first-row primary flag. Complete 49-case follow-up and identical-R13 histories are retained below; do not replace the primary timing with a favorable rerun.',
    'fts-lookup :: detail-column': 'Managed −0.5/+9.0%; repeated ratio increase includes native timing movement. Full lookup and identical controls remain separate.',
    'fts-lookup :: common-limit-segments': 'Managed +9.9/+0.8%; repeated native-relative +7.4/+5.3% loses 1.6×. Keep the short-operation follow-up and identical controls without restoring the pass.',
    'fts-merge :: step-16 / WAL/NORMAL': 'Managed improves 16.9/22.2%; ratio worsens because native execution becomes much faster. Merge source is unchanged. This is a real native-relative lost pass, not a managed CPU regression.',
    'fts-merge :: step-tombstones / WAL/NORMAL': 'Managed +5.4/+6.9%; no merge-source change. Complete-family follow-up does not repeat a >5% flag. Both primary samples remain.',
    'parity-functions :: median_index_range / execute': 'Managed +4.0/−0.8%; native timing crosses 2× in one observation. Median/index-range source is unchanged.',
    'parity-maintenance :: backup_same_4096': 'Managed +7.0/+4.6%, native-relative −1.8/+20.2%. No backup-source change; retain the lost pass and complete maintenance follow-up.',
    'parity-maintenance :: vacuum_into_4096': 'One-process +59.2% managed, other +3.7%; follow-up +6.2/−13.6%. Maintenance source unchanged; the lost pass and native-relative follow-up flag remain.',
    'parity-maintenance :: generated_stored_transfer': 'Managed +2.9/+9.9%, not repeated >5%; source unchanged. Complete-family follow-up has no repeated >5% flag for this identity.',
    'parity-maintenance :: generated_transfer_resident': 'Managed −18.5/+9.6%, follow-up −7.7/+2.6%; repeated ratio increases come from native movement. Transfer source unchanged; retain both histories.',
    'parity-maintenance :: generated_transfer_narrow': 'Managed +5.2/+7.9%; unchanged transfer code. Complete-family follow-up does not repeat a >5% flag for this identity.',
}


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def pair(values, digits=2):
    return ' / '.join(f'{x:.{digits}f}' for x in values)


def repeated(row, threshold=5):
    return min(row['managedChangePercent']) > threshold or min(row['slowdownChangePercent']) > threshold


def main():
    sources = {}

    def load(name):
        path = RESULTS / (name + '.json')
        data = json.loads(path.read_text())
        sources[str(path.relative_to(ROOT))] = digest(path)
        if 'manifestSha256' in data:
            assert digest(ROOT / data['manifest']) == data['manifestSha256']
        return data

    ledger = load(PREFIX + 'full-ledger')
    assert ledger['complete448'] and ledger['countsQualifyOriginalGate']
    assert len(ledger['measurements']) == len({r['identity'] for r in ledger['measurements']}) == 448
    reviews = []
    for row in ledger['measurements']:
        lost = [k for k, s in row['thresholdStatus'].items() if s['baseline'] and not s['current']]
        if lost or row['reviewRepeated5Percent']:
            assert row['identity'] in NOTES, row['identity']
            reviews.append(dict(row, lost=lost, assessment=NOTES[row['identity']]))
    protected = [r for r in ledger['measurements'] if r['protectedFasterThanNative']]
    assert len(protected) == 81

    names = ['common-untiered', 'common-default', 'default',
        'common-review-untiered', 'common-identical-untiered',
        'common-review-default', 'common-identical-default',
        'review', 'default-review', 'default-identical', 'lookup-identical',
        'cold-untiered', 'cold-default',
        'lifecycle-untiered', 'lifecycle-default',
        'lifecycle-repeat-untiered', 'lifecycle-repeat-default',
        'lifecycle-identical-untiered', 'lifecycle-identical-default']
    populations = {}
    for name in names:
        summary = load(PREFIX + name + '-summary')
        populations[name] = dict(scenarios=summary['scenarios'],
            baselineEngineSha256=summary['baselineEngineSha256'],
            currentEngineSha256=summary['currentEngineSha256'],
            repeated5Percent=[r for r in summary['measurements'] if repeated(r)],
            repeated10Percent=[r for r in summary['measurements'] if repeated(r, 10)])

    cold = {runtime: load(PREFIX + 'cold-' + runtime + '-cold-summary') for runtime in ('untiered', 'default')}
    isolated = {name: load(PREFIX + name + '-manifest')['comparisons'] for name in
        ('isolated-jsonb_extract-untiered', 'isolated-json_tree-default', 'longedit-isolated-untiered')}
    lifecycle = {}
    for label in ('lifecycle', 'lifecycle-repeat', 'lifecycle-identical', 'lifecycle-jit', 'lifecycle-prepare-jit'):
        for runtime in ('untiered', 'default'):
            name = label + '-' + runtime
            manifest = load(PREFIX + name + '-manifest')
            observations = {}
            for run in manifest['runs']:
                report = run['reports'][0]
                assert digest(ROOT / report['path']) == report['sha256']
                data = json.loads((ROOT / report['path']).read_text())
                sources[report['path']] = report['sha256']
                for row in data['measurements']:
                    if row['phase'] == 'prepare':
                        observations[run['role'], run['repeat'], row['workload']] = row
            rows = []
            for workload in dict.fromkeys(k[2] for k in observations):
                for phase in ('firstPrepare', 'cold', 'admission'):
                    b = [observations['baseline', i, workload].get(phase) for i in (1, 2)]
                    c = [observations['current', i, workload].get(phase) for i in (1, 2)]
                    if b[0] is None:
                        assert all(x is None for x in b + c)
                        continue
                    row = dict(workload=workload, phase=phase, baseline=b, current=c,
                        managedChangePercent=[100 * (y['managedMs'] / x['managedMs'] - 1) for x, y in zip(b, c)],
                        slowdownChangePercent=[100 * (y['slowdown'] / x['slowdown'] - 1) for x, y in zip(b, c)])
                    rows.append(dict(row, repeated5Percent=repeated(row), repeated10Percent=repeated(row, 10)))
            lifecycle[name] = dict(diagnosticOnly='jit' in label, measurements=rows)

    images = load(PREFIX + 'images-summary')
    assert images['scenarios'] == 52
    output = dict(kind='m18-json-search-qualification', scriptSha256=digest(Path(__file__)),
        scope='Local macOS M18.4–M18.7. Original 448 only; follow-ups never replace counts. Timing flags are retained, not automatically waived.',
        baselineEngineSha256=ledger['baselineEngineSha256'], currentEngineSha256=ledger['currentEngineSha256'],
        counts=ledger['currentCounts'], pairedMovement=ledger['pairedMovement'],
        originalReviews=reviews, protected81=protected, supplementalPopulations=populations,
        originalCold=cold, isolatedCold=isolated, extensionLifecycle=lifecycle,
        identicalImages=dict(scenarios=52, repeated5Percent=[r for r in images['measurements'] if repeated(r)],
            repeated10Percent=[r for r in images['measurements'] if repeated(r, 10)]), sources=sources,
        limitations=[
            'The 241/361 population goals and final three-platform confirmation remain open.',
            'Default-runtime histories vary substantially even with identical binaries. No particular JIT event is inferred solely from noisy elapsed time.',
            'Multiple-window callbacks retain a repeated smaller timing increase after the optional callback pilot was withdrawn; allocation and callback sources are unchanged.',
            'First-use preparation, dense-position validation and later position-consumer costs remain separate and visible; throughput and lower allocation do not erase startup flags.',
            'Point SELECT content reuse is deferred to preserve lazy authorization. Safe content reuse is limited to mutation processing.',
        ])
    (RESULTS / (PREFIX + 'qualification.json')).write_text(json.dumps(output, indent=2) + '\n')
    lines = ['# M18 R13: threshold losses and regression review', '',
        '[Implementation and current state](performance-m18-json-search.md).', '',
        'Every primary loss and repeated >5% elapsed-time or native-ratio flag is retained below.',
        'The [machine assessment](../../benchmarks/results/m18-r13-qualification.json) includes all',
        '81 protected identities, full samples, separate supplemental flags and first-use observations.',
        'It never changes the primary counts: **85 / 175 / 260 / 343 / 442** below **1 / 1.2 / 1.6 / 2 / 5×**.', '',
        '| Identity | Lost thresholds | Managed change % | Ratio change % | Assessment |',
        '| --- | --- | ---: | ---: | --- |']
    for r in reviews:
        lost = ', '.join(k.replace('below', '<') for k in r['lost']) or 'None; repeated flag'
        lines.append(f"| {r['identity']} | {lost} | {pair(r['managedChangePercent'])} | {pair(r['slowdownChangePercent'])} | {r['assessment']} |")
    remain = sum(max(r['slowdown']) < 1 for r in protected)
    lines += ['', f'**{remain}/81 historical faster-than-native identities** remain below 1× in both primary observations.',
        'The other five are short opposite-endian conversion, two FULL pager controls,',
        'foreign-key insert and FTS4 changed update. Their rows and raw samples remain protected;',
        'the native-default growing-WAL case was already above 1× in the fresh matched baseline.', '',
        '## Separate follow-up populations', '',
        'These flags are observations, not automatic waivers. Identical-engine rows explicitly',
        'compare R13 with itself. No follow-up restores a lost primary threshold pass.', '',
        '| History | Cases | Repeated >5% flags | Repeated >10% flags |',
        '| --- | ---: | ---: | ---: |']
    for name, pop in populations.items():
        lines.append(f"| [{name}](performance-m18-r13-{name}-scenarios.md) | {pop['scenarios']} | {len(pop['repeated5Percent'])} | {len(pop['repeated10Percent'])} |")
    lines += ['', 'The separate [52 identical-native-image controls](performance-m18-r13-images.md)',
        'have no repeated >5% managed-time flag. Four native-ratio flags remain:',
        '`or_cold_limit`, `phrase_offset`, `fts4_lookup_al*` and `fts5_large_update`.',
        'The first two exceed 10% in both ratios, while managed changes are +7.8/−9.2%',
        'and −0.05/−0.97%. Faster native samples drive these flags; no primary pass is restored.']
    lines += ['', '## First-use and admission flags', '',
        'The original 63-workload cold histories, all 20 extension workloads and their repeats',
        'are retained in the machine assessment. The following table shows repeated >5%',
        '**managed-time** flags from the primary 20-workload history. Ratio-only flags remain',
        'in the assessment as well. Preparation and first complete execution are separate;',
        'later admission is charged to the consumer setup that requests it.', '',
        '| Runtime | Workload | Phase | C6 ms | R13 ms | Managed change % |',
        '| --- | --- | --- | ---: | ---: | ---: |']
    for runtime in ('untiered', 'default'):
        for r in lifecycle['lifecycle-' + runtime]['measurements']:
            if min(r['managedChangePercent']) > 5:
                lines.append(f"| {runtime} | {r['workload']} | {r['phase']} | {pair([x['managedMs'] for x in r['baseline']], 4)} | {pair([x['managedMs'] for x in r['current']], 4)} | {pair(r['managedChangePercent'], 1)} |")
    lines += ['', 'Interpretation, isolated controls, JIT attribution and remaining limits are in the',
        '[completion report](performance-m18-json-search.md#regression-and-first-use-review).', '']
    (ROOT / 'docs/performance/performance-m18-r13-regressions.md').write_text('\n'.join(lines))
    print(f'{len(reviews)} primary identities reviewed; {remain}/81 protected below 1×; {len(populations)} supplemental histories.')


if __name__ == '__main__':
    main()
