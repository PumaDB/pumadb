#!/usr/bin/env python3
"""Report separate pager work attribution without treating clocks as qualification."""
import argparse, hashlib, json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]

def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('--prefix', required=True)
    p.add_argument('--qualification-prefix', help='Original paired matrix prefix for native commit/tail ratios.')
    p.add_argument('--title',default='M16 pager and WAL work attribution')
    p.add_argument('--baseline-label',default='frozen C24')
    a = p.parse_args()
    manifest = ROOT/'benchmarks/results'/(a.prefix+'-manifest.json')
    proof = json.loads(manifest.read_text())
    assert proof['completedUtc'] and len(proof['runs']) == 2
    data = {}
    for run in proof['runs']:
        path = ROOT/run['report']
        assert hashlib.sha256(path.read_bytes()).hexdigest() == run['reportSha256']
        report = json.loads(path.read_text())
        assert report['engineSha256'] == run['engineSha256']
        data[run['role']] = {(r['workload'],r['durability']):r for r in report['measurements']}
    assert data['baseline'].keys() == data['current'].keys() and len(data['current']) == 8
    lines = ['# '+a.title, '',
        f'These are separate instrumented managed runs of identical harnesses on {a.baseline_label} and the current candidate. VFS calls and requested bytes are not kernel syscall counts or native I/O counts. Phase clocks include instrumentation and a single process order; they are not acceptance timings. Native ratios and commit distributions remain in the reversed original qualification.', '',
        '| Workload / durability | Commits / pages each | WAL bytes before → current | Identity checks | SHM lock / unlock calls | WAL gathered writes / sync calls |',
        '| --- | ---: | ---: | ---: | ---: | ---: |']
    changes = []
    for key, current in data['current'].items():
        before = data['baseline'][key];c = current['foreground']
        for section in ('foreground','checkpoint'):
            b, n = before[section], current[section]
            for name in sorted(b.keys()|n.keys()):
                if b.get(name,0) != n.get(name,0):changes.append((key,section,name,b.get(name,0),n.get(name,0)))
        lines.append(f'| {key[0]} / {key[1]} | {current["operations"]} / {current["pagesPerCommit"]} | {before["walBytes"]:,} → {current["walBytes"]:,} | {c.get("DB.Identity",0):,} | {c.get("SHM.TryLock",0):,} / {c.get("SHM.Unlock",0):,} | {c.get("WAL.WriteGathered",0):,} / {c.get("WAL.Sync",0):,} |')
    lines += ['', 'All foreground and checkpoint VFS counts/bytes match the control.' if not changes else
              'Changed VFS counts/bytes: '+str(changes), '',
        'NORMAL and FULL retain their distinct sync/padding policies. Entry and pre-publication identity checks guard different external-change windows. Gathered writes, retained descriptors and resident-page reuse already operate here; removing these checks is not justified by their count alone.', '',
        '| Workload / durability | Phase | Allocation before → current, B | Instrumented phase total before → current, ms |',
        '| --- | --- | ---: | ---: |']
    for key,current in data['current'].items():
        before = data['baseline'][key]
        for b,c in zip(before['phases'],current['phases']):
            assert b['phase']==c['phase']
            lines.append(f'| {key[0]} / {key[1]} | {c["phase"]} | {b["allocatedBytes"]:,} → {c["allocatedBytes"]:,} | {b["milliseconds"]:.3f} → {c["milliseconds"]:.3f} |')
    lines += ['',
        'The read-copy-dispose phase deliberately exercises the public page lease/copy contract. It does not imply that internal B-tree mutation makes a full page copy per field. Transaction counts and page counts above explain the cumulative phase allocations. Checkpoint and rollback remain separate from foreground commit clocks; full fault/native coexistence tests cover publication, read marks and ownership.', '',
        f'[Raw before/after manifest](../../benchmarks/results/{a.prefix}-manifest.json)', '']
    if a.qualification_prefix:
        runs = {}
        for role in ('baseline','current'):
            runs[role] = []
            for repeat in (1,2):
                path = ROOT/'benchmarks/results'/f'{a.qualification_prefix}-m3-pager-{role}-{repeat}.json'
                report = json.loads(path.read_text())
                runs[role].append({(r['workload'],r['durability'],r['reference']):r for r in report['measurements']})
        pair = lambda values, digits=3: ' / '.join(f'{v:.{digits}f}' for v in values)
        lines += ['## Native commit ratios and separate tail diagnostics', '',
            'Batch ratios below come from the original reversed paired qualification. Each raw process also records 128 individually timed transactions after the indicated growing-WAL history, native first and then managed. Those p95 observations are separate diagnostics, not percentiles inferred from batch averages. FULL/native-default and FULL/conservative-PSOW=0 remain distinct contracts.', '',
            '| Workload / durability / native reference | Before batch × | Current batch × | Current native / managed p95, µs (two pairs each) | Current p95 slowdown × | Current B/transaction |',
            '| --- | ---: | ---: | ---: | ---: | ---: |']
        for key,r in runs['current'][0].items():
            if r.get('transactionLatencyDiagnostic') is None:continue
            before = [d[key] for d in runs['baseline']];current = [d[key] for d in runs['current']]
            tails = [v['transactionLatencyDiagnostic'] for v in current]
            lines.append(f'| {" / ".join(key)} | {pair(v["slowdown"] for v in before)} | {pair(v["slowdown"] for v in current)} | {pair((v["native"]["p95Ms"]*1000 for v in tails),1)} / {pair((v["managed"]["p95Ms"]*1000 for v in tails),1)} | {pair(v["p95Slowdown"] for v in tails)} | {pair((v["managed"]["allocatedBytesPerOperation"] for v in current),1)} |')
        lines += ['',f'[Original full matrix](performance-{a.qualification_prefix}-scenarios.md)', '']
    output = ROOT/'docs/performance'/('performance-'+a.prefix+'.md')
    output.write_text('\n'.join(lines));print(output.relative_to(ROOT))

if __name__ == '__main__':main()
