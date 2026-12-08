#!/usr/bin/env python3
"""Pin actual Tcl selectors and explicit managed/runtime/build dispositions."""
import argparse
import hashlib
import json
from pathlib import Path
import re
from admission import ROOT, STATE, sha

GROUPS = [
    ('full quick veryquick extraquick nofaultsim coverage-analyze coverage-pager coverage-sorter coverage-wal queryplanner window fts3 fts5 fts5-light rtree',
     'source-selection', 'Complete source/case owners in corpus-reconciliation.json; FTS3 public alias and optional FTS grammar are individually excluded. Source selection is not an additional execution claim.'),
    ('wal utf16 mmap', 'mapped-runtime', 'M19PermutationTests: full Cartesian NORMAL/FULL, all three encodings, mmap 0/256MiB, page 512/1024/4096/65536, cache 2/64, temp 1/2, FK and recursive triggers both values. Original WAL savepoint6=100 remains in M19.10 schedules.'),
    ('exclusive', 'mapped-runtime', 'Existing M19.10 locking/exclusive source schedules and WAL reopen/ownership tests; locking_mode=EXCLUSIVE is retained.'),
    ('no_optimization', 'mapped-runtime', 'M19PermutationTests exercises every managed TestOptimizations flag and Supported/None; M19.12 optfuzz runs complete retained inputs. Native-only optimizer bits have no managed implementation ABI.'),
    ('singlethread multithread fullmutex nomutex threads', 'mapped-lifetime', 'M19.10 original thread1/thread2/thread3/thread4 and WAL actor schedules map independent connections, shared connection serialization, barriers, BUSY and close. Native process-global mutex replacement/flag ABI is excluded; platform reruns belong to M19.14.'),
    ('autovacuum_crash autovacuum_ioerr safe_append', 'mapped-storage', 'M19.10 complete VFS fault/crash, auto-vacuum and device-characteristic schedules retain WAL equivalents; original rollback-journal branches stay explicitly excluded.'),
    ('persistent_journal persistent_journal_error no_journal no_journal_error truncate_journal exclusive-truncate inmemory_journal journaltest',
     'excluded-journal-policy', 'Rollback journal modes/test_journal sync ordering are excluded by product scope. In this pin even no_journal selects PERSIST; names are not used to infer OFF mode. Independent SQL retains ordinary source owners.'),
    ('atomic-batch-write sorterref', 'excluded-build-profile', 'SQLITE_ENABLE_BATCH_ATOMIC_WRITE plus device capability, or SQLITE_ENABLE_SORTER_REFERENCES: optional native configuration absent from the retained product.'),
    ('memsubsys1 memsubsys2 pcache0 pcache10 pcache50 pcache90 pcache100 nolookaside no_mutex_try',
     'native-internal-counterpart', 'Native global allocator/page-cache/mutex hooks are not CLR APIs. Complete mallocAll and M19.10 resource/eviction/fault schedules plus the runtime cache matrix exercise actual managed resources; no native allocation-position equivalence is claimed.'),
    ('memsys3 memsys5 memsys5-2', 'excluded-native-allocator', 'Optional mem3/mem5 allocators are not the managed allocation model; M19.12 original native fuzzdata5 validates its original memsys5 profile separately.'),
    ('rbu session session_eec session_strm lsm1', 'excluded-module', 'Optional RBU/session/LSM1 APIs are outside the default+FTS4+FTS5+RTREE product profile; selectors do not turn module fixtures into default engine tests.'),
    ('prepare', 'excluded-legacy-api', 'Deprecated sqlite3_prepare ABI and its legacy error reporting are excluded; public owned Prepare/reprepare, schema changes, limits and tails retain M19.6 coverage.'),
    ('onefile', 'excluded-demo-vfs', 'Native test_onefile.c demonstration stores rollback journals inside one file. It is not the platform WAL VFS; independent SQL has ordinary source owners.'),
    ('maindbname', 'excluded-native-config', 'SQLITE_DBCONFIG_MAINDBNAME is an explicit native configuration boundary; PumaDB main/temp naming remains fixed. ATTACH/schema-name behavior is covered independently.'),
    ('shell', 'mixed-cli-boundary', 'CLI rendering/options/.commands are outside the library API. Independent SQL/API assertions resolve through mixed-source-reviews and the M19.13 shell9 counterparts.'),
    ('valgrind valgrind-nolookaside vfslog', 'native-instrumentation', 'Native Valgrind/VFS logging/allocator builds are diagnostic configurations, not C# compiler settings. Actual managed file counts, resources and fault observations are retained.'),
    ('win_unc_locking', 'native-platform-internal', 'Native single-file-descriptor UNC locking switch has no equivalent macOS knob. Windows WAL/shared-memory correctness has named M19.10 host owners; their final cross-host confirmation remains M19.14.')
]


def generate(capture):
    rows=[json.loads(line) for line in capture.read_text().splitlines()]
    mappings={}
    for names,kind,reason in GROUPS:
        for name in names.split():
            assert name not in mappings
            mappings[name]=(kind,reason)
    suites=[r for r in rows if r['kind']=='suite']
    assert {r['name'] for r in suites}==set(mappings), 'Unreviewed or stale permutation'
    source=ROOT/'vendor/sqlite/source'
    result=[]
    for row in suites:
        kind,reason=mappings[row['name']]
        members=[]
        for name in row['members']:
            path=Path(name)
            assert path.is_relative_to(source), name
            relative=path.relative_to(source).as_posix()
            if not path.is_file():
                assert row['name']=='queryplanner' and relative in ('test/tkt-94c04eaadb.test','test/where8m.test'), name
                members.append(dict(path=relative,sha256=None,disposition='stale-upstream-selector',
                    review='Name is present in permutations.test but absent from the entire pinned official archive. No acquired source/case exists to execute; not a skipped or passing test.'))
            else:members.append(dict(path=relative,sha256=sha(path)))
        options={v['key']:v['value'].replace(str(source),'${SQLITE_SOURCE}') for v in row['options'] if v['key']!='-files'}
        result.append(dict(name=row['name'],disposition=kind,review=reason,options=options,members=members))
    builds=[]
    for row in rows:
        if row['kind']!='build':continue
        builds.append(dict(name=row['name'],originalFlags=row['value'],
            disposition='native-C-build-profile',
            review='Preserve all flags verbatim: native compiler/ABI/sanitizer/allocator options do not map to CLR flags. Retained SQL/storage options map through the runtime matrix and individual source guards. Optional modules, deprecated APIs and rollback policies remain excluded; Debug/Release managed builds and host VFS validation are separate lanes.'))
    assert len(builds)==26
    main=(source/'main.mk').read_text()
    targets=[dict(line=i,text=line) for i,line in enumerate(main.splitlines(),1)
             if re.match(r'^[A-Za-z0-9_.$()/-][^=]*:',line) and not line.startswith('#')]
    return dict(schemaVersion=1,inputs=[dict(path=p,sha256=sha(source/p)) for p in
        ('test/permutations.test','test/testrunner_data.tcl','main.mk','test/testrunner.tcl','test/tester.tcl')],
        suites=result,builds=builds,routes=[r for r in rows if r['kind'] in ('tcltest','extra','all-configs','malloc-selection')],
        makeTargets=targets,
        targetMapping=dict(fuzztest='M19.12 public-review/fuzz-corpus/public-seeds',
            sourcetest='Pinned full archive/hash/generator and license checks; native C amalgamation symbol/compiler checks have no managed test cases.',
            mptest='M19.10 storage-reconciliation and multiprocess owners',threadtest='M19.10 thread/WAL/host owners',
            tcltest='Exact suites/members above plus corpus-reconciliation source/case owners',
            speedtest='M19.13 public speed companions; original 448 metrics stay separate',
            other='Build/code-generation/install/docs targets are dependencies, not independent SQL assertions. Their complete target text is retained above.'),
        boundary='Mapping, not a claim to have run the whole corpus under every Cartesian product. Config assertions and execution receipts are independently qualified.')


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--capture',type=Path,default=ROOT/'artifacts/m19-reconcile/permutation-native-selection-3.jsonl')
    parser.add_argument('--write',action='store_true')
    args=parser.parse_args();result=generate(args.capture)
    path=STATE/'permutations.json'
    if args.write:path.write_text(json.dumps(result,indent=2)+'\n')
    else:assert json.loads(path.read_text())==result,'Permutation review drift'
    print(json.dumps(dict(suites=len(result['suites']),builds=len(result['builds']),makeTargets=len(result['makeTargets']))))
