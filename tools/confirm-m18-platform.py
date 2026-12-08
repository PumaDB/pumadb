#!/usr/bin/env python3
"""Serial M18 confirmation in an isolated Windows/Linux source copy.

Initialize the platform environment first. The original checkout and evidence
are read-only inputs; every output belongs to a fresh confirmation directory.
"""
import argparse
import collections
from datetime import datetime, timezone
import hashlib
import importlib.util
import json
import os
from pathlib import Path
import platform
import shutil
import subprocess
import sys
import time
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]
PROJECTS = ('PumaDB.Tests', 'PumaDB.SqliteParityTests', 'PumaDB.SamplesTests', 'PumaDB.AsyncTests')
NS = {'t': 'http://microsoft.com/schemas/VisualStudio/TeamTest/2010'}


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('stage', choices=('prepare', 'test', 'package', 'performance'))
    parser.add_argument('--prefix', required=True)
    parser.add_argument('--baseline-source', type=Path, required=True)
    parser.add_argument('--native-reference', type=Path, required=True)
    parser.add_argument('--historical-native-inputs', type=Path)
    args = parser.parse_args()
    assert sys.platform in ('win32', 'linux')
    output = ROOT / 'artifacts/qualification' / args.prefix
    output.mkdir(parents=True, exist_ok=True)
    receipt = output / (args.stage + '.json')
    assert not receipt.exists(), 'Preserve previous evidence; inspect the saved commands before retrying.'
    start = args.baseline_source.resolve()
    reference = args.native_reference.resolve()
    assert start != ROOT and reference != ROOT / 'artifacts/native'
    spec = importlib.util.spec_from_file_location('base', ROOT / 'tools/run-m15-baseline.py')
    base = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(base)
    baseline = ROOT / 'artifacts/performance/m18-host-start'
    current = ROOT / 'artifacts/performance/m18-host-final'
    env = {k:v for k,v in os.environ.items() if not k.startswith(('PUMADB_', 'DOTNET_Tiered'))}
    env.update(PYTHONUTF8='1', DOTNET_CLI_TELEMETRY_OPTOUT='1', DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE='true')
    report = dict(complete=False, stage=args.stage, platform=platform.platform(), architecture=platform.machine(),
        startedUtc=datetime.now(timezone.utc).isoformat(), commands=[], tests=[],
        confirmationScriptSha256=sha(Path(__file__)),
        productionSources=base.files_digest(p for p in (ROOT/'src').rglob('*') if p.is_file()
            and p.suffix in ('.cs','.csproj','.c','.h') and not {'bin','obj'} & set(p.parts)))

    def save():
        receipt.write_text(json.dumps(report, indent=2)+'\n', encoding='utf-8')

    def run(name, command, cwd=ROOT, settings=None):
        command = list(map(str, command))
        log = output / (name+'.log')
        assert not log.exists(), log
        print(name, flush=True)
        begin = time.monotonic()
        with log.open('x', encoding='utf-8') as stream:
            result = subprocess.run(command, cwd=cwd, env=env | (settings or {}), stdout=stream, stderr=subprocess.STDOUT)
        report['commands'].append(dict(name=name, command=command, cwd=str(cwd), exitCode=result.returncode,
            seconds=time.monotonic()-begin, log=log.relative_to(ROOT).as_posix(), sha256=sha(log)))
        save()
        print('\n'.join(log.read_text(encoding='utf-8', errors='replace').splitlines()[-5:]), flush=True)
        if result.returncode:
            raise SystemExit(f'{name} failed; retained {log}')

    save()
    if args.stage == 'prepare':
        # A copied, previously qualified oracle is adequate only if every
        # helper's inputs and actual binary match its retained build metadata.
        expected = json.loads((ROOT/'benchmarks/results/m18-start-source-manifest.json').read_text())['files']
        for name, digest in expected.items():
            if name.startswith(('src/', 'tools/native/', 'vendor/sqlite/amalgamation/')):
                assert sha(start/name) == digest, name
        for file in (ROOT/'tools/native').glob('*'):
            if file.suffix in ('.c','.h'):
                assert sha(file) == sha(start/file.relative_to(ROOT)), file
        suffix = '.dll' if os.name == 'nt' else '.so'
        metadata = {}
        for folder in ('default','enabled','codec','vfs','pager','pager-workloads','btree','sql','query','builtins','extensions','api','m15-diagnostics','m16-diagnostics'):
            path = reference/folder/'metadata.json'
            data = json.loads(path.read_text(encoding='utf-8'))
            assert data['sourceId'] == '2026-10-09 15:46:58 be8d059e9a49089ab2dce5ed26dd87aaf598fdc5fbe0b107c0dd758464bcd5e3'
            for name, digest in data.get('helpersSha256', {}).items():
                actual = sha(ROOT/'tools/native'/name)
                if actual != digest:
                    # The qualified Windows oracle predates the Linux port.
                    # Accept only the two known inactive-branch edits, proven
                    # against the exact archived source and Windows preprocessor.
                    assert os.name == 'nt' and name in ('benchmark-clock.h','vfs-benchmark.c'), (folder,name)
                    assert args.historical_native_inputs, 'Supply the exact archived helper sources.'
                    old = json.loads(args.historical_native_inputs.read_text(encoding='utf-8'))[name].encode('utf-8')
                    assert hashlib.sha256(old).hexdigest() == digest, (folder,name,'historical source')
                    command = ['clang','-E','-P','-x','c','-','-I',str(ROOT/'tools/native')]
                    before = subprocess.check_output(command,input=old,cwd=ROOT)
                    after = subprocess.check_output(command,input=(ROOT/'tools/native'/name).read_bytes(),cwd=ROOT)
                    assert before == after, (folder,name,'active Windows code changed')
                    report.setdefault('inactiveWindowsSourceEdits',{})[name] = dict(
                        archivedSha256=digest,currentSha256=actual,gitSource='53ca657b',
                        preprocessedSha256=hashlib.sha256(after).hexdigest(),command=command,
                        reason='Linux-only branches; identical preprocessed Windows source. Original reference binary retained.')
            binaries = list((reference/folder).glob('*'+suffix))
            assert len(binaries) == 1, folder
            if 'librarySha256' in data:
                assert sha(binaries[0]) == data['librarySha256'], folder
            metadata[folder] = dict(metadataSha256=sha(path), binarySha256=sha(binaries[0]), build=data)
        report['nativeInputs'] = metadata
        for destination in (ROOT/'artifacts/native', start/'artifacts/native'):
            # The extracted starting archive contains macOS artifacts. Replace
            # only this isolated copy, never the original host reference.
            if destination.exists(): shutil.rmtree(destination)
            shutil.copytree(reference, destination)
        for name, command in (
            ('sdk',['dotnet','--version']), ('runtimes',['dotnet','--list-runtimes']),
            ('compiler',['clang','--version']), ('existing-checkout',['git','-C',reference.parent.parent,'status','--short'])):
            run(name,command)
        if os.name == 'nt': run('host',['python','tools/windows/platform-info.py'])
        else:
            run('host',['lscpu'])
            run('filesystem',['findmnt','-T',str(ROOT),'-o','SOURCE,FSTYPE,OPTIONS'])
        for source in (ROOT,start):
            run(('current' if source==ROOT else 'start')+'-inventories',[sys.executable,'tools/generate-inventories.py','--artifacts-only'],source)
        for config in ('Debug','Release'):
            run('build-'+config,['dotnet','build','PumaDB.slnx','-c',config,'--disable-build-servers','-m:1','-p:UseSharedCompilation=false'])
        for name in ('generate','generate-functions','generate-runtime','generate-fts-unicode'):
            run(name,[sys.executable,'tools/parser/'+name+'.py','--check',*(['--verify-lemon'] if name=='generate' else [])])
        base.freeze(current)
        # Rebuild the starting source with this host's same compiler and native
        # inputs, then reuse the final harness bytes for the paired comparison.
        for project in sorted({c[1] for c in base.CASES}):
            run('start-'+project,['dotnet','build',f'benchmarks/{project}/{project}.csproj','-c','Release',
                '--disable-build-servers','-m:1','-p:UseSharedCompilation=false'],start)
        for name in ('freeze-m17-candidate.py','run-m15-baseline.py'):
            shutil.copy2(ROOT/'tools'/name,start/'tools'/name)
        shared = start/'artifacts/performance/m18-host-harness'
        shutil.copytree(current,shared)
        run('freeze-start',[sys.executable,'tools/freeze-m17-candidate.py','--archive','artifacts/performance/m18-host-start',
            '--harness','artifacts/performance/m18-host-harness'],start)
        shutil.copytree(start/'artifacts/performance/m18-host-start',baseline)
        for role, folder in (('start',baseline),('final',current)):
            report[role+'Proof'] = json.loads((folder/'provenance.json').read_text())
    elif args.stage == 'test':
        final_sha = json.loads((current/'provenance.json').read_text())['engineSha256']
        for config in ('Debug','Release'):
            for project in PROJECTS:
                name = config+'-'+project
                run(name,['dotnet','test',f'tests/{project}/{project}.csproj','-c',config,'--no-build','--no-restore',
                    '--blame-hang-timeout','5m','--results-directory',output/'tests','--logger','trx;LogFileName='+name+'.trx'])
                trx = output/'tests'/(name+'.trx')
                root = ET.parse(trx).getroot()
                results = root.findall('.//t:UnitTestResult',NS)
                counters = collections.Counter(r.get('outcome') for r in results)
                assert counters['Passed'] > 0 and counters['Failed'] == 0
                engine = ROOT/'tests'/project/'bin'/config/'net10.0/PumaDB.dll'
                if config == 'Release': assert sha(engine) == final_sha
                report['tests'].append(dict(project=project,configuration=config,counts=dict(counters),
                    path=trx.relative_to(ROOT).as_posix(),sha256=sha(trx),engineSha256=sha(engine),
                    exclusions=[dict(name=r.get('testName'),reason=' '.join(r.itertext()).strip()) for r in results if r.get('outcome')=='NotExecuted']))
                save()
                if project == 'PumaDB.SqliteParityTests':
                    run(name+'-audit',[sys.executable,'tests/PumaDB.SqliteParityTests/audit-results.py',trx])
    elif args.stage == 'package':
        packages = output/'packages'
        run('async-package',[sys.executable,'tools/package-m14.py','--output',packages])
        package = packages/'packages/PumaDB.0.1.0-preview.m14.nupkg'
        run('jit-trim-aot-package',[sys.executable,'tools/verify-m13-package.py','--package',package,'--output',output/'package-smokes'])
    else:
        for suffix, runner, extra in (
            ('full','run-m15-foundations.py',[]),
            ('common-untiered','run-m18-common-control.py',['--runtime','untiered']),
            ('common-default','run-m18-common-control.py',['--runtime','default'])):
            prefix=args.prefix+'-'+suffix
            run(suffix,[sys.executable,'tools/'+runner,'--baseline',baseline.relative_to(ROOT),'--current',current.relative_to(ROOT),'--prefix',prefix,*extra])
            run(suffix+'-report',[sys.executable,'tools/report-m15-foundations.py','--prefix',prefix,'--allow-plan-changes','--title','M18 '+prefix,'--overview','performance-m18.md'])
            if suffix=='full': run('ledger',[sys.executable,'tools/report-m18.py','--prefix',prefix])
        wal_prefix=args.prefix+'-wal'
        run('wal-companions',[sys.executable,'tools/run-m15-query-diagnostics.py','--baseline',baseline.relative_to(ROOT),
            '--current',current.relative_to(ROOT),'--prefix',wal_prefix,'--only','coverage','--query-only',
            'checkpoint_sql_NORMAL,checkpoint_sql_FULL,blob_write_64k_NORMAL,blob_write_64k_FULL,eight_readers_one_writer_NORMAL,eight_readers_one_writer_FULL'])
        run('wal-report',[sys.executable,'tools/report-m15-query-diagnostics.py','--prefix',wal_prefix,'--title','M18 '+args.prefix+' WAL companion checks'])
        # Original pager and FTS reports already retain NORMAL/FULL foreground,
        # transaction tails and checkpoint timings. Keep the basic async check
        # separate; none of its eight cases enter the synchronous denominator.
        for repeat in (1,2):
            run('async-'+str(repeat),['dotnet','benchmarks/PumaDB.AsyncBench/bin/Release/net10.0/PumaDB.AsyncBench.dll',
                ROOT/'benchmarks/results'/(args.prefix+'-async-'+str(repeat)+'.json')],settings={'DOTNET_TieredCompilation':'0'})
    for name,digest in report['productionSources'].items(): assert sha(ROOT/name)==digest,name
    report.update(complete=True,completedUtc=datetime.now(timezone.utc).isoformat())
    save()
    print(str(receipt),flush=True)


if __name__ == '__main__':
    main()
