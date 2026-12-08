"""Join complete crash-source reviews with real process and NUnit evidence."""
import json
from admission import ROOT, STATE, sha
from reconcile_storage_processes import selected_names
from qualify_savepoint_crash import qualify
from qualify_prefix_crash import qualify as qualify_prefix


def savepoint_record(passing_tests):
    mapping = json.loads((STATE/'storage-savepoint-crash.json').read_text())
    report = ROOT/mapping['evidence']['report']
    assert qualify(report) == mapping
    trx = ROOT/'artifacts/m19-storage/tests-1076/parity.trx'
    names = selected_names(trx, 'M19SavepointCrashTests', 5)
    assert set(names) <= passing_tests(trx)
    original = ROOT/'vendor/sqlite/source'/mapping['path']
    owners = ['tests/PumaDB.SqliteParityTests/Cases/M19SavepointCrashTests.cs',
        'tests/PumaDB.SqliteParityTests/Worker/PowerLossVfs.cs',
        'tests/PumaDB.SqliteParityTests/Worker/TclPowerLoss.cs',
        'tools/m19/savepoint_crash_schedule.py', 'tools/m19/crash_child.tcl']
    return dict(path=mapping['path'],sourceSha256=sha(original),
        reviewedSpan=dict(startLine=1,endLine=len(original.read_bytes().splitlines()),sha256=sha(original)),
        disposition='reconciled-complete-savepoint-crash-owner',review=mapping['adaptation'],
        owners=[dict(path=p,sha256=sha(ROOT/p)) for p in owners],
        mapping=dict(path='tests/PumaDB.SqliteParityTests/UpstreamM19/storage-savepoint-crash.json',
                     sha256=sha(STATE/'storage-savepoint-crash.json')),
        nativeOriginalAssertions=next(p['assertions'] for p in mapping['evidence']['populations'] if p['profile']=='original/native'),
        namedPolicyCases=5,passingAssertionsAdded=0,
        validation=dict(path=trx.relative_to(ROOT).as_posix(),sha256=sha(trx),names=names))


def prefix_record(passing_tests):
    mapping = json.loads((STATE/'storage-prefix-crash.json').read_text())
    assert qualify_prefix(ROOT/mapping['evidence']['report']) == mapping
    trx = ROOT/'artifacts/m19-storage/tests-1083/parity.trx'
    names = selected_names(trx, 'M19PrefixCrashTests', 5)
    assert set(names) <= passing_tests(trx)
    original = ROOT/'vendor/sqlite/source'/mapping['path']
    owners = ['tests/PumaDB.SqliteParityTests/Cases/M19PrefixCrashTests.cs',
        'tests/PumaDB.SqliteParityTests/Worker/PowerLossVfs.cs',
        'tests/PumaDB.SqliteParityTests/Worker/TclPowerLoss.cs',
        'tools/m19/prefix_crash_schedule.py', 'tools/m19/crash_child.tcl']
    return dict(path=mapping['path'],sourceSha256=sha(original),
        reviewedSpan=dict(startLine=1,endLine=len(original.read_bytes().splitlines()),sha256=sha(original)),
        disposition='reconciled-complete-prefix-crash-owner',review=mapping['adaptation'],
        owners=[dict(path=p,sha256=sha(ROOT/p)) for p in owners],
        mapping=dict(path='tests/PumaDB.SqliteParityTests/UpstreamM19/storage-prefix-crash.json',
                     sha256=sha(STATE/'storage-prefix-crash.json')),
        nativeOriginalAssertions=next(p['assertions'] for p in mapping['evidence']['populations'] if p['profile']=='original/native'),
        namedPolicyCases=5,passingAssertionsAdded=0,
        validation=dict(path=trx.relative_to(ROOT).as_posix(),sha256=sha(trx),names=names))
