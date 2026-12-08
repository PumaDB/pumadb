#!/usr/bin/env python3
"""Preserve all M21.4/5 flags/lost passes and verify final source/test evidence."""
import hashlib
import json
from pathlib import Path
import xml.etree.ElementTree as ET

ROOT=Path(__file__).resolve().parents[1]
INPUTS={}
DISK_MINIMA=[]
def sha(path):return hashlib.sha256(path.read_bytes()).hexdigest()
def collect_disk_samples(value):
    if isinstance(value,dict):
        if 'minimumDiskFreeFraction' in value:DISK_MINIMA.append(value['minimumDiskFreeFraction'])
        for child in value.values():collect_disk_samples(child)
    elif isinstance(value,list):
        for child in value:collect_disk_samples(child)
def read(name):
    path=ROOT/'benchmarks/results'/name
    INPUTS[str(path.relative_to(ROOT))]=sha(path)
    value=json.loads(path.read_text())
    collect_disk_samples(value)
    return value
def flag(row):return min(row['managedChangePercent'])>5 or min(row['slowdownChangePercent'])>5
def key(row):return row['family'],row['scenario']
def small(row):return {k:row[k] for k in ['family','scenario','baselineSlowdown','slowdown','managedChangePercent','slowdownChangePercent']}


def main():
    original=read('m21-ej-full-summary.json')
    repeat=read('m21-ej-review-summary.json')
    confirm=read('m21-ej-codec-confirm-summary.json')
    assert original['scenarios']==448 and not original['unavailable']
    assert len({key(r) for r in original['measurements']})==448
    for threshold in [1.0,1.2,1.6,2.0,5.0]:
        label=f'below{threshold}x'
        assert original['thresholdCounts'][label]==sum(max(r['slowdown'])<threshold for r in original['measurements'])
        assert original['baselineThresholdCounts'][label]==sum(max(r['baselineSlowdown'])<threshold for r in original['measurements'])
    for summary in [original,repeat,confirm]:
        manifest=ROOT/summary['manifest']
        assert sha(manifest)==summary['manifestSha256']
        INPUTS[str(manifest.relative_to(ROOT))]=sha(manifest)
        for run in json.loads(manifest.read_text())['runs']:
            for raw in run['reports']:assert sha(ROOT/raw['path'])==raw['sha256'],raw['path']
    follow={key(r):r for r in repeat['measurements']}
    codec={key(r):r for r in confirm['measurements']}
    isolated={}
    for name in ['m21-ej-transfer-isolated','m21-ej-lookup-isolated']:
        data=read(name+'-review.json')
        assert not any(r['repeated5PercentFlag'] for r in data['rows'])
        for r in data['rows']:isolated[r['scenario']]={'receipt':name+'-review.json','row':r}
    flags=[]
    for row in original['measurements']:
        if not flag(row):continue
        next_row=follow[key(row)]
        detail=isolated.get(row['scenario'])
        reason=('Original-family repeated flag did not reproduce in the unchanged-workload repeat.' if not flag(next_row) else
                'Retained family-history/denominator flag; isolated unchanged-workload follow-up has no repeated flag. No primary count is replaced.')
        if flag(next_row):assert detail,row['scenario']
        flags.append(dict(primary=small(row),repeat=small(next_row),isolated=detail,disposition=reason))
    losses=[];gains=[]
    for threshold in [1,1.2,1.6,2,5]:
        for row in original['measurements']:
            if max(row['baselineSlowdown'])<threshold<=max(row['slowdown']):
                losses.append(dict(threshold=threshold,primary=small(row),repeat=small(follow[key(row)]),
                    disposition='Retained in primary counts; follow-up is explanatory, not a restored threshold pass.'))
            if max(row['slowdown'])<threshold<=max(row['baselineSlowdown']):
                gains.append(dict(threshold=threshold,primary=small(row),
                    disposition='Observed threshold crossing; native denominator and unrelated variability can contribute.'))
    late=[]
    for row in repeat['measurements']:
        if not flag(row):continue
        if row['family'].startswith('m1-'):
            reason='Pure codec/affinity path: Core/Values/Storage implementation is unchanged and no modified row/JSON path executes. Native denominator and microtiming flags are preserved; separate codec confirmation is included.'
            detail=small(codec[key(row)])
        elif row['scenario'] in isolated:
            reason='Isolated original case no longer has a repeated time/ratio flag.';detail=isolated[row['scenario']]
        else:
            reason='No repeated >5% managed-time increase: native denominator contributes to the ratio flag. Primary observation and common controls retained.'
            assert min(row['managedChangePercent'])<=5,key(row)
            detail=None
        late.append(dict(row=small(row),followup=detail,disposition=reason))
    controls={}
    fts=read('m21-ej-fts-default-repeat-review.json')
    assert not any(r['repeated5PercentFlag'] for r in fts['rows'])
    read('m21-ej-fts-default-identical-review.json')
    for runtime in ['untiered','default']:
        engine=read('m21-ej-common-'+runtime+'-review.json')
        provider=read('m21-ej-provider-'+runtime+'-manifest.json')
        assert len(engine['rows'])==28 and len(provider['rows'])==13
        assert not any(r['repeated5PercentFlag'] for r in provider['rows'])
        initial=[r for r in engine['rows'] if r['repeated5PercentFlag']]
        if runtime=='untiered':assert not initial
        else:assert {r['scenario'] for r in initial}=={
            'fts4 / update-changing / memory / one batch transaction','fts5 / update-changing / memory / one batch transaction'}
        controls[runtime]=dict(engineScenarios=28,providerScenarios=13,initialEngineFlags=initial,
            providerFlags=[],followup='m21-ej-fts-default-repeat-review.json' if initial else None,
            disposition='No established causal basic read/write regression; initial default FTS flags and contradictory/identical controls remain explicit.')
    cold=[]
    for path in sorted((ROOT/'benchmarks/results').glob('m21-ej-cold-*-manifest.json')):
        data=read(path.name)
        assert all(min(r['managedChangePercent'])<=5 for r in data['comparisons'].values())
        cold.append(dict(receipt=path.name,comparisons=data['comparisons']))
    assert len(cold)==10
    for name in ['m21-ej-lifecycle-untiered-summary.json','m21-ej-lifecycle-default-summary.json',
                 'm21-ej-lifecycle-untiered-cold-summary.json','m21-ej-lifecycle-default-cold-summary.json',
                 'm21-ej-json-untiered-manifest.json','m21-ej-json-default-manifest.json',
                 'm21-ej-json-default-identical-manifest.json','m21-ej-json-unique-default-long-manifest.json',
                 'm21-ej-sort-untiered-manifest.json','m21-ej-owners-untiered-manifest.json',
                 'm21-ej-cache-pressure-manifest.json','m21-ej-companion-source-provenance.json']:
        read(name)
    steady=read('m21-ej-json-unique-default-steady-manifest.json')['comparisons']
    changes=[]
    for r in steady:
        if r['role']=='current':
            before=next(x for x in steady if x['role']=='baseline' and x['repeat']==r['repeat'])
            changes.append(100*(r['managedMs']/before['managedMs']-1))
    assert max(changes)<5
    archive=ROOT/'artifacts/performance/m21-execution-json-final'
    proof=json.loads((archive/'provenance.json').read_text())
    baseline_proof=json.loads((ROOT/'artifacts/performance/m21-prepare-p3/provenance.json').read_text())
    unchanged_primitives={file:digest for file,digest in proof['sourceFiles'].items()
        if file.startswith(('src/PumaDB/Core/','src/PumaDB/Values/','src/PumaDB/Storage/'))}
    assert unchanged_primitives
    for file,digest in unchanged_primitives.items():assert baseline_proof['sourceFiles'][file]==digest,file
    for file,digest in proof['sourceFiles'].items():assert sha(ROOT/file)==digest,file
    for file,digest in proof['nativeFiles'].items():assert sha(ROOT/file)==digest,file
    assert sha(ROOT/'src/PumaDB/bin/Release/net10.0/PumaDB.dll')==proof['engineSha256']
    tests=[];ns={'t':'http://microsoft.com/schemas/VisualStudio/TeamTest/2010'}
    folder=ROOT/'artifacts/test-results/m21-execution-json'
    for label,trx,project,config in [
        ('engine-release','m21-ej-release.trx','PumaDB.Tests','Release'),
        ('affected-debug','m21-ej-debug.trx','PumaDB.Tests','Debug'),
        ('sqlite-fast-parity','m21-ej-parity.trx','PumaDB.SqliteParityTests','Release'),
        ('provider-final','m21-ej-provider-final.trx','PumaDB.Data.Sqlite.Tests','Release')]:
        path=folder/trx;root=ET.parse(path).getroot();counters=root.find('.//t:Counters',ns).attrib
        assert int(counters['failed'])==0,label
        output=ROOT/'tests'/project/'bin'/config/'net10.0'
        engine=sha(output/'PumaDB.dll')
        if config=='Release':assert engine==proof['engineSha256']
        record=dict(label=label,path=str(path.relative_to(ROOT)),sha256=sha(path),counters=counters,
            engineSha256=engine,testAssemblySha256=sha(output/(project+'.dll')),
            notPassed=[dict(name=r.attrib['testName'],outcome=r.attrib['outcome'])
                for r in root.findall('.//t:UnitTestResult',ns) if r.attrib['outcome']!='Passed'])
        tests.append(record)
    references=ROOT/'tests/PumaDB.Data.Sqlite.Tests/Reference/engine-changes-m20-features.json'
    assert DISK_MINIMA and min(DISK_MINIMA)>=0.2
    report=dict(kind='m21-execution-json-qualification',sourceEngineSha256=proof['engineSha256'],
        sourceFiles=proof['sourceFiles'],sourceProvenanceSha256=sha(archive/'provenance.json'),
        baselineCounts=original['baselineThresholdCounts'],currentCounts=original['thresholdCounts'],
        primaryFlags=flags,gainedPasses=gains,lostPasses=losses,followupFlags=late,codecConfirmationFlags=[small(r) for r in confirm['measurements'] if flag(r)],
        unchangedPrimitiveSourceFiles=unchanged_primitives,
        controls=controls,isolatedCold=cold,longJsonSteadyChangePercent=changes,tests=tests,
        providerReviewLedgerSha256=sha(references),inputReceipts=INPUTS,
        remainingGoals=dict(below1_2=241-original['thresholdCounts']['below1.2x'],below1_6=361-original['thresholdCounts']['below1.6x']),
        minimumRecordedDiskFreePercent=100*min(DISK_MINIMA),
        diskSampling='Minimum of periodic free-space observations recorded in the companion manifests; not an exact continuous filesystem minimum.',
        limits='macOS only; final three-platform confirmation belongs to M21 completion. Query/cache byte charges are accounting models, not process caps. Peak samplers are periodic; live snapshots may exceed sampled peaks. Histories/default runtime and larger-memory companions never replace the original 448 counts.')
    destination=ROOT/'benchmarks/results/m21-execution-json-qualification.json'
    destination.write_text(json.dumps(report,indent=2)+'\n')
    lines=['# M21.4–M21.5 regression and threshold review','',
        'Every original flag and lost pass remains in the primary 448-case result. Follow-ups explain variability; they do not replace counts. See the [verified receipt](../../benchmarks/results/m21-execution-json-qualification.json) for raw times, ratios, all later flags, cold controls and test hashes.','',
        '| Original repeated flag | Primary managed-time change | Original-order repeat | Disposition |','| --- | --- | --- | --- |']
    fmt=lambda values:' / '.join(f'{v:+.1f}%' for v in values)
    for row in flags:
        lines.append('| '+row['primary']['family']+' / '+row['primary']['scenario']+' | '+fmt(row['primary']['managedChangePercent'])+' | '+fmt(row['repeat']['managedChangePercent'])+' | '+row['disposition']+' |')
    lines+=['','| Lost threshold | Identity | Primary before → after (two ratios) |','| --- | --- | --- |']
    ratio=lambda vs:' / '.join(f'{v:.4f}×' for v in vs)
    for item in losses:
        row=item['primary']
        lines.append(f"| <{item['threshold']}× | {row['family']} / {row['scenario']} | {ratio(row['baselineSlowdown'])} → {ratio(row['slowdown'])} |")
    lines+=['','| Gained threshold | Identity | Primary before → after (two ratios) |','| --- | --- | --- |']
    for item in gains:
        row=item['primary']
        lines.append(f"| <{item['threshold']}× | {row['family']} / {row['scenario']} | {ratio(row['baselineSlowdown'])} → {ratio(row['slowdown'])} |")
    lines+=['','The later codec flags are retained in the receipt. Their primitive paths execute no modified row/JSON code; their Core/Values/Storage sources are byte-identical. Several flags move to different identities on confirmation. No codec gain or loss is attributed to this implementation. Default window/FTS and long JSON histories, including same-binary outliers, are discussed in the [implementation report](performance-m21-execution-json.md).','']
    (ROOT/'docs/performance/performance-m21-execution-json-review.md').write_text('\n'.join(lines))
    print(json.dumps(dict(counts=report['currentCounts'],primaryFlags=len(flags),lostPasses=len(losses),
        tests=[(x['label'],x['counters']['passed']) for x in tests]),indent=2))

if __name__=='__main__':main()
