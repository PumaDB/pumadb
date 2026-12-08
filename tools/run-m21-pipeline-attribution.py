#!/usr/bin/env python3
"""Compare work counts in isolated instrumented before/after engines, never timing."""
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess

ROOT=Path(__file__).resolve().parents[1]
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()


def main():
    folder=ROOT/'artifacts/performance/m21-pipeline-attribution'
    assert not folder.exists();folder.mkdir()
    manifest=ROOT/'benchmarks/results/m21-pipeline-attribution.json';assert not manifest.exists()
    report=dict(kind='instrumented-m21-work-attribution',timingIsAcceptance=False,runs=[])
    cases=[('queries',x) for x in ['scan','join','full_join','aggregate','sort_top100','correlated_subquery','derived_table',
            'distinct_collation','or_in','intersect','window_rank','window_frame']]
    cases += [('builtins',x) for x in ['json_text_extract','jsonb_extract','json_mutate','jsonb_mutate','json_patch','json_each','json_tree']]
    cases += [('parity-functions',x) for x in ['median_unsorted','median_distinct','median_expression','percentiles_grouped','percentiles_sliding_128']]
    for role,archive in [('baseline','m21-prepare-p3'),('current','m21-json-j1')]:
        source=folder/role/'source';shutil.copytree(ROOT/'artifacts/performance'/(archive+'-source'),source)
        engine=source/'src/PumaDB';f=engine/'Core/WorkDiagnostics.cs'
        text=f.read_text().replace('RecordDecodes, DecodedFields,','JsonHeaderReads, JsonRenderNodes, RecordDecodes, DecodedFields,')
        f.write_text(text)
        f=engine/'Json/JsonBinary.cs';text=f.read_text()
        anchor='{if(!TryHeader(Data.Span,at,out int header,out size))'
        assert anchor in text
        f.write_text(text.replace(anchor,'{WorkDiagnostics.Count(WorkCounter.JsonHeaderReads);if(!TryHeader(Data.Span,at,out int header,out size))'))
        f=engine/'Json/JsonBinary.Values.cs';text=f.read_text()
        anchor='if(depth>1000)throw TooDeep();byte type=Type(at);'
        assert anchor in text
        f.write_text(text.replace(anchor,'WorkDiagnostics.Count(WorkCounter.JsonRenderNodes);'+anchor))
        output=folder/role/'build'
        with (folder/role/'build.log').open('x') as log:
            subprocess.run(['dotnet','build',str(engine/'PumaDB.csproj'),'-c','Release','--disable-build-servers',
                '-m:1','--nologo','-p:DefineConstants=PUMADB_WORK_DIAGNOSTICS','-o',str(output)],
                cwd=ROOT,stdout=log,stderr=subprocess.STDOUT,check=True)
        harness=folder/role/'harness';shutil.copytree(ROOT/'artifacts/performance'/archive/'PumaDB.SqlBench',harness)
        for name in ['PumaDB.dll','PumaDB.pdb']:shutil.copy2(output/name,harness/name)
        for family,case in cases:
            stem='m21-work-'+role+'-'+case
            path=ROOT/'benchmarks/results'/(stem+'.json')
            work=ROOT/'benchmarks/results'/(stem+'-counts.json')
            env={k:v for k,v in os.environ.items() if not k.startswith(('PUMADB_','DOTNET_Tiered'))}
            env.update(DOTNET_TieredCompilation='0',PUMADB_WORK_DIAGNOSTICS=str(work))
            env['PUMADB_QUERY_ONLY' if family=='queries' else 'PUMADB_BUILTINS_ONLY']=case
            with (folder/(stem+'.log')).open('x') as log:
                subprocess.run(['dotnet',str(harness/'PumaDB.SqlBench.dll'),'--'+family,str(path)],
                    cwd=ROOT,env=env,stdout=log,stderr=subprocess.STDOUT,check=True)
            data=json.loads(path.read_text());assert len(data['measurements'])==2
            assert all(r['status']=='measured' and not r['error'] for r in data['measurements'])
            report['runs'].append(dict(role=role,family=family,case=case,engineSha256=sha(output/'PumaDB.dll'),
                report=str(path.relative_to(ROOT)),sha256=sha(path),counts=str(work.relative_to(ROOT)),countsSha256=sha(work)))
            manifest.write_text(json.dumps(report,indent=2)+'\n')
            print(stem,'complete',flush=True)
    report['complete']=True;manifest.write_text(json.dumps(report,indent=2)+'\n')

if __name__=='__main__':main()
