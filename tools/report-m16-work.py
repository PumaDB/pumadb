#!/usr/bin/env python3
"""Report instrumented work separately from clean M16 timing qualification."""
import argparse,collections,hashlib,json
from pathlib import Path

ROOT=Path(__file__).resolve().parents[1]
def read(path):return json.loads(path.read_text())
def sha(path):return hashlib.sha256(path.read_bytes()).hexdigest()
def cells(c,names):return ' / '.join(f'{c.get(n,0):,}' for n in names)
def main():
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('--prefix',required=True)
    p.add_argument('--title',default='M16 work attribution');a=p.parse_args()
    manifest=ROOT/'benchmarks/results'/(a.prefix+'-manifest.json');proof=read(manifest)
    assert proof['kind']=='m16-instrumented-work' and len(proof['runs'])==13
    rows=[];preparations=[]
    for run in proof['runs']:
        for name,digest in run['reports'].items():assert sha(ROOT/name)==digest,name
        raw=next(ROOT/name for name in run['reports'] if name.endswith('-work.json'))
        measurement=next(ROOT/name for name in run['reports'] if not name.endswith(('-work.json','-preparation.json')))
        data=read(measurement);assert data['managedAssemblySha256']==run.get('engineSha256',proof['engineSha256'])
        rows.append((run['case'],read(raw)['counters'],data['measurements'][0]))
        prep=next((ROOT/name for name in run['reports'] if name.endswith('-preparation.json')),None)
        if prep is not None:
            phases={};counts=collections.Counter();calls=0
            for m in read(prep)['measurements']:
                calls+=m['Preparations'];counts.update(m['Counts'])
                for phase in m['PhaseTotals']:
                    total=phases.setdefault(phase['phase'],[0,0,0])
                    for i,k in enumerate(('visits','milliseconds','allocatedBytes')):total[i]+=phase[k]
            preparations.append((run['case'],calls,counts,phases))
    lines=['# '+a.title,'',
        'These are instrumented process totals: fixture reads, cold execution, warmups, all measured batches, preparations, reset and disposal are included. They are not per-query counts, native VM-step equivalents, allocator high-water marks or acceptance timings. Conditional instrumentation and argument evaluation are absent from ordinary Release IL. Gauge columns are maxima; all other counters accumulate.',
        '', '| Scenario | Numeric attempts / fallbacks / operations | Record decodes / fields | Decoded TEXT/BLOB bytes / deferred logical bytes | Cursor seeks / same-leaf set reuse |',
        '| --- | ---: | ---: | ---: | ---: |']
    for name,c,_ in rows:
        lines.append(f'| {name} | {cells(c,["NumericAttempts","NumericFallbacks","NumericOperations"])} | {cells(c,["RecordDecodes","DecodedFields"])} | {cells(c,["DecodedPayloadBytes","DeferredFieldBytes"])} | {cells(c,["CursorSeeks","SetLeafReuses"])} |')
    lines+=['','Decoded byte counts cover materialized TEXT/BLOB payloads; numeric decoding is represented by field counts. Deferred logical bytes count each metadata consumer; repeated length/typeof uses may count the same field again. Complete record header/payload-bound validation still occurs. Overflow payload acquisition is independent of avoiding materialization.']
    if any(name=='sort_top100' for name,_,_ in rows):
        lines += ['', '| Scenario | General projected rows / hash admissions | Sort admissions / comparisons / resident peak B |',
                  '| --- | ---: | ---: |']
        for name,c,_ in rows:
            lines.append(f'| {name} | {cells(c,["OwnedRows","HashAdmissions"])} | {cells(c,["SortAdmissions","SortComparisons","SortResidentPeak"])} |')
        lines += ['', 'OwnedRows counts the general query projection branch, not every row allocation. Bounded top-K uses its separate admission path; a zero OwnedRows counter does not imply zero owned sort outputs. Admissions include replacements across all executions; resident peak is a gauge, not a cumulative allocation count.']
    groups=[r for r in rows if r[0].startswith(('group-','sort-'))]
    if groups:
        lines+=['', '| Scenario | Hash input visits / admitted groups / cumulative state charge B | Key comparisons | Sort admissions / comparisons / resident peak B | Statement spill bytes including warmup |',
            '| --- | ---: | ---: | ---: | ---: |']
        for name,c,m in groups:
            lines.append(f'| {name} | {cells(c,["GroupInputs","GroupAdmissions","GroupStateBytes"])} | {c["KeyComparisons"]:,} | {cells(c,["SortAdmissions","SortComparisons","SortResidentPeak"])} | {m["workIncludingWarmup"]["spillBytes"]:,} |')
        lines+=['','Group counters describe the bounded hash path; ordered/sorted aggregation has no hash admissions. State charge is cumulative over executions, while sort resident peak is a gauge. Clean forced-spill cohorts retain actual spill bytes and resource policies separately.']
    rtrees=[r for r in rows if r[0].startswith('rtree-')]
    if rtrees:
        lines+=['', '| Scenario / input rows | Node bytes validated / coordinate reads / coordinate arrays | Node visits | Cache hits / evictions | Cache peak B / cumulative admissions B |',
            '| --- | ---: | ---: | ---: | ---: |']
        for name,c,m in rtrees:
            size=f'{m["rows"]:,}' if 'rows' in m else 'fixture-defined'
            lines.append(f'| {name} / {size} | {cells(c,["RtreeNodeBytes","RtreeCoordinateReads","RtreeCoordinateArrays"])} | {c["RtreeVisits"]:,} | {cells(c,["RtreeCacheHits","RtreeCacheEvictions"])} | {cells(c,["RtreeCachePeak","RtreeCacheAdmissions"])} |')
    lines+=['','## Write, JSON and FTS attribution','',
            '| Scenario | JSON parsed bytes / cache hits / copied buffer bytes | FK child entries | Pending posting bytes | FTS4 selected segments / estimated input bytes |',
            '| --- | ---: | ---: | ---: | ---: |']
    for name,c,_ in rows:
        copies=f'{c["JsonBufferCopiedBytes"]:,}' if 'JsonBufferCopiedBytes' in c else '—'
        lines.append(f'| {name} | {cells(c,["JsonParsedBytes","JsonCacheHits"])} / {copies} | {cells(c,["ForeignChildEntries"])} | {cells(c,["PendingPostingBytes"])} | {cells(c,["Fts4MergeSegments","Fts4MergeInputEstimate"])} |')
    lines += ['', 'JSON copied bytes count requested byte-buffer copies in the JSON builder (including capacity growth and header compaction), binary edits/patches/nodes, unescape compaction and aggregate output. They exclude scalar byte writes, encoding conversion, input ownership outside JSON and copies of member-reference structs. Same-buffer compaction requests are counted even when the runtime can elide them. This is a logical copy count, not measured memory-bus traffic; “—” means the older instrumented engine did not record it.']
    if any('SchemaTableParses' in c for _,c,_ in rows):
        lines += ['', '| Scenario | Synthetic schema-table parses / metadata-cache hits |', '| --- | ---: |']
        for name,c,_ in rows:
            lines.append(f'| {name} | {cells(c,["SchemaTableParses","SchemaTableCacheHits"])} |')
        lines += ['', 'The cached object contains the fixed sqlite_schema table definition, not enumeration results. The normal schema refresh still runs before lookup and invalidates this metadata owner.']
    fts=[r for r in rows if r[0].startswith('fts')]
    if fts:
        lines+=['','| Scenario | FTS doclist-index probes / same-leaf advances |','| --- | ---: |']
        for name,c,_ in fts:lines.append(f'| {name} | {cells(c,["FtsDoclistIndexProbes","FtsSameLeafAdvances"])} |')
    lines+=['','| Scenario | CHECK evaluations / owned keys | WAL frames / merge output bytes |','| --- | ---: | ---: |']
    for name,c,_ in rows:
        lines.append(f'| {name} | {cells(c,["ChecksEvaluated","OwnedKeys"])} | {cells(c,["WalFrames","MergeOutputBytes"])} |')
    lines+=['','## Preparation attribution','',
        'These are inclusive process totals over all preparation calls, including fixture SQL and nested preparations. They are not exclusive phase costs or per-operation allocation. The normal final reports retain clean fresh-prepare timings. Page-copy/undo and commit phases are measured separately in the pager profile.',
        '', '| Scenario | Preparations | Metadata rows / query-tree visits / access candidates |','| --- | ---: | ---: |']
    for name,calls,counts,phases in preparations:
        lines.append(f'| {name} | {calls:,} | {cells(counts,["metadata-row-arrays","prepare-query-tree-visits","access-candidates"])} |')
    lines+=['','| Scenario | Phase | Visits | Instrumented ms | Instrumented allocated B |','| --- | --- | ---: | ---: | ---: |']
    for name,calls,counts,phases in preparations:
        for phase,(visits,ms,allocated) in sorted(phases.items()):
            lines.append(f'| {name} | {phase} | {visits:,} | {ms:.3f} | {allocated:,} |')
    if any(name=='rtree-broad' and m.get('rows')==100000 for name,_,m in rows):
        lines+=['','The broad 100k fixture deliberately exceeds cache capacity. Cache peak charges resident cache owners under the unchanged decoded-node envelope; active cursor owners and the whole GC heap are separate.']
    lines+=['','Native cold VM steps remain in raw query reports and have a different scope.',
        '',f'[Hashed work manifest](../../benchmarks/results/{a.prefix}-manifest.json)','']
    if 'maintenanceEngine' in proof:
        lines += ['The full FTS maintenance family uses a second build of the same source with work counters only. Preparation instrumentation would retain each large setup SQL suffix in its aggregation dictionary and distort live heap/GC history. It is omitted for that profile; its work totals still include setup, and neither instrumented engine supplies acceptance timing.', '']
    output=ROOT/'docs/performance'/('performance-'+a.prefix+'.md');output.write_text('\n'.join(lines));print(output.relative_to(ROOT))

if __name__=='__main__':main()
