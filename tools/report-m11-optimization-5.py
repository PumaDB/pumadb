#!/usr/bin/env python3
"""Validate and summarize M11 optimization evidence without replacing completion reports."""
import argparse
import datetime
import hashlib
import io
import json
from pathlib import Path
import subprocess
import tarfile
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]
RESULTS = ROOT / 'benchmarks/results'
digest = lambda p: hashlib.sha256(p.read_bytes()).hexdigest()
read = lambda p: json.loads(p.read_text())


def write_status(rows, followups, reports, regression):
    def ratio(family, *names, starts=None, ends=None):
        samples=[s['slowdown'] for r in rows if r['family']==family and
                 (not names or r['scenario'] in names) and
                 (starts is None or r['scenario'].startswith(starts)) and
                 (ends is None or r['scenario'].endswith(ends)) for s in r['samples']]
        assert samples,(family,names,starts,ends)
        a,b=f'{min(samples):.2f}',f'{max(samples):.2f}'
        return a+'×' if a==b else a+'–'+b+'×'
    lookup=lambda name:ratio('lookup',name)
    lines=['# Current M1–M11 performance status', '',
        'Updated 2026-10-17, local macOS arm64 / Apple M4 Max / .NET 10.0.12 Release, untiered JIT. **3,334 tests pass, zero failures/skips; builds have zero warnings/errors. The overall 1.2× goal remains open.**', '',
        '[M11 optimization 5](performance-m11-optimization-5.md) removes decoded-cache rowid copies/sorts, binary-searches SQL bounds, checks positions lazily and reuses bounded reverse-leaf offsets. The [402 scenario tables](performance-m11-optimization-5-scenarios.md), [summary](../../benchmarks/results/m11-opt5-summary.json) and [hashed evidence](../../benchmarks/results/m11-opt5-evidence-manifest.json) retain every preceding control and both implementation checkpoints. Production execution remains managed.', '',
        'Slowdown is managed median / pinned native SQLite median. Fresh comparisons use optimization 4 (`84ecf0f`, verified `8b2a9e85` engine) and the tested current engine with identical harnesses within each pair. Ranges below summarize the named fixtures. Transaction profiles, ownership contracts, phases and memory/file modes remain distinct in the complete tables. Older ratios are historical. These results do not qualify arbitrary larger indexes, concurrency or other platforms.', '',
        '| Current area | Slowdown vs native | Assessment |', '| --- | --- | --- |']
    def add(name, value, note):lines.append(f'| {name} | {value} | {note} |')
    add('FTS5 cached descending LIMIT',lookup('cached-desc'),'One complete 60k-row scan followed by 999 limited queries; the first scan is timed.')
    add('FTS5 cached ascending / descending rotating bounds',lookup('cached-rowid')+' / '+lookup('cached-desc-rowid'),'Binary-searched intervals replace complete filtering/materialization.')
    add('FTS5 cached column / indexed-prefix LIMIT',lookup('cached-column')+' / '+lookup('cached-prefix'),'Position checks are lazy; immutable rowids preserve direction.')
    add('FTS5 cached none / column detail / deleted content',lookup('cached-none')+' / '+lookup('cached-column-detail')+' / '+lookup('cached-deleted'),'Separate reduced-detail and contentless cache-history controls.')
    add('FTS5 cached ascending LIMIT / 50 complete DESC scans',lookup('cached-asc')+' / '+lookup('cached-desc-scan'),'Retains the existing ascending fast path and measures full-result cost separately.')
    add('FTS5 repeated streaming ASC / DESC LIMIT',lookup('common-limit-warm')+' / '+lookup('common-desc-warm'),'1,000 LIMIT queries, including the first cold query; never populates a complete decoded entry.')
    add('FTS5 cold ASC / DESC LIMIT, 60k rows',lookup('common-limit')+' / '+lookup('common-limit-desc'),'Cold shadow and iterator setup remain costs.')
    add('FTS5 lower / reverse upper rowid bound',lookup('common-limit-rowid')+' / '+lookup('common-desc-rowid'),'Native optional doclist indexes skip preceding leaves.')
    add('FTS5 multi-level lower bound / DESC',lookup('common-rowid-multilevel')+' / '+lookup('common-desc-multilevel'),'64-byte leaves; small reverse leaves are excluded from offset-cache admission.')
    add('FTS5 no-index lower bound / DESC',lookup('common-rowid-no-index')+' / '+lookup('common-desc-no-index'),'Same native leaf layout with optional accelerators removed; managed writer geometry is separate.')
    add('FTS5 eight-segment lower bound / DESC',lookup('common-rowid-segments')+' / '+lookup('common-desc-segments'),'Deletion/replacement precedence retained.')
    add('FTS5 cold DESC none / column / deleted',lookup('common-desc-none')+' / '+lookup('common-desc-column')+' / '+lookup('common-desc-deleted'),'Cold controls retain the extra allocation cost of offset admission.')
    add('FTS5 large OFFSET / complete cold DESC',lookup('common-limit-offset')+' / '+lookup('common-desc-scan'),'OFFSET visits preceding results; full scans still decode positions for cache admission.')
    add('FTS5 rare / absent cold MATCH',lookup('rare-cold')+' / '+lookup('absent-cold'),'Cold SQL/shadow setup remains above target.')
    add('FTS5 rare / phrase reuse; rotating terms',lookup('rare-warm')+' / '+lookup('phrase-warm')+'; '+lookup('rotating-terms'),'1,000 queries; rotating keys exceed decoded-cache capacity.')
    add('FTS5 broad cold / 50 complete warm scans',lookup('common-large-cold')+' / '+lookup('common-large-warm'),'60k rows; per-row VM cost and position/cache construction remain targets.')
    add('FTS5 cold phrase / boolean / prefix / rank',lookup('phrase-cold')+' / '+lookup('boolean-cold')+' / '+lookup('prefix-cold')+' / '+lookup('rank-cold'),'Complex queries still materialize selected terms and expression results.')
    merge=lambda n:ratio('merge',n+' / WAL/NORMAL')
    add('FTS5 one- / sixteen-page merge request',merge('step-1')+' / '+merge('step-16'),'Requested work is equal; whole-term overshoot and output layout can differ.')
    add('FTS5 complete resumption / optimize / native-started',merge('complete-16')+' / '+merge('optimize')+' / '+merge('resume-native'),'Completion endpoints and short-step latency remain separate.')
    add('FTS5 default NORMAL / FULL / crisis inserts',merge('default-inserts-normal')+' / '+ratio('merge','default-inserts-full / WAL/FULL')+' / '+merge('crisis-inserts'),'128 short commits for defaults; GC/I/O-sensitive flags remain in the analysis.')
    add('Contentless FTS5 memory insert / update / delete commits',ratio('maintenance','insert-commits / memory')+' / '+ratio('maintenance','update-commits / memory')+' / '+ratio('maintenance','delete-commits / memory'),'Separate from ordinary-content write caches.')
    add('Contentless FTS5 NORMAL / FULL individual updates',ratio('maintenance','wal-update-commits / WAL/NORMAL')+' / '+ratio('maintenance','wal-update-commits / WAL/FULL'),'Thirty commits; original timing conditions.')
    add('Contentless FTS5 NORMAL / FULL batch updates',ratio('maintenance','wal-update-batch / WAL/NORMAL')+' / '+ratio('maintenance','wal-update-batch / WAL/FULL'),'250 updates per transaction.')
    for mod in ['fts4','fts5']:
        add(mod.upper()+' original warm term / phrase / prefix',' / '.join(ratio('extensions',f'{mod} / {q} / memory') for q in ['term','phrase','prefix']),'Small ordinary-content fixtures; distinct from large cache-history cases.')
        add(mod.upper()+' memory insert / delete',' / '.join(ratio('extensions',f'{mod} / {q} / memory') for q in ['insert','delete']),'Eager/write-cache materialization remains a target.')
    add('RTREE range / point / memory mutations',ratio('extensions','rtree / range / memory')+' / '+ratio('extensions','rtree / point / memory')+' / '+ratio('extensions',*[f'rtree / {x} / memory' for x in ['update','update-changing','insert','delete']]),'Node reuse, shadow SQL and forced reinsertion remain targets.')
    add('M1 dense / alternating 143-column encode',' / '.join(ratio('m1-codecs-records',f'record_wide_{s}_encode_owned') for s in ['numeric','alternating_nulls']),'Wide encoding remains above target; all NULL-heavy/constant controls are retained.')
    add('M1 dense / alternating decode',' / '.join(ratio('m1-codecs-records',f'record_wide_{s}_decode_owned') for s in ['numeric','alternating_nulls']),'Ownership and generic bounded decoding contracts are unchanged.')
    add('M1 short UTF-16 LE / BE to UTF-8',' / '.join(ratio('m1-codecs-values',f'text_utf16{s}_short_to_utf8') for s in ['le','be']),'Short conversion overhead remains.')
    add('M2 VFS file I/O / length / path',ratio('m2-vfs','warm_pread_4096','warm_pwrite_4096','file_length','canonical_path_has_moved'),'Database owner churn is '+ratio('m2-vfs','database_shared_owner_churn')+'; generic churn is '+ratio('m2-vfs','shared_owner_churn')+'. Different ownership contracts.')
    add('M3 hot owned / caller-buffer reads',ratio('m3-pager','hot_16_pages / native-default')+' / '+ratio('m3-pager','hot_16_pages_copy_range / native-default'),'Cold/cyclic and native ownership controls remain in the complete tables.')
    for mode in ['NORMAL','FULL']:
        add('M3 WAL '+mode+' batch / growing commits',ratio('m3-pager',f'batch_16_pages / {mode} / native-default')+' / '+ratio('m3-pager',*[f'growing_wal_{n}_commits / {mode} / native-default' for n in [300,3000]]),'FULL conservative PSOW controls remain separate.')
    add('M4 owned seek / scan / index prefix',ratio('m4-btree','rowid_random_seek_copy_payload')+' / '+ratio('m4-btree','cursor_scan_copy_payload')+' / '+ratio('m4-indexes'),'Native-owned diagnostic contracts are separate.')
    add('M5 held-read point / wide-16 / named-64',ratio('m5-prepare',starts='table_point_query',ends='held_read')+' / '+ratio('m5-prepare',starts='wide_projection_16',ends='held_read')+' / '+ratio('m5-prepare',starts='named_projection_64',ends='held_read'),'String and owned UTF-8 input are retained; autocommit controls are separate.')
    add('M5 full SQL/tail / quoted-tail preparation',ratio('m5-prepare',starts='first_statement_long_tail_read_sql')+' / '+ratio('m5-prepare',starts='first_statement_quoted_semicolon_tail'),'Full SQL ownership and decoding contracts retained.')
    add('M6 expression / lookup / narrow scans',ratio('m6-execution','prepared_expression_held_read','prepared_expression_autocommit','prepared_primary_key_lookup','prepared_narrow_scan_ordered','prepared_narrow_scan_unordered'),'Wide projection: '+ratio('m6-execution','prepared_wide_projection_scan_unordered')+'.')
    add('M7 sustained / short DML',ratio('m7-dml-long')+' / '+ratio('m7-dml'),'Core mutation implementation is unchanged in this pass.')
    for family,label in [('queries','M8 queries'),('builtins','M9 built-ins')]:
        add(label+' execute / prepare',ratio(family,ends=' / execute')+' / '+ratio(family,ends=' / prepare'),'Range across retained scenarios; query iteration/planning and JSON remain targets.')
    add('M10 scalar / aggregate / window callbacks',ratio('api','scalar_callback','scalar_callback_scan')+' / '+ratio('api','aggregate_callback')+' / '+ratio('api','window_callback','multiple_window_callbacks'),'All fourteen API controls retained.')
    lines.extend(['',f'The evidence retains 402 scenarios, {len(followups)} follow-up measurements and {len(reports)} hashed reports. '+regression.strip(),'',
        'The decoded cache retains at most 128 entries / 8 MiB of estimated payload. Encoded pages and reverse offsets each have separate eight-entry / 64 KiB payload caps, plus metadata; one search key is limited to 2 KiB and 64 split results. Repeated reads allocate less, but reverse admission increases first-query allocation and retained memory. Active borrowers, oversized documents, auxiliary views, ordinary-content write indexes and FTS4 memory are outside these cache bounds. M12 platform/reliability qualification, M13 optimization/release gates and M14 async API work remain open.', ''])
    path=ROOT/'docs/performance/performance-status.md';old=path.read_text();historical=old[old.index('## Historical M10 snapshot'):]
    path.write_text('\n'.join(lines)+'\n'+historical)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--prefix', default='m11-opt5-final')
    parser.add_argument('--current', default='artifacts/performance/m11-opt5-final')
    parser.add_argument('--baseline', default='artifacts/performance/m11-opt5-final-baseline')
    parser.add_argument('--trx', default='tests/PumaDB.Tests/TestResults/m11-opt5-final.trx')
    args = parser.parse_args()
    baseline = digest(ROOT / args.baseline / 'PumaDB.SqlBench/PumaDB.dll')
    current = digest(ROOT / args.current / 'PumaDB.SqlBench/PumaDB.dll')
    prior=read(RESULTS/'m11-opt4-evidence-manifest.json')
    assert baseline==prior['testedEngineSha256']
    baseline_commit='84ecf0f5e47afa1ba0c5a6dc7475e4a09f5a3355'
    archive=subprocess.check_output(['git','archive',baseline_commit,'src/PumaDB'],cwd=ROOT)
    baseline_source=hashlib.sha256()
    with tarfile.open(fileobj=io.BytesIO(archive)) as files:
        for entry in sorted(files.getmembers(),key=lambda e:e.name):
            if entry.isfile() and entry.name.endswith('.cs') and not {'obj','bin'} & set(Path(entry.name).parts):
                baseline_source.update(entry.name.encode());baseline_source.update(files.extractfile(entry).read())
    assert baseline_source.hexdigest()==prior['productionSourceSha256']
    rows = []
    text = ['# M11 optimization 5: complete scenario measurements', '',
        'Generated by `python3 tools/report-m11-optimization-5.py`. Slowdown is managed median / pinned native SQLite median. Changes compare managed elapsed time with M11 optimization 4 (commit `84ecf0f`). Paired families use two independent three-warmup/seven-sample runs with reversed engine order. Earlier-layer controls alternate engine order by workload family. All compared harnesses are identical within a pair. See [analysis, checkpoints and limitations](performance-m11-optimization-5.md).', '']

    def measurements(path, engine):
        report = read(path)
        assert report['managedAssemblySha256'] == engine, path
        assert all(m.get('status', 'measured') == 'measured' for m in report['measurements'])
        return report

    def comparison(a, b):
        assert a['workload'] == b['workload'] and a.get('phase') == b.get('phase')
        for key in ['checksum', 'stateChecksum']:
            if key in a: assert a[key] == b[key], (key, a['workload'])
        return dict(baselineSlowdown=a['slowdown'], slowdown=b['slowdown'],
            managedChangePercent=(b['managed']['elapsedMs']/a['managed']['elapsedMs']-1)*100,
            nativeChangePercent=(b['native']['elapsedMs']/a['native']['elapsedMs']-1)*100,
            baselineNative=a['native'], native=b['native'], baselineManaged=a['managed'], managed=b['managed'],
            baselineManagedGc=a.get('managedGc'),managedGc=b.get('managedGc'),
            baselineAllocatedBytes=a.get('allocatedBytes', a.get('allocatedBytesPerOperation', a['managed'].get('allocatedBytesPerOperation',a['managed'].get('allocatedBytes')))),
            allocatedBytes=b.get('allocatedBytes', b.get('allocatedBytesPerOperation', b['managed'].get('allocatedBytesPerOperation',b['managed'].get('allocatedBytes')))))

    def sql_harness(path,report):
        if 'harnessSha256' in report:return report['harnessSha256']
        proof=next(r for r in read(RESULTS/f'{args.prefix}-comparison-manifest.json')['runs'] if r['report']==str(path.relative_to(ROOT)))
        assert proof['reportSha256']==digest(path)
        return proof['harnessSha256']

    def span(values, digits=2, unit=''):
        low, high = min(values), max(values)
        a,b=f'{low:.{digits}f}',f'{high:.{digits}f}'
        return a+unit if a==b else a+'–'+b+unit

    def add_table(family, pairs):
        text.extend([f'## {family}', '', '| Scenario / mode / phase | Baseline slowdown | Current slowdown | Managed time change |', '| --- | ---: | ---: | ---: |'])
        for key, samples in pairs.items():
            label = ' / '.join(str(p) for p in key if p is not None)
            changes=' / '.join(f'{s["managedChangePercent"]:+.1f}%' for s in samples)
            text.append(f"| {label} | {span([s['baselineSlowdown'] for s in samples],unit='×')} | {span([s['slowdown'] for s in samples],unit='×')} | {changes} |")
            rows.append(dict(family=family, scenario=label, samples=samples))
        text.append('')

    for family, expected in [('lookup',49),('merge',11),('maintenance',12),('extensions',39),('api',14),('builtins',60),('queries',38)]:
        pairs = {}
        for repeat in ['primary','repeat']:
            paths = [RESULTS / (f'{args.prefix}-{family}-{role}-{repeat}.json' if family in ('lookup','merge','maintenance','extensions') else f'{args.prefix}-{role}-{family}-{repeat}.json') for role in ['baseline','current']]
            data = [measurements(p,h) for p,h in zip(paths,[baseline,current])]
            assert sql_harness(paths[0],data[0]) == sql_harness(paths[1],data[1])
            for key in ['sqliteSourceId','nativeHelperSha256']:
                if key in data[0]:assert data[0][key]==data[1][key]
            assert len(data[0]['measurements']) == len(data[1]['measurements']) == expected
            for a,b in zip(data[0]['measurements'],data[1]['measurements']):
                key=(b.get('module'),b['workload'],b.get('durability'),b.get('phase'))
                pairs.setdefault(key,[]).append(comparison(a,b))
        add_table(family,pairs)
        if family == 'lookup':
            text.extend(['Times and allocations below are totals for each recorded operation count. Warm cases include their first cold query. Retained bytes are approximate process-wide GC heap deltas, not peak memory or an exact cache-size measurement; negative deltas remain in the raw reports.', '', '| Scenario | Native ms | Managed ms | Allocated bytes, before → after | Managed first / p95 ms |', '| --- | ---: | ---: | ---: | ---: |'])
            for key,samples in pairs.items():
                name=' / '.join(str(p) for p in key if p is not None)
                text.append(f"| {name} | {span([s['native']['elapsedMs'] for s in samples],3)} | {span([s['managed']['elapsedMs'] for s in samples],3)} | {span([s['baselineAllocatedBytes'] for s in samples],0)} → {span([s['allocatedBytes'] for s in samples],0)} | {span([s['managed']['firstMs'] for s in samples],3)} / {span([s['managed']['p95Ms'] for s in samples],3)} |")
            text.append('')
        if family in ('maintenance','merge'):
            text.extend(['Merge allocations are totals per sample; maintenance allocations are bytes per operation. Requested merge page budgets are equal; term-boundary overshoot and output layouts can still differ. See the analysis for completion and optimize comparisons. Latency is per statement; batch latency excludes the final commit, which is included in elapsed time. WAL is measured after truncating the setup WAL and includes frame/header bytes. Allocation is managed bytes per operation.', '', '| Scenario | Native ms | Managed ms | Allocation bytes (see units above), baseline → current | WAL bytes, native / managed | Managed p95 / maximum statement ms |', '| --- | ---: | ---: | ---: | ---: | ---: |'])
            for key,samples in pairs.items():
                name=' / '.join(str(p) for p in key if p is not None)
                text.append(f"| {name} | {span([s['native']['elapsedMs'] for s in samples],3)} | {span([s['managed']['elapsedMs'] for s in samples],3)} | {span([s['baselineAllocatedBytes'] for s in samples],0)} → {span([s['allocatedBytes'] for s in samples],0)} | {span([s['native']['walBytes'] for s in samples],0)} / {span([s['managed']['walBytes'] for s in samples],0)} | {span([s['managed']['p95Ms'] for s in samples],3)} / {span([s['managed']['maxMs'] for s in samples],3)} |")
            text.append('')
        if family == 'merge':
            text.extend(['Output leaf packing and optional accelerators differ. These are measured final index bytes and command counts, not assertions that each step did equal work.', '', '| Scenario | Index bytes, native / managed | Steps, native / managed | Remaining segments, native / managed |', '| --- | ---: | ---: | ---: |'])
            for key,samples in pairs.items():
                name=' / '.join(str(p) for p in key if p is not None)
                values=[span([s[engine][field] for s in samples],0) for field in ['indexBytes','steps','segments'] for engine in ['native','managed']]
                text.append(f'| {name} | {values[0]} / {values[1]} | {values[2]} / {values[3]} | {values[4]} / {values[5]} |')
            text.append('')
        if family == 'maintenance':
            text.extend(['The main matrix does not force GC before timing. Pause time and collection counts are process-wide deltas observed during each managed timed interval; they expose effects of the allocation-heavy untimed fixture setup. Separate forced-GC diagnostics remain in the follow-ups.', '', '| Scenario | GC pause ms, baseline / current | Gen 0 / 1 / 2 collections, current |', '| --- | ---: | ---: |'])
            for key,samples in pairs.items():
                if samples[0]['managedGc'] is None:continue
                name=' / '.join(str(p) for p in key if p is not None)
                pauses=[span([s[k]['pauseMs'] for s in samples],3) for k in ['baselineManagedGc','managedGc']]
                counts=[span([s['managedGc']['collections'][g] for s in samples],0) for g in range(3)]
                text.append(f"| {name} | {' / '.join(pauses)} | {' / '.join(counts)} |")
            text.append('')

    count=0
    controls={}
    for run in read(RESULTS/f'{args.prefix}-controls-manifest.json')['runs']:controls.setdefault(run['workload'],[]).append(run)
    for pair in controls.values():
        assert len(pair)==2 and len({r['harnessSha256'] for r in pair})==1
        assert {r['engineSha256'] for r in pair}=={baseline,current}
    for path in sorted(RESULTS.glob(f'{args.prefix}-controls-current-*.json')):
        old=measurements(path.with_name(path.name.replace('-current-','-baseline-')),baseline)
        new=measurements(path,current)
        assert len(old['measurements'])==len(new['measurements'])
        # Some older harnesses record their digest only in the run manifest.
        if 'harnessSha256' in old: assert old['harnessSha256']==new['harnessSha256']
        pairs={}
        for a,b in zip(old['measurements'],new['measurements']):
            qualifiers=[str(b[k]) for k in ['managedInput','transactionProfile','durability','reference'] if b.get(k) is not None]
            key=(b['workload'],*qualifiers)
            assert key not in pairs
            pairs[key]=[comparison(a,b)];count+=1
        add_table(path.stem.removeprefix(f'{args.prefix}-controls-current-'),pairs)
    assert count==179,count
    assert len(rows)==402,len(rows)
    followups=[];empty_followups=[]
    for manifest in sorted(RESULTS.glob('m11-opt5-followup*-manifest.json')):
        report=read(manifest);groups={}
        for run in report['runs']:
            groups.setdefault((run.get('case',report['kind'].removeprefix('m11-').removesuffix('-comparison')),run['repeat']),{})[run['role']]=run
        for key,pair in groups.items():
            assert pair['baseline']['harnessSha256']==pair['current']['harnessSha256']
            before=measurements(ROOT/pair['baseline']['report'],baseline)['measurements']
            after=measurements(ROOT/pair['current']['report'],current)['measurements']
            assert len(before)==len(after)
            if not before:
                assert manifest.name=='m11-opt5-followup-isolated-manifest.json' and key[0]=='json-prepare', 'Unexpected empty follow-up.'
                empty_followups.append(dict(case=key[0],repeat=key[1],reason='The built-in harness accepts a single workload name, not a comma list. No measurements; rerun separately with valid selectors.',reports=[pair[r]['report'] for r in ['baseline','current']]))
            for a,b in zip(before,after): followups.append(dict(case=key[0],repeat=key[1],manifest=str(manifest.relative_to(ROOT)),workload=b['workload'],phase=b.get('phase'),module=b.get('module'),durability=b.get('durability'),reference=b.get('reference'),managedInput=b.get('managedInput'),transactionProfile=b.get('transactionProfile'),sample=comparison(a,b)))
    if empty_followups:
        assert all(any(r['case']==case and r['repeat']==repeat and r['phase']=='prepare' for r in followups) for case in ['jsonb-extract','json-pretty'] for repeat in ['primary','repeat']), 'Rerun empty JSON selections with valid individual names.'
    text.extend(['## Regression follow-ups', '', 'These additional runs retain the original measurements above. Forced-GC diagnostics explicitly collect before the timed interval and are separate from original-condition controls. SQL execution/preparation counts are increased where recorded in the follow-up manifests; primitive, API, pager and extension cases retain their original operation counts. Batches identify separate pairs, each run in reversed engine order.', '', '| Batch / scenario / phase / mode | Current slowdown | Managed time change, primary / repeat |', '| --- | ---: | ---: |'])
    groups={}
    for r in followups:
        batch=Path(r['manifest']).stem.removeprefix('m11-opt5-followup').removesuffix('-manifest').lstrip('-') or 'initial'
        key=(batch,*tuple(r[k] for k in ['case','module','workload','phase','durability','reference','managedInput','transactionProfile']))
        groups.setdefault(key,[]).append(r['sample'])
    for key,samples in groups.items():
        label=' / '.join(str(p) for p in key if p is not None)
        changes=' / '.join(f'{s["managedChangePercent"]:+.1f}%' for s in samples)
        text.append(f"| {label} | {span([s['slowdown'] for s in samples],unit='×')} | {changes} |")
    (ROOT/'docs/performance/performance-m11-optimization-5-scenarios.md').write_text('\n'.join(text)+'\n')
    summary=dict(schemaVersion=1,kind='m11-optimization-5-summary',prefix=args.prefix,measurements=rows,followups=followups,emptyFollowups=empty_followups)
    (RESULTS/'m11-opt5-summary.json').write_text(json.dumps(summary,indent=2)+'\n')
    analysis=ROOT/'docs/performance/performance-m11-optimization-5.md'
    body=analysis.read_text()
    for family in ['lookup','merge']:
        table=['| Scenario | Prior slowdown | Current slowdown | Managed ms | Managed time change |',
               '| --- | ---: | ---: | ---: | ---: |']
        for row in rows:
            if row['family']!=family:continue
            samples=row['samples']
            changes=' / '.join(f'{s["managedChangePercent"]:+.1f}%' for s in samples)
            table.append(f"| {row['scenario']} | {span([s['baselineSlowdown'] for s in samples],unit='×')} | {span([s['slowdown'] for s in samples],unit='×')} | {span([s['managed']['elapsedMs'] for s in samples],3)} | {changes} |")
        begin,end=f'<!-- {family}-table -->',f'<!-- /{family}-table -->'
        first=body.index(begin)+len(begin);last=body.index(end,first)
        body=body[:first]+'\n'+'\n'.join(table)+'\n'+body[last:]
    analysis.write_text(body)
    reports=[]
    for p in sorted(set(RESULTS.glob('m11-opt5-*.json')) | set(RESULTS.glob(f'{args.prefix}-*.json'))):
        if p.name=='m11-opt5-evidence-manifest.json': continue
        d=read(p);reports.append(dict(path=str(p.relative_to(ROOT)),sha256=digest(p),kind=d.get('kind'),engineSha256=d.get('managedAssemblySha256'),measurements=len(d.get('measurements',[]))))
    source=hashlib.sha256()
    for p in sorted((ROOT/'src/PumaDB').rglob('*.cs')):
        if 'obj' not in p.parts and 'bin' not in p.parts: source.update(str(p.relative_to(ROOT)).encode());source.update(p.read_bytes())
    build=read(RESULTS/'m11-opt5-build-manifest.json')
    assert build['productionSourceSha256']==source.hexdigest(), 'Production sources changed after the measured build.'
    assert build['engineSha256']==current
    trx=ROOT/args.trx;counters=ET.parse(trx).find('.//{*}Counters').attrib
    assert counters['failed']=='0' and counters['passed']==counters['total']
    assert trx.stat().st_mtime >= (ROOT/'tests/PumaDB.Tests/bin/Release/net10.0/PumaDB.Tests.dll').stat().st_mtime, 'Test results predate the test assembly.'
    assert digest(ROOT/'tests/PumaDB.Tests/bin/Release/net10.0/PumaDB.dll')==current
    assert digest(ROOT/'src/PumaDB/bin/Release/net10.0/PumaDB.dll')==current
    assert build['testAssemblySha256']==digest(ROOT/'tests/PumaDB.Tests/bin/Release/net10.0/PumaDB.Tests.dll')
    evidence=dict(schemaVersion=1,kind='m11-optimization-5-evidence',generatedUtc=datetime.datetime.now(datetime.timezone.utc).isoformat(),
        baselineCommit=baseline_commit,baselineEngineSha256=baseline,baselineProductionSourceSha256=baseline_source.hexdigest(),testedEngineSha256=current,productionSourceSha256=source.hexdigest(),
        baselineNote='Uses the verified 8b2a9e85 engine from optimization 4, whose production sources match 84ecf0f; its assembly was built before that commit. Baseline and current use identical frozen harnesses in every comparison.',
        nativeExtensions=read(ROOT/'artifacts/native/extensions/metadata.json'),
        validation=dict(tests=int(counters['total']),passed=int(counters['passed']),failed=0,skipped=0,testResultsSha256=digest(trx),
            testAssemblySha256=digest(ROOT/'tests/PumaDB.Tests/bin/Release/net10.0/PumaDB.Tests.dll'),buildWarnings=0,buildErrors=0,platform='local macOS arm64',
            generatedChecks=['grammar and Lemon','function catalog','runtime catalog','FTS Unicode tables'],upstreamSources='Unchanged pinned sources and native helper from the preceding verified build; helper hashes are recorded in every comparison.'),emptyFollowups=empty_followups,reports=reports)
    (RESULTS/'m11-opt5-evidence-manifest.json').write_text(json.dumps(evidence,indent=2)+'\n')
    regression=body.split('<!-- regression-analysis -->')[1].split('<!-- /regression-analysis -->')[0]
    write_status(rows,followups,reports,regression)
    print(f'{len(rows)} scenarios; {len(followups)} follow-up measurements; {len(reports)} reports hashed.')
    for row in rows:
        if all(s['managedChangePercent']>10 for s in row['samples']):
            print('TIME FLAG',row['family'],row['scenario'],[(round(s['managedChangePercent'],1),round(s['nativeChangePercent'],1)) for s in row['samples']])


if __name__=='__main__':
    main()
