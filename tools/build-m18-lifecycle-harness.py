#!/usr/bin/env python3
"""Add first-prepare observations to an isolated copy of the frozen SQL harness."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import tarfile

ROOT = Path(__file__).resolve().parents[1]


def sha(data):
    return hashlib.sha256(data).hexdigest()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--output', required=True, type=Path)
    parser.add_argument('--jit-info', action='store_true', help='Separate first-use compilation attribution; not acceptance timing.')
    parser.add_argument('--source-manifest', type=Path, help='Use a hash-verified sourceDirectory/sourceFiles snapshot instead of the historical M18 tar.')
    parser.add_argument('--engine', type=Path, help='Frozen reference engine for a newer source snapshot.')
    args = parser.parse_args()
    output = args.output.resolve()
    assert not output.exists(), output
    output.mkdir(parents=True)
    sources, overrides = {}, {}
    if args.source_manifest:
        manifest = args.source_manifest.resolve()
        current = json.loads(manifest.read_text())
        proof = dict(archive=str(manifest.relative_to(ROOT)), sha256=sha(manifest.read_bytes()))
        for name, digest in current['sourceFiles'].items():
            if not (name in ('Directory.Build.props', 'global.json') or
                    name.startswith(('benchmarks/PumaDB.SqlBench/', 'benchmarks/Fixtures/')) and name.endswith(('.cs', '.csproj'))):
                continue
            data = (ROOT/current['sourceDirectory']/name).read_bytes()
            assert sha(data) == digest, name
            sources[name] = digest
            target = output/name
            target.parent.mkdir(parents=True, exist_ok=True)
            target.write_bytes(data)
    else:
        proof = json.loads((ROOT/'benchmarks/results/m18-start-source-manifest.json').read_text())
        archive = ROOT/proof['archive']
        assert sha(archive.read_bytes()) == proof['sha256']
        with tarfile.open(archive) as saved:
            for name, digest in proof['files'].items():
                if not (name in ('Directory.Build.props', 'global.json') or
                        name.startswith(('benchmarks/PumaDB.SqlBench/', 'benchmarks/Fixtures/')) and name.endswith(('.cs', '.csproj'))):
                    continue
                data = saved.extractfile(name).read()
                assert sha(data) == digest, name
                sources[name] = digest
                target = output/name
                target.parent.mkdir(parents=True, exist_ok=True)
                target.write_bytes(data)
    project = output/'benchmarks/PumaDB.SqlBench'
    path = project/'PumaDB.SqlBench.csproj'
    text = path.read_text()
    old = '<ProjectReference Include="../../src/PumaDB/PumaDB.csproj" />'
    assert text.count(old) == 1
    engine = args.engine.resolve() if args.engine else ROOT/'artifacts/performance/m18-start/PumaDB.SqlBench/PumaDB.dll'
    path.write_text(text.replace(old, f'<Reference Include="PumaDB"><HintPath>{engine}</HintPath></Reference>'))
    overrides[str(path.relative_to(output))] = sha(path.read_bytes())
    for name in ('QueryBench.cs', 'BuiltinsBench.cs'):
        path = project/name
        text = path.read_text()
        replacements = {
            'Check(NativeQuery.Prepare(native, test.Sql), native);': '''long firstPrepareStart = firstExecution ? Stopwatch.GetTimestamp() : 0;
                    Check(NativeQuery.Prepare(native, test.Sql), native);
                    double firstNativePrepareMs = firstExecution ? Stopwatch.GetElapsedTime(firstPrepareStart).TotalMilliseconds : 0;''',
            'var preparation = db.Prepare(test.Sql); using Statement? statement = preparation.Statement;': '''long firstPrepareBytes = firstExecution ? GC.GetAllocatedBytesForCurrentThread() : 0;
                    firstPrepareStart = firstExecution ? Stopwatch.GetTimestamp() : 0;
                    var preparation = db.Prepare(test.Sql);
                    double firstManagedPrepareMs = firstExecution ? Stopwatch.GetElapsedTime(firstPrepareStart).TotalMilliseconds : 0;
                    object? firstPrepare = firstExecution ? new {
                        nativeMs = firstNativePrepareMs, managedMs = firstManagedPrepareMs,
                        slowdown = firstManagedPrepareMs / firstNativePrepareMs,
                        allocatedBytes = GC.GetAllocatedBytesForCurrentThread() - firstPrepareBytes,
                        contract = "First prepare of this SQL on its connection, including lazy setup/JIT after existing fixture/BEGIN work. Original family order; not a fresh process per SQL. Excludes plan extraction and execution."
                    } : null;
                    using Statement? statement = preparation.Statement;''',
            'expectedRows, expectedHash, cold,': 'expectedRows, expectedHash, cold, firstPrepare,'
        }
        for before, after in replacements.items():
            assert text.count(before) == 1, (name, before)
            text = text.replace(before, after)
        if args.jit_info:
            for prefix, hook, result in (
                ('prepare', '                    var preparation = db.Prepare(test.Sql);', 'object? firstPrepare = firstExecution ? new {'),
                ('execute', '                            coldStart=firstExecution?Stopwatch.GetTimestamp():0;', 'cold=new {')):
                assert text.count(hook)==1 and text.count(result)==1, (name,prefix)
                counters=f'''long {prefix}Methods=System.Runtime.JitInfo.GetCompiledMethodCount();
                    long {prefix}Il=System.Runtime.JitInfo.GetCompiledILBytes();
                    var {prefix}Thread=System.Runtime.JitInfo.GetCompilationTime(true);
                    var {prefix}Process=System.Runtime.JitInfo.GetCompilationTime();
'''
                text=text.replace(hook,counters+hook)
                text=text.replace(result,result+f'''jit=new {{methods=System.Runtime.JitInfo.GetCompiledMethodCount()-{prefix}Methods,
                    ilBytes=System.Runtime.JitInfo.GetCompiledILBytes()-{prefix}Il,
                    threadMs=(System.Runtime.JitInfo.GetCompilationTime(true)-{prefix}Thread).TotalMilliseconds,
                    processMs=(System.Runtime.JitInfo.GetCompilationTime()-{prefix}Process).TotalMilliseconds}},''')
        path.write_text(text)
        overrides[str(path.relative_to(output))] = sha(path.read_bytes())
    command = ['dotnet', 'build', str(project/'PumaDB.SqlBench.csproj'), '-c', 'Release',
               '--nologo', '--disable-build-servers', '-m:1']
    with (output/'build.log').open('x') as log:
        subprocess.run(command, cwd=ROOT, stdout=log, stderr=subprocess.STDOUT, check=True)
    harness = project/'bin/Release/net10.0'
    # A direct assembly reference does not copy the core project's native
    # content items. Keep the frozen VFS shim beside the supplemental harness.
    native = list(engine.parent.glob('*pumadb_vfs*'))
    assert native, engine.parent
    for file in native:
        shutil.copy2(file, harness/file.name)
    receipt = dict(kind='m18-first-prepare-jit-harness' if args.jit_info else 'm18-first-prepare-harness', sourceArchive=proof['archive'],
        sourceArchiveSha256=proof['sha256'], sourceFiles=sources, sourceOverrides=overrides,
        referenceEngineSha256=sha(engine.read_bytes()), buildCommand=command,
        files={str(p.relative_to(output)):sha(p.read_bytes()) for p in sorted(harness.iterdir()) if p.is_file()},
        scope='Supplemental lifecycle harness only. Adds clocks around existing first native/managed prepares; no extra warmups, fixture changes or production instrumentation. Both engines use this same harness. Original 448 remain on the untouched frozen harness.' +
            (' JIT counters add diagnostic overhead; none of these elapsed values qualifies acceptance.' if args.jit_info else ''))
    (output/'provenance.json').write_text(json.dumps(receipt, indent=2)+'\n')
    print(harness)


if __name__ == '__main__':
    main()
