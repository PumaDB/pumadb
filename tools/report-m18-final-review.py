#!/usr/bin/env python3
"""Retain every final macOS threshold loss, timing flag and companion history."""
import hashlib
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
RESULTS = ROOT / 'benchmarks/results'
PREFIX = 'm18-final-macos-'
NOTES = {
    'm1-codecs-representative :: mixed_1_9_byte_encode_decode': 'Unchanged codec source; full-family follow-up improves both managed observations. Original repeated ratio flag stays recorded.',
    'm1-codecs-representative :: exact_span_page_edge_decode': 'Opposite-signed primary changes; unchanged codec source and both follow-up managed observations improve. Retain the lost 2x pass.',
    'm2-vfs :: database_already_held_shared_lock': 'Unchanged lock source and ownership contract; final second observation is 2.001x with +0.15% managed time. Retain the boundary crossing.',
    'm3-pager-basic :: page1_transaction_commits / FULL / checkpoint inclusive': 'Primary +9.4/+8.5%; follow-up +1.9/+2.3%. Pager, sync and checkpoint source unchanged. WAL companions have no repeated >10% flag. Keep the 1.2x loss.',
    'm3-pager :: batch_16_pages / NORMAL / native-default': 'One-process primary increase; follow-up -1.7/+0.8%. Unchanged storage implementation. Keep the 1x loss.',
    'm3-pager :: growing_wal_3000_commits / FULL / native-default': 'One process has +205% managed time, with large stalls in both native and managed raw samples, no timed GC, identical allocations and WAL sizes. Follow-up improves both managed times. Short transaction-tail and WAL companions remain separate; the three lost passes stay recorded.',
    'm3-pager :: batch_16_pages / FULL / conservative-psow-0': 'Primary +3.7/+6.5%; follow-up +1.2/-0.3%, unchanged durability/padding. Keep the 1x loss.',
    'm4-btree :: insert_3000_single_transaction / NORMAL': 'Primary +0.65/-2.64%; unchanged B-tree implementation. Preserve the 1x crossing and all common write controls.',
    'm5-prepare :: first_statement_long_tail / held_read / preencoded_utf8': 'One-process +11.8%, other +0.7%. Repeated default-runtime family has no >10% flag. Original long-tail ownership contract and 1.2x loss remain.',
    'm7-dml :: indexed_update_same_rowid / NORMAL': 'Small +3.2/+1.4% crossing of 1x; ordinary indexed writes have no repeated >5% common-control flag under either runtime. No DML source change.',
    'm7-maintenance :: create_index_shuffled_keys / NORMAL': 'Primary +6.5/+5.5%; follow-up -7.8/+73.7% with changing native timing. Storage/index builder source unchanged, and no repeatable >10% change is established. Preserve this smaller watchpoint.',
    'sql :: single_insert_commits / FULL': 'Managed +0.5/+0.6%; faster native timing causes the 1.2x loss. Common FULL writes and WAL tails remain protected.',
    'queries :: sort_top100 / execute': 'Primary +1.7/-0.3%, one final ratio 2.002x. Separate common top-100 has no repeated >5% flag. Retain the lost pass.',
    'queries :: partial_index / prepare': 'One-process +7.6%, other -0.4%; retain the 2x boundary crossing. No repeated slowdown is established.',
    'builtins :: format_integer / execute': 'Opposite-signed small managed changes around 1.6x, unchanged integer formatting. Lost pass retained.',
    'builtins :: format_real / execute': 'Small opposite-signed changes around 2x, unchanged real formatting. Lost pass retained.',
    'builtins :: date_parse / execute': 'Small opposite-signed changes around 1.6x, unchanged date parser. Lost pass retained.',
    'builtins :: json_operators / prepare': 'Small opposite-signed changes around 1.6x. Preparation and JSON execution gains do not restore this pass.',
    'api :: scalar_callback': 'Managed +4.6/+1.1%, native-relative +3.6/+8.0%. Callback source is unchanged after the earlier rejected pilot; keep the 1.6x loss.',
    'fts-maintenance :: wal-update-commits / WAL/NORMAL': 'Managed +2.2/+1.8%; one ratio crosses 1.6x. No durability change; preserve the lost pass and neighboring write controls.',
    'fts-lookup :: rare-cold': 'Primary +12.3/+2.5%, follow-up -4.1/+14.0%. Short rare-first-row timings vary; no repeated >10% managed change is established. Ratio flags and original encoded-ownership cold costs remain visible.',
    'fts-lookup :: contentless-deleted': 'Primary +5.1/+10.3%; follow-up +1.0/+9.6%, with both native-relative observations improving. Retain the smaller primary watchpoint.',
    'fts-merge :: step-1 / WAL/NORMAL': 'Follow-up managed times improve both observations. Same work/geometry as step-16 in this fixture; timing order, I/O and collection history matter. No primary ratio is replaced.',
    'fts-merge :: step-16 / WAL/NORMAL': 'Repeated request-level +23/+25% follow-up is real in this history. Final run 6 collects 0.15-0.23 ms where baseline does not; odd/even timing groups differ by about 0.3 ms of measured I/O. This can change the seven-sample median. Independent no-forced-GC I/O diagnostic shows unchanged operation counts and lower non-I/O time. Completion remains unchanged; retain request/GC-history cost as an explicit uncommon exception, not a fixed timing.',
    'fts-merge :: optimize / WAL/NORMAL': 'Primary managed +2.2/-1.8%; the >10% ratio flag comes from native improvement. Follow-up +2.4/+0.0%, with both ratios improving. Separate completion diagnostics preserve their own populations.',
    'fts-merge :: step-column / WAL/NORMAL': 'Primary +1.5/-40.6%; follow-up -12.8/-2.9%. Identical-final-binary control itself flags +31.6/+27.9%, and I/O diagnostics expose a run-6 collection boundary. Preserve the lost 1.2x pass.',
    'fts-merge :: step-tombstones / WAL/NORMAL': 'Opposite-signed primary changes; follow-up +1.3/+8.6%. No stable >10% increase. Retain the lost 2x pass.',
    'fts-merge :: default-inserts-full / WAL/FULL': 'Primary +1.9/+6.1%, follow-up +3.8/+7.0%; keep this small FULL-commit watchpoint and the native-relative flag. No relaxed sync or merge policy.',
    'parity-maintenance :: backup_1024_to_4096': 'Primary +11.0/+1.3%, follow-up -11.9/+1.0%, unchanged backup source. Stable-image staging and the lost 2x pass remain.',
    'parity-maintenance :: vacuum_into_4096': 'Primary managed -4.8/+3.4%; ratio-only repeated flag. Follow-up +26.4/+4.0%, no repeated >10% increase. Transfer pilot was rejected and original source restored.',
    'parity-maintenance :: generated_transfer_no_index': 'Primary managed -3.1/+0.9%; faster native timing drives the >10% ratio flag. Follow-up -8.7/+23.4% while both ratios improve. Original implementation and lost 1.2x pass retained.',
}


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def main():
    sources = {}
    def load(name):
        path = RESULTS / (PREFIX + name + '.json')
        data = json.loads(path.read_text())
        sources[path.relative_to(ROOT).as_posix()] = sha(path)
        return data
    ledger = load('full-ledger')
    assert ledger['complete448'] and ledger['countsQualifyOriginalGate']
    reviews = []
    for row in ledger['measurements']:
        lost = [k for k, v in row['thresholdStatus'].items() if v['baseline'] and not v['current']]
        if lost or row['reviewRepeated5Percent']:
            reviews.append(dict(row, lost=lost, assessment=NOTES[row['identity']]))
    histories = {}
    for name in ('review','identical','default','common-untiered','common-default','cold-untiered','cold-default','lifecycle-untiered','lifecycle-default'):
        data = load(name+'-summary')
        histories[name] = dict(scenarios=data['scenarios'], baseline=data['baselineEngineSha256'], current=data['currentEngineSha256'],
            repeated5Percent=[r for r in data['measurements'] if min(r['managedChangePercent'])>5 or min(r['slowdownChangePercent'])>5],
            repeated10Percent=[r for r in data['measurements'] if min(r['managedChangePercent'])>10 or min(r['slowdownChangePercent'])>10])
    cold = {runtime: load('cold-'+runtime+'-cold-summary') for runtime in ('untiered','default')}
    jit = load('cold-jit-untiered-cold-summary')
    isolated = {name:load('isolated-'+name+'-manifest')['comparisons'] for name in ('json5','json_insert_array','jsonb_tree')}
    protected = [r for r in ledger['measurements'] if r['protectedFasterThanNative']]
    report = dict(kind='m18-final-macos-regression-review', counts=ledger['currentCounts'], pairedMovement=ledger['pairedMovement'],
        originalReviews=reviews, protectedHistorical=protected, histories=histories, cold=cold, jitDiagnostic=jit,
        isolatedColdDiagnostics=isolated, sources=sources,
        gate='Numerical 241/361 gate remains open. Request GC-history and documented cold-start costs remain explicit exceptions; no follow-up restores a primary pass.')
    (RESULTS/(PREFIX+'qualification.json')).write_text(json.dumps(report,indent=2)+'\n')
    pair=lambda v:' / '.join(f'{x:.2f}' for x in v)
    lines=['# M18 final macOS: losses and regression review','','[Final implementation and platform evidence](performance-m18.md).', '',
        report['gate'],'','Counts stay **82 / 180 / 259 / 343 / 442**. Every lost threshold and repeated >5% flag follows; full absolute times and native ratios are in the [448-scenario report](performance-m18-final-macos-full-scenarios.md).', '',
        '| Identity | Lost thresholds | Managed change % | Ratio change % | Assessment |','| --- | --- | ---: | ---: | --- |']
    for r in reviews:
        lines.append('| '+r['identity']+' | '+(', '.join(r['lost']) or 'None; flag')+' | '+pair(r['managedChangePercent'])+' | '+pair(r['slowdownChangePercent'])+' | '+r['assessment']+' |')
    lines += ['',f"{sum(max(r['slowdown'])<1 for r in protected)}/{len(protected)} historically faster-than-native controls remain below 1× in both final observations. No lost pass is silently removed.", '',
        '| Separate history | Cases | Repeated >5% flags | Repeated >10% flags |','| --- | ---: | ---: | ---: |']
    for name,d in histories.items():lines.append(f"| [{name}](performance-{PREFIX}{name}-scenarios.md) | {d['scenarios']} | {len(d['repeated5Percent'])} | {len(d['repeated10Percent'])} |")
    lines += ['', 'Follow-up `resume-native` and generated-small-page flags do not repeat their primary histories. Identical-engine controls themselves flag step-column, native-resume ratios and nonempty transfers. These establish substantial timing variability, not a universal waiver. Complete merging and all common-operation gates remain separate.', '',
        'Original first-use observations, JIT/GC diagnostics and clean-process controls remain in the [machine review](../../benchmarks/results/m18-final-macos-qualification.json). JSON5 has the same compiled method/IL count and no consistent clean-process increase. Array insertion moves a Gen0 boundary despite allocating less; default JSONB aggregation and long-JSON preparation retain their documented GC-boundary costs. Tiny preparation changes are not replaced by throughput gains. The earlier uncommon dense-position/phrase compilation cost and smaller multiple-window watchpoint also remain in the [R13 review](performance-m18-r13-regressions.md).', '']
    (ROOT/'docs/performance/performance-m18-final-macos-regressions.md').write_text('\n'.join(lines))
    print(len(reviews),'identities reviewed')


if __name__ == '__main__':
    main()
