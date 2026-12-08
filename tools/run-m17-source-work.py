#!/usr/bin/env python3
"""Count owned SQL bytes/decoding/cache hits separately from clean timing."""
import argparse
from datetime import datetime, timezone
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess

ROOT = Path(__file__).resolve().parents[1]
def sha(path): return hashlib.sha256(path.read_bytes()).hexdigest()

def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('--engine', required=True)
    p.add_argument('--prefix', required=True)
    a = p.parse_args()
    target = ROOT/'artifacts/performance'/a.prefix
    assert not target.exists(), target
    shutil.copytree(ROOT/'benchmarks/PumaDB.SqlBench/bin/Release/net10.0', target)
    for name in ('PumaDB.dll', 'PumaDB.pdb'):
        shutil.copy2(ROOT/a.engine/name, target/name)
    result = dict(kind='m17-source-instrumented-work', engineSha256=sha(target/'PumaDB.dll'),
        scope='Process totals include both SQL-consumption variants, two warmups and seven measured batches per variant. Instrumented elapsed time is not acceptance. SqlSourceCopiedBytes counts exact UTF-8 cache keys; SqlDecodedBytes counts input bytes passed to full UTF-8 decoding. It does not count initial string-to-UTF-8 encoding in Execute or infer retained memory.',
        sourceFiles={str(f.relative_to(ROOT)):sha(f) for f in (ROOT/'src/PumaDB').rglob('*.cs') if not {'bin','obj'}.intersection(f.parts)},
        harnessSha256=sha(target/'PumaDB.SqlBench.dll'), runs=[])
    manifest = ROOT/'benchmarks/results'/(a.prefix+'-manifest.json')
    assert not manifest.exists(), manifest
    for case in ('first-use','repeated','changing','alternating','uncached-large','batch'):
        stem = ROOT/'benchmarks/results'/(a.prefix+'-'+case)
        output, work = Path(str(stem)+'.json'), Path(str(stem)+'-work.json')
        assert not output.exists() and not work.exists()
        env = {k:v for k,v in os.environ.items() if not k.startswith('PUMADB_')}
        env.update(DOTNET_TieredCompilation='0', PUMADB_M17_SOURCE_ONLY=case,
            PUMADB_WORK_DIAGNOSTICS=str(work))
        command = ['dotnet',str(target/'PumaDB.SqlBench.dll'),'--m17-source-diagnostics',str(output)]
        with (target/(case+'.log')).open('x') as log:
            subprocess.run(command,cwd=ROOT,env=env,stdout=log,stderr=subprocess.STDOUT,check=True)
        data = json.loads(output.read_text()); counts = json.loads(work.read_text())['counters']
        assert data['managedAssemblySha256']==result['engineSha256'] and len(data['measurements'])==2
        assert all(r['status']=='measured' and r['workload']==case for r in data['measurements'])
        result['runs'].append(dict(case=case,command=command,selection=case,
            counters={k:counts[k] for k in ('SqlSourceCopiedBytes','SqlDecodedBytes','SqlSourceCacheHits')},
            reports={str(f.relative_to(ROOT)):sha(f) for f in (output,work)}))
        manifest.write_text(json.dumps(result,indent=2)+'\n')
        print(case,'complete',flush=True)
    result['completedUtc']=datetime.now(timezone.utc).isoformat()
    manifest.write_text(json.dumps(result,indent=2)+'\n')

if __name__=='__main__': main()
