#!/usr/bin/env python3
"""Audit final per-host M18 inventories and retain every loss/regression for review."""
import collections
import csv
import hashlib
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
THRESHOLDS = (1, 1.2, 1.6, 2, 5)


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def main():
    inventory = json.loads((ROOT/'benchmarks/results/m18-planning-inventory.json').read_text())
    groups = {(r['family'],r['scenario']):r['group'] for r in inventory['measurements']}
    report = dict(kind='m18-final-platform-inventory', population=448,
        rule='Five cumulative counts; both unrounded observations strictly below the threshold. Each platform, engine and runtime history is independent. Windows HAS_MOVED stays unavailable in denominator 448. Flags and lost passes are retained, not automatically waived.', platforms={})
    lines = ['# M18 final platform inventories', '', report['rule'], '',
        '| Platform | Measured / population | <1× | <1.2× | <1.6× | <2× | <5× | Meets 241 / 361 |',
        '| --- | ---: | ---: | ---: | ---: | ---: | ---: | --- |']
    details = []
    for platform in ('macos','windows','linux'):
        prefix='m18-final-'+platform+'-full'
        summary_path=ROOT/'benchmarks/results'/(prefix+'-summary.json')
        summary=json.loads(summary_path.read_text())
        manifest_path=ROOT/summary['manifest'].replace('\\','/')
        assert sha(manifest_path)==summary['manifestSha256']
        manifest=json.loads(manifest_path.read_text())
        assert manifest['configuration'].get('runtime','untiered')=='untiered'
        raw=[]
        for run in manifest['runs']:
            for entry in run['reports']:
                path=ROOT/entry['path'].replace('\\','/')
                assert sha(path)==entry['sha256'],path
                raw.append(dict(path=path.relative_to(ROOT).as_posix(),sha256=sha(path)))
        rows=summary['measurements']
        keys={(r['family'],r['scenario']) for r in rows}
        assert len(keys)==len(rows)
        missing=set(groups)-keys
        unavailable=summary.get('unavailable',[])
        if platform=='windows':
            assert missing=={('m2-vfs','canonical_path_has_moved')} and len(unavailable)==1
        else: assert not missing and not unavailable
        assert len(rows)+len(unavailable)==448
        for row in rows:
            row['group']=groups[row['family'],row['scenario']]
        counts=lambda selected,field:{str(t):sum(max(r[field])<t for r in selected) for t in THRESHOLDS}
        before,after=counts(rows,'baselineSlowdown'),counts(rows,'slowdown')
        movements={str(t):dict(gained=[r['family']+' :: '+r['scenario'] for r in rows if max(r['baselineSlowdown'])>=t>max(r['slowdown'])],
            lost=[r['family']+' :: '+r['scenario'] for r in rows if max(r['baselineSlowdown'])<t<=max(r['slowdown'])]) for t in THRESHOLDS}
        by_group={name:dict(cases=sum(g==name for g in groups.values()),measured=sum(r['group']==name for r in rows),
            before=counts([r for r in rows if r['group']==name],'baselineSlowdown'),
            after=counts([r for r in rows if r['group']==name],'slowdown')) for name in dict.fromkeys(groups.values())}
        review=[r for r in rows if min(r['managedChangePercent'])>5 or min(r['slowdownChangePercent'])>5]
        significant=[r for r in rows if min(r['managedChangePercent'])>(30 if platform=='linux' else 10) or min(r['slowdownChangePercent'])>(30 if platform=='linux' else 10)]
        entry=dict(prefix=prefix,summarySha256=sha(summary_path),manifestSha256=sha(manifest_path),rawReports=raw,
            baselineEngineSha256=summary['baselineEngineSha256'],currentEngineSha256=summary['currentEngineSha256'],
            measured=len(rows),unavailable=unavailable,before=before,after=after,movements=movements,groups=by_group,
            meetsNumericGoals=after['1.2']>=241 and after['1.6']>=361,
            reviewRepeated5Percent=review,significantRegressions=significant)
        report['platforms'][platform]=entry
        entry['goalShortfall'] = {'below1.2x': max(0, 241-after['1.2']), 'below1.6x': max(0, 361-after['1.6'])}
        goal = 'Yes' if entry['meetsNumericGoals'] else f"No; short {entry['goalShortfall']['below1.2x']} / {entry['goalShortfall']['below1.6x']}"
        lines.append('| '+platform+' | '+str(len(rows))+' / 448 | '+' | '.join(str(after[str(t)]) for t in THRESHOLDS)+' | '+goal+' |')
        details += ['', '## '+platform, '',
            f'[Every scenario and ratio](performance-{prefix}-scenarios.md), '
            f'[before/after absolute times as CSV](../../benchmarks/results/{prefix}-times.csv), and '
            f'[regression review](performance-m18-final-{platform}-regressions.md).', '',
            '| Group | Population | <1× | <1.2× | <1.6× | <2× | <5× |',
            '| --- | ---: | ---: | ---: | ---: | ---: | ---: |']
        for name,data in by_group.items():
            details.append('| '+name+' | '+str(data['cases'])+' | '+' | '.join(str(data['after'][str(t)]) for t in THRESHOLDS)+' |')
        details += ['', '| Threshold | Fresh before | Final | Gained | Lost |', '| --- | ---: | ---: | ---: | ---: |']
        for t in THRESHOLDS:
            change=movements[str(t)]
            details.append(f"| <{t}× | {before[str(t)]} | {after[str(t)]} | {len(change['gained'])} | {len(change['lost'])} |")
        details += ['', 'Repeated significant flags require the separate regression review; they are not automatically excused by other gains.', '',
            '| Flagged identity | Raw managed change % | Native-ratio change % |', '| --- | ---: | ---: |']
        for row in significant:
            details.append('| '+row['family']+' :: '+row['scenario']+' | '+' / '.join(f'{x:+.1f}' for x in row['managedChangePercent'])+' | '+' / '.join(f'{x:+.1f}' for x in row['slowdownChangePercent'])+' |')
        if not significant:
            details.append('| None at this platform’s repeated significant threshold | — | — |')
        csv_path=ROOT/'benchmarks/results'/(prefix+'-times.csv')
        with csv_path.open('w',newline='') as stream:
            writer=csv.writer(stream)
            writer.writerow(['group','family','scenario','pair','before_native_ms','before_managed_ms','before_slowdown','final_native_ms','final_managed_ms','final_slowdown','managed_change_percent','ratio_change_percent'])
            for row in rows:
                for i in range(2):
                    writer.writerow([row['group'],row['family'],row['scenario'],i+1,
                        row['baselineNativeMs'][i],row['baselineManagedMs'][i],row['baselineSlowdown'][i],
                        row['nativeMs'][i],row['managedMs'][i],row['slowdown'][i],row['managedChangePercent'][i],row['slowdownChangePercent'][i]])
        entry['csv']=dict(path=csv_path.relative_to(ROOT).as_posix(),sha256=sha(csv_path))
    (ROOT/'benchmarks/results/m18-final-platforms.json').write_text(json.dumps(report,indent=2)+'\n')
    (ROOT/'docs/performance/performance-m18-platforms.md').write_text('\n'.join(lines+details)+'\n')
    print(json.dumps({k:{n:v[n] for n in ('measured','before','after','meetsNumericGoals')} for k,v in report['platforms'].items()},indent=2))


if __name__=='__main__':
    main()
