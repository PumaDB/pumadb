#!/usr/bin/env python3
"""Run the frozen M11 streaming/merge matrix serially; preserve previous evidence."""
import argparse
from pathlib import Path
import subprocess

ROOT=Path(__file__).resolve().parents[1]

def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--prefix',default='m11-opt3-verified')
    parser.add_argument('--baseline',default='artifacts/performance/m11-opt3-verified2-baseline')
    parser.add_argument('--current',default='artifacts/performance/m11-opt3-verified2')
    parser.add_argument('--controls-baseline',default='artifacts/performance/m11-opt3-verified2-controls-baseline')
    parser.add_argument('--controls-current',default='artifacts/performance/m11-opt3-verified2-controls-current')
    args=parser.parse_args()
    # Archive identical harnesses with the two production engines before running.
    # No builds/tests run while these timing processes execute.
    jobs=[('run-m11-lookup.py','lookup',['--expected-count','27']),
          ('run-m11-merge.py','merge',[]),
          ('run-m11-maintenance.py','maintenance',[]),
          ('run-m11-extensions.py','extensions',[]),
          ('run-m10-api-comparison.py',None,[]),
          ('run-m9-comparison.py',None,[]),
          ('run-m8-controls.py','controls',[])]
    for script,family,extra in jobs:
        prefix=args.prefix+('-'+family if family else '')
        suffix='api-comparison' if script=='run-m10-api-comparison.py' else 'comparison' if script in ('run-m11-extensions.py','run-m9-comparison.py') else None
        manifest=ROOT/'benchmarks/results'/(prefix+('-'+suffix if suffix else '')+'-manifest.json')
        assert not manifest.exists(),f'Preserve earlier evidence: {manifest}'
        controls=family=='controls'
        subprocess.run(['python3',str(ROOT/'tools'/script),'--prefix',prefix,
            '--baseline',args.controls_baseline if controls else args.baseline,
            '--current',args.controls_current if controls else args.current,*extra],cwd=ROOT,check=True)

if __name__=='__main__':main()
