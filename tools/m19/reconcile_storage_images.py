"""Complete memdb1 review, retaining native replacement and owned-copy contracts."""
import json

from admission import ROOT, STATE, sha
from reconcile_storage_processes import selected_names


def image_records(passing_tests, canonical):
    path = 'test/memdb1.test'
    source = ROOT/'vendor/sqlite/source'/path
    trx = ROOT/'artifacts/m19-storage/tests-766/parity.trx'
    passed = passing_tests(trx)
    mappings = [row for row in json.loads((STATE/'manual-equivalents.json').read_text())['files']
                if row['path'] == path]
    assert len(mappings) == 1 and mappings[0]['retainedCount'] == 23
    mapping = mappings[0]
    assert sha(source) == mapping['sourceSha256']
    earlier = [p['managedTest'] for case in mapping['cases'] for p in case['parameters']]
    names = selected_names(trx, 'M19ImageOwnershipTests', 19)
    assert len(earlier) == 46 and set(earlier + names) == passed
    owners = [mapping['owner'], 'tests/PumaDB.SqliteParityTests/Cases/M19ImageOwnershipTests.cs']
    return [dict(path=path, sourceSha256=sha(source),
        reviewedSpan=dict(startLine=1, endLine=len(source.read_bytes().splitlines()), sha256=sha(source)),
        disposition='reconciled-complete-image-owner',
        review='Review every original assertion and all fixtures. The unchanged native source independently passes all 56 assertions. Earlier owners retain all 23 ordinary image cases: 100-140, 151-162, 200-220, 300-310, 700-710, 900 and 1300-1340. The owned companions retain empty/malformed input (400-410,500-510), all 1000 random integer rows and TEMP isolation (650), the exact 20-KiB truncated three-page 8192-byte WAL image plus native delayed CORRUPT and owned eager NOTADB (800-830), ordinary and eponymous live readers (1000-1020,1230-1250), backup destination lifetime (1100-1110), every one of the eight json_each columns before/after replacement (1210-1220), prepared metadata and three attached rows (1350-1360), and all TEMP trigger/orphan/catalog mutations (1400-1460). Native in-place replacement is never simulated on an owned managed connection: a fresh image owner is independent, active old readers and TEMP objects remain on their owner. The malformed-image tests also prove the corresponding complete image remains readable/writable and passes integrity. Only Tcl command-option/arity assertions 150/600/610/620 and rollback/OFF mode selector assertion 420 have no managed counterpart; their original native assertions still execute. Receipt 761 preserves the stale managed disk-full diagnostic failure; the corrected adapter requires public SQLITE_FULL and the same SQLite diagnostic, with no relaxed alternative.',
        owners=[dict(path=owner, sha256=sha(ROOT/owner)) for owner in owners],
        mappings=[dict(ledger='manual-equivalents', recordSha256=canonical(mapping))],
        nativeOriginalAssertions=56, namedPolicyCases=len(passed), passingAssertionsAdded=0,
        validation=dict(path=trx.relative_to(ROOT).as_posix(), sha256=sha(trx), names=sorted(passed)))]


def reset_record(passing_tests, canonical):
    import xml.etree.ElementTree as ET
    from storage_host_owners import owners as host_owners
    path = 'test/resetdb.test'
    source = ROOT/'vendor/sqlite/source'/path
    ordinary_trx = ROOT/'artifacts/m19-storage/tests-1018/parity.trx'
    companion_trx = ROOT/'artifacts/m19-storage/tests-1011/parity.trx'
    mapping, = [r for r in json.loads((STATE/'storage-schedules.json').read_text())['files'] if r['path'] == path]
    assert mapping['originalCount'] == 27 and mapping['retainedCount'] == 9 and len(mapping['excluded']) == 18
    ordinary = passing_tests(ordinary_trx)
    assert len(ordinary) == 18 and all(n.startswith('M19Storage[resetdb/') for n in ordinary)
    names = selected_names(companion_trx, 'M19ResetStorageTests', 10)
    rows = ET.parse(companion_trx).findall('.//{*}UnitTestResult')
    results = {r.attrib['testName']: r.attrib['outcome'] for r in rows}
    assert len(results) == len(rows) == 45
    guards = {n for r in host_owners(companion_trx)['files'] for n in r['names']}
    expected = set(names) | {f'M19StorageResourceFault[test/shared_err.test:{m}]' for m in ('Normal','Full')}
    assert set(results) == expected | guards and all(results[n] == 'Passed' for n in expected)
    replay_trx = ROOT/'artifacts/m19-storage/tests-1341/parity.trx'
    replay_names = selected_names(replay_trx, 'M19ResetStorageTests', 10)
    assert replay_names == names
    replay_passed = passing_tests(replay_trx)
    assert ordinary | set(names) <= replay_passed
    owner_files = ['tests/PumaDB.SqliteParityTests/Cases/M19ResetStorageTests.cs', mapping['owner'],
                   'tests/PumaDB.SqliteParityTests/Infrastructure/M19HostDatabase.cs', 'tools/m19/reset_storage_schedule.py']
    return dict(path=path, sourceSha256=sha(source),
        reviewedSpan=dict(startLine=1,endLine=len(source.read_bytes().splitlines()),sha256=sha(source)),
        disposition='reconciled-complete-owned-reset-counterpart',
        review='All 300 lines and 27 original assertions reviewed. The complete unchanged native source executes all 27. '
            'The nine independent SQL fixtures execute under both policies and engines, restoring all omitted 600/610/700/800/810 '
            'assertions alongside the earlier four 4096/8192-byte cases. Full populations and original 19-page 512-byte indexed '
            'fixture remain. Ten typed companions retain malformed full first pages, eager NOTADB, fresh empty geometry, '
            'prepared-schema/finalized lifetime before VACUUM, actual third-row reader progress, the exact original 512-byte '
            'future-write-version header with readable integrity and READONLY writes, owned-import version rejection, and '
            'separate UTF-16/UTF-8 owners with hello-world TEMP data. Native RESET_DATABASE mutates a handle in place; the '
            'public managed API creates an independent owner, so the old reader/catalog/TEMP remain owned and unchanged. '
            'No RESET_DATABASE configuration or live sqlite_dbpage mutation is claimed. Original native controls retain those '
            'contracts separately. All 18 ordinary and ten supplemental named policy cases pass; the other 33 host cases '
            'in the supplemental receipt are independently verified NotExecuted and receive no passing credit. '
            'Receipt 1341 repeats the same 18 ordinary and ten supplemental names after the shared schedule failure-cache '
            'and frozen-harness changes; these repeated names add no coverage credit.',
        owners=[dict(path=p,sha256=sha(ROOT/p)) for p in owner_files],
        mapping=dict(ledger='storage-schedules',recordSha256=canonical(mapping)),
        nativeOriginalAssertions=27, namedPolicyCases=10, sharedNamedCases=18, passingAssertionsAdded=0,
        validations=[dict(path=ordinary_trx.relative_to(ROOT).as_posix(),sha256=sha(ordinary_trx),names=sorted(ordinary)),
                     dict(path=companion_trx.relative_to(ROOT).as_posix(),sha256=sha(companion_trx),names=names),
                     dict(path=replay_trx.relative_to(ROOT).as_posix(),sha256=sha(replay_trx),names=sorted(ordinary | set(names)))])
