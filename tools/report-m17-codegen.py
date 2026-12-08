#!/usr/bin/env python3
"""Validate retained disassembly without rewriting earlier codegen observations."""
import argparse
import hashlib
import importlib.util
import json
from pathlib import Path

ROOT=Path(__file__).resolve().parents[1]
spec=importlib.util.spec_from_file_location('capture',ROOT/'tools/run-m17-codegen.py')
capture=importlib.util.module_from_spec(spec);spec.loader.exec_module(capture)


def sha(path):return hashlib.sha256(path.read_bytes()).hexdigest()


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--prefix',required=True)
    args=parser.parse_args();runs=[];evidence={}
    for path in sorted((ROOT/'benchmarks/results').glob('m17-*-codegen.json')):
        proof=json.loads(path.read_text())
        if proof.get('kind')!='m17-generated-code-diagnostic' or not proof.get('completedUtc'):continue
        evidence[str(path.relative_to(ROOT))]=sha(path)
        for run in proof['runs']:
            log=ROOT/run['log'];assert sha(log)==run['logSha256']
            raw=ROOT/run['report'];assert sha(raw)==run['reportSha256']
            blocks=capture.code_blocks(log.read_text())
            runs.append(dict(source=str(path.relative_to(ROOT)),role=run['role'],runtime=run['runtime'],
                engineSha256=proof[run['role']]['engineSha256'],log=run['log'],logSha256=run['logSha256'],
                completeListings=sum(b['completeArm64Listing'] for b in blocks),
                inconclusiveListings=sum(not b['completeArm64Listing'] for b in blocks),code=blocks))
    caveat=('Supersedes earlier parsed byte sizes and normalized hashes for attribution, while retaining their original receipts. '
            'Concurrent JIT output can interleave method headers, bodies and footers. Only complete ARM64 listings with matching '
            'instruction counts and monotonic offsets receive a byte size; all others remain inconclusive, including literal-pool '
            'or alignment cases. Earlier normalization also erased hexadecimal offsets/constants, so its matching hashes are '
            'not proof of identical machine code. Validated instruction hashes preserve all literals and addresses. '
            'Disassembly is diagnostic; no timing here qualifies performance.')
    output=ROOT/'benchmarks/results'/(args.prefix+'-validated-codegen.json');assert not output.exists(),output
    output.write_text(json.dumps(dict(kind='m17-validated-generated-code',caveat=caveat,evidence=evidence,runs=runs),indent=2)+'\n')
    lines=['# M17 generated-code validation','',caveat,'',
        '| Capture / runtime / role | Complete listings | Inconclusive listings |',
        '| --- | ---: | ---: |']
    for run in runs:
        lines.append(f"| {Path(run['source']).name} / {run['runtime']} / {run['role']} | {run['completeListings']} | {run['inconclusiveListings']} |")
    lines+=['',f'[Per-method validated sizes, tiers, instruction hashes and raw-log hashes](../../benchmarks/results/{output.name}).','']
    (ROOT/'docs/performance'/('performance-'+args.prefix+'-codegen-validation.md')).write_text('\n'.join(lines))
    print(len(runs),'validated captures')


if __name__=='__main__':main()
