#!/usr/bin/env python3
"""Run complete affected families and neighboring controls from the fixed M17 ledger."""
import argparse
import importlib.util
import json
from pathlib import Path
import subprocess

ROOT = Path(__file__).resolve().parents[1]


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('--ledger', default='benchmarks/results/m17-c10-control-ledger.json')
    p.add_argument('--owners', nargs='+', default=['M17.2'])
    p.add_argument('--baseline', default='artifacts/performance/m17-c10-control')
    p.add_argument('--current', required=True)
    p.add_argument('--prefix', required=True)
    p.add_argument('--full', action='store_true')
    a = p.parse_args()
    ledger = json.loads((ROOT / a.ledger).read_text())
    affected = {r['family'] for r in ledger['measurements'] if r['primaryOwner'] in a.owners}
    # Full original families, never a selected favorable workload. The codec
    # invocation includes its representative, record, value and checksum sidecars.
    neighbors = {'m1-codecs', 'm4-btree', 'm4-indexes-owned', 'm5-prepare', 'm6-execution', 'm7-dml', 'extensions'}
    families = {('m1-codecs' if f.startswith('m1-codecs') else f) for f in affected} | neighbors
    spec = importlib.util.spec_from_file_location('baseline', ROOT / 'tools/run-m15-baseline.py')
    base = importlib.util.module_from_spec(spec); spec.loader.exec_module(base)
    selected = [c[0] for c in base.CASES if c[0] in families]
    command = ['python3', 'tools/run-m15-foundations.py', '--baseline', a.baseline,
               '--current', a.current, '--prefix', a.prefix]
    if not a.full: command += ['--only', *selected]
    receipt = ROOT / 'benchmarks/results' / (a.prefix+'-gate-plan.json')
    assert not receipt.exists()
    receipt.write_text(json.dumps(dict(ledger=a.ledger, ledgerSha256=base.digest(ROOT/a.ledger),
        owners=a.owners, affectedFamilies=sorted(affected), neighbors=sorted(neighbors), command=command,
        integration='Full original 448 plus all 22 M16 cohorts, inherited default/long histories, and identical-image FTS diagnostics; separate denominators, serial CPU jobs.'), indent=2)+'\n')
    subprocess.run(command, cwd=ROOT, check=True)
    subprocess.run(['python3','tools/report-m15-foundations.py','--prefix',a.prefix,'--allow-plan-changes',
                    '--title','M17 affected and neighboring controls','--overview','performance-m17-preparation.md'], cwd=ROOT, check=True)


if __name__ == '__main__': main()
