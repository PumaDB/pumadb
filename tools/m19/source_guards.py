#!/usr/bin/env python3
"""Verify reviewed whole-source guards without turning zero cases into passes."""
import argparse
import hashlib
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
STATE = ROOT / "tests/PumaDB.SqliteParityTests/UpstreamM19"
# Explicitly reviewed guards precede every assertion and fixture in each source.
STAT4 = {"analyze3": 21, "analyze5": 20, "analyze6": 20, "analyze8": 19,
         "analyze9": 20, "analyzeD": 19, "analyzeE": 19, "analyzeF": 19,
         "analyzeG": 17, "skipscan5": 21, "skipscan6": 25, "whereJ": 20}
OPTIONAL = {
    "mem5": (18, "mem5", "ENABLE_MEMSYS5"),
    "cursorhint": (18, "cursorhints", "ENABLE_CURSOR_HINTS"),
    "cursorhint2": (21, "cursorhints", "ENABLE_CURSOR_HINTS"),
    "scanstatus": (17, "scanstatus", "ENABLE_STMT_SCANSTATUS"),
    "scanstatus2": (17, "scanstatus", "ENABLE_STMT_SCANSTATUS"),
    "sqllog": (19, "sqllog", "ENABLE_SQLLOG"),
    "wherelimit2": (20, "update_delete_limit", "ENABLE_UPDATE_DELETE_LIMIT"),
    "func6": (20, "offset_sql_func", "ENABLE_OFFSET_SQL_FUNC"),
    "hook2": (18, "preupdate", "ENABLE_PREUPDATE_HOOK"),
    "uri2": (17, "uri_00_error", "ENABLE_URI_00_ERROR"),
    "wherelfault": (21, "update_delete_limit", "ENABLE_UPDATE_DELETE_LIMIT"),
    "snapshot": (17, "snapshot", "ENABLE_SNAPSHOT", 17),
    "snapshot2": (17, "snapshot", "ENABLE_SNAPSHOT", 17),
    "snapshot3": (17, "snapshot", "ENABLE_SNAPSHOT", 17),
    "snapshot4": (17, "snapshot", "ENABLE_SNAPSHOT", 17),
    "snapshot_fault": (17, "snapshot", "ENABLE_SNAPSHOT", 17),
    "snapshot_up": (18, "snapshot", "ENABLE_SNAPSHOT", 18),
    "walsetlk_snapshot": (21, "snapshot", "ENABLE_SNAPSHOT", 21),
    "walsetlk2": (21, "setlk_timeout", "ENABLE_SETLK_TIMEOUT", 21),
    "walsetlk3": (21, "setlk_timeout", "ENABLE_SETLK_TIMEOUT", 21),
}
EXTENSIONS = {
    'rbu': '''rbu1 rbu10 rbu11 rbu12 rbu13 rbu14 rbu3 rbu5 rbu6 rbu7 rbu8 rbu9
        rbuA rbuB rbuC rbubusy rbucollate rbucorrupt rbucrash rbucrash2 rbudiff
        rbudor rbuexlock rbuexpr rbufault rbufault2 rbufault3 rbufault4 rbufts
        rbugen rbumisc rbumulti rbupartial rbupass rbuprogress rburename rburesume
        rbusave rbusplit rbutemplimit rbuvacuum rbuvacuum2 rbuvacuum3 rbuvacuum4'''.split(),
    'session': '''changesetfuzz1 session1 session2 session3 session4 session5 session6
        session8 session9 sessionA sessionB sessionC sessionD sessionE sessionF
        sessionG sessionH sessionI session_gen sessionalter sessionat sessionbig
        sessionbig2 sessionblob sessionchange sessionchange2 sessionconflict
        sessionconflict2 sessioncorrupt sessiondiff sessionfault sessionfault2
        sessionfault3 sessioninvert sessionmem sessionnoact sessionnoop sessionnoop2
        sessionrebase sessionrebase2 sessionrowid sessionsize sessionstat1 sessionwor'''.split(),
}


def digest(data):
    return hashlib.sha256(data).hexdigest()


def record(name, line, inactive=False):
    path = "test/" + name + ".test"
    data = (ROOT / "vendor/sqlite/source" / path).read_bytes()
    lines = data.decode().splitlines(keepends=True)
    length = 1 if inactive else 4
    span = "".join(lines[line-1:line-1+length])
    if inactive:
        assert span == "return\n", (path, span)
    else:
        assert span in ("ifcapable !stat4 {\n  finish_test\n  return\n}\n",
                        "ifcapable {!stat4} {\n  finish_test\n  return\n}\n"), (path, span)
    return dict(path=path, sourceSha256=digest(data),
                disposition="inactive-upstream-proposal" if inactive else "excluded-build-profile",
                guard=dict(startLine=line, endLine=line+length-1, sha256=digest(span.encode()), text=span),
                reason=("Unconditional upstream return; lines 21-22 say this proposed alias evaluation change is not implemented. Later assertions are inactive proposals, not the current SQLite contract."
                        if inactive else "The whole assertion population requires SQLITE_ENABLE_STAT4, absent from every frozen native profile and excluded by the default-feature product scope. STAT1 and ordinary planner tests remain retained in other sources."),
                passingAssertionsAdded=0, excludedAssertionsAdded=0)


def optional_record(name, line, capability, flag, end=None):
    path = "test/" + name + ".test"
    data = (ROOT / "vendor/sqlite/source" / path).read_bytes()
    lines = data.decode().splitlines(keepends=True)
    end = end or line + 3
    span = "".join(lines[line-1:end])
    if name == "wherelimit":
        # The only executable assertion block is positively guarded. The
        # helper before it is a definition, not an independently run fixture.
        assert span.startswith("ifcapable {update_delete_limit} {\n")
        assert span.endswith("}\n")
        assert "".join(lines[end:]).strip() == "finish_test"
        boundary = "All assertions and helper invocations are inside the positive guard at lines 39-340; create_test_data at lines 20-37 is only defined outside it. There is no independent SELECT branch."
    else:
        assert span in (f"ifcapable !{capability} {{\n  finish_test\n  return\n}}\n",
                        f"ifcapable !{capability} {{finish_test; return}}\n",
                        f"ifcapable !{capability} {{finish_test ; return }}\n"), (path, span)
        boundary = "The early guard precedes every fixture and assertion, including nested extension branches."
    return dict(path=path, sourceSha256=digest(data), disposition="excluded-build-profile",
                guard=dict(startLine=line, endLine=end, sha256=digest(span.encode()), text=span),
                requiredCompileOption=flag,
                reason=f"SQLITE_{flag} is disabled in the default amalgamation and every frozen native profile. {boundary} Ordinary engine SQL is retained in its other source owners.",
                passingAssertionsAdded=0, excludedAssertionsAdded=0)


def atomic_record(name, first):
    path = 'test/' + name + '.test'
    data = (ROOT / 'vendor/sqlite/source' / path).read_bytes()
    lines = data.decode().splitlines(keepends=True)
    guard = ''.join(lines[first-1:first+4])
    assert guard == ('if {[atomic_batch_write test.db]==0} {\n'
                     '  puts "No f2fs atomic-batch-write support. Skipping tests..."\n'
                     '  finish_test\n  return\n}\n')
    helpers = []
    for helper, start, end in [('src/test1.c', 2953, 2991), ('src/os_unix.c', 4356, 4365)]:
        source = (ROOT / 'vendor/sqlite/source' / helper).read_bytes()
        span = ''.join(source.decode().splitlines(keepends=True)[start-1:end])
        helpers.append(dict(path=helper, sourceSha256=digest(source), startLine=start,
                            endLine=end, sha256=digest(span.encode()), text=span))
    assert 'SQLITE_IOCAP_BATCH_ATOMIC' in helpers[0]['text']
    assert '#if defined(__linux__) && defined(SQLITE_ENABLE_BATCH_ATOMIC_WRITE)' in helpers[1]['text']
    return dict(path=path, sourceSha256=digest(data),
        disposition='excluded-build-and-device-profile',
        guard=dict(startLine=first, endLine=first+4, sha256=digest(guard.encode()), text=guard),
        requiredCompileOption='ENABLE_BATCH_ATOMIC_WRITE', helpers=helpers,
        reason='This is a device guard, not an ifcapable compile guard: atomic_batch_write opens the file and asks xDeviceCharacteristics for SQLITE_IOCAP_BATCH_ATOMIC. The pinned Unix VFS exposes F2FS batch-atomic support only on Linux with SQLITE_ENABLE_BATCH_ATOMIC_WRITE, absent from every frozen profile. The guard precedes every assertion and fixture invocation. The suite exercises optional batch-atomic commits (and atomic2 rollback-journal fallback), outside the WAL-only product scope. Ordinary transaction and fault contracts remain retained in their WAL owners.',
        passingAssertionsAdded=0, excludedAssertionsAdded=0)


def extension_record(extension, name):
    path = f'ext/{extension}/{name}.test'
    data = (ROOT / 'vendor/sqlite/source' / path).read_bytes()
    lines = data.decode().splitlines(keepends=True)
    guard = ('if_no_rbu_support { finish_test ; return }\n' if extension == 'rbu'
             else 'ifcapable !session {finish_test; return}\n')
    assert lines.count(guard) == 1, path
    first = lines.index(guard)
    prelude = ''.join(line for line in lines[:first] if line.strip() and not line.startswith('#'))
    if extension == 'rbu':
        expected = 'source [file join [file dirname [info script]] rbu_common.tcl]\n'
        if name == 'rbubusy': expected += 'ifcapable !rbu { finish_test ; return }\n'
        assert prelude == expected, (path, prelude)
    else:
        setup = 'if {![info exists testdir]} {\n  set testdir [file join [file dirname [info script]] .. .. test]\n}'
        expected = setup + ('\n' if name == 'sessiondiff' else ' \nsource [file join [file dirname [info script]] session_common.tcl]\n')
        expected += 'source $testdir/tester.tcl\n'
        if name == 'session4':
            expected = 'if {$tcl_version<8.6} {\n  puts "This module requires Tcl 8.6 or later"\n  return\n}\n' + expected
        assert prelude == expected, (path, prelude)
    helper_path = f'ext/{extension}/{extension}_common.tcl'
    helper = (ROOT / 'vendor/sqlite/source' / helper_path).read_bytes()
    if extension == 'rbu':
        expected_helper = ('proc if_no_rbu_support {tcl} {\n  set bOk 1\n'
            '  ifcapable !rbu { set bOk 0 }\n'
            '  if {[permutation]=="journaltest"} { set bOk 0 }\n'
            '  if {$bOk==0} {\n    set c [catch {uplevel 1 $tcl} r]\n'
            '    return -code $c $r\n  } \n}\n')
        assert expected_helper in helper.decode()
    return dict(path=path, sourceSha256=digest(data), disposition='excluded-build-profile',
        guard=dict(startLine=1, endLine=first+1, sha256=digest(''.join(lines[:first+1]).encode()),
                   text=''.join(lines[:first+1])), requiredCompileOption='ENABLE_'+extension.upper(),
        helpers=[dict(path=helper_path, sourceSha256=digest(helper), startLine=1,
                      endLine=len(helper.splitlines()), sha256=digest(helper))],
        reason=f'The original early {extension} capability return precedes all fixtures and assertions. '
            'The checked prelude contains only test harness/helper definitions (session4 also rejects old Tcl). '
            'The reviewed helper contains no independently invoked SQL assertion; session number-name lookup lists are fixture inputs only. '
            f'SQLITE_ENABLE_{extension.upper()} is absent from the default-feature product and every frozen profile. '
            'No post-guard setup SQL or optional-extension result is assigned execution credit.',
        passingAssertionsAdded=0, excludedAssertionsAdded=0)


def storage_guard_records():
    reviewed = [
        ('crash5', 23, 27, 'ifcapable !crashtest||!memorymanage {\n   puts "Skipping crash5 tests: not compiled with -DSQLITE_ENABLE_MEMORY_MANAGEMENT..."\n   finish_test\n   return\n}\n',
         'excluded-build-profile', 'Reviewed all 127 lines. The mandatory ENABLE_MEMORY_MANAGEMENT guard precedes every database fixture and assertion. All ten seeds by 99 allocator positions depend on the optional global release-memory implementation forcing a moved overflow page into a rollback-journal spill. This option is absent from every frozen profile; ordinary per-connection reclamation and WAL fault schedules remain separately retained.'),
        ('malloc5', 37, 40, 'ifcapable !memorymanage {\n   finish_test\n   return\n}\n',
         'excluded-build-profile', 'Reviewed all 421 lines, including both 10000-row soft-limit fixtures and the two-cache global LRU sequence. The mandatory ENABLE_MEMORY_MANAGEMENT guard precedes every fixture/assertion, and that option is absent from all frozen profiles. The earlier MEMDEBUG guard is an additional restriction. This does not exclude ordinary per-connection cache reclamation, which has independent retained owners.'),
        ('crashM', 19, 22, 'ifcapable !crashtest||!8_3_names {\n  finish_test\n  return\n}\n',
         'excluded-build-profile', 'The mandatory guard precedes every database open and assertion. ENABLE_8_3_NAMES is absent from all frozen profiles. Every later setup and crash iteration requires multiplexed 8.3-name chunk files across two attached databases. These optional VFS/filename assertions are not ordinary WAL crash tests or host execution credit.'),
        ('multiplex3', 22, 27, 'ifcapable !8_3_names {\n  puts -nonewline "SQLite compiled without SQLITE_ENABLE_8_3_NAMES. "\n  puts            "Skipping tests multiplex3-*."\n  finish_test\n  return\n}\n',
         'excluded-build-profile', 'Reviewed all 168 lines, including the complete 512-row two-column BLOB fixture, all hundred hot-journal image copies, fault loops and backup cleanup. The mandatory ENABLE_8_3_NAMES guard precedes every fixture and helper invocation; that option is absent from every frozen profile. Every post-guard file operation requires multiplexed 8.3-name chunks. There is no independently invoked ordinary-engine assertion outside this guard. Earlier retained-tail routing is superseded by this complete guard review, with no execution or skip credit.'),
        ('notify1', 19, 22, 'ifcapable !unlock_notify||!shared_cache {\n  finish_test\n  return\n}\n',
         'excluded-build-profile', 'The mandatory unlock_notify/shared_cache guard precedes every fixture and assertion. ENABLE_UNLOCK_NOTIFY is absent from every frozen product profile. These tests require the optional shared-cache wake-up API, not ordinary WAL busy callbacks.'),
        ('notify2', 17, 17, 'ifcapable !unlock_notify||!shared_cache { finish_test ; return }\n',
         'excluded-build-profile', 'The mandatory guard precedes every fixture and assertion. ENABLE_UNLOCK_NOTIFY is absent from every frozen product profile. The blocking-step demonstration and its throughput comparison depend on unlock-notify shared-cache synchronization; the earlier run_thread_tests check is only an additional harness guard.'),
        ('notify3', 20, 23, 'ifcapable !unlock_notify||!shared_cache { \n  finish_test \n  return \n}\n',
         'excluded-build-profile', 'The mandatory unlock_notify/shared_cache guard precedes every database open and assertion. ENABLE_UNLOCK_NOTIFY is absent from every frozen product profile; attached rows and callbacks are part of that guarded optional API fixture.'),
        ('win32heap', 20, 23, 'ifcapable !win32malloc {\n  finish_test\n  return\n}\n',
         'excluded-build-profile', 'Reviewed the complete 1-MiB heap-size/1-MiB BLOB fixture. Every assertion is behind both the Windows host guard and optional WIN32_MALLOC allocator guard. The allocation failure and subsequent row counts depend on registering the native Win32 heap; WIN32_MALLOC is absent from all frozen profiles. This is not Windows execution credit.'),
        ('ioerr5', 22, 25, 'ifcapable !memorymanage||!shared_cache {\n  finish_test\n  return\n}\n',
         'excluded-build-profile', 'ENABLE_MEMORY_MANAGEMENT is absent from every frozen profile. The early guard precedes all fixtures and assertions. Both error-state sequences depend on global native memory reclamation from a shared pager and native malloc high-water limits. Ordinary independent-owner WAL recovery remains retained separately.'),
        ('bigmmap', 35, 39, 'if {$mmap_limit < [expr 8 * 1<<30]} {\n  puts "Skipping bigmmap.test - requires SQLITE_MAX_MMAP_SIZE >= 8G"\n  finish_test\n  return\n}\n',
         'excluded-build-profile', 'Reviewed the complete source including all eight sparse 1-GiB boundaries, nine mapping sizes and correlated query/plan assertions. Every frozen native profile caps MAX_MMAP_SIZE at 0x7fff0000, below the mandatory 8-GiB guard. The preceding compile_options query only determines that guard. The earlier Darwin return is an additional actual host boundary; this is not a claim of successful large-map execution on any platform.'),

        ('corrupt3', 31, 34, 'ifcapable !pager_pragmas||direct_read {\n  finish_test\n  return\n}\n',
         'excluded-build-profile', 'DIRECT_OVERFLOW_READ is enabled in every frozen native profile. The original explicitly returns before all overflow-corruption fixtures in this configuration; the preceding database_may_be_corrupt call only changes harness policy. No assertion is assigned a pass or skip. Other corruption owners still exercise overflow validation.'),
        ('pageropt', 21, 24, 'ifcapable {!pager_pragmas||secure_delete||direct_read} {\n  finish_test\n  return\n}\n',
         'excluded-build-profile', 'DIRECT_OVERFLOW_READ is enabled in every frozen native profile. The original returns before all fixture SQL and pager-counter assertions; the earlier codec exclusion does not execute SQL. These rollback-era page-read/write counts are not claimed as WAL observations.'),
        ('lock6', 81, 165, None, 'excluded-build-profile',
         'Every assertion is inside the positive lock_proxy_pragmas&&prefer_proxy_locking block. The earlier code only defines process helpers and writes their script. PREFER_PROXY_LOCKING is absent from all frozen builds; macOS ordinary POSIX locking remains enabled and retained elsewhere. No ordinary SQL assertion executes outside the proxy-only block.'),
        ('walblock', 18, 18, 'finish_test; return;    #  Feature currently not implemented.\n',
         'inactive-upstream-proposal', 'The unconditional upstream finish_test/return precedes all fixtures and assertions. The later blocking wal-index publication proposal is explicitly unimplemented upstream; its unreachable assertions do not establish the current SQLite contract.'),
        ('ioerr6', 18, 22, 'ifcapable !atomicwrite {\n  puts "skipping tests - not compiled with SQLITE_ENABLE_ATOMIC_WRITE..."\n  finish_test\n  return\n}\n',
         'excluded-build-profile', 'SQLITE_ENABLE_ATOMIC_WRITE is disabled in all frozen profiles. The early return precedes every atomic-device disk-full fixture and assertion. All later blocks require the atomic write optimization; ordinary WAL disk-full tests remain retained separately.'),
        ('pcache', 27, 30, 'ifcapable {!memorymanage && threadsafe} {\n  finish_test\n  return\n}\n',
         'excluded-build-profile', 'All frozen profiles have THREADSAFE=1 and omit ENABLE_MEMORY_MANAGEMENT, so the original exits before every fixture and assertion. The later global mode-2 PCACHE count sequence requires a nondefault single shared page pool. It is not a managed per-connection cache-size oracle.'),
    ]
    result = []
    for name, first, last, expected, disposition, reason in reviewed:
        path = 'test/' + name + '.test'
        data = (ROOT/'vendor/sqlite/source'/path).read_bytes()
        lines = data.decode().splitlines(keepends=True)
        span = ''.join(lines[first-1:last])
        if name == 'lock6':
            assert span.startswith('ifcapable lock_proxy_pragmas&&prefer_proxy_locking {\n')
            assert span.endswith('}\n') and ''.join(lines[last:]).strip() == 'finish_test'
        else:
            assert span == expected, path
        result.append(dict(path=path, sourceSha256=digest(data), disposition=disposition,
            reviewedSpan=dict(startLine=1, endLine=len(lines), sha256=digest(data)),
            guard=dict(startLine=first, endLine=last, sha256=digest(span.encode()), text=span),
            reason=reason, passingAssertionsAdded=0, excludedAssertionsAdded=0))
    return result


def generate():
    corpus = json.loads((STATE / "corpus.json").read_text())
    profiles = []
    for profile in corpus["profiles"]:
        flags = profile['flags'].split() if isinstance(profile['flags'], str) else profile['flags']
        disabled = sorted({"ENABLE_STAT4", "ENABLE_BATCH_ATOMIC_WRITE", "ENABLE_RBU", "ENABLE_SESSION", "ENABLE_UNLOCK_NOTIFY", "ENABLE_8_3_NAMES", "WIN32_MALLOC", *(guard[2] for guard in OPTIONAL.values())})
        for flag in disabled:
            assert not any(flag in value for value in flags)
            assert not any(flag in str(option) for option in profile["compileOptions"])
        assert not any('PREFER_PROXY_LOCKING' in value for value in flags)
        assert not any('PREFER_PROXY_LOCKING' in str(option) for option in profile['compileOptions'])
        assert any('DIRECT_OVERFLOW_READ' in str(option) for option in profile['compileOptions'])
        assert any('MAX_MMAP_SIZE=0x7fff0000' in str(option) for option in profile['compileOptions'])
        assert not any('ENABLE_ATOMIC_WRITE' in str(option) or 'ENABLE_MEMORY_MANAGEMENT' in str(option)
                       for option in profile['compileOptions'])
        assert any(option == 'THREADSAFE=1' or option == ['THREADSAFE=1'] for option in profile['compileOptions'])
        profiles.append(dict(name=profile["name"], sourceId=profile["sourceId"],
                             binarySha256=profile["binarySha256"], stat4=False,
                             excludedCompileOptions=disabled))
    files = [record(name, line) for name, line in STAT4.items()]
    files.append(record("alias", 23, inactive=True))
    files.extend(optional_record(name, *guard) for name, guard in OPTIONAL.items())
    files.append(optional_record("wherelimit", 39, "update_delete_limit", "ENABLE_UPDATE_DELETE_LIMIT", 340))
    files.extend([atomic_record('atomic', 20), atomic_record('atomic2', 23)])
    files.extend(extension_record(extension, name) for extension, names in EXTENSIONS.items() for name in names)
    files.extend(storage_guard_records())
    files.sort(key=lambda value: value["path"])
    return dict(schemaVersion=1, profiles=profiles, files=files,
                summary=dict(reviewedSources=len(files), excludedBuildSources=sum(r['disposition']=='excluded-build-profile' for r in files),
                             excludedBuildAndDeviceSources=2,
                             inactiveUpstreamSources=2, passingAssertionsAdded=0, excludedAssertionsAdded=0),
                boundary="Source-level applicability reviews only. These records never enter admission.json or passing/skipped assertion totals. Hash/guard/profile drift reopens review; an unexecuted retained branch is not covered by these dispositions.")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    result = generate()
    text = json.dumps(result, indent=2) + "\n"
    path = STATE / "source-guards.json"
    if args.check:
        if path.read_text() != text:
            raise ValueError("Reviewed source guard/profile drift")
    else:
        path.write_text(text)
    print(json.dumps(result["summary"], indent=2))


if __name__ == "__main__":
    main()
