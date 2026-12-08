#!/usr/bin/env python3
"""Publish the reviewed M17 C21 flags, cold costs and rejected source pilots."""
import argparse
import importlib.util
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location('evidence', ROOT/'tools/report-m16-execution-evidence.py')
evidence_tool = importlib.util.module_from_spec(spec); spec.loader.exec_module(evidence_tool)
read, sha = evidence_tool.read, evidence_tool.sha
FLAG_KEYS = ('managedRegressionBothPairs', 'slowdownRegressionBothPairs', 'prepareRegressionBothPairs')


def label(row):
    if 'scenario' in row:
        return (row.get('family', '')+' / '+row['scenario']).strip(' /')
    if 'workload' in row:
        return row['workload']+' / '+row.get('phase', '')
    return ' / '.join(str(v) for v in row['identity'].values() if v is not None)


def pair(values): return ' / '.join('—' if v is None else f'{v:.1f}' for v in values)


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('--prefix', required=True)
    p.add_argument('--followup', nargs='*', default=[])
    a = p.parse_args()
    assert a.prefix == 'm17-mid-c21', 'Review the narrative dispositions before applying this report to a different candidate.'
    results, docs = ROOT/'benchmarks/results', ROOT/'docs/performance'
    proof_path = ROOT/'artifacts/performance'/a.prefix/'provenance.json'
    proof = read(proof_path)
    evidence, flags, populations, cold = {str(proof_path.relative_to(ROOT)): sha(proof_path)}, [], [], []
    cohorts = list(evidence_tool.COHORTS)+['front', 'front-default', 'writes', 'fts4',
        'anchor', 'default-families', 'lifecycle-untiered', 'lifecycle-default']
    for prefix in [a.prefix+'-'+s for s in cohorts]+a.followup:
        file = results/(prefix+'-summary.json'); data = read(file)
        manifest_path = ROOT/data['manifest']; manifest = read(manifest_path)
        assert sha(manifest_path) == data['manifestSha256'] and manifest.get('completedUtc'), file
        actual = manifest['provenance']['current']['engineSha256'] if 'provenance' in manifest else manifest['files']['candidate']['PumaDB.dll']
        assert actual == proof['engineSha256'], prefix
        evidence[str(file.relative_to(ROOT))] = sha(file)
        count = 0
        for row in data['measurements']:
            if not any(row.get(k) for k in FLAG_KEYS): continue
            count += 1
            flags.append(dict(cohort=prefix, scenario=label(row),
                **{k:row.get(k) for k in ('slowdown', 'baselineSlowdown', 'managedChangePercent',
                    'slowdownChangePercent', 'prepareChangePercent', *FLAG_KEYS)}))
        populations.append(dict(cohort=prefix, cases=len(data['measurements']), flaggedCases=count))
    source_flags = []
    for suffix in ('source', 'source-default'):
        file = results/(a.prefix+'-'+suffix+'-summary.json'); data = read(file)
        evidence[str(file.relative_to(ROOT))] = sha(file)
        source_flags += [dict(runtime=data['runtime'], scenario=label(r), managedChangePercent=r['managedChangePercent'])
                        for r in data['measurements'] if min(r['managedChangePercent']) > 10]
    for runtime in ('untiered', 'default'):
        file = results/(a.prefix+'-lifecycle-'+runtime+'-cold-summary.json'); data = read(file)
        evidence[str(file.relative_to(ROOT))] = sha(file)
        cold += [dict(runtime=runtime, family=r['family'], workload=r['workload'],
            managedChangePercent=r['coldManagedChangePercent'], baseline=r['baselineCold'], current=r['currentCold'])
            for r in data['measurements'] if min(r['coldManagedChangePercent']) > 10]
    target_path = results/(a.prefix+'-execution-summary.json'); targets = read(target_path)
    evidence[str(target_path.relative_to(ROOT))] = sha(target_path)
    risks = [dict(id='assigned-'+owner, owner=owner,
        status='numerical-gate-passed' if counts['passed']==counts['total'] else 'open',
        finding=f"{counts['passed']} of {counts['total']} assigned original controls pass both complete candidate histories. Default, cold and regression obligations remain separate.")
        for owner,counts in targets['targetStates'].items()]
    risks += [
        dict(id='fts-control-follow-ups', owner='M17.1/M17.6/M17.8', status='original-flags-retained', finding=
            'The full 49-case immediate-C12 lookup repeat has no repeated flags. The 52-case shared-image untiered follow-up also has none; default retains two ratio-only flags (FTS4 token lookup and native-written reverse). Native-written seek and warm AND managed increases do not repeat on the shared images. These follow-ups do not replace the original descending lookup, cold-limit, crisis-merge or default observations.'),
        dict(id='default-general-reads', owner='M17.1/M17.5', status='open', finding=
            'The full 74-case comparison against immediate C12 repeats mixed DISTINCT/block costs. It also retains BETWEEN, materialization and preparation flags. Lower untiered timings do not resolve these default-runtime regressions.'),
        dict(id='default-rtree', owner='M17.1/M17.9', status='not-repeated-in-immediate-anchor-follow-up', finding=
            'The fixed-reference default 70-case population records broad RTREE at 2.770/2.930x. The unchanged candidate measures 1.113/1.112x in the complete immediate-C12 follow-up, whose 70 cases have no repeated flags. This demonstrates substantial history dependence but does not establish the CPU cause or erase the original observation.'),
        dict(id='default-json-functions', owner='M17.1/M17.4', status='open', finding=
            'The final 228-case default family retains JSON text extraction (+83.7/+131.8%), JSONB extraction (+19.4/+51.6%), operators and binary edits, plus RTREE point and an aggregate-covering ratio flag. The default lifecycle also retains binary extraction/edits and percentile preparation flags. Shared generated-code/tier differences remain attribution targets, not proven causes. Prepared builtin dispatch pilots were rejected rather than used to cover these flags.'),
        dict(id='default-runtime-history', owner='M17.1/M17.4/M17.5', status='open', finding=
            'Default and first-use results are separate histories, retained in full. Generated-code diagnostics show differing tier/profile histories but do not establish a causal explanation or waive time regressions. Rejected dispatch pilots are absent from the production engine.'),
        dict(id='unrelated-controls', owner='M17.1/M17.6/M17.8/M17.11/M17.13', status='investigation-required', finding=
            'Every repeated >10% time, ratio or prepare flag is retained below. A ratio-only flag is distinguished from managed elapsed time; unchanged code is not proof of noise. Shared-image FTS follow-ups cannot replace original rows.'),
        dict(id='source-ownership', owner='M17.3', status='open' if source_flags else 'no-repeated-managed-flag-in-supplement', finding=
            'Twelve complete ownership/consumption scenarios per runtime retain first-use, changing, alternating, oversized and batch inputs, allocations and GC. Cache capacity is 64 KiB per connection; public full SQL is eagerly decoded on misses. Native SQL retention has a narrower contract, so supplemental ratios do not replace the original eight gates.'),
        dict(id='cold-execution', owner='M17.3/M17.4/M17.5', status='recorded-tradeoff', finding=
            'Cold observations are first complete executions in existing family order after preparation and plan extraction. Two process observations are not a steady-state confidence interval. All >10% increases in both observations remain listed; throughput gains do not erase them.')]
    pilots = []
    for name, directory, decision in [
        ('c12', 'rejected-batch-source', 'Rejected batch/window ownership: full-suite FTS update regressions and GC effects; batch-only ablation restores the controls.'),
        ('c14', 'rejected-join-source', 'Rejected second join executor: insufficient complete-query improvement to justify the extra path.'),
        ('c17', 'rejected-dispatch-source', 'Rejected shared prepared builtin dispatch: substantial default-family regressions despite untiered gains.'),
        ('c18', 'rejected-dispatch-source', 'Rejected isolated builtin dispatch: default concat, date and JSON-edit regressions remain.')]:
        stem = 'm17-mid-'+name; archive_path = ROOT/'artifacts/performance'/stem/'provenance.json'
        archive = read(archive_path); folder = ROOT/'artifacts/performance'/(stem+'-'+directory)
        map_path = folder/'sources.json'; sources = read(map_path); verified = {}
        for source, digest in sources.items():
            snapshot = folder/source
            if not snapshot.exists(): snapshot = folder/Path(source).name
            assert sha(snapshot) == digest, snapshot
            if source.startswith('src/PumaDB/'):
                assert archive['sourceFiles'][source] == digest, source
            evidence[str(snapshot.relative_to(ROOT))] = digest
            verified[source] = dict(path=str(snapshot.relative_to(ROOT)), sha256=digest)
        for file in (map_path, archive_path): evidence[str(file.relative_to(ROOT))] = sha(file)
        pilots.append(dict(checkpoint=stem, engineSha256=archive['engineSha256'], sources=verified, decision=decision))
    output = dict(kind='m17-execution-regression-dispositions', productionEngine=proof['engineSha256'],
        rule='Original observations remain. Follow-ups never replace acceptance, expand the 448, or waive unresolved causes.',
        evidence=evidence, risks=risks, populations=populations, recordedFlags=flags,
        sourceOwnershipFlags=source_flags, coldObservations=cold, rejectedPilots=pilots)
    json_path = results/(a.prefix+'-regression-dispositions.json')
    json_path.write_text(json.dumps(output, indent=2)+'\n')
    lines = ['# M17.3–M17.5 regression and cold-path review', '',
        '[Implementation](performance-m17-execution.md) · [Complete measured overview](performance-'+a.prefix+'-overview.md).', '',
        'Positive change means slower. Flags require >10% in both paired observations. They are investigation triggers, not statistical confidence claims. Original rows, native denominators, samples, allocation and available GC fields remain in the linked summaries. No blanket no-regression claim is made.', '',
        '| Population | Cases | Flagged cases (time, ratio or preparation) |', '| --- | ---: | ---: |']
    lines += [f"| [{r['cohort']}](../../benchmarks/results/{r['cohort']}-summary.json) | {r['cases']} | {r['flaggedCases']} |" for r in populations]
    lines += ['', '## Dispositions', '']
    lines += [f"- **{r['id']} — {r['status']}.** {r['finding']}" for r in risks]
    lines += ['', '## Retained repeated flags', '',
        '| Population / scenario | Managed time change % | Slowdown-ratio change % | Preparation change % |',
        '| --- | ---: | ---: | ---: |']
    lines += [f"| {r['cohort']} / {r['scenario']} | {pair(r['managedChangePercent'] or [None,None])} | {pair(r['slowdownChangePercent'] or [None,None])} | {pair(r['prepareChangePercent'] or [None,None])} |" for r in flags]
    lines += ['', '## Ownership and first complete execution', '',
        f"The two twelve-case source populations retain {len(source_flags)} repeated managed-time flags. The two 63-workload first-execution populations retain {len(cold)} paired increases over 10%; these are first-use observations, not repeated throughput estimates.", '',
        '| Runtime / scenario | First complete execution change % |', '| --- | ---: |']
    lines += [f"| {r['runtime']} / {r['family']} / {r['workload']} | {pair(r['managedChangePercent'])} |" for r in cold]
    lines += ['', '## Rejected pilots', '']
    lines += [f"- **{r['checkpoint']}** (`{r['engineSha256'][:8]}`): {r['decision']} Archived source hashes match the frozen pilot engine provenance." for r in pilots]
    lines += ['', '[Machine-readable evidence](../../'+str(json_path.relative_to(ROOT))+') includes all flag fields, source ownership flags, absolute cold observations and verified rejected source snapshots.', '']
    (docs/('performance-'+a.prefix+'-regressions.md')).write_text('\n'.join(lines))
    print(json.dumps(dict(populations=len(populations), flags=len(flags), coldIncreases=len(cold), sourceFlags=len(source_flags)), indent=2))


if __name__ == '__main__': main()
