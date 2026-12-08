#!/usr/bin/env python3
"""Keep the full M21.2 sweep, its flags and every lost pass beside follow-ups."""
import hashlib
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
inputs = {}


def read(name):
    path = ROOT/'benchmarks/results'/name
    inputs[str(path.relative_to(ROOT))] = hashlib.sha256(path.read_bytes()).hexdigest()
    return json.loads(path.read_text())


def identity(row): return row['family'], json.dumps(row['identity'], sort_keys=True)


def main():
    original = read('m21-p3-full-summary.json')
    repeat = read('m21-p3-confirm-summary.json')
    flags = read('m21-p3-full-review.json')
    followup = read('m21-p3-confirm-review.json')
    repeated = {tuple(r['identity']):r for r in followup['rows']}
    history = {identity(r):r for r in repeat['measurements']}
    primary_flags = []
    for row in flags['rows']:
        if not row['repeated5PercentFlag']: continue
        after = repeated[tuple(row['identity'])]
        primary_flags.append(dict(primary=row, followup=after,
            disposition='Did not reproduce at the repeated 5% time/ratio gate in the original-workload follow-up. Original result retained.'))
        assert not after['repeated5PercentFlag'], row['scenario']
    lost = []
    for threshold in (1,1.2,1.6,2,5):
        for row in original['measurements']:
            if max(row['baselineSlowdown']) < threshold <= max(row['slowdown']):
                follow = history[identity(row)]
                lost.append(dict(threshold=threshold, primary=row, followup=follow,
                    disposition='Threshold sensitivity retained in the primary counts; follow-up is explanatory only. No repeated 5% flag for this identity in the follow-up.'))
    late_reasons = {
        'packed_record_header_encode':'Managed time -2.2/+4.3%; native denominator fell. Codec source unchanged; absent from primary flags.',
        'declared_affinity_varchar':'Managed time +0.07/+0.12%; native denominator explains +33.4/+13.6% ratios. No preparation code executes here.',
        'declared_affinity_numeric':'Managed time -0.1/+12.2% does not repeat; native denominator contributes to both ratio flags. Codec source unchanged.',
        'database_shared_owner_churn':'Managed +2.8/+5.7%; native denominator contributes to +10.4/+5.4% ratios. VFS code unchanged, primary has no flag.',
        'detail-none':'Managed +5.9/+11.3%, ratios -0.3/+4.8%; native time rose too. Earlier P3 target/full histories do not flag this case; timed allocation unchanged.',
        'common-limit-rowid':'Managed +5.5/+3.0%, ratios +9.2/+10.4%; native denominator also fell. Earlier P3 target/full histories do not flag this case; timed allocation unchanged.',
    }
    late = [dict(measurement=r, disposition=late_reasons[r['scenario']]) for r in followup['rows'] if r['repeated5PercentFlag']]
    controls = {}
    for runtime in ('untiered','default'):
        common = read(f'm21-p3-common-{runtime}-review.json')
        provider = read(f'm21-p3-provider-{runtime}-manifest.json')
        assert len(common['rows'])==28 and len(provider['rows'])==13
        assert not any(r['repeated5PercentFlag'] for r in common['rows']+provider['rows'])
        controls[runtime] = dict(commonScenarios=28, providerScenarios=13, repeatedFlags=0)
    cold = []
    for path in sorted((ROOT/'benchmarks/results').glob('m21-p3-cold-*-manifest.json')):
        record=read(path.name)
        assert all(min(c['managedChangePercent'])<=5 for c in record['comparisons'].values())
        cold.append(dict(manifest=str(path.relative_to(ROOT)), comparisons=record['comparisons']))
    assert len(cold)==12
    ablations=[]
    for prefix in ('m21-p3-lookup-isolated','m21-p3-lookup-identical','m21-ablation-baseline-rebuilt-lookup',
                   'm21-ablation-binding-only-lookup','m21-ablation-catalog-only-lookup','m21-binding-removal-lookup'):
        ablations.append(read(prefix+'-review.json'))
    result=dict(kind='m21-preparation-regression-review',inputs=inputs,
        engineSha256=original['currentEngineSha256'],primaryScenarioCount=448,
        primaryThresholdCounts=original['thresholdCounts'],baselineThresholdCounts=original['baselineThresholdCounts'],
        primaryFlags=primary_flags,lostThresholds=lost,followupFlags=late,controls=controls,
        coldFollowups=cold,ftsAblations=ablations,
        decision='Retain P3. No established causal loss on protected operations. Keep all unfavorable primary and follow-up results; do not substitute companion counts into the original 448. Tiny FTS cold timings remain variable across identical/rebuilt/ablated engines, with no consistent direction following binding reuse.')
    path=ROOT/'benchmarks/results/m21-preparation-regression-review.json'
    assert not path.exists(),path
    path.write_text(json.dumps(result,indent=2)+'\n')
    print(json.dumps(dict(primaryFlags=len(primary_flags),lostThresholds=len(lost),lateFlags=len(late),coldFollowups=len(cold))))


if __name__=='__main__': main()
