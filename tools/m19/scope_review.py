#!/usr/bin/env python3
"""Re-review inherited file policies against named PumaDB feature boundaries.

These reviews route work. They neither execute nor exclude individual cases.
Only source admission or a separate assertion-level review can close a case.
"""
import argparse
import collections
import hashlib
import json
from pathlib import Path
import re

ROOT = Path(__file__).resolve().parents[2]
STATE = ROOT / 'tests/PumaDB.SqliteParityTests/UpstreamM19'


def review(path, task):
    name = Path(path).stem
    if task == 'M19.7':
        return ['M19.7'], 'FTS4, shared FTS3/4 algorithms, tokenizers, auxiliary functions, corruption checks and complete generated workloads.', 'Only the public FTS3 alias, excluded shared-cache schedules and raw native pointer/allocator ABI. An FTS3 filename is not an exclusion.'
    if task == 'M19.8':
        return ['M19.8'], 'FTS5 locale, token data, origin text, custom tokenizers, synonyms and complete runner-selected workloads.', 'Only native loading/pointer ABI; managed tokenizer/extension equivalents remain required.'
    if path.startswith(('ext/rbu/', 'ext/session/', 'ext/recover/', 'ext/intck/', 'ext/expert/')):
        module = path.split('/')[1]
        return ['M19.12' if module == 'recover' else 'M19.6'], f'Independent default-engine SQL, database-open robustness and managed callback assertions, if separable from the {module} fixture.', f'The {module} module API/output, its native handles and module-specific fault schedules are optional and outside the product profile. Setup SQL alone is not an independent assertion.'
    if path.startswith('ext/jni/'):
        if name == '000-001-ignored':
            return [], 'None: this file is the Java runner ignore/parser sentinel containing an invalid vertical bar.', 'Java test-runner parser behavior only; no SQL engine assertion.'
        if name == '900-001-fts':
            return ['M19.8'], 'The email FTS5 fixture and MATCH assistance result, including text and ordering.', 'JNI calling convention and Java harness annotations only.'
        return ['M19.3', 'M19.5', 'M19.6'], 'SELECT, NULL/glob matching, deliberate SQL errors, JSON and result-column-name contracts in the sanity SQL script.', 'JNI calling convention and Java harness annotations only; the .test file contains reusable SQL, not just ABI checks.'
    if task == 'M19.13':
        if name in ('rbu', 'session'):
            return [], 'Referenced independent engine assertions remain in their own source inventories.', f'The {name} runner selects an optional module outside the product profile.'
        return ['M19.13'], 'Runner/permutation/support dependencies and full speed/soak workloads; FTS3 runner children are reviewed for FTS4/shared-internal behavior.', 'Rollback-journal, legacy and disabled-module permutations only. Runner inventory is not assertion execution.'
    if task == 'M19.10':
        if name == 'pcache':
            return ['M19.6', 'M19.10'], 'Managed cache-size pressure, pinned/dirty-page lifetime, recycling after reader rollback, connection close and cache resizing, plus the original SQL. Review retained WAL schedules separately from rollback-lock assumptions.', 'Native mode-2 shared page-pool statistics and allocator representation; the memorymanage/threadsafe guard is a build boundary, not a Windows requirement.'
        if name == 'pcache2':
            return ['M19.6', 'M19.10'], 'Cache isolation between two database connections under the complete repeated INSERT workload, bounded managed cache allocation, and the independent page-size/CREATE TABLE assertion pcache2-2.2.', 'sqlite3_config_pagecache native buffer registration, global shutdown/thread-mode ABI and exact SQLITE_STATUS_PAGECACHE_USED allocation counts; ordinary SQL and resource isolation remain retained.'
        if name.startswith(('carray', 'dbpage', 'statfault', 'swarmvtab', 'unionvtab', 'zipfile')):
            return ['M19.10'], 'Independent managed callback, fault cleanup and file-lifetime assertions separable from the optional-module fixture.', 'The named optional test extension and raw C fault injector ABI; do not discard engine cleanup semantics.'
        if name == 'win32heap':
            return ['M19.6', 'M19.10'], 'Managed allocation-failure/resource-lifetime counterparts where an independent contract exists.', 'Optional Win32 native heap allocator registration and native heap layout.'
        if name.startswith('walsetlk'):
            return ['M19.10'], 'WAL snapshot, checkpoint, recovery and independent-connection schedules without a blocking-lock extension dependency.', 'SQLITE_ENABLE_SETLK_TIMEOUT-specific fcntl/blocking-lock API; platform unavailability is pending, not passing.'
        return ['M19.10'], 'Current Windows locking, Unicode/long-path, no-lock and shared-memory contracts, in the platform lane.', 'Only explicitly obsolete OS/ABI variants. Windows tests cannot pass through macOS omission.'
    if task == 'M19.6':
        if name.startswith(('shared', 'notify')):
            return ['M19.6', 'M19.10'], 'Independent private-cache WAL visibility, statement lifetime and callback/transaction assertions when separable.', 'Shared-cache/read-uncommitted locking and unlock-notify contracts only.'
        if name.startswith(('mem5', 'memsubsys', 'mutex')):
            return ['M19.6', 'M19.10'], 'Managed allocation pressure, callback/resource lifetime and failure-cleanup counterparts.', 'Native allocator/mutex registration, native memory layout and optional MEMSYS3/MEMSYS5 contracts.'
        return ['M19.6'], 'Public connection/statement/value ownership, text conversion, binding, error and callback contracts mapped to managed APIs.', 'Native pointer addresses, destructor calling convention, native extension loading and explicitly deprecated API-only contracts.'
    if name == 'alterlegacy':
        return ['M19.4', 'M19.8'], 'Independent initial SQL plus sections 2, 6, 7, 8, 11, 12 and 14 have named modern WAL counterparts. In particular, section 6 has no local legacy pragma, and missing-module, attached-FK and TEMP-trigger behavior survives modern rename. FTS5 section 10 remains M19.8.', 'Only assertions depending on legacy non-rewriting/invalid-schema rename behavior; see mixed-source-reviews.json for individual identities. Never exclude virtual-table branches solely because of this filename.'
    if name.startswith('regexp'):
        return ['M19.5', 'M19.6'], 'REGEXP operator dispatch and managed function error/NULL/reentrancy/auxdata lifetime. regexp2 specifically retains trigger/auxdata lifetime.', 'The optional ext/misc/regexp.c matching algorithm and native loading ABI.'
    if name == 'amatch1':
        return ['M19.7'], 'amatch1-1.0, 1.1 and 1.2 (lines 32-53): FTS4, fts4aux and the original genesis fixture before loadamatch.', 'Approximate-match optional module contracts following loadamatch (line 55 onward), not the initial FTS4 assertions.'
    if name in ('wherelimit', 'wherelimit2'):
        return ['M19.3'], 'Any independent SELECT semantics outside the optional grammar guard; wherelimit3 is a different, retained SELECT LIMIT source.', 'UPDATE/DELETE ORDER BY LIMIT grammar guarded by update_delete_limit: wherelimit lines 39-340 and wherelimit2 early exit at lines 20-23.'
    if name in ('cost', 'wherelimit3', 'tpch01'):
        return ['M19.3'], 'Ordinary query results, generated inputs, plan/work invariants and complete workloads.', 'Only STAT4/native opcode representation branches; preserve SQL and managed optimizer invariants.'
    if name in ('ctime', 'tclsqlite', 'dbstatus', 'dbstatus2', 'extension01', 'loadext', 'loadext2', 'filectrl', 'init'):
        return ['M19.6'], 'Managed public API/configuration/status/extension-callback equivalents and independent SQL assertions.', 'Tcl/native ABI, native status counters with no managed contract, optional native loading, and legacy DQS branches only.'
    if name in ('nolock', 'unixexcl', 'backcompat', 'cksumvfs', 'avfs', 'superlock'):
        return ['M19.10', 'M19.12'], 'Supported VFS/URI/read-only/immutable/locking, current-format interoperability, WAL visibility and file identity; keep unavailable fixtures pending.', 'Historical executable/format and rollback-journal contracts or optional test VFS implementation details, not reusable storage behavior.'
    if name in ('soak', 'bitvec', 'varint', 'softheap1', 'lookaside'):
        return ['M19.10', 'M19.13'], 'Full stress workloads and managed primitive/allocation/lifetime equivalents; native internal setup requires explicit equivalent mappings.', 'Native representation/allocator ABI and optional native memory-manager configuration only.'
    if name.startswith('shell') or name in ('analyzer1', 'sqldiff1', 'genfkey'):
        return ['M19.3', 'M19.6'], 'Independent SQL/managed API assertions, if separable; tool-produced SQL must retain its own engine oracle.', 'Shell commands/output, command-line index/schema analysis, external process UI and tool build contracts.'
    optional = {
        'atomic': 'ATOMIC/BATCH_ATOMIC_WRITE and rollback-journal filesystem protocol',
        'atomic2': 'ATOMIC/BATCH_ATOMIC_WRITE and rollback-journal filesystem protocol',
        'basexx1': 'base64/base85 extension', 'carray01': 'CARRAY', 'carray02': 'CARRAY',
        'closure01': 'transitive_closure extension', 'csv01': 'CSV virtual table',
        'cursorhint': 'SQLITE_ENABLE_CURSOR_HINTS', 'cursorhint2': 'SQLITE_ENABLE_CURSOR_HINTS',
        'dbdata': 'sqlite_dbdata/sqlite_dbptr extension', 'dbpage': 'DBPAGE virtual table',
        'decimal': 'decimal extension', 'ieee754': 'ieee754 extension', 'intarray': 'native intarray extension',
        'normalize': 'SQLITE_ENABLE_NORMALIZE', 'scanstatus': 'STMT_SCANSTATUS', 'scanstatus2': 'STMT_SCANSTATUS',
        'sqllog': 'SQLITE_ENABLE_SQLLOG', 'stat': 'DBSTAT virtual table', 'stmtvtab1': 'STMTVTAB virtual table',
    }
    for prefix, module in [('multiplex','multiplex VFS'), ('quota','quota VFS'), ('spellfix','spellfix extension'), ('swarmvtab','swarmvtab extension'), ('unionvtab','unionvtab extension'), ('zipfile','zipfile extension')]:
        if name.startswith(prefix): optional[name] = module
    if name in optional:
        return ['M19.3', 'M19.6', 'M19.10'], 'Independent default-engine SQL, managed callback/lifetime and storage assertions separable from optional setup. Exact plans need semantic/work counterparts.', optional[name] + ' contracts and raw native ABI only; extension-specific setup is not an independent engine assertion.'
    raise ValueError('Missing individual scope review: ' + path)


def generate():
    old = json.loads((STATE / 'reconciliation.json').read_text())['revokedWholeFilePolicies']
    records = []
    for entry in old:
        source = ROOT / 'vendor/sqlite/source' / entry['path']
        body = source.read_bytes()
        sha = hashlib.sha256(body).hexdigest()
        assert sha == entry['sha256']
        tasks, retained, exclusions = review(entry['path'], entry['task'])
        anchors = [dict(line=i, text=line) for i,line in enumerate(body.decode('utf-8',errors='replace').splitlines(),1)
                   if re.search(r'ifcapable|load_static_extension|legacy_alter_table|return_if_no_|SQLITE_ENABLE_|loadamatch|sqlite3_shared_cache|sqlite3_enable_shared_cache',line)]
        records.append(dict(path=entry['path'], sourceSha256=sha, oldPolicy=entry['priorDisposition'],
            disposition='scope-boundaries-reviewed; no file-wide case admission or exclusion',
            retainedContracts=retained, excludedContracts=exclusions, retainedTasks=tasks,
            sourceAnchors=anchors, execution='Retained cases remain open unless separately admitted with original assertions and independent native evidence.'))
    return dict(schemaVersion=1, scopePolicy='src/PumaDB/Configuration/ScopePolicy.cs',
        scopePolicySha256=hashlib.sha256((ROOT/'src/PumaDB/Configuration/ScopePolicy.cs').read_bytes()).hexdigest(),
        records=records, summary=dict(reviewedHistoricalFilePolicies=len(records),
          admittedCases=0, excludedCases=0, note='Routing and contract boundaries only; source anchors are not executed-case counts.'))


def main():
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('--check',action='store_true');args=p.parse_args()
    result=generate();text=json.dumps(result,indent=2)+'\n';path=STATE/'scope-reviews.json'
    if args.check:
        if path.read_text()!=text:raise ValueError('Scope review/source drift')
    else:path.write_text(text)
    print(json.dumps(result['summary'],indent=2))

if __name__=='__main__':main()
