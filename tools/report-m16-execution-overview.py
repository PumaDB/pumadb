#!/usr/bin/env python3
"""Publish complete M16 cohort counts and retained movement audit."""
import argparse,collections,importlib.util,json,statistics
from pathlib import Path

ROOT=Path(__file__).resolve().parents[1]
spec=importlib.util.spec_from_file_location('evidence',ROOT/'tools/report-m16-execution-evidence.py')
evidence=importlib.util.module_from_spec(spec);spec.loader.exec_module(evidence)
def pair(values,d=3):return ' / '.join('—' if x is None else f'{x:.{d}f}' for x in values)
def label(row):
    if 'family' in row:return row['family']+' / '+row['scenario']
    if 'identity' in row and 'workload' in row['identity']:
        identity=row['identity']
        parts=[str(identity[k]) for k in ('workload','rows','width','queryMemoryBytes','mode') if identity.get(k) is not None]
        if identity.get('prepared') is not None:parts.append('prepared' if identity['prepared'] else 'ordinary')
        return ' / '.join(parts)
    return row['scenario']

def main():
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('--prefix',required=True);p.add_argument('--title',default='M16.6–M16.10');p.add_argument('--tail',action='store_true');p.add_argument('--overview');a=p.parse_args()
    populations=evidence.COHORTS|({'front':22,'front-default':22,'writes':44,'fts4':4} if a.tail else {})
    summaries={suffix:evidence.read(ROOT/'benchmarks/results'/(a.prefix+'-'+suffix+'-summary.json')) for suffix in populations}
    lines=['# '+a.title+' measured overview','',
           'Slowdown is managed median / pinned native SQLite median. Paired values retain the reversed run order; positive managed change means slower. Counts are cumulative and require both unrounded ratios strictly below each threshold. Cohorts overlap in workload coverage and must not be summed into one denominator.',
           '', '| Cohort | Cases | Before <1 / <1.2 / <1.6 / <2 / <5× | Current <1 / <1.2 / <1.6 / <2 / <5× | Repeated >10% time / ratio / prepare flags |',
           '| --- | ---: | ---: | ---: | ---: |']
    if a.tail:
        lines[3:3]=['', '[Implementation and remaining gates]('+a.overview+')'] if a.overview else ['', '[Implementation and remaining gates](performance-m16-tail-completion.md) · [Regression and history dispositions](performance-m16-tail-regressions.md)']
    audits=[]
    for suffix,summary in summaries.items():
        rows=summary['measurements'];assert summary['scenarios']==len(rows)==populations[suffix]
        counts=lambda key:' / '.join(str(v) for v in evidence.counts(rows,key).values())
        flags=' / '.join(str(sum(bool(r.get(k)) for r in rows)) for k in ('managedRegressionBothPairs','slowdownRegressionBothPairs','prepareRegressionBothPairs'))
        target='performance-'+a.prefix+'-'+suffix+('-scenarios' if suffix=='qualification' else '')+'.md'
        lines.append(f'| [{suffix}]({target}) | {len(rows)} | {counts("baselineSlowdown")} | {counts("slowdown")} | {flags} |')
        for row in rows:
            changes={k:row[k] for k in ('managedChangePercent','slowdownChangePercent','prepareChangePercent') if k in row and all(v is not None for v in row[k])}
            if any(min(v)>5 for v in changes.values()):
                audits.append({'cohort':suffix,'scenario':label(row),'slowdown':row['slowdown'],**changes,
                               'repeatedOver10':any(min(v)>10 for v in changes.values())})
    rows=summaries['qualification']['measurements']
    lines+=['','## Original 448 families','',
            '| Family | Cases | Current <1 / <1.2 / <1.6 / <2 / <5× | Below / crossing / above 1.2× | Native slowdown range × |',
            '| --- | ---: | ---: | ---: | ---: |']
    for family in dict.fromkeys(r['family'] for r in rows):
        group=[r for r in rows if r['family']==family];status=collections.Counter(r['status'] for r in group)
        counts=' / '.join(str(v) for v in evidence.counts(group,'slowdown').values())
        all_ratios=[v for r in group for v in r['slowdown']]
        lines.append(f'| {family} | {len(group)} | {counts} | {status["below-target"]} / {status["crosses-target"]} / {status["above-target"]} | {min(all_ratios):.3f}–{max(all_ratios):.3f} |')
    lines+=['','Ranges include labelled ownership and subsystem diagnostics; they are not workload-weighted overall speedups.',
            '', '## New execution scenarios at 10k rows','',
            '| Scenario | Before × | Current × | Managed elapsed change % | Before → current B/op |',
            '| --- | ---: | ---: | ---: | ---: |']
    new=[r for r in summaries['front' if a.tail else 'layers']['measurements'] if r['identity']['rows']==10000]
    for r in new:
        lines.append(f'| {r["identity"]["workload"]} | {pair(r["baselineSlowdown"])} | {pair(r["slowdown"])} | {pair(r["managedChangePercent"],1)} | {pair(r["baselineAllocatedBytes"],0)} → {pair(r["allocatedBytes"],0)} |')
    lines+=['','## Preparation and latency contracts','',
            'These 10k untiered observations separate fresh prepare/finalize, first returned row and complete consumption. Cold measurements are one observation per fresh process/history, not a statistically qualified startup median. The complete raw reports retain all seven timing and allocation samples, default-runtime counterparts and early-reset checks.',
            '', '| Scenario | Current prepare slowdown × | Managed first row ms | Managed complete query ms | Cold before → current ms |',
            '| --- | ---: | ---: | ---: | ---: |']
    for r in new:
        after=r['current'];before=r['baseline']
        lines.append(f'| {r["identity"]["workload"]} | {pair([v["prepareSlowdown"] for v in after])} | {pair([v["managed"]["firstRowMs"] for v in after],4)} | {pair([v["managed"]["elapsedMs"] for v in after],4)} | {pair([v["cold"]["managedMs"] for v in before],4)} → {pair([v["cold"]["managedMs"] for v in after],4)} |')
    if a.tail:
        lines+=['','## New writes under both durability and API contracts','',
            'Every row includes 64 individual commits per sample, two warmups and seven alternating samples. Checkpoint TRUNCATE is outside timing. Deletes continue to remove actual rows throughout the run. Endpoints are checked against SQLite. These cases are separate from the 448; NORMAL and FULL are never pooled.',
            '', '| Scenario / durability / API | Before × | Current × | Managed elapsed change % | Before → current B/commit |',
            '| --- | ---: | ---: | ---: | ---: |']
        for r in summaries['writes']['measurements']:
            identity=r['identity'];name=f'{identity["workload"]} / {identity["mode"]} / '+('prepared' if identity['prepared'] else 'ordinary')
            lines.append(f'| {name} | {pair(r["baselineSlowdown"])} | {pair(r["slowdown"])} | {pair(r["managedChangePercent"],1)} | {pair(r["baselineAllocatedBytes"],0)} → {pair(r["allocatedBytes"],0)} |')
        lines+=['','## FTS4 step and completion contracts','',
            'Complete16 includes repeated bounded requests, the no-progress probe and final optimize. The step trace and final geometry are retained for every sample. Encoded input estimates bound selection to at most sixteen siblings; an oversized term/segment can exceed a requested page budget.',
            '', '| Scenario | Before × | Current × | Managed change % | Before → current B/op | Current native / managed command count | Native / managed final segment bytes |',
            '| --- | ---: | ---: | ---: | ---: | ---: | ---: |']
        for r in summaries['fts4']['measurements']:
            snapshots=[v['samples'][0] for v in r['current']]
            commands=' / '.join(f'{len(v["native"]["Steps"])} / {len(v["managed"]["Steps"])}' for v in snapshots)
            sizes=' / '.join(f'{v["native"]["Steps"][-1]["Bytes"]:,} / {v["managed"]["Steps"][-1]["Bytes"]:,}' for v in snapshots)
            lines.append(f'| {r["scenario"]} | {pair(r["baselineSlowdown"])} | {pair(r["slowdown"])} | {pair(r["managedChangePercent"],1)} | {pair(r["baselineAllocatedBytes"],0)} → {pair(r["allocatedBytes"],0)} | {commands} | {sizes} |')
        lines+=['','## Dispersion and FTS collection history','',
            'The following are min–max ranges of the seven current samples in each process, not confidence intervals. Each pair keeps its own range. GC pause is the median timed pause in each process when the harness records it; “—” means not collected. New WAL and FTS4 fixtures record allocation but do not infer GC pauses from elapsed time. The original full matrix retains its separate native/managed transaction-tail diagnostics.',
            '', '| Cohort / scenario | Native sample range ms, pairs 1 / 2 | Managed sample range ms, pairs 1 / 2 | Median timed GC pause ms, pairs 1 / 2 |',
            '| --- | ---: | ---: | ---: |']
        selected=[('front',r) for r in new]
        selected += [('writes',r) for r in summaries['writes']['measurements']]
        selected += [('fts4',r) for r in summaries['fts4']['measurements']]
        selected += [(cohort,r) for cohort in ('retained','default-retained') for r in summaries[cohort]['measurements'] if r['scenario'] in ('phrase_cold_limit','phrase_cold_complete','phrase_warm_history')]
        for cohort,r in selected:
            def ranges(role):
                return ' / '.join(f'{min(v[role]["samplesMs"]):.4f}–{max(v[role]["samplesMs"]):.4f}' for v in r['current'])
            pauses=[]
            for v in r['current']:
                samples=[x['gcPauseMs'] for x in v.get('samples',[]) if x.get('gcPauseMs') is not None]
                pauses.append(statistics.median(samples) if samples else None)
            name=label(r)
            if cohort=='writes':name=r['identity']['workload']+' / '+r['identity']['mode']+' / '+('prepared' if r['identity']['prepared'] else 'ordinary')
            lines.append(f'| {cohort} / {name} | {ranges("native")} | {ranges("managed")} | {pair(pauses,4)} |')
    lines+=['','## Retained movements requiring disposition','',
            'Every >5% increase in both pairs is retained below, including preparation. A >10% flag means investigation is required; a targeted follow-up does not replace these original cohort rows. See the completion report for source attribution, follow-ups and unresolved limits.',
            '', '| Cohort | Scenario | Current × | Managed time change % | Native-ratio change % | Prepare change % | >10% flag |',
            '| --- | --- | ---: | ---: | ---: | ---: | --- |']
    for r in audits:
        lines.append(f'| {r["cohort"]} | {r["scenario"]} | {pair(r["slowdown"])} | {pair(r["managedChangePercent"],1)} | {pair(r["slowdownChangePercent"],1)} | {pair(r.get("prepareChangePercent",[None,None]),1)} | {"yes" if r["repeatedOver10"] else "5–10%"} |')
    output=ROOT/'docs/performance'/('performance-'+a.prefix+'-overview.md');output.write_text('\n'.join(lines)+'\n')
    evidence_file=ROOT/'benchmarks/results'/(a.prefix+'-movement-audit.json')
    evidence_file.write_text(json.dumps({'rule':'Repeated >5% in managed time, native slowdown ratio or preparation. Original rows are never replaced by follow-ups.','scenarios':audits},indent=2)+'\n')
    print(len(audits),'movements;',sum(r['repeatedOver10'] for r in audits),'over 10%;',output.relative_to(ROOT))

if __name__=='__main__':main()
