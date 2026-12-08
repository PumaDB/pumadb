#!/usr/bin/env python3
"""Retain the M18.0–M18.3 loss review, protected identities and supplemental histories."""
import hashlib
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
RESULTS = ROOT/'benchmarks/results'

# Assessments describe retained measurements; they never change a pass count.
NOTES = {
    'm1-codecs-records :: record_wide_mixed_numeric_encode_owned': 'Crosses 1x in one observation; raw +1.9/+5.2%. Codec sources unchanged. Retain the loss and the earlier identical-engine codec variability control.',
    'm1-codecs-values :: text_utf16be_ascii_to_utf8': 'One-process +29.6% outlier; the other changes +0.4%. Unchanged conversion source; the lost pass remains counted.',
    'm1-codecs-values :: decimal_exponent_utf8': 'One-process increase; the second managed observation improves 0.5%. Unchanged numeric-conversion source; no claimed improvement or restored pass.',
    'm4-btree :: rowid_random_seek_owned_native_control': 'Borderline 1x crossing with +0.8/+1.3% managed time. No storage-source change. Owned-control work and allocation retained.',
    'm5-prepare :: named_projection_16 / held_read / preencoded_utf8': 'One ratio crosses 1.2x by 0.0045; managed -0.8/+1.3%. Bounded scope metadata adds bytes, recorded rather than hidden.',
    'm5-prepare :: named_projection_16 / autocommit / preencoded_utf8': 'One ratio crosses 1.2x by 0.0078; managed +0.5/+3.3%. No repeated >5% flag; no claimed restored pass.',
    'm7-dml :: indexed_update_interior_all_values_changed / NORMAL': 'Raw +1.8/+0.5%; corresponding long indexed-write watchlist control +0.4/-0.6%. Both populations retain their original fixture sizes.',
    'm7-dml-long :: update_with_unaffected_index / NORMAL': 'Raw +3.0/+4.8%; exact common-watchlist workload -1.2/-0.7%. No repeated worsening in the independent common control.',
    'sql :: batched_insert / NORMAL': 'Raw +0.1/+2.5%, ratio +6.6/+6.8%; native-time change contributes. Common control +2.5/-3.5%. WAL and commit policy unchanged.',
    'queries :: sort_top100 / execute': 'Raw -2.0/+4.0%; common control -1.7/-1.3%. Threshold crossing remains a loss in the primary population.',
    'builtins :: json_operators / prepare': 'Managed time improves in both observations (-1.0/-4.0%); native timing moves one ratio above 1.6x.',
    'builtins :: json_validate / execute': 'Raw +2.3/+2.7%, with one 1.6x crossing. Original-policy lifecycle follow-up +1.1/+2.6%. No JSON validation implementation change; retain the small positive changes and the lost pass.',
    'api :: scalar_callback': 'Managed time improves in both primary observations; native timing causes the lost pass. Complete API follow-up +3.6/+1.5% managed time.',
    'api :: client_data': 'Complete API follow-up +3.4/-0.8%; native timing moves considerably more. Public callback/client-data code unchanged.',
    'extensions :: rtree / wal-update-batch / WAL/NORMAL / one batch transaction': 'Original-policy follow-up -0.7/+3.6%. Default-runtime variability is separately retained and reproduced by identical binaries.',
    'fts-lookup :: common-limit-segments': 'Primary +8.3/+22.8%, follow-up +92.0/-2.5%; identical C6 original-policy control -10.9/+16.2%. Short cold queries remain timing-sensitive; no result/cursor work removed and primary loss retained.',
    'parity-functions :: median_unsorted / execute': 'Primary +1.8/+0.2%; complete-family follow-up -0.5/+0.7%. Fast median algorithm unchanged.',
    'parity-maintenance :: generated_stored_transfer': 'Opposite-signed primary observations; complete-family follow-up -7.7/+1.1%. No transfer implementation change.',
    'm1-codecs-comparisons :: mixed_storage_class_compare': 'Managed -0.02/+0.22%; repeated ratio increase comes from native timing. Comparison code unchanged.',
    'api :: column_metadata': 'Protected API path: primary raw +4.1/+2.4%; complete-family follow-up +0.0/+3.6%. Both remain below 1x; no repeated >5% managed-time increase.',
    'fts-lookup :: phrase-cold': 'Primary +6.7/+9.5%; follow-up +1.3/-6.5%. Identical C6 original-policy control +22.5/+8.1%. No stable additional work identified.',
    'fts-lookup :: common-desc-column': 'Primary +6.8/+9.1%; follow-up -4.3/-2.6%; identical original-policy control -11.1/-0.5%. Default-runtime history remains separate.',
    'fts-merge :: default-inserts-full / WAL/FULL': 'Managed +8.8/+4.6%, ratio +8.1/+6.4%; no merge or synchronization implementation change. FULL native-time variation and all samples retained; no repeated >10% flag.',
}


def load(name):
    path = RESULTS/(name+'.json')
    data = json.loads(path.read_text())
    if 'manifestSha256' in data:
        assert hashlib.sha256((ROOT/data['manifest']).read_bytes()).hexdigest() == data['manifestSha256']
    return data, dict(path=str(path.relative_to(ROOT)), sha256=hashlib.sha256(path.read_bytes()).hexdigest())


def changes(row):
    return {k: row[k] for k in ('family', 'scenario', 'baselineSlowdown', 'slowdown',
        'managedChangePercent', 'slowdownChangePercent', 'nativeChangePercent')}


def pair(values, digits=2):
    return ' / '.join(f'{x:.{digits}f}' for x in values)


def main():
    ledger, source = load('m18-c6-full-ledger')
    assert ledger['complete448'] and ledger['countsQualifyOriginalGate']
    rows = ledger['measurements']
    assert len(rows) == 448 and len({r['identity'] for r in rows}) == 448
    reviews = []
    for row in rows:
        lost = [key for key, status in row['thresholdStatus'].items() if status['baseline'] and not status['current']]
        if lost or row['reviewRepeated5Percent']:
            assert row['identity'] in NOTES, row['identity']
            reviews.append(dict(changes(row), identity=row['identity'], lost=lost,
                repeated5Percent=row['reviewRepeated5Percent'], assessment=NOTES[row['identity']]))
    protected = [dict(changes(r), identity=r['identity'], thresholdStatus=r['thresholdStatus'])
                 for r in rows if r['protectedFasterThanNative']]
    assert len(protected) == 81
    populations = {}
    sources = [source]
    names = ['common-untiered', 'common-default', 'default', 'review-untiered', 'review-default',
        'fts-identical-default', 'extensions-identical-default', 'lookup-identical-untiered',
        'lifecycle-untiered', 'lifecycle-default', 'lifecycle-repeat-untiered',
        'lifecycle-repeat-default', 'lifecycle-identical-default',
        'virtual-lifecycle-untiered', 'virtual-lifecycle-default']
    for name in names:
        summary, proof = load('m18-c6-'+name+'-summary')
        sources.append(proof)
        populations[name] = dict(scenarios=summary['scenarios'], before=summary['baselineThresholdCounts'],
            current=summary['thresholdCounts'], repeated5Percent=[changes(r) for r in summary['measurements']
                if min(r['managedChangePercent']) > 5 or min(r['slowdownChangePercent']) > 5])
    assert not populations['common-untiered']['repeated5Percent']
    cold = {}
    for name in names:
        if not name.startswith('lifecycle-'): continue
        summary, proof = load('m18-c6-'+name+'-cold-summary')
        sources.append(proof)
        phases = {}
        for phase, before, current, delta in [('firstPrepare', 'baselineFirstPrepare', 'currentFirstPrepare', 'firstPrepareManagedChangePercent'),
            ('firstExecution', 'baselineCold', 'currentCold', 'coldManagedChangePercent')]:
            phases[phase] = dict(baselineTotalMs=[sum(r[before][i]['managedMs'] for r in summary['measurements']) for i in (0, 1)],
                currentTotalMs=[sum(r[current][i]['managedMs'] for r in summary['measurements']) for i in (0, 1)],
                repeated5Percent=[dict(family=r['family'], workload=r['workload'], baseline=r[before], current=r[current],
                    managedChangePercent=r[delta]) for r in summary['measurements'] if min(r[delta]) > 5])
        cold[name] = phases
    isolated, proof = load('m18-c6-jsonb-cold-isolated-manifest')
    sources.append(proof)
    virtual = {}
    for runtime in ('untiered', 'default'):
        manifest, _ = load('m18-c6-virtual-lifecycle-'+runtime+'-manifest')
        observations = {}
        for run in manifest['runs']:
            report = run['reports'][0]
            data = json.loads((ROOT/report['path']).read_text())
            assert hashlib.sha256((ROOT/report['path']).read_bytes()).hexdigest() == report['sha256']
            for row in data['measurements']:
                observations[run['role'], run['repeat'], row['workload'], row['phase']] = row
        combined = []
        workloads = list(dict.fromkeys(key[2] for key in observations))
        for workload in workloads:
            roles = {}
            for role in ('baseline', 'current'):
                values = []
                for repeat in (1, 2):
                    prepare = observations[role, repeat, workload, 'prepare']
                    execute = observations[role, repeat, workload, 'execute']
                    per_call = {engine: prepare[engine]['elapsedMs']/prepare['operationsPerRepeat'] +
                        execute[engine]['elapsedMs']/execute['operationsPerRepeat'] for engine in ('native', 'managed')}
                    values.append(dict(nativeMs=per_call['native'], managedMs=per_call['managed'],
                        slowdown=per_call['managed']/per_call['native'], firstPrepare=prepare['firstPrepare'], firstExecution=prepare['cold']))
                roles[role] = values
            combined.append(dict(workload=workload, **roles,
                managedChangePercent=[100*(c['managedMs']/b['managedMs']-1) for b, c in zip(roles['baseline'], roles['current'])]))
        virtual[runtime] = dict(caveat='Derived cost of one recurring prepare/finalize plus one complete step/consume/reset; phases measured separately. Not a direct combined clock. First lifecycle observations are retained separately.', measurements=combined)
    output = dict(kind='m18-preparation-execution-qualification', sources=sources,
        scriptSha256=hashlib.sha256(Path(__file__).read_bytes()).hexdigest(),
        scope='Local macOS M18.0–M18.3; original 448 remain authoritative. Supplemental/identical/cold observations never replace primary counts.',
        counts=ledger['currentCounts'], pairedMovement=ledger['pairedMovement'], originalReviews=reviews,
        protected81=protected, supplementalPopulations=populations, cold=cold,
        isolatedJsonb=isolated['comparisons'], virtualLifecycle=virtual,
        limitations=['Default-runtime timing states vary substantially even between identical binaries; no specific JIT event is claimed.',
            'JSONB aggregate cold allocation is unchanged, but the family history moves a GC collection into first execution. Isolated natural-GC history has no first-execution increase in both observations. Original cold costs remain recorded.',
            'Smaller boundary crossings and native-time changes remain lost passes. No primary timing report is replaced by a more favorable control.',
            'Overall M18 241/361 goals and final three-platform confirmation remain open.'])
    (RESULTS/'m18-c6-qualification.json').write_text(json.dumps(output, indent=2)+'\n')
    lines = ['# M18 C6: threshold losses and regression review', '',
        '[Implementation and complete results](performance-m18-preparation-execution.md).', '',
        'This review retains every lost pass and every repeated >5% flag from the primary 448.',
        'The [machine-readable assessment](../../benchmarks/results/m18-c6-qualification.json)',
        'also retains all 81 protected identities, supplemental flags and cold observations.',
        'It never changes the primary counts: **81 / 179 / 259 / 349 / 441** below **1 / 1.2 / 1.6 / 2 / 5×**.', '',
        '| Identity | Lost thresholds | Managed time change, % | Ratio change, % | Assessment |',
        '| --- | --- | --- | --- | --- |']
    for r in reviews:
        lost = ', '.join(k.replace('below', '<') for k in r['lost']) or 'None; repeated flag'
        lines.append(f"| {r['identity']} | {lost} | {pair(r['managedChangePercent'])} | {pair(r['slowdownChangePercent'])} | {r['assessment']} |")
    lines += ['', 'Of the 81 protected historical <1× identities, 78 remain below 1× in both primary observations.',
        'The three remaining identities are short opposite-endian UTF-16 conversion (already above 1× in the fresh anchor),',
        'ASCII opposite-endian conversion (one-process outlier), and the owned rowid-seek control (+0.8/+1.3% raw).',
        'All 81 remain protected; the 28 common-operation control has no repeated >5% raw or ratio flag.', '',
        'Complete-family follow-ups and identical-binary controls remain separate:', '']
    for name in names:
        pop = populations[name]
        lines.append(f"- [{name}](performance-m18-c6-{name}-scenarios.md): {pop['scenarios']} cases, {len(pop['repeated5Percent'])} repeated >5% flags retained.")
    lines += ['', 'The original-policy follow-up newly flags FTS `detail-column` (+12.7/+14.4%);',
        'the identical C6 original-policy control itself changes +11.2/+10.0% on the same 40–47 µs operation.',
        'Different-page backup ratios rise +14.6/+11.6% while managed time rises +4.3/+5.7%; the backup code is unchanged.',
        'FULL write and maintenance ratio flags retain their native timing and durability contracts.', '',
        'Default-runtime RTREE delete and batch-update flags reproduce as opposite timing states in identical binaries.',
        'The identical FTS common control shows +62.8/+122.8% update changes; identical full-family FTS controls',
        'also flag cold and warm phrases. These are observed runtime-history effects, not evidence of a particular JIT event.',
        'Cold JSONB aggregation has unchanged execution allocation but a different GC boundary; the isolated',
        'natural-GC control changes first execution −3.3/+0.2%. See the main report for absolute times and limitations.', '']
    (ROOT/'docs/performance/performance-m18-c6-regressions.md').write_text('\n'.join(lines))
    print(f'{len(reviews)} original identities reviewed; 81 protected; {len(populations)} supplemental populations retained')


if __name__ == '__main__':
    main()
