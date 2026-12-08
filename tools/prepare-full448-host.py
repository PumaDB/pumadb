#!/usr/bin/env python3
"""Build a fresh 448-scenario source snapshot with a verified host-native oracle.

Run only inside the extracted snapshot. The existing checkout, reference
libraries and historical benchmark evidence remain read-only inputs.
"""
import argparse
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

ROOT = Path(__file__).resolve().parents[1]


def sha(path):
    for attempt in range(3):
        try:
            return hashlib.sha256(path.read_bytes()).hexdigest()
        except OSError as error:
            # Windows may briefly hold freshly extracted executable images.
            # Retry only input verification; timed measurements never retry.
            if os.name != 'nt' or error.errno not in (13, 22) or attempt == 2:
                raise
            time.sleep(1)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--reference-root', type=Path, required=True)
    parser.add_argument('--reference-archive', default='artifacts/performance/m18-host-final')
    args = parser.parse_args()
    reference = args.reference_root.resolve()
    assert reference != ROOT
    manifest = json.loads((ROOT / 'source-manifest.json').read_text())
    for name, digest in manifest['files'].items():
        assert sha(ROOT / name) == digest, name
    prior_path = reference / args.reference_archive / 'provenance.json'
    prior = json.loads(prior_path.read_text())
    candidate = json.loads((ROOT / 'artifacts/performance/input/provenance.json').read_text())
    assert prior['sqlite']['sourceId'] == candidate['sqlite']['sourceId']
    # The reference proof includes the source inputs as well as the actual
    # per-platform library bytes used in the previous qualified inventory.
    for name, digest in prior['nativeFiles'].items():
        assert sha(reference / name) == digest, name
        if name.startswith(('tools/', 'vendor/')):
            assert sha(ROOT / name) == digest, name
            assert candidate['nativeFiles'][name] == digest, name
    for name, digest in candidate['sourceFiles'].items():
        assert sha(ROOT / name) == digest, name
    native = ROOT / 'artifacts/native'
    assert not native.exists()
    shutil.copytree(reference / 'artifacts/native', native)
    output = ROOT / 'artifacts/full448'
    output.mkdir(parents=True, exist_ok=False)
    (ROOT / 'benchmarks/results').mkdir(parents=True, exist_ok=True)
    (ROOT / 'docs/performance').mkdir(parents=True, exist_ok=True)
    receipt = dict(kind='fresh-full448-host-build', complete=False,
        startedUtc=datetime.now(timezone.utc).isoformat(), platform=platform.platform(),
        architecture=platform.machine(), sourceManifestSha256=sha(ROOT / 'source-manifest.json'),
        referenceRoot=str(reference), referenceProvenanceSha256=sha(prior_path),
        candidateEngineSha256=candidate['engineSha256'], commands=[])
    env = {k: v for k, v in os.environ.items() if not k.startswith(('PUMADB_', 'DOTNET_Tiered'))}
    env.update(DOTNET_CLI_TELEMETRY_OPTOUT='1', DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE='true')

    def save():
        (output / 'prepare.json').write_text(json.dumps(receipt, indent=2) + '\n', encoding='utf-8')

    def run(name, command):
        path = output / (name + '.log')
        print(name, flush=True)
        begin = time.monotonic()
        with path.open('x', encoding='utf-8') as log:
            result = subprocess.run(command, cwd=ROOT, env=env, stdout=log, stderr=subprocess.STDOUT)
        receipt['commands'].append(dict(name=name, command=command, exitCode=result.returncode,
            seconds=time.monotonic() - begin, log=path.relative_to(ROOT).as_posix(), sha256=sha(path)))
        save()
        print('\n'.join(path.read_text(encoding='utf-8', errors='replace').splitlines()[-6:]), flush=True)
        assert result.returncode == 0, name

    save()
    run('sdk', ['dotnet', '--version'])
    run('runtimes', ['dotnet', '--list-runtimes'])
    run('compiler', ['clang', '--version'])
    if os.name == 'nt':
        run('host', [sys.executable, 'tools/windows/platform-info.py'])
    else:
        run('host', ['lscpu'])
        run('filesystem', ['findmnt', '-T', str(ROOT), '-o', 'SOURCE,FSTYPE,OPTIONS'])
    spec = importlib.util.spec_from_file_location('baseline', ROOT / 'tools/run-m15-baseline.py')
    base = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(base)
    for project in sorted({case[1] for case in base.CASES}):
        run('build-' + project, ['dotnet', 'build', f'benchmarks/{project}/{project}.csproj',
            '-c', 'Release', '--disable-build-servers', '-m:1', '-p:UseSharedCompilation=false'])
    proof = base.freeze(ROOT / 'artifacts/performance/current', ROOT / 'artifacts/performance/input')
    assert proof['sourceFiles'] == candidate['sourceFiles']
    for project in sorted({case[1] for case in base.CASES}):
        name = project + '/' + project + '.dll'
        assert proof['archiveFiles'][name] == candidate['archiveFiles'][name], name
    base.validate_archive(ROOT / 'artifacts/performance/current', proof)
    receipt.update(complete=True, completedUtc=datetime.now(timezone.utc).isoformat(),
        engineSha256=proof['engineSha256'], provenanceSha256=sha(ROOT / 'artifacts/performance/current/provenance.json'))
    save()
    print(json.dumps({k: receipt[k] for k in ('complete', 'platform', 'engineSha256')}, indent=2))


if __name__ == '__main__':
    main()
