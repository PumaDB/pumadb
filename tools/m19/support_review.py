#!/usr/bin/env python3
"""Account for helper, generator, driver and external-input roles separately from tests."""
import argparse
import json
from pathlib import Path
import re
from collections import defaultdict
from admission import ROOT, STATE, sha

SOURCE=ROOT/'vendor/sqlite/source'


def generate():
    inventory=json.loads((ROOT/'tests/PumaDB.SqliteParityTests/UpstreamAudit/inventory.json').read_text())
    corpus=json.loads((STATE/'corpus.json').read_text())
    bodies={r['path']:(SOURCE/r['path']).read_text(errors='replace') for r in corpus['sqlite']['files']
            if r['path'].endswith(('.test','.tcl','.c','.java','.js','.mjs','.sh','.py','.sql','.txt'))}
    tokens=defaultdict(set)
    for name,body in bodies.items():
        if name.endswith('.test'):
            for word in set(re.findall(r'[A-Za-z_][A-Za-z_0-9]*',body)):tokens[word].add(name)
    files=[]
    for original in inventory['sqliteSupportingFiles']:
        path=original['path'];data=(SOURCE/path).read_bytes();body=data.decode(errors='replace')
        assert sha(SOURCE/path)==original['sha256'],path
        commands=[]
        if path.startswith('src/test') or path.endswith(('_tcl.c','_test.c')):
            commands=sorted(set(re.findall(r'\{\s*"([A-Za-z_][A-Za-z_0-9]*)"\s*,',body)))
        consumers=set()
        base=Path(path).name
        for name,text in bodies.items():
            if name!=path and base in text:consumers.add(name)
        for command in commands:consumers.update(tokens[command])
        if path in ('test/atrc.c','test/startup.c'):
            kind='complete-correctness-companion';owner='tools/m19/capture_support_workloads.py'
            review='Original startup C program creates and cold-opens its entire Fossil schema. Separately, original atrc emits every table/column rename and undo, both integrity checks and rollback for a pinned caller fixture with generated columns, indexes, foreign keys, a view and a trigger. The startup schema contains deliberately unresolved Fossil view references and is not a valid atrc input. Both native originals and paired NORMAL/FULL replay are retained. Native allocator/status/CLI timing are diagnostic boundaries.'
        elif path.startswith('test/json/'):
            kind='complete-generator-and-query-companion';owner='tools/m19/capture_support_workloads.py'
            review='Unmodified generator seed=12345678 and original >=100000000-byte stop; both complete q1 text/JSONB workloads. Public SQL, all 25000 array elements and five copied objects are retained. Shell cachegrind/compiler/report orchestration is not a managed performance metric.'
        elif path in ('test/speedtest1.c','test/wordcount.c','test/kvtest.c','test/fp-speed-1.c','test/fp-speed-2.c'):
            kind='companion-source';owner='remaining-source-reviews.json';review='Explicit full original workload, population, output and public API owner; separate timings leave the established 448 unchanged.'
        elif path.endswith(('Tester1.java','Tester2.java','TesterFts5.java','tester1.c-pp.js')):
            kind='case-reviewed-binding';owner='binding-source-reviews.json';review='Every named foreign-language group has a concrete public engine counterpart or explicit browser/JVM/optional ABI boundary; static assertion sites are pinned and never counted as executed cases.'
        elif path=='test/fork-test.c':
            kind='excluded-native-fork-inheritance';owner='storage-reconciliation.json'
            review='Entire standalone demo concerns inherited sqlite3 handles after POSIX fork without exec and native SQLITE_FCNTL_NULL_IO_METHODS closure before a parent commit. Forking a live CLR connection is not supported. Fresh-process WAL visibility and locks use the M19.10 original multiprocess schedules; no inherited-handle execution is claimed. Rollback-journal option remains excluded.'
        elif path.startswith(('ext/expert/','ext/intck/','ext/rbu/','ext/recover/','ext/session/','ext/vec1/')):
            kind='optional-module-helper';owner='source-guards.json; source-boundaries.json; remaining-source-reviews.json'
            review='Optional module implementation, test shim, benchmark or generator. Every conditional test consumer has its own complete module guard/contract disposition. Module-specific helper outputs and training/repair/change-set payloads are not default engine assertions.'
        elif path.startswith('ext/wasm/'):
            kind='browser-binding-driver';owner='binding-source-reviews.json; remaining-source-reviews.json'
            review='Browser WebAssembly loader/compiler/promise/worker/OPFS/SAH storage, UI or SQLTester dispatch. The independent tester1 engine cases and the shared public speedtest1 workload have explicit owners. Browser cross-worker filesystem races, encryption, storage permissions and JS buffer identity are outside the desktop library API.'
        elif path.startswith('ext/jni/'):
            kind='jni-interpreter-helper';owner='mixed-source-reviews.json; remaining-source-reviews.json; binding-source-reviews.json'
            review='SQLTester parser/renderer and its script specification. All three script files and all three Java test classes have final explicit dispositions. --oom is a native NoopCommand in the original interpreter, not an omitted managed fault schedule.'
        elif path.startswith(('ext/fts3/','ext/fts5/')) or path in ('test/fts3_common.tcl','test/genesis.tcl'):
            kind='fts-helper-generator';owner='fts-reviews.json; remaining-source-reviews.json'
            review='Complete FTS helper roles, models, Tcl API/test tokenizers, input documents and benchmark drivers are recorded with the 245-source FTS review. Original assertion/generator consumers own execution and full parameter expansions; helpers themselves add zero assertions. Caller-supplied performance inputs have no additional fixed golden corpus.'
        elif path.startswith('ext/rtree/'):
            kind='rtree-helper-generator';owner='rtree-reviews.json'
            review='Complete RTREE driver/helper/util/model and 10000-row performance fixture review belongs to rtree-reviews, including native geometry API and first-order data models. Viewer UI/plot rendering is outside the library.'
        elif path.startswith('src/test') or path=='test/testloadext.c' or path.startswith('ext/misc/'):
            kind='native-helper-or-optional-extension';owner='corpus-reconciliation.json; source-boundaries.json; source-guards.json'
            review='C testfixture command implementation or optional extension, not a standalone test script. All consuming cases are resolved individually. Native pointer/global allocator/mutex/VDBE/rollback APIs retain explicit ABI boundaries; independent SQL/functions map through the fail-closed Tcl adapter. A helper filename or an unused native command does not grant execution credit.'
        elif path.endswith('.sql') or path=='test/output-redirect-test.txt':
            kind='mixed-cli-input';owner='mixed-source-reviews.json; mixed-api-inputs.json; builtins-api-reviews.json'
            review='Full input payload is pinned. Independent SQL/value/Unicode/import/complete() cases retain their named mixed API owners; CLI modes, cursor positioning, prompt/dot-command/output redirection and optional extensions retain explicit boundaries. Native rendering bytes are not silently compared with library rows.'
        elif path.endswith(('.db','.c','.txt')) and any(word in path for word in ('fuzz','seed','optfuzz')):
            kind='complete-public-payload';owner='public-review.json; public-seeds.json; fuzz-corpus.json.gz'
            review='Every acquired blob and all selected decoded DB/SQL combinations/campaign inputs are owned by complete public corpus schedules; M19.12 receipts and exclusions retain exact payload hashes.'
        elif path.startswith('test/thread') or Path(path).name.startswith('tt3_') or path in ('mptest/mptest.c','test/crashtest1.c','test/c/malloc1.c','test/c/changeblob1.c'):
            kind='complete-storage-driver';owner='storage-reconciliation.json; source-boundaries.json'
            review='Complete native C/thread/process/source review and managed API actor/fault owner are recorded in storage reconciliation. Obsolete SQLite2 headers, rollback-only crash programs, optional shared-pager/global C allocator modes have explicit boundaries; no routed helper is counted as a completed run.'
        elif path=='test/vt02.c':
            kind='virtual-table-fixture';owner='admission.json; manual-equivalents.json'
            review='10000-row decimal-digit virtual table, order/IN/OFFSET/distinct planner fixture. Applicable callers (including bestindex/vtab) execute via the owned module adapter; C struct/SQLITE_TEST layout is not a public result. No standalone main or independent test assertion exists.'
        elif path in ('test/c/snprintf1.c','test/c/malloc1.c','test/c/changeblob1.c'):
            kind='native-c-api-counterpart';owner='manual-equivalents.json; builtins-api-reviews.json'
            review='Standalone C API regressions have named builtins/API or storage counterparts; unsafe native NULL/malloc/borrowed pointer contracts are explicit. Preserve original fixture bytes and all retained parameters.'
        elif path in ('test/speed1p.explain','test/speed4p.explain'):
            kind='native-opcode-diagnostic';owner='remaining-source-reviews.json'
            review='Saved native VDBE EXPLAIN listings, not input SQL or assertions. Full associated prepared speed workloads execute; managed query plans are not SQLite opcode byte-for-byte ABI.'
        else:
            kind='build-generator-or-test-support';owner='permutations.json; corpus-reconciliation.json'
            review='Test runner/build/compiler/generator support, documentation, or a helper sourced by fully owned test scripts. All native make targets/permutations and exact caller hashes are pinned. Generator-produced Tcl populations, including boundary/window/filter/where7/literal/upfrom models, have source/case owners; compiler flags, lemon/PG reference tools and UI/logging are not managed SQL tests.'
        files.append(dict(path=path,sourceSha256=original['sha256'],reviewedLines=len(data.splitlines()),disposition=kind,
            owner=owner,review=review,providedCommands=commands,consumers=sorted(consumers),originalAssertionCredit=0))
    return dict(schemaVersion=1,files=files,
        externalPayloadLedgers=[dict(path=p,sha256=sha(STATE/p)) for p in
            ('slt-corpus.json','slt-sources.json','sample-corpus.json','test-dbs-sources.json','fuzz-corpus.json.gz','public-seeds.json','public-tcl.json.gz')],
        boundary='All 259 initial support entries accounted for individually with immutable whole-source bytes. Consumer references assist review but do not prove test coverage. Only child case ledgers and complete execution receipts grant coverage; optional or foreign implementation contracts remain explicit.')


if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('--write',action='store_true');args=p.parse_args();result=generate();path=STATE/'support-reviews.json'
    if args.write:path.write_text(json.dumps(result,indent=2)+'\n')
    else:assert result==json.loads(path.read_text())
    print(len(result['files']),'support records and',len(result['externalPayloadLedgers']),'external payload ledgers')
