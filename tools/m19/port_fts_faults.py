#!/usr/bin/env python3
"""Register source-bound FTS4 fault ports after an unobserved native run."""
import argparse
import collections
import ctypes
from tcl_runtime import library as tcl_library
import json
import re

from admission import ROOT, STATE, sha, sha_text, require
from port_reopened_schedules import patches
from qualify_fts_faults import native_blocks, legacy_regular_names

EXPR_OPTIONAL = {'fts3expr-'+suffix for suffix in (
    '1.2','1.4','1.8.2','1.8.3','1.8.4',
    *('1.'+str(i) for i in range(16,24)),'1.27','1.28',
    '2.1','2.2','2.3','2.4','3.1','3.2','3.5','3.8','3.9','3.10','3.12','3.16','3.17',
    *('4.2.'+str(i) for i in range(1,7)),'4.4.3','4.4.4','4.5.1','4.5.2')}


def omit_tests(source, identities, pattern=r'\s*do_(?:test|execsql_test|catchsql_test)\s+(\S+)'):
    tcl=tcl_library()
    tcl.Tcl_CommandComplete.argtypes=[ctypes.c_char_p];tcl.Tcl_CommandComplete.restype=ctypes.c_int
    lines=source.splitlines(keepends=True);seen=set()
    for first,line in enumerate(lines):
        match=re.match(pattern,line)
        if not match or match[1] not in identities:continue
        last=first+1
        while not tcl.Tcl_CommandComplete(''.join(lines[first:last]).encode()):last+=1
        lines[first:last]=['\n']*(last-first);seen.add(match[1])
    require(seen==identities,'Optional assertion identity drift')
    return ''.join(lines)


def modern_source(name, original):
    require(name in ('fts3fault','fts3fault2','fts3fault3','fts3tok_err','fts4merge2','fts3malloc','fts3cov','fts3expr',
                    'fts3defer','fts3rnd','fts3snippet','e_fts3','fts5interrupt'), 'Unreviewed fault port')
    modern, count = re.subn(r'(?i)(\bUSING\s+)fts3\b', r'\1fts4', original)
    note = ('Complete original native allocation schedules run independently without observer allocations. '
        'Managed NORMAL/FULL schedules enumerate every reached VFS/tokenizer/progress resource position '
        'through the terminal no-fault iteration. C allocation positions are not managed resource positions. '
        f'Change {count} shared FTS3 CREATE declarations to retained FTS4; all input rows and fault blocks remain. ')
    if name == 'fts3fault2':
        old='  t8 t8_content t8_segments t8_segdir t8_stat'
        require(modern.count(old)==1, 'FTS4 shadow declaration drift')
        modern=modern.replace(old,'  t8 t8_content t8_segments t8_segdir t8_docsize t8_stat')
        require(modern.count('set chunkconfig [fts3_configure_incr_load 1 1]')==1 and
                modern.count('eval fts3_configure_incr_load $chunkconfig')==1, 'Incremental read fixture drift')
        modern=modern.replace('set chunkconfig [fts3_configure_incr_load 1 1]',
            '# Native original retains one-byte incremental blob loading; managed reads own validated segment blocks.')
        modern=modern.replace('eval fts3_configure_incr_load $chunkconfig','')
        note+=('The retained FTS4 schema also owns docsize; the original native FTS3 stat-upgrade schema '
            'still runs independently. The managed reader has no native incremental-blob chunk switch; '
            'all 50-row, 512-byte-page phrase I/O fault schedules remain, including duplicate 8.2 blocks. ')
    if name == 'fts4merge2':
        old='  if {$iFail<100} {set iFail 803}'
        require(modern.count(old)==1,'Native allocator offset drift')
        modern=modern.replace(old,'  # Managed resource positions begin at one; native allocation search still begins at 803.')
        note+='Retain all 1000 generated documents and both merge=1,2 calls; enumerate every managed position instead of starting at native allocator position803.'
    if name == 'fts3malloc':
        require(modern.count('set sqlite_fts3_enable_parentheses 1')==1,'Malloc grammar switch drift')
        modern=modern.replace('set sqlite_fts3_enable_parentheses 1','set sqlite_fts3_enable_parentheses 0')
        require(modern.count('1 "SELECT count(*) FROM sqlite_master" {5}')==1,'FTS3 schema count drift')
        modern=modern.replace('1 "SELECT count(*) FROM sqlite_master" {5}','1 "SELECT count(*) FROM sqlite_master" {7}')
        marker='  do_select_test fts3_malloc-2.$tn $sql $result'
        require(modern.count(marker)==1,'Malloc optional block drift')
        modern=modern.replace(marker,'  if {$tn in {18 19 20}} continue ;# Optional enhanced NOT grammar.\n'+marker)
        note+='All 1023 documents, quoted columns, complete read/write/porter failures and repeated test 2.12 remain. The retained FTS4 schema has two extra shadows; three explicit enhanced NOT blocks are individually excluded.'
    if name in ('fts3malloc','fts3cov'):
        note+='Legacy helpers retain original restart, preparation, cleanup and checksum-based write termination, with exhaustive independent resource positions; a changed checksum is recorded explicitly instead of fabricating a no-fault terminal.'
    if name=='fts3expr':
        modern=modern.replace('set sqlite_fts3_enable_parentheses 1','set sqlite_fts3_enable_parentheses 0')
        modern=omit_tests(modern,EXPR_OPTIONAL)
        marker='  do_test fts3expr-6.1.$id {'
        require(modern.count(marker)==1,'Enhanced result-set loop drift')
        modern=modern.replace(marker,'  if {$id!=10} continue ;# Enhanced AND/NOT and OR precedence.\n'+marker)
        note+='Retain all basic NEAR distances, phrase/prefix/column syntax, punctuation, malformed quotes, OR operand errors, all 31 documents, six minus-NOT permutations, both independent legacy fault blocks and the full 200000-term depth boundary. Enhanced-only expressions have individual original identity exclusions; the complete native enhanced source executes independently.'
    if name in ('fts3defer','fts3rnd','fts3snippet','e_fts3'):
        modern=modern.replace('set sqlite_fts3_enable_parentheses 1','set sqlite_fts3_enable_parentheses 0')
        if name=='fts3defer':
            modern=omit_tests(modern,{'4.3','6.1'},r'\s*do_select_test\s+(\S+)')
            note+='Retain all five original document configurations, 15000/100000-position postings, poisoned unused doclists, complete 0/1/2 fault modes, 20-column/20000-row final boundary, snippets and offsets. Only the ten enhanced grouped-OR assertions are excluded. The original simple-deferred-token switch already suppresses two enhanced alternatives; its original value and guard remain.'
        elif name=='fts3rnd':
            marker='        do_orderbydocid_test $tn.$i {'
            require(modern.count(marker)==2,'Random set-operation loop drift')
            modern=modern.replace(marker,'        if {$op ne "OR"} continue ;# Consume every original random term before excluding optional AND/NOT.\n'+marker)
            note+='All five node-size/order profiles, 100 trials each, 100-row three-column fixtures and the full seeded random stream remain. Exclude only explicit AND/NOT families 9/10/12/13 after consuming their original random input; all basic term/prefix/phrase/NEAR/OR, both rowid orders and matchinfo assertions remain, including final-trial faults.'
        elif name=='fts3snippet':
            modern=omit_tests(modern,{'$T.4.11'},r'\s*do_snippet_test\s+(\S+)')
            modern=omit_tests(modern,{'2.2','2.3','2.5','2.6'})
            note+='Keep all 300-number documents, duplicate identities, UTF-8/UTF-16, every original transient fault, complete fragment/overlap/NEAR/prefix/NULL-column/matchinfo/64-token/32-bit-wrap boundary. Exclude only explicit enhanced NOT and grouped AND examples, preserving their setup and all default-profile assertions.'
        else:
            # Select by SQL rather than repeated identity: 1.5.2.3 occurs
            # twice, and its SQL INTERSECT counterpart must still execute.
            modern=modern.replace('subject VARCHAR(256) NOT NULL,','subject,').replace('body TEXT CHECK(length(body)<10240)','body')
            marker='proc read_test {tn sql result} {\n'
            require(modern.count(marker)==1,'Documentation read helper drift')
            modern=modern.replace(marker,marker+'  if {$tn in {1.5.1.4 1.5.1.7 1.5.2.2 1.6.1.3 1.6.1.4} ||\n      ($tn eq "1.5.2.3" && [string first "sqlite AND database" $sql]>=0)} {return}\n')
            note+='All four UTF/fault profiles, DDL/DML and full 100000-character ignored-constraint document remain. FTS4 uses bare column names because FTS3-only ignored declaration text is not its grammar. Individually exclude enhanced AND/NOT/group precedence examples; retain the duplicate-name pure SQL INTERSECT equivalent, basic minus-NOT, all auxiliary/tokenizer/join/rename/corruption schedules and actual write checksums.'
    if name=='fts5interrupt':
        replacements={
            '  incr ::progress_handler_delay -1':'  incr ::m19_progress_visited\n  incr ::progress_handler_delay -1',
            'if {$::progress_handler_delay<=0} { return 1 }':'if {$::progress_handler_delay<=0} { incr ::m19_progress_hits; return 1 }',
            '  set bDone 0':'  m19_emit fts-fault-block-start fts5interrupt-1.$tn {original progress interval=1}\n  set bDone 0',
            '      set ::progress_handler_delay $i':'      set ::m19_progress_visited 0\n      set ::m19_progress_hits 0\n      set ::progress_handler_delay $i\n      m19_emit fts-fault-start fts5interrupt-1.$tn.$i "interrupt 1 $i"',
            '      set res [catchsql $sql]':'      set res [catchsql $sql]\n      m19_emit fts-fault-stop fts5interrupt-1.$tn.$i "$::m19_progress_hits $::m19_progress_visited"',
            '\n}\n\n#-------------------------------------------------------------------------':'\n  m19_emit fts-fault-block-end fts5interrupt-1.$tn 0\n}\n\n#-------------------------------------------------------------------------'}
        for before,after in replacements.items():
            require(modern.count(before)==1,'Progress schedule source drift: '+before)
            modern=modern.replace(before,after)
        note='Complete unchanged native progress-interrupt original runs independently. Managed port retains original saved database, four pending inserts, both tested SQL statements, interval-one public progress callbacks, every reached position through first successful no-interrupt iteration, close/restore/reopen on every attempt, and final explicit-interrupt ROLLBACK. Additional events record actual callback hits/visits; native and managed VM instruction populations are independently exhaustive, never equated.'
    return modern,note


def optional_occurrences(name,names):
    """Only reviewed expanded grammar identities; preserve multiplicity."""
    result=[];seen=collections.Counter()
    for identity in names:
        base=re.sub(r'\.(transient|persistent|ridiculous)$','',identity)
        skip=False
        if name=='fts3defer':skip=bool(re.fullmatch(r'fts3defer-2\.[1-5]\.(4\.3|6\.1)',base))
        elif name=='fts3rnd':skip=bool(re.fullmatch(r'fts3rnd-1\.[^/]+/(?:ASC|DESC)\.\d+\.(?:9|10|12|13)\.\d+\.(?:asc|desc)',base))
        elif name=='fts3snippet':skip=bool(re.fullmatch(r'fts3snippet-(?:1\.utf(?:8|16)\.4\.11|2\.[2356])',base))
        elif name=='e_fts3':
            skip=base in {'e_fts3-'+suffix for suffix in ('1.5.1.4','1.5.1.7','1.5.2.2','1.6.1.3','1.6.1.4')}
            if base=='e_fts3-1.5.1.4' and identity!=base:
                # This identity also labels the preceding document INSERT.
                # DO_MALLOC_TEST=1/2/1 gives write/read suffix sequences
                # persistent/transient, transient/persistent, persistent/transient.
                seen[identity]+=1
                skip=seen[identity]==2 if identity.endswith('.persistent') else seen[identity]%2==1
            if base=='e_fts3-1.5.2.3':
                seen[identity]+=1;skip=seen[identity]%2==1
        if skip:result.append(dict(id=identity,reason='Explicit enhanced AND/NOT/grouping or OR precedence requires optional SQLITE_ENABLE_FTS3_PARENTHESIS; the complete unchanged native source executes independently.'))
    return result


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--native-report',required=True);parser.add_argument('--output',required=True)
    parser.add_argument('sources',nargs='*')
    parser.add_argument('--revise',action='store_true',help='Preserve and explicitly supersede existing fault owners')
    args=parser.parse_args();path=ROOT/args.native_report;report=json.loads(path.read_text())
    require(report['completed'] and report['observer'] is False,'Incomplete/observed native fault lane')
    require(sha(path.parent/'testfixture')==report['nativeSha256'],'Native fixture drift')
    output=ROOT/args.output;require(not output.exists(),'Preserve earlier port receipt')
    ledger_path=STATE/'fts-fault-schedules.json';ledger=json.loads(ledger_path.read_text());added=[];previous=[]
    for run in report['runs']:
        if args.sources and run['path'] not in args.sources:continue
        require(run['complete'] and run['exitCode']==0 and run['errors']==0 and not run['limit'],'Failed native fault source')
        source=ROOT/'vendor/sqlite/source'/run['path'];require(sha(source)==run['sourceSha256'],'Original source drift')
        log=ROOT/run['log'];identities=log.parent/'passing-identities.json'
        require(sha(log)==run['logSha256'] and sha(identities)==run['identitiesSha256'],'Native evidence drift')
        original=source.read_text();modern,note=modern_source(source.stem,original)
        names=json.loads(identities.read_text())
        blocks=native_blocks(names,run['path']);require(blocks,'Missing native block population')
        excluded=[]
        if source.stem=='fts3malloc':
            optional={f'fts3_malloc-2.{n}.transient' for n in (18,19,20)}
            require(optional.issubset(blocks),'Missing original enhanced NOT blocks')
            excluded=[dict(id=b,reason='Explicit NOT grammar requires optional SQLITE_ENABLE_FTS3_PARENTHESIS; the complete native original independently executes this block.') for b in blocks if b in optional]
            blocks=[b for b in blocks if b not in optional]
        if source.stem in ('fts3defer','fts3rnd','fts3snippet','e_fts3'):
            excluded=optional_occurrences(source.stem,blocks)
            remove=collections.Counter(e['id'] for e in excluded);retained=[]
            for block in blocks:
                if remove[block]:remove[block]-=1
                else:retained.append(block)
            blocks=retained
        record=dict(path=run['path'],sourceSha256=sha(source),nativeReceipt=args.native_report,
            nativeOriginalTests=run['tests'],faultBlocks=blocks,patches=patches(original,modern),
            modernSourceSha256=sha_text(modern),owner='tests/PumaDB.SqliteParityTests/Cases/M19FtsFaultTests.cs',
            timeoutSeconds=3600 if source.stem in ('e_fts3','fts3rnd') else 600,adaptation=note)
        if source.stem=='e_fts3':record['lane']='fts-document-fault'
        # Keep the complete seeded random workload within the existing stress
        # budget on slower hosts; both runners consume this same classification.
        if source.stem=='fts3rnd':record['lane']='stress'
        if excluded:record['excludedFaultBlocks']=excluded
        if source.stem=='fts3expr':
            regular=EXPR_OPTIONAL|{f'fts3expr-6.1.{i}' for i in (*range(2,10),11,12,13)}
            record['excludedRegularCases']=[dict(id=i,reason='Optional enhanced AND/NOT/grouping or OR precedence requires SQLITE_ENABLE_FTS3_PARENTHESIS; unchanged native original passes independently.') for i in sorted(regular)]
        if source.stem in ('fts3defer','fts3rnd','fts3snippet','e_fts3'):
            record['excludedRegularCases']=optional_occurrences(source.stem,legacy_regular_names(names))
        existing=[e for e in ledger['files'] if e['path']==run['path']]
        require(bool(existing)==args.revise,'Use --revise only when replacing a reviewed fault owner')
        previous.extend(existing)
        ledger['files']=[e for e in ledger['files'] if e['path']!=run['path']]
        ledger['files'].append(record);added.append(dict(path=run['path'],blocks=len(blocks)))
    if previous:output.with_suffix('.previous-owners.json').write_text(json.dumps(previous,indent=2)+'\n')
    ledger_path.write_text(json.dumps(ledger,indent=2)+'\n')
    output.write_text(json.dumps(dict(nativeReport=args.native_report,nativeReportSha256=sha(path),
        registered=added,note='Registration requires independent complete managed qualification before source closure.'),indent=2)+'\n')
    print(json.dumps(added,indent=2))


if __name__=='__main__':main()
