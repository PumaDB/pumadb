#!/usr/bin/env python3
"""Validate and report M17 RTREE, callback and streamed maintenance work."""
import argparse
import hashlib
import json
import statistics
from pathlib import Path

ROOT=Path(__file__).resolve().parents[1]
def sha(path):return hashlib.sha256(path.read_bytes()).hexdigest()
def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--prefix',required=True)
    args=parser.parse_args()
    manifest=ROOT/'benchmarks/results'/(args.prefix+'-manifest.json')
    proof=json.loads(manifest.read_text())
    assert proof['kind']=='m17-late-instrumented-work' and len(proof['runs'])==28 and proof.get('completedUtc')
    rows=[];phases=[]
    for run in proof['runs']:
        for name,digest in run['reports'].items():assert sha(ROOT/name)==digest,name
        path=next(name for name in run['reports'] if name.endswith('-work.json'))
        counters=json.loads((ROOT/path).read_text())['counters']
        counters['RtreeCoordinateBytes']=4*counters['RtreeCoordinateReads']
        rows.append(dict(case=run['case'],counters=counters))
        phase_path=next((name for name in run['reports'] if name.endswith('-phases.jsonl')),None)
        if phase_path:
            groups={}
            for sample in (json.loads(line) for line in (ROOT/phase_path).read_text().splitlines()):
                key=tuple(sample[k] for k in ('sourcePageSize','destinationPageSize','durability','fullFileSync'))
                groups.setdefault(key,[]).append(sample)
            for key,samples in groups.items():
                assert len(samples)==10,(run['case'],key,len(samples))
                measured=samples[3:]
                phases.append(dict(case=run['case'],contract=key,report=phase_path,
                    warmups=3,samples=measured,medianConversionMs=statistics.median(r['conversionMs'] for r in measured),
                    medianAllocatedBytes=statistics.median(r['conversionAllocatedBytes'] for r in measured)))
    lines=['# M17.9–M17.11 work attribution','',
        'These are instrumented process totals, including fixture setup, preparation, warmups, execution and disposal. They are not per-query counts or acceptance timings. Native callback order/count is checked separately by differential tests. An absent older counter is unavailable, not evidence of zero work.',
        'Conditional calls and their arguments are removed from ordinary Release builds. All raw counters and hashes remain in the manifest and JSON summary.','']
    groups=[
        ('RTREE','rtree-',[
            ('Node visits / validated bytes',['RtreeVisits','RtreeNodeBytes']),
            ('Coordinate loads / bytes / decoded arrays',['RtreeCoordinateReads','RtreeCoordinateBytes','RtreeCoordinateArrays']),
            ('Shadow reads / writes',['RtreeShadowReads','RtreeShadowWrites']),
            ('Published nodes / bytes / encoded cell bytes',['RtreePublishedNodes','RtreePublishedBytes','RtreeEncodedCellBytes']),
            ('Publication slots inspected',['RtreePublicationSlots']),
            ('Unchanged recomputed bounds / cursor reuses',['RtreeUnchangedBounds','RtreeCursorReuses']),
            ('Choose cells / splits / reinserted cells',['RtreeChooseCells','RtreeSplits','RtreeReinsertedCells']),
            ('Cache peak bytes',['RtreeCachePeak'])]),
        ('Callbacks and collations','api-',[
            ('Aggregate steps / inverses',['AggregateSteps','AggregateInverses']),
            ('Direct / copied argument values',['DirectAggregateArguments','CopiedAggregateArguments']),
            ('Custom comparisons / transcoded bytes',['CustomCollationComparisons','CustomCollationConvertedBytes']),
            ('Sort comparisons / admissions',['SortComparisons','SortAdmissions'])]),
        ('Maintenance',('maintenance-','index-maintenance'),[
            ('Copied backup pages',['BackupCopiedPages']),
            ('Index records / payload bytes',['IndexTransferRecords','IndexTransferRecordBytes']),
            ('Source pages / overflow bytes',['IndexTransferSourcePages','IndexTransferOverflowBytes']),
            ('Promotions',['IndexTransferPromotions']),
            ('Destination buffer / scratch peak bytes',['IndexTransferBufferPeak','IndexTransferScratchPeak']),
            ('Source ancestor page-byte bound',['IndexTransferAncestorBytesPeak']),
            ('Ownership set peak entries',['IndexTransferOwnershipPeak'])])]
    for title,prefix,columns in groups:
        lines+=['## '+title,'','| Scenario | '+' | '.join(c[0] for c in columns)+' |',
            '| --- | '+' | '.join('---:' for _ in columns)+' |']
        for row in rows:
            if row['case'].startswith(prefix):
                values=[' / '.join(f'{row["counters"][key]:,}' if key in row['counters'] else 'unavailable' for key in keys) for _,keys in columns]
                lines+=['| '+row['case']+' | '+' | '.join(values)+' |']
        lines+=['']
    lines+=['Cache and buffer peaks are gauges; other counters accumulate across the process. Coordinate bytes are four times the count of packed 32-bit loads, including validation, decoding and filtering; repeated loads count again. They are not distinct bytes or disk I/O. The destination-buffer gauge excludes source ancestor nodes, object headers and the ownership set. The ancestor-page bound is maximum traversal depth times source page size; it excludes parsed cell descriptors and may conservatively include a no-longer-live ancestor at its final child. Scratch is the largest pooled overflow-record array, not total allocation. The ownership set scales with visited pages; bounded record retention does not imply constant total memory. The rich maintenance process contains all 18 durability/page-size cases.','']
    if phases:
        lines+=['## Exclusive final backup conversion','',
            'This isolated build times only final B-tree CopyTo, excluding remaining page copies, schema-cookie publication, commit and probe file output. Work instrumentation is enabled, so these are attribution timings, not clean acceptance ratios. Three warmups are retained but excluded from the seven-sample medians. Native backup adopts its source geometry and has no equivalent logical conversion phase. Clean first/last Step and complete timings are in the maintenance report.','',
            '| Profile / source → destination / mode / fullfsync | Conversion median, ms | Conversion allocation, B |',
            '| --- | ---: | ---: |']
        for row in phases:
            source,destination,mode,full=row['contract']
            lines.append(f'| {row["case"]} / {source} → {destination} / {mode} / {full} | {row["medianConversionMs"]:.4f} | {row["medianAllocatedBytes"]:,.0f} |')
        lines+=['']
    output=ROOT/'benchmarks/results'/(args.prefix+'-summary.json')
    output.write_text(json.dumps(dict(kind='m17-late-work-summary',manifest=str(manifest.relative_to(ROOT)),
        manifestSha256=sha(manifest),profiles=len(rows),measurements=rows,conversionPhases=phases),indent=2)+'\n')
    (ROOT/'docs/performance'/('performance-'+args.prefix+'.md')).write_text('\n'.join(lines))
    print(output.relative_to(ROOT))

if __name__=='__main__':main()
