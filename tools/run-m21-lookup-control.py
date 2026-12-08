#!/usr/bin/env python3
"""Isolate original lookup/maintenance cases without changing work or GC policy."""
import argparse
import importlib.util
import json
import os
from pathlib import Path
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location('paired', ROOT/'tools/run-m15-foundations.py')
paired = importlib.util.module_from_spec(spec); spec.loader.exec_module(paired)
base = paired.baseline


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('--baseline', required=True)
    p.add_argument('--current', required=True)
    p.add_argument('--prefix', required=True)
    p.add_argument('--cases', nargs='+', required=True)
    p.add_argument('--family',choices=('fts-lookup','fts-merge','parity-maintenance'),default='fts-lookup')
    a = p.parse_args()
    archives = {r:ROOT/getattr(a,r) for r in ('baseline','current')}
    proofs = {r:paired.validate(d) for r,d in archives.items()}
    harnesses = {r:d/'PumaDB.SqlBench/PumaDB.SqlBench.dll' for r,d in archives.items()}
    assert len({base.digest(f) for f in harnesses.values()}) == 1
    manifest = ROOT/'benchmarks/results'/(a.prefix+'-manifest.json')
    assert not manifest.exists()
    report = dict(kind='m21-isolated-'+a.family, configuration=dict(vars(a), repeats=2),
        startedUtc=base.now(), provenance=proofs, scriptSha256=base.digest(Path(__file__)), runs=[],
        caveat='Original filtered FTS cases, SQL, fixture sizes, warmups, seven alternating samples and GC policy. Two AB/BA processes. Isolation removes preceding-family allocation history; it never replaces the original 448 or full-family regression observations.')
    env = {k:v for k,v in os.environ.items() if not k.startswith(('PUMADB_','DOTNET_Tiered'))}
    setting={'fts-lookup':'PUMADB_FTS_LOOKUP_ONLY','fts-merge':'PUMADB_FTS_MERGE_ONLY',
             'parity-maintenance':'PUMADB_PARITY_MAINTENANCE_ONLY'}[a.family]
    env.update(DOTNET_TieredCompilation='0');env[setting]=','.join(a.cases)
    expected = {}
    for repeat in (1,2):
        for role in ('baseline','current') if repeat==1 else ('current','baseline'):
            stem=f'{a.prefix}-{role}-{repeat}'
            output=ROOT/'benchmarks/results'/(stem+'.json'); assert not output.exists()
            command=['dotnet',str(harnesses[role]),'--'+a.family,str(output)]
            with (ROOT/'artifacts/performance'/(stem+'.log')).open('x') as log:
                subprocess.run(command,cwd=ROOT,env=env,stdout=log,stderr=subprocess.STDOUT,check=True)
            data=json.loads(output.read_text())
            assert data['managedAssemblySha256']==proofs[role]['engineSha256']
            assert {r['workload'] for r in data['measurements']}==set(a.cases)
            for row in data['measurements']:
                fields={
                    'fts-lookup':('sql','rows','batches','tableOptions','operationsPerRepeat','rotating','checksum'),
                    'fts-merge':('sql','durability','work','mode','operations','tableOptions','checksum'),
                    'parity-maintenance':('rows','sourcePageSize','destinationPageSize','blobBytes','indexed','existingRows','contract','timedOperation')
                }[a.family]
                contract={k:row[k] for k in fields}
                assert expected.setdefault(row['workload'],contract)==contract
            report['runs'].append(dict(family=a.family,role=role,repeat=repeat,command=command,
                settings={setting:env[setting]},
                engineSha256=proofs[role]['engineSha256'],harnessSha256=base.digest(harnesses[role]),
                reports=[dict(family=a.family,path=str(output.relative_to(ROOT)),sha256=base.digest(output))]))
            base.write(manifest,report);print(stem,'complete',flush=True)
    for role,archive in archives.items(): assert paired.validate(archive)==proofs[role]
    report['completedUtc']=base.now();base.write(manifest,report)
    subprocess.run([sys.executable,'tools/report-m20-controls.py',a.prefix],cwd=ROOT,check=True)


if __name__=='__main__': main()
