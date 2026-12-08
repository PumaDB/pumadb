"""Explicit aggregate-child adaptations; native allocation positions stay native."""
from storage_fault_sources import SOURCES, modern_fault_source
from storage_schedules import modern_source


def prepare(name, original):
    environment, excluded = {}, {}
    if name in ('trans.test', 'corruptC.test'):
        source, note, excluded = modern_source(name[:-5], original)
    elif name == 'fts3malloc.test':
        from port_fts_faults import modern_source as fts_source
        source, note = fts_source('fts3malloc', original)
        environment['M19_FTS_FAULT_MODEL'] = 'owned-resource'
        excluded = {'fts3_malloc-2.'+str(n): 'Optional enhanced FTS3 NOT grammar; independent native original retains it.' for n in (18,19,20)}
    elif 'test/'+name in SOURCES:
        source, note = modern_fault_source('test/'+name, original)
        environment['M19_STORAGE_FAULT_MODEL'] = 'owned-resource'
    elif name == 'misuse.test':
        from port_builtins_api_schedules import modern_source as api_source
        source, note = api_source('misuse', original)
        excluded = {'misuse-6.2': 'NULL native connection pointer has no owned managed receiver.',
                    'misuse-4.4,4.5,5.1,5.2,5.3': 'Disabled by the original literal && 0 guard; no execution credit.'}
    elif name == 'malloc4.test':
        # The fourteen successful API stages use the original long fixture.
        # CLR-owned strings have no C malloc/NULL-return ABI; never synthesize
        # fault counters to make the native allocator loop appear to execute.
        fixture = original[original.index('execsql {\n  CREATE TABLE tbl'):original.index('\ndo_stmt_test 1')]
        stages = [
            ('1', 'set ::STMT [sqlite3_prepare db {SELECT * FROM tbl} -1 TAIL]; expr {[string length $::STMT]>0}', '1'),
            ('2.1', 'set ::name8 [sqlite3_column_name $::STMT 0]', 'the_first_reasonably_long_column_name'),
            ('2.2', 'set ::name16 [string range [encoding convertfrom unicode [sqlite3_column_name16 $::STMT 0]] 0 end-1]', 'the_first_reasonably_long_column_name'),
            ('2.3', 'set ::name8_2 [sqlite3_column_name $::STMT 0]', 'the_first_reasonably_long_column_name'),
            ('2.4', 'expr {$::name8 eq $::name16 && $::name8 eq $::name8_2}', '1'),
            ('3', 'sqlite3_step $::STMT', 'SQLITE_ROW'),
            ('4.1', 'set ::text8 [sqlite3_column_text $::STMT 0]', 'An extra long string. Far too long to be stored in NBFS bytes.'),
            ('4.2', 'set ::text16 [string range [encoding convertfrom unicode [sqlite3_column_text16 $::STMT 0]] 0 end-1]', 'An extra long string. Far too long to be stored in NBFS bytes.'),
            ('4.3', 'expr {[sqlite3_column_text $::STMT 0] eq $::text8 && $::text16 eq $::text8}', '1'),
            ('4.4.1', 'sqlite3_column_text16 $::STMT 0; sqlite3_column_int $::STMT 0', '0'),
            ('4.5', 'sqlite3_column_text16 $::STMT 0; sqlite3_column_int64 $::STMT 0', '0'),
            ('4.6', 'sqlite3_column_text16 $::STMT 0; sqlite3_column_double $::STMT 0', '0.0'),
            ('5', 'sqlite3_step $::STMT', 'SQLITE_DONE'),
            ('6', 'sqlite3_finalize $::STMT', 'SQLITE_OK')]
        source = 'set testdir [file dirname $argv0]\nsource $testdir/tester.tcl\n'+fixture+'\n'
        source += '\n'.join('do_test malloc4-owned-1.'+stage+' {'+body+'} {'+golden+'}' for stage,body,golden in stages)
        source += '\nfinish_test\n'
        note = 'Complete fourteen successful API stages from malloc4 with its exact long metadata/value fixture, alternating UTF conversions, numeric accessors, step and finalization. Check full returned contents instead of native allocation-dependent NULL implications. Independent native campaign retains every reached allocator position; M19ColumnAllocationBoundaryTests additionally checks owned values after finalization and disables lookaside for a separate native supplement.'
        excluded = {'native-allocation-positions': 'C allocator injection and borrowed NULL-pointer contracts have no managed ABI equivalent.'}
    elif name in ('fuzz.test', 'fuzz_malloc.test', 'malloc5.test'):
        source, note = original, 'Unchanged original source; original aggregate G(isquick)=1.'
        if name == 'fuzz_malloc.test': environment['M19_STORAGE_FAULT_MODEL'] = 'owned-resource'
        if name == 'malloc5.test':
            note += ' Keep the original optional MEMDEBUG/ENABLE_MEMORY_MANAGEMENT guards. Native global soft-heap/LRU accounting is excluded by the frozen default profile; zero assertions are explicit scope disposition, not a managed allocator pass.'
            excluded['whole-optional-memory-management-population'] = 'Existing builtins-api-reviews.json exact guard and full source hash; no native global memory-management API.'
    else:
        raise ValueError('Unreviewed aggregate source: '+name)
    return source, note, excluded, environment
