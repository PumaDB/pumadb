#!/usr/bin/env python3
"""Publish reviewed FTS checkpoints, rejected ownership pilots and final flags."""
import argparse
import importlib.util
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location('evidence', ROOT / 'tools/report-m16-execution-evidence.py')
evidence_tool = importlib.util.module_from_spec(spec)
spec.loader.exec_module(evidence_tool)
read, sha = evidence_tool.read, evidence_tool.sha
FLAG_KEYS = ('managedRegressionBothPairs', 'slowdownRegressionBothPairs', 'prepareRegressionBothPairs')


def label(row):
    if 'scenario' in row:
        return (row.get('family', '') + ' / ' + row['scenario']).strip(' /')
    return ' / '.join(str(v) for v in row['identity'].values() if v is not None)


def pair(values):
    return ' / '.join('—' if v is None else f'{v:.1f}' for v in values)


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('--prefix', required=True)
    a = p.parse_args()
    assert a.prefix in ('m17-fts-c10', 'm17-fts-c16'), 'Only completely qualified checkpoints have a final disposition report.'
    results, docs = ROOT / 'benchmarks/results', ROOT / 'docs/performance'
    proof_path = ROOT / 'artifacts/performance' / a.prefix / 'provenance.json'
    proof = read(proof_path)
    evidence = {str(proof_path.relative_to(ROOT)): sha(proof_path)}
    populations, flags, cold = [], [], []
    summaries = {}

    def collect(prefix, engine, scope):
        file = results / (prefix + '-summary.json')
        data = read(file)
        manifest_path = ROOT / data['manifest']
        manifest = read(manifest_path)
        assert sha(manifest_path) == data['manifestSha256'] and manifest.get('completedUtc'), file
        actual = (manifest['provenance']['current']['engineSha256'] if 'provenance' in manifest
                  else manifest['files']['candidate']['PumaDB.dll'])
        assert actual == engine, prefix
        for path in (file, manifest_path):
            evidence[str(path.relative_to(ROOT))] = sha(path)
        count = 0
        for row in data['measurements']:
            if any(row.get(k) for k in FLAG_KEYS):
                count += 1
                flags.append(dict(cohort=prefix, scope=scope, scenario=label(row),
                                  **{k: row.get(k) for k in ('slowdown', 'baselineSlowdown', 'managedChangePercent',
                                                            'slowdownChangePercent', 'prepareChangePercent', *FLAG_KEYS)}))
            before = [r.get('cold') for r in row.get('baseline', [])]
            after = [r.get('cold') for r in row.get('current', [])]
            if len(before) == len(after) == 2 and all(before + after):
                changes = [(v['managedMs'] / b['managedMs'] - 1) * 100 for b, v in zip(before, after)]
                if min(changes) > 10:
                    cold.append(dict(cohort=prefix, scenario=label(row), managedChangePercent=changes,
                                     baseline=before, current=after))
        populations.append(dict(cohort=prefix, scope=scope, cases=len(data['measurements']), flaggedCases=count))
        summaries[prefix] = data
        return data

    cohorts = list(evidence_tool.COHORTS) + ['front', 'front-default', 'writes', 'fts4', 'fixed', 'images-default', 'images']
    for suffix in cohorts:
        collect(a.prefix + '-' + suffix, proof['engineSha256'],
                'fixed-original448' if suffix == 'fixed' else 'immediate-original448' if suffix == 'qualification'
                else 'shared-image-follow-up' if suffix.startswith('images') else 'supplemental')
    merge_proof = read(ROOT / 'artifacts/performance/m17-fts-c10/provenance.json')
    collect('m17-fts-c10-merge-order', merge_proof['engineSha256'], 'checkpoint-against-C9')
    checkpoints = []
    for number in range(1, 10):
        stem = 'm17-fts-c' + str(number)
        archive_path = ROOT / 'artifacts/performance' / stem / 'provenance.json'
        archive = read(archive_path)
        evidence[str(archive_path.relative_to(ROOT))] = sha(archive_path)
        data = collect(stem, archive['engineSha256'], 'checkpoint-not-final-qualification')
        gc = []
        for row in data['measurements']:
            if row['family'] != 'fts-maintenance':
                continue
            # These original raw histories, unlike supplemental merge ownership
            # probes, have no added forced collection before their timed loop.
            raw = {role: [read(results / f'{stem}-fts-maintenance-{role}-{n}.json')['measurements']
                          for n in (1, 2)] for role in ('baseline', 'current')}
            selected = {role: [next(r for r in process if f'{r["workload"]} / {r["durability"]}' == row['scenario'])
                               for process in processes] for role, processes in raw.items()}
            gc.append(dict(scenario=row['scenario'], managedChangePercent=row['managedChangePercent'],
                           **{role: [r['managedGc'] for r in records] for role, records in selected.items()}))
        checkpoints.append(dict(checkpoint=stem, engineSha256=archive['engineSha256'], timedMaintenanceGc=gc,
                                exception='C1 final baseline extension process overlapped a build; that extension pair is excluded from acceptance.' if number == 1 else None))
    for suffix in ('c3-images-default', 'c9-fts4'):
        collect('m17-fts-' + suffix, read(ROOT / 'artifacts/performance' / ('m17-fts-' + suffix.split('-')[0]) / 'provenance.json')['engineSha256'],
                'checkpoint-follow-up-not-final')
    if a.prefix != 'm17-fts-c10':
        for suffix in cohorts:
            collect('m17-fts-c10-' + suffix, merge_proof['engineSha256'], 'complete-C10-checkpoint')
        c11 = read(ROOT / 'artifacts/performance/m17-fts-c11/provenance.json')
        for suffix in ('', '-images', '-images-default'):
            collect('m17-fts-c11' + suffix, c11['engineSha256'], 'C11-RTREE-cursor-checkpoint')
        if a.prefix == 'm17-fts-c16':
            c12 = read(ROOT / 'artifacts/performance/m17-fts-c12/provenance.json')
            for suffix in ('', '-images', '-images-default', '-near-order'):
                collect('m17-fts-c12' + suffix, c12['engineSha256'], 'C12-NEAR-checkpoint')
            for suffix in ('transfer', 'near-order', 'merge-writer'):
                collect('m17-fts-c13-' + suffix, read(ROOT / 'artifacts/performance/m17-fts-c13/provenance.json')['engineSha256'], 'C13-against-C12')
        if a.prefix == 'm17-fts-c16':
            c14 = read(ROOT / 'artifacts/performance/m17-fts-c14/provenance.json')
            for suffix in ('layers', 'layers-default', 'spill', 'tiny'):
                collect('m17-fts-c14-' + suffix, c14['engineSha256'], 'rejected-C14-incomplete-qualification')
            path = results / 'm17-fts-c14-coordinator-stop.json'; evidence[str(path.relative_to(ROOT))] = sha(path)
            c15 = read(ROOT / 'artifacts/performance/m17-fts-c15/provenance.json')
            for suffix in ('layers', 'layers-default', 'spill', 'tiny', 'qualification', 'default-retained', 'startup8'):
                collect('m17-fts-c15-' + suffix, c15['engineSha256'], 'C15-incomplete-correctness-follow-up-required')
            path = results / 'm17-fts-c15-coordinator-stop.json'; evidence[str(path.relative_to(ROOT))] = sha(path)
            collect(a.prefix + '-near-eof', proof['engineSha256'], 'C16-empty-NEAR-correction-against-C15')
            if (results / (a.prefix + '-regression-followup-summary.json')).exists():
                collect(a.prefix + '-regression-followup', proof['engineSha256'], 'complete-FTS-and-codec-family-follow-up')
            if (results / (a.prefix + '-wal-followup-summary.json')).exists():
                collect(a.prefix + '-wal-followup', proof['engineSha256'], 'complete-WAL-family-follow-up')
            if (results / (a.prefix + '-retained-followup-summary.json')).exists():
                collect(a.prefix + '-retained-followup', proof['engineSha256'], 'complete-supplemental-family-follow-up')
            if (results / (a.prefix + '-maintenance-followup-summary.json')).exists():
                collect(a.prefix + '-maintenance-followup', proof['engineSha256'], 'fixed-reference-complete-maintenance-family-follow-up')
        ablation = read(ROOT / 'artifacts/performance/m17-fts-c10-cursor-ablation/archive/provenance.json')
        for suffix in ('default', 'untiered', 'original'):
            collect('m17-fts-c10-cursor-ablation-' + suffix, ablation['engineSha256'], 'one-change-cursor-ablation')
        for filename in ('m17-fts-c10-cursor-ablation-build.json', 'm17-fts-c10-cursor-ablation-jit-codegen.json'):
            path = results / filename; evidence[str(path.relative_to(ROOT))] = sha(path)
    target_path = results / (a.prefix + '-fixed-fts-targets.json')
    targets = read(target_path)
    evidence[str(target_path.relative_to(ROOT))] = sha(target_path)
    risks = [dict(id='assigned-' + owner, owner=owner,
                  status='numerical-gate-passed' if counts['below2'] == counts['assigned'] else 'open',
                  finding=f"{counts['below2']} of {counts['assigned']} assigned original misses pass both complete qualification histories. Supplemental/default gates remain separate.")
             for owner, counts in targets['owners'].items()]
    risks += [
        dict(id='allocation-and-GC', owner='M17.7', status='rejected-pilots-retained', finding=
             'C4/C5 ownership reductions repeatedly moved Gen0 collections into original maintenance timing. C6 restored the old number producer; C7/C8 canonical tokens and exact encoders still failed. C9 restores the prior normalization, token-key and number representations; all 111 original controls then have no repeated flag, and the 12 maintenance Gen0 medians match the immediate anchor. C10 retains that source and only changes explicit FTS4 merge ordering. Final qualification is independent evidence, not a replacement for these failures.'),
        dict(id='reverse-and-cold-reads', owner='M17.6', status='review-required', finding=
             'C3 default shared images retain cold-NEAR +13.9/+11.8% managed time and native-written reverse 1.150/4.968x (one +340.6% observation). C9 original cold phrase has +23/-7% managed time. Both complete final original histories and full shared-image/default families remain separate below; a later pass does not prove the CPU cause or erase an earlier spike.'),
        dict(id='fts4-small-step', owner='M17.8', status='recorded-tradeoff', finding=
             'The term-at-a-time C10 versus C9 comparison improves complete16 by 18–20% and optimize by 18–19%. request1 records +29.5/+8.7% managed time, 1.125/1.150x SQLite, and +216 B. This one-pair >10% observation remains; request/complete/optimize endpoints are never pooled.'),
        dict(id='merge-working-bound', owner='M17.8', status='retained-explicit-limit', finding=
             'FTS4 explicit requests select at most sixteen siblings; optimize holds one encoded leaf per input plus one complete output term/doclist and root directory. FTS5 still finishes a term before pausing. Finer persisted continuation is not implemented; row-level trimming, origin/deletion accounting and output doclist indexes require one complete design.'),
        dict(id='packed-pending', owner='M17.7', status='rejected-until-complete-consumers', finding=
             'The M16 append prototype and C7/C8 token representation experiments remain rejected. Direct span producers alone do not remove conversion at query/flush, bounded dead-byte reclamation or savepoint/flush undo obligations.'),
        dict(id='unrelated-and-default-flags', owner='M17.1/M17.6/M17.8', status='review-required', finding=
             'All repeated >10% managed-time, ratio and preparation flags remain listed. A native-denominator flag is distinct from managed elapsed time. Unchanged non-FTS source is not evidence that its observed change is harmless; inherited default JSON/mixed-read and first-use gates are not closed by this batch.'),
        dict(id='first-complete-execution', owner='M17.1', status='recorded-history', finding=
             'Cold values embedded in supplemental query families are one first complete execution per process after preparation/plan extraction. Paired >10% increases are retained below, separately from medians of repeated throughput and reopened FTS cold cases.')]
    if a.prefix == 'm17-fts-c16':
        risks += [
            dict(id='independent-cursor-routing', owner='M17.6/M17.9', status='broader-routes-rejected', finding=
                 'The C10 one-change ablation ties default FTS-family RTREE history to the shared iterator tier. C11 routes RTREE through the reusable iterator and improves that family, but C14 default execution repeats selective +59/+56%, broad +110/+124% and LIMIT +31/+33%. C14 stops after four complete cohorts. C15 restores RTREE source exactly and restricts FTS pooling to dependent filters. This gives up some independent FTS scan gains. The C15 default execution pair still has 1.1x/2.8x broad-scan states in both engines, so a missing repeated flag is not a universal no-regression claim.'),
            dict(id='near-hit-ownership', owner='M17.6', status='native-monotone-writer-implemented', finding=
                 'C12 replaces repeated IReadOnlyList access and a hit hash with concrete private lists and a last-accepted position per phrase, following fts5ExprNearIsMatch. The complete C11 comparison reduces untiered NEAR completion 52%; default completion improves 32–35% against the immediate anchor. C13 local position/lookahead reuse adds 3–5%. Final C16 controls remain separate from those checkpoint timings.'),
            dict(id='whole-doclist-and-writer-pilots', owner='M17.8', status='rejected-source-restored', finding=
                 'C13 validated FTS4 whole-doclist transfer does not improve complete16/optimize repeatably. The FTS5 term-array identity shortcut improves completion only 0–4% and retains a +10/+14% tombstone-step time flag. C14–C16 restore exact C12 FTS4 and FTS5 merge source. Four native-format/late-corruption tests remain; no pilot gain is credited to final source.'),
            dict(id='empty-NEAR-correctness', owner='M17.6', status='fixed-and-differentially-tested', finding=
                 'C15 review finds EOF must precede the first phrase rowid access. Four new cases reproduce three exceptions and an inherited mismatch: native sqlite3Fts5ParseNearset removes empty phrases from mixed groups. C16 preserves that rule and contiguous auxiliary phrase numbers. Six differential cases plus two auxiliary cases cover the boundary; all 3912 engine and 13611 parity cases pass. The separate complete 52-case comparison against C15 retains all timing/ratio flags. C15 has seven complete populations and an interrupted overflow population, not a complete qualification.')]
        if a.prefix + '-maintenance-followup' in summaries:
            risks += [
                dict(id='C16-original-family-follow-up', owner='M17.6/M17.8', status='unresolved-time-flags-retained', finding=
                     'The complete 180-case FTS/codec follow-up does not repeat decimal UTF-16LE (+5.9/-14.2%), rare-cold (+11.3/0.0%) or resume-native (-1.2/+10.4%) managed-time flags. It retains contentless-deleted (+29.4/+17.3%), common-desc-none (+12.7/+10.4%) and step-column (+10.1/+27.7%). Three codec affinity rows have ratio-only flags. common-desc-none is a descending detail=none LIMIT 1, not a full scan; its reverse path does not use the new forward short-position decoder. Reduced allocation alone does not resolve the cause. Earlier original observations remain acceptance evidence.'),
                dict(id='C16-maintenance-follow-up', owner='M17.1/M17.6', status='mixed-follow-up-not-a-waiver', finding=
                     'All 12 WAL follow-up cases pass <2x with no repeated flags. The 120-case supplemental repeat does not repeat FULL/fullfsync backup, FULL blob, skewed RTREE or NEAR LIMIT time flags, but flags NORMAL backup (+12.9/+16.3%) and native-written seek/reverse. Seek rises from 0.198/0.214 to 0.510/0.720 ms while native rises from 0.167/0.159 to 0.438/0.636 ms; ratios improve to 1.164/1.132x. Reverse ratios also improve to 1.216/1.140x despite +19/+102% managed time. The separate identical-image families retain no repeated managed-time flag; that does not establish exclusive CPU attribution or erase these histories. Fixed-reference maintenance repeats VACUUM INTO at +1.9/+3.1% and nonempty transfer at -9.3/-1.7%; no repeated time flag, but no-index transfer has a ratio flag. Default RTREE runtime-history attribution remains open.')]
    pilots = []
    for number, decision in [
        (5, 'Rejected broad write/number ownership changes with maintenance GC regressions.'),
        (6, 'Diagnostic restoration of prior docsize/totals producer; remaining detail-none regression.'),
        (7, 'Rejected canonical token strings despite fewer owned term copies.'),
        (8, 'Rejected combined exact encoder and canonical-token candidate; three repeated maintenance flags.'),
        (9, 'Accepted narrower write ownership; pre-C10 term/row heap checkpoint.'),
        (10, 'Term-at-a-time FTS4 merge checkpoint; complete C10 qualification retained.')]:
        stem = 'm17-fts-c' + str(number)
        archive_path = ROOT / 'artifacts/performance' / stem / 'provenance.json'
        archive = read(archive_path)
        folder = ROOT / 'artifacts/performance' / (stem + '-source')
        map_path = folder / 'sources.json'
        verified = {}
        for source, digest in read(map_path).items():
            snapshot = folder / source
            if not snapshot.exists(): snapshot = folder / Path(source).name
            assert sha(snapshot) == digest == archive['sourceFiles'][source], snapshot
            evidence[str(snapshot.relative_to(ROOT))] = digest
            verified[source] = dict(path=str(snapshot.relative_to(ROOT)), sha256=digest)
        for file in (map_path, archive_path): evidence[str(file.relative_to(ROOT))] = sha(file)
        pilots.append(dict(checkpoint=stem, engineSha256=archive['engineSha256'], sources=verified, decision=decision))
    if a.prefix != 'm17-fts-c10':
        numbers = range(11, int(a.prefix.rsplit('c', 1)[1]) + 1)
        for number in numbers:
            stem = 'm17-fts-c' + str(number)
            archive_path = ROOT / 'artifacts/performance' / stem / 'provenance.json'
            archive = read(archive_path)
            folder = ROOT / 'artifacts/performance' / (stem + '-source')
            mapping = folder / 'sources.json'; verified = {}
            for source, digest in read(mapping).items():
                snapshot = folder / Path(source).name
                assert sha(snapshot) == digest == archive['sourceFiles'][source], snapshot
                evidence[str(snapshot.relative_to(ROOT))] = digest
                verified[source] = dict(path=str(snapshot.relative_to(ROOT)), sha256=digest)
            for file in (mapping, archive_path): evidence[str(file.relative_to(ROOT))] = sha(file)
            decision = {11:'RTREE private cursor; NEAR regression retained.',
                        12:'Native monotone NEAR hit handling; 180 original controls have no repeated flags.',
                        13:'Local NEAR values retained; FTS4 whole-doclist transfer and FTS5 writer identity are rejected after paired controls.',
                        14:'Correctness passes, but default RTREE execution regresses; qualification stopped after four complete populations.',
                        15:'Restore RTREE source and restrict FTS cursor pooling to dependent filters. Qualification stops after seven complete populations; the overflow cohort is interrupted for an empty-phrase NEAR correctness follow-up.',
                        16:'Empty-token NEAR phrases follow sqlite3Fts5ParseNearset, with EOF checked before rowid and contiguous auxiliary phrase numbers. Retain narrower routing and measured FTS changes.'}[number]
            pilots.append(dict(checkpoint=stem, engineSha256=archive['engineSha256'], sources=verified, decision=decision))
    followups = []
    for initial, repeated in (('qualification', 'regression-followup'), ('wal', 'wal-followup'),
                              ('retained', 'retained-followup'), ('fixed', 'maintenance-followup')):
        initial, repeated = a.prefix + '-' + initial, a.prefix + '-' + repeated
        if repeated not in summaries:
            continue
        original, subsequent = summaries[initial], summaries[repeated]
        def anchor(data):
            manifest = read(ROOT / data['manifest'])
            return (manifest['provenance']['baseline']['engineSha256'] if 'provenance' in manifest
                    else manifest['files']['baseline']['PumaDB.dll'])
        assert anchor(original) == anchor(subsequent), 'Follow-ups must retain the same comparison anchor.'
        previous = {label(row): row for row in original['measurements']}
        current = {label(row): row for row in subsequent['measurements']}
        assert current.keys() <= previous.keys(), 'A follow-up cannot rename or add an original scenario.'
        for name, row in current.items():
            old = previous[name]
            if not any(old.get(k) or row.get(k) for k in FLAG_KEYS):
                continue
            keys = ('managedChangePercent', 'slowdownChangePercent', 'prepareChangePercent',
                    'slowdown', 'baselineSlowdown', *FLAG_KEYS)
            followups.append(dict(scenario=name, initial=initial, followup=repeated,
                                  original={k: old.get(k) for k in keys},
                                  subsequent={k: row.get(k) for k in keys}))
    output = dict(kind='m17-fts-regression-dispositions', productionEngine=proof['engineSha256'],
                  rule='Original observations remain. Follow-ups do not replace acceptance, expand the 448 or waive unresolved causes.',
                  evidence=evidence, risks=risks, populations=populations, recordedFlags=flags,
                  coldObservations=cold, checkpoints=checkpoints, sourceSnapshots=pilots,
                  followUpComparisons=followups)
    json_path = results / (a.prefix + '-regression-dispositions.json')
    json_path.write_text(json.dumps(output, indent=2) + '\n')
    lines = ['# M17.6–M17.8 regression and history review', '',
             '[Implementation](performance-m17-fts.md) · [Complete overview](performance-' + a.prefix + '-overview.md)', '',
             'Positive changes mean slower. Flags require >10% in both observations. They are',
             'investigation triggers, not statistical confidence claims. Final populations and',
             'historical experiments are labelled separately; no blanket no-regression claim is made.', '',
             '| Population / scope | Cases | Flagged time, ratio or preparation |', '| --- | ---: | ---: |']
    lines += [f"| [{r['cohort']}](../../benchmarks/results/{r['cohort']}-summary.json) / {r['scope']} | {r['cases']} | {r['flaggedCases']} |" for r in populations]
    lines += ['', '## Dispositions', '']
    lines += [f"- **{r['id']} — {r['status']}.** {r['finding']}" for r in risks]
    if followups:
        lines += ['', '## Same-anchor complete-family follow-ups', '',
                  'The table retains every flag in either history for the repeated families.',
                  'A follow-up without a repeated flag does not erase the original observation',
                  'or establish its cause. New flags remain investigation targets. Neither',
                  'history changes the primary 448 counts. Changes compare managed time or',
                  'native slowdown with the same anchor, not the follow-up with its first run.', '',
                  '| Scenario / follow-up | Original managed change % → follow-up | Original ratio change % → follow-up |',
                  '| --- | ---: | ---: |']
        for r in followups:
            def change(key):
                return pair(r['original'][key] or [None, None]) + ' → ' + pair(r['subsequent'][key] or [None, None])
            lines.append('| ' + r['scenario'] + ' / ' + r['followup'] + ' | '
                         + change('managedChangePercent') + ' | ' + change('slowdownChangePercent') + ' |')
    lines += ['', '## Retained repeated flags', '',
              '| Population / scenario | Managed time change % | Ratio change % | Preparation change % |', '| --- | ---: | ---: | ---: |']
    lines += [f"| {r['cohort']} / {r['scenario']} | {pair(r['managedChangePercent'] or [None, None])} | {pair(r['slowdownChangePercent'] or [None, None])} | {pair(r['prepareChangePercent'] or [None, None])} |" for r in flags]
    lines += ['', '## First complete execution', '',
              '| Population / scenario | Managed change % |', '| --- | ---: |']
    lines += [f"| {r['cohort']} / {r['scenario']} | {pair(r['managedChangePercent'])} |" for r in cold]
    lines += ['', '## Verified source snapshots', '']
    lines += [f"- **{r['checkpoint']}** (`{r['engineSha256'][:8]}`): {r['decision']}" for r in pilots]
    lines += ['', '[Machine-readable evidence](../../' + str(json_path.relative_to(ROOT)) + ') includes hashes, all flags,',
              'checkpoint GC medians and absolute first-use observations.', '']
    (docs / ('performance-' + a.prefix + '-regressions.md')).write_text('\n'.join(lines))
    print(json.dumps(dict(populations=len(populations), flags=len(flags), coldIncreases=len(cold)), indent=2))


if __name__ == '__main__':
    main()
