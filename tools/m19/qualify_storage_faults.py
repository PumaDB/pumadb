#!/usr/bin/env python3
"""Qualify original allocator schedules and independent managed resource faults."""
import argparse
import collections
import json
import re
from pathlib import Path

from admission import ROOT, STATE, require, sha, sha_text
from port_reopened_schedules import patches
from ioerr2_schedule import EXCLUDED as IOERR2_EXCLUDED
from qualify_fts_faults import fault_blocks, fault_events, managed_regular_names, native_blocks
import misc_storage_schedule
from storage_fault_sources import (SOURCES, modern_fault_source, checked_native_fault_source, check_temp_trigger_original, storage_native_blocks,
    storage_regular_names, storage_cleanup_positions, storage_io_positions, storage_preparation_rows, storage_required_resources, storage_excluded_fault_blocks, storage_excluded_regular, LEGACY_IO_BLOCKS)


def qualify(native_path, managed_path, selected):
    native = json.loads(native_path.read_text())
    managed = json.loads(managed_path.read_text())
    require(native['completed'] and native['observer'] is False, 'Native allocator schedule must be complete and unobserved')
    require(sha(native_path.parent/'testfixture') == native['nativeSha256'], 'Native binary drift')
    for path, digest in native['helperHashes'].items():
        require(sha(ROOT/'vendor/sqlite/source'/path) == digest, 'Native helper drift')
    require(managed['kind'] == 'storage-resource-faults' and managed['completed'], 'Incomplete managed fault report')
    for path, digest in managed['harnessFiles'].items():
        require(sha(managed_path.parent/'harness'/path) == digest, 'Frozen fault harness drift')
    require(sha(managed_path.parent/'harness/worker/PumaDB.dll') == managed['engineSha256'], 'Fault engine drift')
    profile=managed_path.parent/'harness/native-profile.json'
    windows=profile.is_file() and json.loads(profile.read_text()).get('platform')=='Windows'
    if windows:
        require('native-profile.json' in managed['harnessFiles'], 'Missing immutable host profile')
        require(sha(native_path.parent/'native-profile.json')==native.get('nativeProfileSha256'), 'Native fault host profile drift')
        require(json.loads((native_path.parent/'native-profile.json').read_text())['platform']=='Windows', 'Fault host mismatch')
    owners = []
    for source in selected:
        require(source in SOURCES, 'Unreviewed fault source')
        original = ROOT/'vendor/sqlite/source'/source
        modern, adaptation = modern_fault_source(source, original.read_text())
        native_runs = [run for run in native['runs'] if run['path'] == source]
        require(len(native_runs) == 1, 'Missing/duplicate native original')
        run = native_runs[0]
        if source == misc_storage_schedule.PATH and not windows:
            require(run.get('descriptorBudget') == 256, 'Missing original descriptor-exhaustion budget')
        if source == 'test/temptrigfault.tes':
            require(run.get('allocationNeutral') is True and run['executionSourceSha256'] == sha_text(modern),
                'TEMP-trigger allocator-dependent original requires the reviewed successful-operation counter')
            control_path = ROOT/run['originalControl']
            require(sha(control_path) == run['originalControlSha256'], 'Original failure receipt drift')
            control = json.loads(control_path.read_text())
            require(control['completed'] and control['observer'] is False and
                control['nativeSha256'] == native['nativeSha256'], 'Missing unchanged native control')
            control = control['runs'][0]
            require(control['sourceSha256'] == sha(original),
                'Original native control changed')
            control_log = ROOT/control['log']
            require(sha(control_log) == control['logSha256'], 'Original failure log drift')
            check_temp_trigger_original(control, control_log.read_text(), windows)
        elif source == 'test/indexfault.test':
            require(run.get('assertionRepair') is True and not run.get('allocationNeutral') and
                run['executionSourceSha256'] == sha_text(checked_native_fault_source(source, original.read_text())),
                'Index fault verdicts require the reviewed post-fault callback repair')
            control_path = ROOT/run['originalControl']
            require(sha(control_path) == run['originalControlSha256'], 'Original index fault receipt drift')
            control_report = json.loads(control_path.read_text())
            require(control_report['completed'] and control_report['observer'] is False and
                control_report['nativeSha256'] == native['nativeSha256'], 'Missing unchanged native index fault control')
            control = control_report['runs'][0]
            require(control['sourceSha256'] == sha(original) and control['complete'] and not control['limit'] and
                control['exitCode'] == control['errors'] == 0 and sha(ROOT/control['log']) == control['logSha256'],
                'Invalid original index fault control')
        else:
            require(not run.get('allocationNeutral'), 'Unreviewed native input adaptation')
            require(not run.get('assertionRepair'), 'Unreviewed native verdict adaptation')
        require(run['sourceSha256'] == sha(original) and run['complete'] and run['exitCode'] == 0 and
            run['errors'] == 0 and not run['limit'], 'Failed native original fault population')
        log = ROOT/run['log']
        names_file = log.parent/'passing-identities.json'
        require(sha(log) == run['logSha256'] and sha(names_file) == run['identitiesSha256'], 'Native evidence drift')
        names = json.loads(names_file.read_text())
        blocks = storage_native_blocks(names, source)
        require(blocks, 'Missing native fault blocks')
        excluded = storage_excluded_fault_blocks(source, blocks)
        blocks = [block for block in blocks if block not in excluded]
        ordinary = storage_regular_names(source, names, windows)
        runs = [run for run in managed['runs'] if run['path'] == source]
        require(len(runs) == 2 and {run['durability'] for run in runs} == {'Normal','Full'}, 'Missing unique managed policy')
        modes = []
        for run in runs:
            mode = run['durability']
            require(run['sourceSha256'] == sha(original) and run.get('modernSourceSha256', run['sourceSha256']) == sha_text(modern) and run['environment'] ==
                dict(M19_STORAGE_FAULT_MODEL='owned-resource', M19_SCHEDULE_DURABILITY=mode), 'Fault source/profile drift')
            backend = run['backend']
            require(backend['backend'] == 'puma' and backend['complete'] and backend['exitCode'] == 0 and
                backend['discovered'] == backend['executed'] == backend['passed'] and
                not any(backend.get(key) for key in ('failed','excluded','unsupported','limit','protocolError')),
                'Incomplete or failed managed fault population')
            path = ROOT/backend['events']
            require(sha(path) == backend['eventsSha256'] and sha(path.parent.parent/original.name) == sha_text(modern),
                'Managed fault input/evidence drift')
            rows = fault_events(path)
            fault_blocks(rows, blocks)
            storage_io_positions(rows)
            preparation_count = storage_preparation_rows(source, rows)
            required_resources = storage_required_resources(source, rows)
            cleanup_count = storage_cleanup_positions(source, rows, windows)
            regular = [] if source == 'test/malloc3.test' else managed_regular_names(rows)
            if source == misc_storage_schedule.PATH:
                regular=[n for n in regular if not misc_storage_schedule.descriptor_name(n)]
            require(collections.Counter(regular) == collections.Counter(ordinary),
                'Missing ordinary original assertions')
            positions = [row for row in rows if row['kind'] == 'fts-fault-stop']
            modes.append(dict(durability=mode, assertions=backend['passed'], positions=len(positions),
                cleanupAssertions=cleanup_count,
                preparationRowDigests=preparation_count,
                requiredResourcePositions=required_resources,
                reachedFaultPositions=sum(int(row['detail'].split()[0]) > 0 for row in positions),
                events=backend['events'], eventsSha256=backend['eventsSha256']))
        owners.append(dict(path=source, sourceSha256=sha(original),
            timeoutSeconds=managed.get('timeoutSeconds', 600),
            modernSourceSha256=sha_text(modern), patches=patches(original.read_text(),modern), adaptation=adaptation,
            owner='tests/PumaDB.SqliteParityTests/Cases/M19StorageResourceFaultTests.cs',
            legacyIoBlocks=list(LEGACY_IO_BLOCKS.get(source, ())),
            sourceLines=len(original.read_text().splitlines()), faultBlocks=blocks,
            excludedFaultBlocks=[dict(id=key, reason=value) for key,value in excluded.items()],
            excludedRegularCases=[dict(id=key, reason=value) for key, value in storage_excluded_regular(source, names).items()],
            ordinaryAssertions=ordinary, nativeTests=native_runs[0]['tests'], modes=modes,
            nativeReceipt=native_path.relative_to(ROOT).as_posix(), nativeReceiptSha256=sha(native_path),
            managedReceipt=managed_path.relative_to(ROOT).as_posix(), managedReceiptSha256=sha(managed_path),
            engineSha256=managed['engineSha256'],
            nativeAllocationNeutral=native_runs[0].get('allocationNeutral', False),
            nativeAssertionRepair=native_runs[0].get('assertionRepair', False),
            boundary='Real VFS resource and interruption positions are independent of native C allocation/syscall counts. Zero reached resources are recorded, not claimed as allocator failure coverage.'))
    return owners


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--native', required=True)
    parser.add_argument('--managed', required=True)
    parser.add_argument('--admit', action='store_true')
    parser.add_argument('sources', nargs='+', choices=SOURCES)
    args = parser.parse_args()
    owners = qualify((ROOT/args.native).resolve(), (ROOT/args.managed).resolve(), args.sources)
    if args.admit:
        path = STATE/'storage-resource-faults.json'
        ledger = json.loads(path.read_text()) if path.exists() else dict(schemaVersion=1, files=[])
        selected = {owner['path'] for owner in owners}
        ledger['files'] = sorted([owner for owner in ledger['files'] if owner['path'] not in selected]+owners, key=lambda owner: owner['path'])
        path.write_text(json.dumps(ledger, indent=2)+'\n')
    print(json.dumps(dict(sources=len(owners), blocks=sum(len(owner['faultBlocks']) for owner in owners),
        managedAssertions=sum(mode['assertions'] for owner in owners for mode in owner['modes']))))


if __name__ == '__main__': main()
