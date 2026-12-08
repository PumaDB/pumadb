#!/usr/bin/env python3
"""Recurring M1–M11 controls, or the complete frozen 448-scenario integration gate."""
import argparse
import json
from pathlib import Path
import subprocess
import sys

ROOT=Path(__file__).resolve().parents[1]

def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--baseline',default='artifacts/performance/m15-extensions-baseline')
    parser.add_argument('--current',required=True)
    parser.add_argument('--prefix',required=True)
    parser.add_argument('--full',action='store_true',help='All original 448 controls instead of the recurring subset.')
    parser.add_argument('--fail-regressions',action='store_true',help='Exit nonzero for >10%% time or ratio growth in both pairs; investigate before acceptance.')
    args=parser.parse_args()
    runner='run-m15-foundations.py' if args.full else 'run-m15-foundation-diagnostics.py'
    command=[sys.executable,str(ROOT/'tools'/runner),'--baseline',args.baseline,'--current',args.current,'--prefix',args.prefix]
    if not args.full:command+=['--only','values-original','records-original','gate-vfs','gate-pager','gate-index','gate-prepare','gate-execution','dml-original','gate-query','gate-builtins','gate-api','gate-extension','gate-lookup','contentless-original','contentless-regressions','fts-cold-original','merge-complete-original','maintenance-family-original']
    subprocess.run(command,cwd=ROOT,check=True)
    subprocess.run([sys.executable,str(ROOT/'tools/report-m15-foundations.py'),'--prefix',args.prefix,'--no-doc'],cwd=ROOT,check=True)
    report=json.loads((ROOT/'benchmarks/results'/(args.prefix+'-summary.json')).read_text())
    print(json.dumps(dict(scenarios=report['scenarios'],counts=report['counts'],regressions=report['regressions']),indent=2))
    assert report['scenarios']==(448 if args.full else 131)
    if args.fail_regressions and report['regressions']:sys.exit(1)

if __name__=='__main__':main()
