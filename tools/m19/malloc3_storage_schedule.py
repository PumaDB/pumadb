"""Preserve malloc3's complete SQL/PREP/TEST program and recovery driver."""
import re

PATH='test/malloc3.test'


def modern_source(source):
    old='''        sqlite3_memdebug_fail $iFail -repeat 0
        set rc [catch {db eval [lindex $v 2]} msg]   ;# True error occurs
        set nac [sqlite3_get_autocommit $::DB]       ;# New Auto-Commit '''
    new='''        set block malloc3-sql-$iRepeat-$id
        if {$iFail==1} {m19_emit fts-fault-block-start $block [list original-malloc3 $pc [lindex $v 2]]}
        m19_fts_fault_start memory 0 $iFail
        set rc [catch {db eval [lindex $v 2]} msg]
        set nac [sqlite3_get_autocommit $::DB]
        set nFail [m19_fts_fault_stop]
        set nBenign 0
        m19_emit storage-malloc3-position $block [list $pc $iFail $ac $nac $rc $nFail $::rollback_hook_count]
        do_test $block.$iFail [list expr [expr {($nFail==0 && $rc==0) || ($nFail>0 && $rc==1 && $msg eq "out of memory")}]] 1
        set m19_position $iFail'''
    assert source.count(old)==1;source=source.replace(old,new)
    old='        set nFail [sqlite3_memdebug_fail -1 -benigncnt nBenign]'
    assert source.count(old)==1;source=source.replace(old,'        # The real owned-resource stop above supplies nFail; no native benign count is invented.')
    marker='''        # back up to the previous "-test" block.'''
    assert source.count(marker)==1
    source=source.replace(marker,'''        m19_emit storage-malloc3-recovered $block [list $m19_position [sqlite3_get_autocommit $::DB]]
        if {$rc==0} {m19_emit fts-fault-block-end $block 0}

'''+marker)
    # All program payloads, autocommit/rollback hooks, catch-up SQL, integrity,
    # active STMT32 and preceding TEST re-execution remain original control flow.
    source=source.replace('sqlite3_memdebug_fail -1\nfinish_test', '''db close
if {[m19_storage_open_file_count]!=0} {error {malloc3 leaked file owners}}
foreach file {test.db test2.db} {
  sqlite3 db $file
  if {[db eval {PRAGMA integrity_check}] ne "ok"} {error {malloc3 cold integrity failed}}
  db eval {BEGIN IMMEDIATE;ROLLBACK}
  db close
}
if {[m19_storage_open_file_count]!=0} {error {malloc3 cold recovery leaked owners}}
m19_emit storage-malloc3-cleanup {} {0}
finish_test''')
    return source, ('Review all 703 original lines. Preserve the original 64-KiB reserved-page location, all SQL/PREP/TEST declarations, full 99-row '
        'variable-length input, all 500-byte indexed doubling/rollback payloads, two-file transactions, '
        'active catalog cursor, rollback hooks, autocommit checks and the original transaction replay '
        'and preceding-TEST driver. Both original passes execute: despite their comments, test_malloc.c '
        'faultsimStep treats the original -repeat 0 as one transient failure, and iRepeat never changes '
        'that native call. Both managed passes likewise enumerate transient real NOMEM resource positions '
        'from one to terminal success, with no native allocation-count equivalence. Each position keeps '
        'the original integrity and replay checks, then verifies recovered transaction state; final '
        'cold reopen/writer reacquisition and zero file owners are additional checks. Native originals '
        'run unchanged and unobserved. Batch-atomic capability remains false for the WAL-only engine.')

# Original SQL instruction PCs, including PREP/TEST instructions between them.
SQL_PCS=(1,4,5,6,8,10,11,12,15,17,19,23,24,26,28,30,34,35,37,39,41,43,
         45,46,48,50,54,55,56,58,59,61,62,63,65,67,68,69,70,71,73,76,78,80)
TESTS={0:(1,['']),2:(2,['.1']),3:(3,['.2']),7:(4,['']),9:(4,['']),13:(5,['']),
       16:(6,['.1','.2']),18:(7,['','']),20:(9,['','']),22:(10,['']),25:(11,['']),
       27:(12,['']),29:(13,['']),31:(14,['.1','.2']),33:(15,[]),36:(16,['']),38:(17,['']),
       40:(18,['']),42:(19,['']),44:(21,['']),47:(22,['']),49:(23,['']),51:(24,['']),
       53:(25,['']),57:(26,['']),60:(27,['']),64:(28,['']),66:(29,['']),72:(30,['']),
       74:(31,['']),75:(32,['']),77:(33,['']),79:(34,[''])}
INTEGRITY=re.compile(r'malloc3-\(integrity (\d+)\)\.pc=(\d+)\.iFail=(\d+)-sql')


def native_program(names):
    """Check all repeats, duplicate TEST names, hooks and both complete passes."""
    pending=[];group=-1;last_id=0;last_position=0;previous_pc=-1;single=set();blocks=[];positions=0
    for name in names:
        match=INTEGRITY.fullmatch(name)
        if not match:
            pending.append(name);continue
        identity,pc,position=map(int,match.groups())
        if identity!=last_id or position==1:
            group+=1
            assert identity==group%44+1 and position==1 and group<88
            if identity==1:previous_pc=-1;single=set()
            else:previous_pc=SQL_PCS[identity-2]
            instructions=range(previous_pc+1,pc)
            blocks.append(f'malloc3-sql-{1-group//44}-{identity}')
        else:
            assert position==last_position+1
            start=pc-1
            while start in TESTS:start-=1
            instructions=range(start+1,pc)
        assert pc==SQL_PCS[identity-1]
        expected=[]
        for testpc in instructions:
            if testpc not in TESTS:continue
            test,suffixes=TESTS[testpc]
            if test in (32,34):
                if test in single:continue
                single.add(test)
            expected.extend(f'malloc3-(test {test}).pc={testpc}.iFail={position}-test{suffix}' for suffix in suffixes)
        hook=f'malloc3-rollback_hook_count.pc={pc}.iFail={position}-sql'
        assert pending==expected or pending==expected+[hook],(identity,position,pending,expected)
        pending=[];last_id=identity;last_position=position;positions+=1
    assert group==87 and not pending
    return blocks,positions


def cleanup_positions(rows):
    names=[r['id'] for r in rows if r['kind']=='assertion-end' and not r['id'].startswith('malloc3-sql-')]
    blocks,original_positions=native_program(names)
    active=None;position=0;count=0;proof=False;integrity=False;state=None;cleanups=0;seen=[]
    for row in rows:
        kind=row['kind'];identity=row.get('id','')
        if kind=='fts-fault-block-start':
            assert active is None
            active=identity;seen.append(active);position=0;proof=True
        elif kind=='fts-fault-start':
            assert active and proof
            position+=1;assert row['detail']==f'memory 0 {position}'
            proof=False;integrity=False;state=None
        elif kind=='storage-malloc3-position':
            assert active==identity and state is None
            state=tuple(map(int,row['detail'].split()));pc,p,ac,nac,rc,hits,hook=state
            index=int(active.split('-')[-1])-1
            assert pc==SQL_PCS[index] and p==position and ac in (0,1) and nac in (0,1)
            assert rc in (0,1) and bool(rc)==bool(hits)
            if rc and nac and not ac:assert hook==1
        elif kind=='assertion-end':
            assert row['status']=='passed'
            if INTEGRITY.fullmatch(identity):
                assert state is not None and not integrity
                m=INTEGRITY.fullmatch(identity)
                assert int(m[2])==state[0] and int(m[3])==position
                integrity=True
        elif kind=='storage-malloc3-recovered':
            assert identity==active and not proof and integrity and state is not None
            p,autocommit=map(int,row['detail'].split())
            assert p==position and autocommit==(state[2] if state[4] else state[3])
            count+=1;proof=True
        elif kind=='fts-fault-block-end':
            assert active==identity and proof and state[4]==0
            active=None
        elif kind=='storage-malloc3-cleanup':
            assert active is None and row['detail']=='0'
            cleanups+=1
    assert active is None and seen==blocks and count==original_positions and cleanups==1
    return count
