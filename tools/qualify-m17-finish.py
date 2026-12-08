#!/usr/bin/env python3
"""Serialize final M17 original, retained, default and attribution populations."""
import argparse
import json
from pathlib import Path
import subprocess

ROOT = Path(__file__).resolve().parents[1]


def run(command):
    print('RUN', ' '.join(command), flush=True)
    subprocess.run(command, cwd=ROOT, check=True)


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('--archive', required=True)
    p.add_argument('--prefix', required=True)
    p.add_argument('--baseline', default='artifacts/performance/m17-late-c23')
    p.add_argument('--overview', default='performance-m17-qualification.md')
    p.add_argument('--title', default='M17.12–M17.14')
    a = p.parse_args()
    common = ['--baseline', a.baseline, '--current', a.archive]
    run(['python3', 'tools/qualify-m16-execution.py', '--archive', a.archive,
         '--prefix', a.prefix, '--baseline', a.baseline, '--tail', '--title-prefix', 'M17',
         '--overview', a.overview])
    if (ROOT / 'artifacts/performance' / (a.prefix + '.stop')).exists():
        return
    jobs = [
        ('fixed', ['python3', 'tools/run-m15-foundations.py', '--baseline', 'artifacts/performance/m17-c10-control', '--current', a.archive], 'foundation'),
        ('default-families', ['python3', 'tools/run-m15-foundations.py', *common, '--runtime', 'default', '--only', 'queries', 'api', 'extensions'], 'foundation'),
        ('default-foundations', ['python3', 'tools/run-m15-foundations.py', *common, '--runtime', 'default', '--only', 'm1-codecs', 'm2-vfs', 'm3-pager'], 'foundation'),
        ('maintenance-clean', ['python3', 'tools/run-m15-query-diagnostics.py', *common, '--only', 'maintenance', 'index-maintenance', '--maintenance-clean'], 'query'),
        ('maintenance', ['python3', 'tools/run-m15-query-diagnostics.py', *common, '--only', 'maintenance', 'index-maintenance'], 'query'),
        ('pager', ['python3', 'tools/run-m15-pager-diagnostics.py', *common], 'pager'),
        ('syscalls', ['python3', 'tools/run-m17-lock-diagnostics.py', *common], 'locks'),
    ]
    for suffix, command, report in jobs:
        prefix = a.prefix + '-' + suffix
        path = ROOT / 'benchmarks/results' / (prefix + '-manifest.json')
        if path.exists():
            assert json.loads(path.read_text()).get('completedUtc'), path
        else:
            run(command + ['--prefix', prefix])
        if report == 'foundation':
            run(['python3', 'tools/report-m15-foundations.py', '--prefix', prefix, '--allow-plan-changes',
                 '--title', a.title + ' qualification: ' + suffix, '--overview', a.overview])
        elif report == 'query':
            run(['python3', 'tools/report-m15-query-diagnostics.py', '--prefix', prefix, '--title', 'M17 retained maintenance: ' + suffix])
        elif report == 'pager':
            run(['python3', 'tools/report-m16-pager.py', '--prefix', prefix, '--qualification-prefix',
                 a.prefix + '-qualification', '--title', a.title + ' pager and WAL attribution', '--baseline-label', Path(a.baseline).name])
        else:
            run(['python3', 'tools/report-m17-lock-diagnostics.py', '--prefix', prefix])
    build = a.prefix + '-probe'
    receipt = ROOT / 'benchmarks/results' / (build + '-build.json')
    if not receipt.exists():
        run(['python3', 'tools/build-m17-late-work.py', '--archive', a.archive, '--prefix', build])
    work = a.prefix + '-work'
    manifest = ROOT / 'benchmarks/results' / (work + '-manifest.json')
    if manifest.exists():
        assert json.loads(manifest.read_text()).get('completedUtc')
    else:
        run(['python3', 'tools/run-m16-work.py', '--suite', 'late', '--engine',
             'artifacts/performance/' + build + '/engine', '--prefix', work,
             '--build-proof', str(receipt.relative_to(ROOT))])
    run(['python3', 'tools/report-m17-late-work.py', '--prefix', work])
    run(['python3', 'tools/report-m16-execution-overview.py', '--prefix', a.prefix, '--tail',
         '--title', a.title, '--overview', a.overview])
    run(['python3', 'tools/report-m17.py', '--current',
         'benchmarks/results/' + a.prefix + '-fixed-summary.json', '--prefix', a.prefix])
    run(['python3', 'tools/report-m17-finish.py', '--prefix', a.prefix, '--followup',
         a.prefix + '-default-foundations', a.prefix + '-maintenance-clean', a.prefix + '-maintenance',
         '--title', a.title, '--overview', a.overview])


if __name__ == '__main__':
    main()
