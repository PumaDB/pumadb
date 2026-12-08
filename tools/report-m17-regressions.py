#!/usr/bin/env python3
"""Retain M17 C12 risk dispositions, complete-family flags and rejected sources."""
import hashlib
import json
from pathlib import Path

ROOT=Path(__file__).resolve().parents[1]

def sha(path):return hashlib.sha256((ROOT/path).read_bytes()).hexdigest()
def read(path):return json.loads((ROOT/path).read_text())

def main():
    evidence={};flags=[]
    cohorts=['m17-c12-qualification','m17-c12-regression-repeat',
        'm17-c12-preparation-repeat-untiered','m17-c12-preparation-repeat-default',
        'm17-c12-inherited-fts-images','m17-c12-inherited-fts-images-default',
        'm17-c12-inherited-original-default','m17-c12-inherited-long-history',
        'm17-c12-pipeline-ablation-untiered','m17-c12-pipeline-ablation-default',
        'm17-c15-gate','m17-c15-local-default','m17-c16-local-untiered','m17-c16-local-default']
    for prefix in cohorts:
        path='benchmarks/results/'+prefix+'-summary.json';data=read(path);evidence[path]=sha(path)
        for row in data['measurements']:
            if any(row.get(k) for k in ('managedRegressionBothPairs','slowdownRegressionBothPairs','prepareRegressionBothPairs')):
                flags.append(dict(cohort=prefix,scenario=row.get('scenario') or row['identity'],
                    **{k:row.get(k) for k in ('slowdown','managedChangePercent','prepareChangePercent',
                        'managedRegressionBothPairs','slowdownRegressionBothPairs','prepareRegressionBothPairs')}))
    risks=[
        dict(id='late-unicode-preparation',owner='M17.1/M17.3',status='open',finding=
            'Original and complete-family repeats retain managed increases. C12 has four of seven Gen0 samples versus three in the original control. C16 removes the eight-byte scope growth without restoring the old median; per-operation allocation alone does not explain the batch history.'),
        dict(id='correlated-execution-history',owner='M17.1/M17.5',status='open',finding=
            'The later complete 126-case repeat is +23.4/+24.0%. Both frozen C10 and C12 have produced approximately 0.65 and 0.82 ms batches. Allocation is unchanged. No causal explanation or waiver is established.'),
        dict(id='managed-reverse-fts-history',owner='M17.1/M17.6',status='not-reproduced-in-shared-image-follow-up',finding=
            'Inherited +21–24% retained. Full 52-case shared-image comparisons in both runtimes do not reproduce it; reverse VFS counts are unchanged. Both writers and no-index controls remain. This does not prove a universal runtime cause.'),
        dict(id='cluster-materialization-default',owner='M17.1/M17.5',status='open',finding=
            'Original/default/long histories and codegen retained. Single-file pipeline ablation does not consistently recover performance and regresses untiered composite/derived controls; rejected.'),
        dict(id='cold-fts-default-phrase',owner='M17.1/M17.6',status='open',finding=
            'Complete phrase improves versus C24 but remains above target. Cold NEAR/AND/OR ratio flags and default histories remain independent controls.'),
        dict(id='original-rare-and-merge',owner='M17.6/M17.8',status='not-repeated-in-complete-family-follow-up',finding=
            'Original rare-small and step-none managed flags retained; neither flags in both pairs of the 187-case repeat. New descending/deleted and integer-affinity flags remain separate.'),
        dict(id='shared-preparation-numeric-gate',owner='M17.2',status='open',finding=
            '22 of 57 initial prepare targets pass original clean <2x ratios; 35 remain. Default and regression gates also remain required. No complete numerical closure is claimed.')]
    pilots=[]
    for name,archive,source,key,decision in [
        ('C13','m17-c13','m17-traversal-pilots/C13.QueryExpressions.cs','Api/Database.QueryExpressions.cs',
         'Rejected: default preparation regressions outweigh small untiered savings.'),
        ('C14','m17-c14','m17-traversal-pilots/C14.QueryExpressions.cs','Api/Database.QueryExpressions.cs',
         'Rejected: optimizing only the replacement walker does not qualify full default families.'),
        ('C15','m17-c15-plan-facts/archive','m17-c15-plan-facts/SqlProgram.cs','Vm/SqlProgram.cs',
         'Rejected: no complete allocation saving or consistent timing gain; correctness not qualified.'),
        ('C16','m17-c16','m17-c16/SqlNameScope.cs','Sql/SqlNameScope.cs',
         'Rejected despite passing correctness: scope saving does not recover tail timing; default family regressions.')]:
        path='artifacts/performance/'+archive+'/provenance.json';proof=read(path)
        source='artifacts/performance/'+source;digest=sha(source)
        assert digest==proof['sourceFiles']['src/PumaDB/'+key],name
        evidence[path]=sha(path);evidence[source]=digest
        pilots.append(dict(checkpoint=name,engineSha256=proof['engineSha256'],source=source,sourceSha256=digest,decision=decision))
    output=ROOT/'benchmarks/results/m17-c12-regression-dispositions.json';assert not output.exists()
    output.write_text(json.dumps(dict(kind='m17-regression-dispositions',
        productionEngine=read('artifacts/performance/m17-c12/provenance.json')['engineSha256'],
        rule='Retain original observations. Follow-ups/pilots do not replace acceptance or expand the 448. Unresolved causes are not waivers.',
        evidence=evidence,risks=risks,rejectedPilots=pilots,recordedFlags=flags),indent=2)+'\n')
    print(len(flags),'recorded flags;',len(risks),'risk dispositions;',len(pilots),'verified rejected sources')

if __name__=='__main__':main()
