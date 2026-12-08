#!/usr/bin/env python3
"""Reconcile every fuzz-named public source and reproduce M19.12 inventories."""
import argparse
from collections import Counter
import gzip
import json
from pathlib import Path
import re

from fuzz_corpus import inventory as fuzz_inventory
from public_seeds import generate as seed_inventory
from sample_corpus import inventory as sample_inventory
from public_tcl import FILES, ROOT, SUITE, filehash

SOURCE = ROOT / 'vendor/sqlite/source'


def review():
    routes = {}

    def route(paths, disposition, owner, reason):
        for path in paths:
            assert path not in routes
            routes[path] = dict(path=path, sha256=filehash(SOURCE/path),
                                disposition=disposition, owner=owner, review=reason)

    route([f'test/fuzzdata{i}.db' for i in range(1, 9)], 'execute', 'fuzz-corpus.json.gz',
          'All original DB/SQL combinations; raw and decoded payload hashes, actual driver selection and configuration.')
    route(FILES, 'execute', 'public-tcl.json.gz',
          'Complete original expanded Tcl population in both WAL durability modes; exact reviewed counterparts in exclusions.json.')
    route(['test/fuzz_malloc.test'], 'execute', 'public-seeds.json; PublicTclCorpusPorts',
          'All 120 accepted original inputs, original native allocator campaign, complete transient/persistent managed resource schedules.')
    route(['test/dbfuzz2-seed1.db', 'test/optfuzz-db01.c'], 'execute', 'public-seeds.json',
          'Original database bytes. Full applicable dbfuzz2 command sequence; additional deterministic optfuzz optimizer comparisons.')
    route(['test/dbfuzz.c', 'test/dbfuzz2.c', 'test/ossfuzz.c', 'test/fuzzcheck.c', 'test/fuzzinvariants.c', 'test/optfuzz.c'],
          'driver', 'Worker/FuzzCorpus.cs; Worker/FuzzInvariants.cs; Worker/PublicSeedCorpus.cs',
          'Reviewed original driver semantics; native original fuzzcheck run and verbatim decoder/invariant controls retained separately.')
    route(['test/fuzz_common.tcl'], 'helper', 'public-tcl.json.gz; public-seeds/fuzz-malloc-inputs.json',
          'Original generator executes through unchanged Tcl sources, including all native-accepted fuzzy malloc expressions.')
    route(['test/optfuzz-db01.txt'], 'recipe', 'public-seeds/optfuzz.db',
          'Generation recipe; use the authoritative embedded C image instead of regenerating volatile random data.')
    route(['tool/fuzzershell.c'], 'driver-outside-library', 'fuzz-corpus.json.gz; public-seeds.json',
          'CLI AFL/SQL harness with caller-supplied files, no separate retained input corpus. Library SQL inputs are owned above; CLI option parsing and optional generate_series are outside scope.')
    for name, owner in [('ext/fts5/test/fts5fuzz1.test', 'fts-reviews.json'),
                        ('test/fts3fuzz001.test', 'fts-reviews.json'),
                        ('ext/rtree/rtreefuzz001.test', 'rtree-schedules.json')]:
        manifest = json.loads((SUITE/owner).read_text())
        original = next(f for f in manifest['files'] if f['path'] == name)
        assert original.get('sha256', original.get('sourceSha256')) == filehash(SOURCE/name)
        route([name], 'existing-owner', owner, 'Retains the completed M19.7–M19.9 source and branch owners; no duplicate coverage claim.')
    route(['ext/misc/fuzzer.c', 'test/fuzzer1.test', 'test/fuzzer2.test', 'test/fuzzerfault.test'],
          'excluded-feature', None, 'Optional fuzzer virtual-table extension is disabled by default and outside the PumaDB product profile.')
    route(['ext/session/changesetfuzz.c', 'ext/session/changesetfuzz1.test', 'test/sessionfuzz.c', 'test/sessionfuzz-data1.db'],
          'excluded-feature', None, 'Session/changeset extension is disabled by default and outside the PumaDB product profile.')
    discovered = {p.relative_to(SOURCE).as_posix() for p in SOURCE.rglob('*') if p.is_file() and 'fuzz' in p.name.lower()}
    assert set(routes) == discovered, dict(missing=sorted(discovered-set(routes)), stale=sorted(set(routes)-discovered))
    return dict(schemaVersion=1, sourceFiles=[routes[k] for k in sorted(routes)],
        profile=dict(
            supportedDbConfigMasks='0x0001,0x0002,0x0004,0x0008,0x0020,0x0040,0x0200,0x2000',
            excludedDbConfigMasks={
                '0x0010': 'Trigger EQP opcode instrumentation; no SQLite bytecode ABI in the managed engine.',
                '0x0080': 'Legacy ALTER TABLE mode is outside the modern product profile.',
                '0x0100': 'Optional STMT_SCANSTATUS instrumentation.',
                '0x0400': 'Experimental STRICT_AGGREGATE is absent from the pinned default SQLite build.',
                '0x0800/0x1000': 'Legacy double-quoted string literals remain disabled in the strict product profile.'},
            optimizerControls='Original mask retained; managed engine applies its supported test controls. Additional optfuzz queries run with all supported controls on and off.',
            optionalNativeModules='Original fuzzcheck enables extra modules, recovery, bytecode/internal helpers and MEMSYS5. Its passing run is supplemental native evidence; module-dependent SQL errors in the product-profile driver are not feature parity claims.',
            memory='runSql private files: 10,000,000 bytes; combined/dbfuzz2: 104,857,600 bytes. Native combined hard heap: 100,000,000; OSS: 20,000,000. Original fuzzdata5 MEMSYS5 config is 10,000,000 and verified in the unchanged native driver. Managed GC/RSS and owned-resource failure schedules do not model individual native malloc positions.',
            journaling='Original bytes retained. Private managed writable images convert only recognized 1/1 rollback headers to 2/2 WAL headers; original combined native driver converts 2/2 to 1/1. Read-only sample/WAL images are copied unchanged.',
            corruption='Fuzz drivers accept SQL/corruption errors, reject crashes/leaks/invariant violations; valid samples and deterministic optimizer controls compare complete typed results.',
            hostBoundaries='No debug output, host temp-directory mutation, process-global hard-heap PRAGMA, or non-WAL journal transitions in the product-profile driver. Authorizer receipts name every denied operation.'))


def verify_reproduction():
    # Two independent generator invocations must agree with the checked-in
    # payloads. Neither invocation rewrites them during qualification.
    cases = [(SUITE/'fuzz-corpus.json.gz', fuzz_inventory, True),
             (SUITE/'sample-corpus.json', sample_inventory, False),
             (SUITE/'public-seeds.json', lambda: seed_inventory(write=False), False)]
    results = []
    for path, generator, compressed in cases:
        expected = json.load(gzip.open(path, 'rt')) if compressed else json.loads(path.read_text())
        first, second = (json.loads(json.dumps(generator())) for _ in range(2))
        assert first == second == expected, 'Non-reproducible inventory: ' + path.name
        results.append(dict(path=path.relative_to(ROOT).as_posix(), sha256=filehash(path),
                            records=sum(len(f.get('cases', [])) for f in expected['files'])))
    return results


def verify_native():
    folder = ROOT/'artifacts/m19-public/native-original'
    execution = json.loads((folder/'execution.json').read_text())
    assert execution['exitCode'] == 0 and execution['stop'] is None
    assert execution['minimumFreeFraction'] >= .20
    manifest = json.load(gzip.open(SUITE/'fuzz-corpus.json.gz', 'rt'))
    log = (folder/'execution.log').read_text()
    counts = re.findall(r'fuzzcheck (fuzzdata\d\.db): 0 errors out of (\d+) tests,', log)
    assert len(counts) == 8
    cumulative = 0
    for original, (name, count) in zip(manifest['files'], counts):
        assert Path(original['path']).name == name
        assert filehash(folder/'corpora'/name) == original['sha256']
        cumulative += len(original['cases'])
        assert int(count) == cumulative, 'Original native cumulative population drift'
    return dict(cases=cumulative, executableSha256=filehash(folder/'fuzzcheck'),
                reportSha256=filehash(folder/'execution.json'), logSha256=filehash(folder/'execution.log'))


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--write', action='store_true')
    parser.add_argument('--reproduce', action='store_true')
    args = parser.parse_args()
    result = review(); path = SUITE/'public-review.json'
    if args.write: path.write_text(json.dumps(result, indent=2)+'\n')
    else: assert json.loads(path.read_text()) == result, 'Public source review drift'
    print(json.dumps(dict(files=len(result['sourceFiles']),
        dispositions=Counter(f['disposition'] for f in result['sourceFiles']),
        reproduction=verify_reproduction() if args.reproduce else None,
        originalNative=verify_native()), indent=2))
