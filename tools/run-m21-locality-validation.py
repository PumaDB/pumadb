#!/usr/bin/env python3
"""Serial macOS correctness qualification of the frozen M21 locality candidate."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import time
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--archive', default='artifacts/performance/m21-locality-final')
    parser.add_argument('--prefix', default='m21-locality')
    args = parser.parse_args()
    folder = ROOT / 'artifacts/test-results' / args.prefix
    folder.mkdir()
    proof = json.loads((ROOT / args.archive / 'provenance.json').read_text())
    report = dict(runs=[], diskFreeFractions=[])
    output = folder / 'validation-launches.json'
    def save():
        output.write_text(json.dumps(report, indent=2) + '\n')
    cases = [
        ('release', 'PumaDB.Tests', 'Release', None),
        ('debug', 'PumaDB.Tests', 'Debug', 'FullyQualifiedName~Rtree|FullyQualifiedName~Blob|FullyQualifiedName~Payload|FullyQualifiedName~Callback|FullyQualifiedName~Collation|FullyQualifiedName~M21StorageLocality'),
        ('parity', 'PumaDB.SqliteParityTests', 'Release', 'TestCategory=SqliteFast'),
        ('provider', 'PumaDB.Data.Sqlite.Tests', 'Release', None)]
    for label, project, configuration, selection in cases:
        for path, digest in proof['sourceFiles'].items():
            assert sha(ROOT / path) == digest, path
        command = ['dotnet', 'test', f'tests/{project}/{project}.csproj', '-c', configuration,
                   '--no-restore', '--disable-build-servers', '-m:1', '--logger', f'trx;LogFileName={label}.trx',
                   '--results-directory', str(folder)]
        if selection:
            command += ['--filter', selection]
        with (folder / (label + '.log')).open('x') as log:
            process = subprocess.Popen(command, cwd=ROOT, stdout=log, stderr=subprocess.STDOUT)
            try:
                while True:
                    disk = shutil.disk_usage(ROOT)
                    report['diskFreeFractions'].append(disk.free / disk.total)
                    if disk.free / disk.total < .2:
                        raise RuntimeError('20% free disk reserve reached')
                    save()
                    if process.poll() is not None:
                        break
                    time.sleep(2)
            except BaseException:
                process.terminate(); process.wait(); raise
        if process.returncode:
            report['failed'] = dict(label=label, command=command, exitCode=process.returncode)
            save()
            raise RuntimeError('Test run failed: ' + label)
        built = ROOT / 'tests' / project / 'bin' / configuration / 'net10.0'
        hashes = {name: sha(built / name) for name in ('PumaDB.dll', project + '.dll')}
        if configuration == 'Release':
            assert hashes['PumaDB.dll'] == proof['engineSha256']
        counters = ET.parse(folder / (label + '.trx')).getroot().find(
            './/{http://microsoft.com/schemas/VisualStudio/TeamTest/2010}Counters').attrib
        report['runs'].append(dict(label=label, project=project, configuration=configuration,
                                  command=command, hashes=hashes, counters=counters))
        save()
        print(label, counters, flush=True)


if __name__ == '__main__':
    main()
