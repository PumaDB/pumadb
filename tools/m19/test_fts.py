"""Negative controls for source-bound FTS representation reviews."""
import copy
import hashlib
import json
import tempfile
import unittest
import subprocess
from pathlib import Path
from unittest.mock import patch
from tcl_runtime import evaluate

import fts_contracts
from fts_plan_ports import HELPER, PLANS, port_plans
from audit_fts import candidates, guards, reconcile, qualified_original, require_known_retained
from qualify_fts_schedules import assertions, population, original_source
from qualify_fts_faults import fault_blocks, native_blocks, legacy_regular_names, managed_regular_names, regular_names, fault_events
from port_fts_faults import optional_occurrences


class FtsBoundedQueryContracts(unittest.TestCase):
    def test_native_rows_or_exact_bounded_rejection_only(self):
        path=fts_contracts.ROOT/'tests/PumaDB.SqliteParityTests/UpstreamM19/fts3corrupt7-bounded-control.jsonl'
        rows=[json.loads(line) for line in path.read_text().splitlines()]
        projected=fts_contracts.fts4_bounded_queries(rows)
        self.assertEqual(len(projected),4)
        rejected=[]
        for event in rows:
            if event['kind']=='typed-row':continue
            if event['kind']=='sql-end':
                d=json.loads(event['detail']);d.update(tclCode=1,extended=267,error='database disk image is malformed');event=event|dict(detail=json.dumps(d))
            rejected.append(event)
        self.assertEqual(fts_contracts.fts4_bounded_queries(rejected),projected)
        for invalid in (rows[1:],rows[:-1],rows+rows[:2],rows[:3]+rows[4:]):
            with self.assertRaises(ValueError):fts_contracts.fts4_bounded_queries(invalid)
        for index,field,value in ((0,'sql','SELECT 1'),(0,'parameters',[1]),(0,'connection','other'),
                (1,'extended',267),(3,'columns',['other']),(3,'row',[dict(Type='integer',Value='2')]),
                (4,'tclCode',1),(4,'error','different'),(4,'call',99)):
            invalid=copy.deepcopy(rows);d=json.loads(invalid[index]['detail']);d[field]=value;invalid[index]['detail']=json.dumps(d)
            with self.assertRaises(ValueError,msg=field):fts_contracts.fts4_bounded_queries(invalid)
        for field,value in (('extended',7),('extended',11),('error','SQL logic error')):
            invalid=copy.deepcopy(rejected);d=json.loads(invalid[1]['detail']);d[field]=value;invalid[1]['detail']=json.dumps(d)
            with self.assertRaises(ValueError):fts_contracts.fts4_bounded_queries(invalid)


class FtsCorruptAContracts(unittest.TestCase):
    def test_original_calls_and_asserted_error_remain_required(self):
        root=Path(__file__).resolve().parents[2]
        rows=[json.loads(l) for l in (root/'tests/PumaDB.SqliteParityTests/UpstreamM19/fts5corruptA-contract-control.jsonl').read_text().splitlines()]
        self.assertEqual(len(fts_contracts.corrupt_a_results(rows)),len(rows))
        for invalid in (rows[1:],rows[:-1],rows[:1]+rows[2:],rows+rows[-4:]):
            with self.assertRaises(ValueError):fts_contracts.corrupt_a_results(invalid)
        for index,field,value in [(0,'sql','SELECT 1'),(0,'parameters',[1]),(0,'call',99),
                (1,'extended',0),(1,'error','other error'),(2,'command','catch {SELECT 1}'),
                (3,'sql','SELECT 1'),(3,'connection','other'),(4,'extended',7),(4,'error','out of memory')]:
            invalid=copy.deepcopy(rows);d=json.loads(invalid[index]['detail']);d[field]=value;invalid[index]['detail']=json.dumps(d)
            with self.assertRaises(ValueError,msg=field):fts_contracts.corrupt_a_results(invalid)
        partial=dict(kind='typed-row',id='fts5corruptA-1.5',detail=json.dumps(dict(call=12,columns=['rowid'],row=[dict(Type='integer',Value='1')])))
        self.assertEqual(fts_contracts.corrupt_a_results([rows[0],partial,*rows[1:]]),fts_contracts.corrupt_a_results(rows))
        with_bytes=partial|dict(detail=json.dumps(dict(call=12,columns=['rowid'],row=[dict(Type='integer',Value='1',Bytes=17)])))
        self.assertEqual(fts_contracts.corrupt_a_results([rows[0],with_bytes,*rows[1:]]),fts_contracts.corrupt_a_results(rows))
        for invalid in ([rows[0],partial,partial,*rows[1:]],[*rows[:2],partial,*rows[2:]]):
            with self.assertRaises(ValueError):fts_contracts.corrupt_a_results(invalid)
        for cell in (dict(Type='integer',Value='2'),dict(Type='text-utf8',Value='31')):
            wrong=partial|dict(detail=json.dumps(dict(call=12,columns=['rowid'],row=[cell])))
            with self.assertRaises(ValueError):fts_contracts.corrupt_a_results([rows[0],wrong,*rows[1:]])


class FtsFaultPopulations(unittest.TestCase):
    def test_large_fault_stream_keeps_assertions_and_rejects_holes_and_hidden_errors(self):
        rows=[dict(sequence=1,kind='sql-start',id='',detail='original binding'),
              dict(sequence=2,kind='assertion-end',id='original',status='passed'),
              dict(sequence=3,kind='complete',id='',status='passed')]
        with tempfile.TemporaryDirectory() as folder:
            path=Path(folder)/'events.jsonl'
            def write(values):path.write_text(''.join(json.dumps(r)+'\n' for r in values))
            write(rows)
            self.assertEqual([e['kind'] for e in fault_events(path)],['assertion-end','complete'])
            for invalid in (rows[1:],rows+rows[-1:],rows[:-1],
                    [rows[0],dict(sequence=2,kind='source-error'),rows[-1]]):
                write(invalid)
                with self.assertRaises(ValueError):fault_events(path)

    def test_progress_interrupts_keep_both_original_blocks_and_rollback_tail(self):
        source='ext/fts5/test/fts5interrupt.test'
        names=['fts5interrupt-1.0','fts5interrupt-1.1.1','fts5interrupt-1.1.2',
               'fts5interrupt-1.2.1','fts5interrupt-2.0','fts5interrupt-2.1','fts5interrupt-2.2']
        self.assertEqual(native_blocks(names,source),['fts5interrupt-1.1','fts5interrupt-1.2'])
        self.assertEqual(regular_names(names,source),['fts5interrupt-1.0','fts5interrupt-2.0','fts5interrupt-2.1','fts5interrupt-2.2'])

    def test_legacy_regular_population_retains_duplicates_and_nonfault_assertions(self):
        names=['case','case','write.nofail.1','read.transient.1','read.transient.2',
               'read.ridiculous.100000.1','last']
        self.assertEqual(legacy_regular_names(names),['case','case','write.nofail.1','last'])
        rows=[dict(kind='assertion-end',id=n) for n in names[:3]]+self.block()+[dict(kind='assertion-end',id='last')]
        self.assertEqual(managed_regular_names(rows),legacy_regular_names(names))
        self.assertNotEqual(managed_regular_names(rows[1:]),legacy_regular_names(names))

    def test_duplicate_documentation_identity_keeps_its_sql_intersect_equivalent(self):
        names=['e_fts3-1.5.2.3.transient']*4+['e_fts3-1.5.2.3.persistent']*2
        self.assertEqual([e['id'] for e in optional_occurrences('e_fts3',names)],
            ['e_fts3-1.5.2.3.transient']*2+['e_fts3-1.5.2.3.persistent'])
        self.assertFalse(optional_occurrences('fts3rnd',['fts3rnd-1.50/ASC.100.8.1.asc']))
        collision=['e_fts3-1.5.1.4.'+suffix for suffix in
                   ('persistent','transient','transient','persistent','persistent','transient')]
        self.assertEqual([e['id'] for e in optional_occurrences('e_fts3',collision)],
                         [collision[1],collision[3],collision[5]])
        self.assertEqual(len(optional_occurrences('fts3rnd',['fts3rnd-1.50/ASC.100.9.1.asc'])),1)

    def test_checksum_terminal_is_only_valid_for_an_observed_original_write(self):
        rows=self.block()[:4]
        name=rows[0]['id'];rows[0]['detail']='legacy-write original-sql'
        rows += [dict(kind='fts-fault-write-effect',id=name,detail='a'*32+' '+'b'*32),
                 dict(kind='fts-fault-block-end',id=name,detail=0)]
        self.assertEqual(fault_blocks(rows,[name]),1)
        for index,change in ((0,dict(detail='legacy-read')), (4,dict(id='other')),
                             (4,dict(detail='a'*32+' '+'a'*32)),(4,dict(detail='bad sums')),
                             (3,dict(status='failed'))):
            invalid=copy.deepcopy(rows);invalid[index].update(change)
            with self.assertRaises(ValueError):fault_blocks(invalid,[name])
        with self.assertRaises(ValueError):fault_blocks(rows[:4]+rows[-1:],[name])

    def test_original_allocator_start_803_does_not_skip_managed_or_other_sources(self):
        names=['fts4merge2-1.1-oom-transient.1','fts4merge2-1.2-oom-transient.803',
               'fts4merge2-1.2-oom-transient.804','other-oom-transient.803']
        self.assertEqual(native_blocks(names,'test/fts4merge2.test'),
            ['fts4merge2-1.1-oom-transient','fts4merge2-1.2-oom-transient'])
        self.assertEqual(native_blocks(names,'test/fts3fault.test'),['fts4merge2-1.1-oom-transient'])

    def block(self, name='original-oom-transient'):
        rows=[dict(kind='fts-fault-block-start',id=name,detail='original options')]
        for position,hits,visited in ((1,1,1),(2,1,2),(3,0,2)):
            rows.extend([
                dict(kind='fts-fault-start',id=name+'.'+str(position),detail='memory 0 '+str(position)),
                dict(kind='fts-fault-stop',id=name+'.'+str(position),detail=f'{hits} {visited}'),
                dict(kind='assertion-end',id=name+'.'+str(position),status='passed')])
        return rows+[dict(kind='fts-fault-block-end',id=name,detail='0')]

    def test_every_original_block_occurrence_and_terminal_iteration_is_required(self):
        rows=self.block();name=rows[0]['id']
        self.assertEqual(fault_blocks(rows,[name]),1)
        self.assertEqual(fault_blocks(rows+rows,[name,name]),2)
        for changed,expected in ((rows[:-1],[name]),(rows[:7]+rows[-1:],[name]),
                                 (rows,[name,name]),(rows+rows,[name]),(rows[1:],[name]),
                                 (rows[:4]+rows[7:],[name])):
            with self.assertRaises(ValueError):fault_blocks(changed,expected)

    def test_stop_reachability_profiles_and_assertions_cannot_be_weakened(self):
        rows=self.block();name=rows[0]['id']
        for index,update in ((1,dict(detail='memory 0 2')),(4,dict(detail='memory 1 2')),
                             (1,dict(detail='ignored 0 1')),(1,dict(detail='memory 2 1')),
                             (2,dict(detail='0 1')),(2,dict(detail='1 0')),
                             (8,dict(detail='1 3')),(3,dict(status='failed')),
                             (3,dict(id='different.1')),(10,dict(detail='1'))):
            changed=copy.deepcopy(rows);changed[index].update(update)
            with self.assertRaises(ValueError):fault_blocks(changed,[name])
        with self.assertRaises(ValueError):fault_blocks(rows[:2]+rows[3:],[name])


class FtsSourceAccounting(unittest.TestCase):
    def test_optional_profile_cannot_hide_confirmed_basic_grammar_assertions(self):
        review = dict(path='test/fts3expr2.test', status='open',
                      requiredRetainedAssertions=[dict(id='generated', occurrence=1),
                                                  dict(id='generated', occurrence=2)])
        require_known_retained(review, [])
        with self.assertRaisesRegex(ValueError, 'cannot be excluded by profile'):
            require_known_retained(review | dict(status='excluded-profile'), [])
        completed = review | dict(status='reviewed')
        with self.assertRaisesRegex(ValueError, 'lost known retained assertions'):
            require_known_retained(completed, [dict(cases=review['requiredRetainedAssertions'][:1])])
        with self.assertRaisesRegex(ValueError, 'lost known retained assertions'):
            require_known_retained(completed, [dict(cases=[c | dict(disposition='excluded')
                for c in review['requiredRetainedAssertions']])])
        require_known_retained(completed, [dict(cases=review['requiredRetainedAssertions'])])

    def test_read_work_projection_retains_every_measurement_and_rejects_input_and_result_drift(self):
        inputs=(fts_contracts.STATE.parent/'fts5ah-read-inputs.tsv').read_text().splitlines()
        rows=[]
        for ordinal,line in enumerate(inputs):
            identity,call=line.split('\t');call=int(call)
            def emit(kind,detail):rows.append(dict(kind=kind,id=identity,detail=json.dumps(detail)))
            emit('sql-start',dict(call=call,connection='db',parameters=[],sql="SELECT t1 FROM t1 WHERE t1 MATCH '*reads'"))
            emit('typed-row',dict(call=call,columns=['t1'],row=[dict(Type='integer',Value='0' if ordinal%2==0 else '47')]))
            emit('sql-end',dict(call=call,tclCode=0,extended=0,error='',totalChanges=123))
        projected=fts_contracts.read_work_counters(rows)
        self.assertEqual(len(projected),510)
        self.assertEqual(projected[2],rows[2])
        for invalid in (rows[3:],rows+rows[:3],rows[:1]+rows[2:],rows[:-1]):
            with self.assertRaises(ValueError):fts_contracts.read_work_counters(invalid)
        for index,field,value in ((0,'sql','SELECT 1'),(0,'parameters',[1]),(0,'call',99),
                (0,'connection','other'),(1,'row',[dict(Type='integer',Value='1')]),
                (4,'row',[dict(Type='integer',Value='0')]),(4,'row',[dict(Type='real',Value='47')]),
                (4,'row',[dict(Type='integer',Value='x')]),(4,'columns',['wrong']),
                (2,'extended',267),(2,'tclCode',1),(2,'error','corrupt')):
            invalid=copy.deepcopy(rows);d=json.loads(invalid[index]['detail']);d[field]=value
            invalid[index]['detail']=json.dumps(d)
            with self.assertRaises(ValueError):fts_contracts.read_work_counters(invalid)

    def test_original_read_identity_mapping_only_removes_the_work_decoration(self):
        original='fts5ah-none-1.7.3.desc.(n=43 ret=999)';modern='fts5ah-none-1.7.3.desc.(ret=999)'
        assertion=dict(command='original threshold',expected='1')
        case=dict(id=modern,occurrence=1,originalId=original,originalExpected='1',modernExpected='1',
            commandSha256=hashlib.sha256(assertion['command'].encode()).hexdigest(),
            modernCommandSha256=hashlib.sha256(assertion['command'].encode()).hexdigest())
        owner=dict(path='ext/fts5/test/fts5ah.test',cases=[case],excluded=[],originalCount=1,retainedCount=1)
        population(owner,{(original,1):assertion},{(modern,1):assertion})
        for field,value in (('id',modern.replace('999','998')),('originalId',original.replace('.3.','.11.')),
                ('originalId',original.replace('desc','asc')),('originalId',original.replace('n=43','n=x'))):
            bad=copy.deepcopy(owner);bad['cases'][0][field]=value
            with self.assertRaises(ValueError):population(bad,{(original,1):assertion},{(modern,1):assertion})
        bad=copy.deepcopy(owner);bad['path']='other.test'
        with self.assertRaises(ValueError):population(bad,{(original,1):assertion},{(modern,1):assertion})

    def test_corrupt_pointer_projection_requires_all_exact_inputs_and_errors(self):
        def fixture(backend):
            rows=[]
            for n,first,native,puma in [(1210,10866,137438953474,137707388810),
                    (1220,10898,137438953750,137707388818),(1230,10930,137438954023,137707388810),
                    (1240,10962,137438954299,137707388816),(1250,10994,137438954574,137707388810)]:
                for suffix in (2,3):
                    identity=f'fts5corrupt2-3.2.{n}.{suffix}';call=first+suffix-2
                    message=f'fts5: corruption found reading blob {native if backend=="native" else puma} from table "x3"'
                    def emit(kind,detail):rows.append(dict(kind=kind,id=identity,detail=json.dumps(detail)))
                    sql=" INSERT INTO x3(x3) VALUES('integrity-check') " if suffix==2 else '\n        PRAGMA integrity_check(x3);\n      '
                    emit('sql-start',dict(call=call,connection='db',sql=sql,parameters=[]))
                    if suffix==2:emit('sql-end',dict(call=call,tclCode=1,extended=267,error=message))
                    else:emit('typed-row',dict(call=call,columns=['integrity_check'],row=[dict(Type='text-utf8',Value=message.encode().hex().upper())]))
                    emit('observation',dict(returnCode=0,value=('1 ' if suffix==2 else '')+'{'+message+'}'))
            return rows
        rows=fixture('puma')
        self.assertEqual(fts_contracts.corrupt2_diagnostics(rows,'puma'),fts_contracts.corrupt2_diagnostics(fixture('native'),'native'))
        for bad in (rows[3:],rows+rows[:3],rows[:1]+rows[2:]):
            with self.assertRaises(ValueError):fts_contracts.corrupt2_diagnostics(bad,'puma')
        for index,field,value in ((0,'sql','SELECT 1'),(0,'parameters',[1]),(0,'call',1),
                (1,'extended',19),(1,'error','database disk image is malformed'),(2,'value','1'),
                (4,'columns',['wrong']),(4,'row',[])):
            bad=copy.deepcopy(rows);detail=json.loads(bad[index]['detail']);detail[field]=value
            bad[index]['detail']=json.dumps(detail)
            with self.assertRaises(ValueError):fts_contracts.corrupt2_diagnostics(bad,'puma')

    def crash_only_events(self, backend):
        rows=[]
        ids=[1,10,*range(137438953473,137438953478)]+[137438953475]*7
        for ordinal,rowid in enumerate(ids):
            name=f'fts5corrupt7-1.2.{rowid}.3'
            docs=[123,124] if ordinal<7 else [124,123]
            command='\n'+''.join(f'    catchsql {{ DELETE FROM t1 WHERE rowid={row}; }}\n' for row in docs)+'    set {} {}\n  '
            assertion=json.dumps(dict(command=command,expected=''))
            rows.append(dict(kind='assertion-start',id=name,detail=assertion))
            for index,row in enumerate(docs):
                call=9+4*ordinal+index
                rows.append(dict(kind='sql-start',id=name,detail=json.dumps(dict(call=call,connection='db',parameters=[],sql=f' DELETE FROM t1 WHERE rowid={row}; '))))
                outcome=(0,'',0,1)
                if call in (17,18,22,25,30):
                    if backend=='puma':outcome=(1,'fts5: corruption in table "t1"',267,0)
                    elif call in (22,30):outcome=(1,f'fts5: corruption on page {2 if call==22 else 4}, segment 1, table "t1"',267,0)
                rows.append(dict(kind='sql-end',id=name,detail=json.dumps(dict(call=call,**dict(zip(('tclCode','error','extended','changes'),outcome)),totalChanges=100,lastInsertRowId=7))))
            rows.append(dict(kind='assertion-end',id=name,detail=assertion,status='passed'))
        return rows

    def test_crash_only_contract_keeps_full_population_and_exact_dual_outcomes(self):
        native=self.crash_only_events('native');managed=self.crash_only_events('puma')
        self.assertEqual(fts_contracts.corrupt7_crash_only(native,'native'),fts_contracts.corrupt7_crash_only(managed,'puma'))
        for changed in (managed[:-6],managed+managed[-6:],managed[1:],managed[:3]+managed[4:]):
            with self.assertRaises(ValueError):fts_contracts.corrupt7_crash_only(changed,'puma')
        for kind,field,value in [('assertion-start','command','catchsql {SELECT 1}'),
                                 ('assertion-start','expected','1'),('sql-start','sql','DELETE FROM other'),
                                 ('sql-start','parameters',[1]),('sql-end','extended',19),
                                 ('sql-end','changes',1),('sql-end','error','unexpected')]:
            bad=copy.deepcopy(managed)
            index=next(i for i,e in enumerate(bad) if e['kind']==kind and (kind=='assertion-start' or json.loads(e['detail'])['call']==17))
            d=json.loads(bad[index]['detail']);d[field]=value;bad[index]['detail']=json.dumps(d)
            with self.assertRaises(ValueError):fts_contracts.corrupt7_crash_only(bad,'puma')
        # Unasserted outcomes are the only fields normalized. Other counters,
        # other SQL results and typed rows cannot disappear under this contract.
        bad=copy.deepcopy(managed);d=json.loads(bad[2]['detail']);d['totalChanges']=101;bad[2]['detail']=json.dumps(d)
        self.assertNotEqual(fts_contracts.corrupt7_crash_only(bad,'puma'),fts_contracts.corrupt7_crash_only(native,'native'))
        bad=copy.deepcopy(managed);bad[2]['kind']='typed-row'
        with self.assertRaises(ValueError):fts_contracts.corrupt7_crash_only(bad,'puma')

    def test_random_rowids_require_all_six_insertions_and_exact_observations(self):
        rows=[]
        for variant in ('full','full-origintext','col','col-origintext','none','none-origintext'):
            for section in ('8','9'):
                name='fts5aa-'+variant+'-17.'+section
                sql=('\n  INSERT INTO uio DEFAULT VALUES;\n  SELECT min(rowid), max(rowid), count(*) FROM uio;\n'
                     if section=='8' else '\n  SELECT min(rowid), max(rowid), count(*) FROM uio WHERE rowid < 10;\n')
                values=['-9223372036854775808','9223372036854775807','259'] if section=='8' else ['-9223372036854775808','9','10']
                call=len(rows)+1
                for kind,value in [('sql-start',dict(call=call,connection='db',parameters=[],sqlHex=sql.encode().hex())),
                        ('typed-row',dict(call=call,columns=['min(rowid)','max(rowid)','count(*)'],row=[dict(Type='integer',Value=v) for v in values])),
                        ('sql-end',dict(call=call,connection='db',tclCode=0,extended=0,error='',changes=1,lastInsertRowId=1<<62))]:
                    rows.append(dict(kind=kind,id=name,detail=json.dumps(value)))
        converted=fts_contracts.random_rowids(rows)
        self.assertEqual(sum('${FTS_RANDOM_ROWID}' in e['detail'] for e in converted),12)
        for field,value in [('lastInsertRowId',0),('lastInsertRowId',256),('lastInsertRowId',(1<<62)+1),('changes',0),('extended',19)]:
            bad=copy.deepcopy(rows);d=json.loads(bad[2]['detail']);d[field]=value;bad[2]['detail']=json.dumps(d)
            with self.assertRaises(ValueError):fts_contracts.random_rowids(bad)
        with self.assertRaises(ValueError):fts_contracts.random_rowids(rows[:-3])
        bad=copy.deepcopy(rows);d=json.loads(bad[1]['detail']);d['row'][-1]['Value']='258';bad[1]['detail']=json.dumps(d)
        with self.assertRaises(ValueError):fts_contracts.random_rowids(bad)
        bad=copy.deepcopy(rows);d=json.loads(bad[5]['detail']);d['lastInsertRowId']=400;bad[5]['detail']=json.dumps(d)
        with self.assertRaises(ValueError):fts_contracts.random_rowids(bad)
        bad=copy.deepcopy(rows);d=json.loads(bad[0]['detail']);d['sqlHex']='00';bad[0]['detail']=json.dumps(d)
        with self.assertRaises(ValueError):fts_contracts.random_rowids(bad)

    def setUp(self):
        self.source = 'test/fts4content.test'
        self.review = dict(path=self.source, milestone='M19.7', status='open',
                           review='External-content and helper branches await complete qualification.', guards=[])

    def test_passing_registration_does_not_close_the_full_source(self):
        result = reconcile({self.source}, [self.review], {self.source: ['admission']})
        self.assertEqual(result[self.source]['status'], 'open')
        with self.assertRaisesRegex(ValueError, 'remain open'):
            reconcile({self.source}, [self.review], {self.source: ['admission']}, True)

    def test_removed_duplicate_or_new_source_cannot_disappear(self):
        for expected, reviews in [({self.source}, []), ({self.source}, [self.review] * 2),
                                  ({self.source, 'ext/fts5/test/fts5new.test'}, [self.review])]:
            with self.assertRaises(ValueError): reconcile(expected, reviews, {})

    def test_prefix_and_passing_goldens_do_not_qualify(self):
        review = self.review | dict(status='reviewed', remaining=[], owners=['admission'])
        for evidence in ({}, dict(complete=True, failed=0, assertions=10, receipt='passed.json'),
                         dict(complete=True, failed=0, qualified=True, assertions=10,
                              receipt='prefix.json', receiptSha256='hash', until='1.9')):
            with self.assertRaisesRegex(ValueError, 'Unqualified'):
                reconcile({self.source}, [review | dict(validation=evidence)], {self.source: ['admission']})

    def test_current_fts_work_cannot_be_relabelled_as_a_later_milestone(self):
        for field, value in [('milestone', 'M19.10'), ('status', 'later')]:
            with self.assertRaises(ValueError): reconcile({self.source}, [self.review | {field: value}], {})

    def test_legacy_shared_cache_exclusion_cannot_hide_other_features_or_retained_assertions(self):
        review=self.review | dict(status='excluded-profile',remaining=[],guardReviews=[],
            excludedFeatures=['shared-cache'],retainedAssertions=[])
        reconcile({self.source},[review],{})
        for changed in (dict(excludedFeatures=['fts4']),dict(excludedFeatures=[]),dict(retainedAssertions=['1.0'])):
            with self.assertRaises(ValueError):reconcile({self.source},[review|changed],{})

    def test_guards_include_disabled_and_enhanced_grammar_branches(self):
        text = '# ifcapable ignored\nifcapable !fts5 {return}\nif 0 {\nset sqlite_fts3_enable_parentheses 1\n}\n'
        found = guards(text)
        self.assertEqual([g['line'] for g in found], [2, 3, 4])
        review = self.review | dict(status='reviewed', guards=found, remaining=[])
        with self.assertRaisesRegex(ValueError, 'Unreviewed FTS guard'):
            reconcile({self.source}, [review], {})

    def test_source_discovery_keeps_all_families_and_nonprefix_regression(self):
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            for name in ('test/fts3.test', 'test/fts4new.test', 'ext/fts5/test/new.test'):
                path = root / name; path.parent.mkdir(parents=True, exist_ok=True); path.write_text('')
            self.assertEqual(candidates(root), {'test/fts3.test', 'test/fts4new.test',
                'ext/fts5/test/new.test', 'test/e_fts3.test', 'test/fts-9fd058691.test'})

    def test_platform_and_length_guards_cannot_hide_boundary_assertions(self):
        source='if {$tcl_platform(byteOrder)=="littleEndian"} {\n}\nif { $tcl_platform(wordSize)<8 } {\n}\nif { $SQLITE_MAX_LENGTH!=0x7FFFFFFF } {\n}\n'
        self.assertEqual([g['line'] for g in guards(source)],[1,3,5])

    def test_completed_review_must_match_actual_paired_population(self):
        validation = dict(assertions=2)
        owner = dict(cases=[{}, {}], executionReport='original.json',
                     executionReportSha256='report-hash', engineSha256='engine-hash')
        receipt = dict(admitted=True, qualified=[dict(path=self.source, assertions=2)],
                       sourceReport='original.json', sourceReportSha256='report-hash', engineSha256='engine-hash')
        backend = dict(complete=True, exitCode=0, passed=2, failed=0)
        execution = dict(completed=True, runs=[dict(path=self.source, backends=[
            backend | dict(backend='native'), backend | dict(backend='puma')])])
        qualified_original(self.source, validation, receipt, owner, execution)
        for replacement in (dict(qualified=[]), dict(admitted=False), dict(engineSha256='stale')):
            with self.assertRaises(ValueError):
                qualified_original(self.source, validation, receipt | replacement, owner, execution)
        for replacement in (dict(passed=1), dict(failed=1), dict(complete=False), dict(backend='native')):
            changed = copy.deepcopy(execution)
            changed['runs'][0]['backends'][1].update(replacement)
            with self.assertRaises(ValueError):
                qualified_original(self.source, validation, receipt, owner, changed)

    def test_every_shared_fts_port_can_be_reconstructed(self):
        from port_fts_schedules import SHARED_MODULE_PORTS, modern_source
        root = Path(__file__).resolve().parents[2] / 'vendor/sqlite/source'
        for name in SHARED_MODULE_PORTS:
            modern, note, excluded = modern_source(name, (root / 'test' / (name + '.test')).read_text())
            self.assertTrue(modern and note, name)


class FtsManualPopulations(unittest.TestCase):
    def test_current_interop_activation_preserves_all_34_original_occurrences(self):
        from port_fts_schedules import current_interop_source, patches
        import qualify_fts_schedules
        source='test/fts4merge3.test'
        text=(Path(__file__).resolve().parents[2]/'vendor/sqlite/source'/source).read_text()
        active=current_interop_source(text)
        self.assertEqual(text.count('\n'),active.count('\n'))
        identities=['fts4merge3-1.1 (this takes around 12 seconds)']+[f'fts4merge3-1.{i}' for i in range(2,6)]
        identities += [f'fts4merge3-1.6.{i}.{j}' for i in range(10) for j in (1,2)]
        identities += [f'fts4merge3-1.{i}' for i in range(7,16)]
        h=lambda s:hashlib.sha256(s.encode()).hexdigest()
        with tempfile.TemporaryDirectory() as folder:
            root=Path(folder);original=root/'vendor/sqlite/source'/source
            original.parent.mkdir(parents=True);original.write_text(text, newline="\n")
            guard=root/'guard';guard.mkdir();(guard/'fts4merge3.test').write_text(text, newline="\n")
            events=guard/'events.jsonl';events.write_text(json.dumps(dict(sequence=1,kind='complete',status='passed'))+'\n', newline='\n')
            owner=dict(sourceSha256=h(text),nativePatches=patches(text,active),nativeSourceSha256=h(active),
                originalCount=34,retainedCount=34,excluded=[],cases=[dict(id=id,occurrence=1) for id in identities],
                guardedOriginal=dict(events='guard/events.jsonl',eventsSha256=h(events.read_text()),assertions=0,profile='without-historical-binaries'))
            with patch.object(qualify_fts_schedules,'ROOT',root):
                self.assertEqual(original_source(owner,source),active)
                for change in (dict(cases=owner['cases'][:-1]),dict(nativePatches=[]),dict(originalCount=0),
                    dict(guardedOriginal=owner['guardedOriginal']|dict(profile='historical-versions-tested'))):
                    with self.assertRaises(ValueError):original_source(owner|change,source)

    def test_hidden_basic_branch_requires_empty_original_and_all_eight_occurrences(self):
        from port_fts_schedules import basic_icu_source, patches
        import qualify_fts_schedules
        source='test/fts3expr4.test'
        text=(Path(__file__).resolve().parents[2]/'vendor/sqlite/source'/source).read_text()
        active=basic_icu_source(text)
        h=lambda s:hashlib.sha256(s.encode()).hexdigest()
        with tempfile.TemporaryDirectory() as folder:
            root=Path(folder)
            original=root/'vendor/sqlite/source'/source
            original.parent.mkdir(parents=True);original.write_text(text, newline="\n")
            guard=root/'guard';guard.mkdir();(guard/'fts3expr4.test').write_text(text, newline="\n")
            events=guard/'events.jsonl'
            events.write_text(json.dumps(dict(sequence=1,kind='complete',status='passed'))+'\n', newline='\n')
            owner=dict(sourceSha256=h(text),nativePatches=patches(text,active),nativeSourceSha256=h(active),
                originalCount=8,retainedCount=8,excluded=[],
                cases=[dict(id='fts3expr4-'+s,occurrence=1) for s in ('3.1','3.3','3.4','3.5','3.6','3.7','3.8')]+
                      [dict(id='fts3expr4-3.8',occurrence=2)],
                guardedOriginal=dict(events='guard/events.jsonl',eventsSha256=h(events.read_text()),
                                     assertions=0,profile='default-without-ICU'))
            with patch.object(qualify_fts_schedules,'ROOT',root):
                self.assertEqual(original_source(owner,source),active)
                for change in (dict(cases=owner['cases'][:-1]),dict(nativeSourceSha256=h(text)),
                               dict(nativePatches=[]),dict(retainedCount=0)):
                    with self.assertRaises(ValueError):original_source(owner|change,source)
                (guard/'fts3expr4.test').write_text(active, newline="\n")
                with self.assertRaisesRegex(ValueError,'Unmodified guard evidence drift'):
                    original_source(owner,source)

    def test_retained_and_excluded_occurrences_partition_the_original(self):
        h=lambda s:hashlib.sha256(s.encode()).hexdigest()
        old={('one',1):dict(command='native',expected='yes'),('one',2):dict(command='private',expected='yes')}
        new={('one',1):dict(command='owned',expected='yes')}
        owner=dict(originalCount=2,retainedCount=1,cases=[dict(id='one',occurrence=1,
            commandSha256=h('native'),modernCommandSha256=h('owned'),originalExpected='yes',modernExpected='yes')],
            excluded=[dict(id='one',occurrence=2,reason='Private native ABI')])
        population(owner,old,new)
        for changed in (dict(originalCount=1),dict(retainedCount=2),dict(excluded=[]),dict(cases=owner['cases']*2)):
            with self.assertRaises(ValueError):population(owner|changed,old,new)
        with self.assertRaises(ValueError):population(owner,old,{})
        with self.assertRaises(ValueError):population(owner,old,{('one',1):dict(command='owned',expected='rebased')})

    def test_complete_wrapper_cannot_hide_a_source_error_or_failed_assertion(self):
        detail=json.dumps(dict(command='SELECT 1',expected='1',line=3))
        rows=[dict(kind='assertion-start',id='one',detail=detail,status=''),
              dict(kind='assertion-end',id='one',detail=detail,status='passed'),
              dict(kind='complete',id='',detail='',status='passed')]
        self.assertEqual(len(assertions(rows)),1)
        for changed in (rows[:-1], rows[:1]+rows[2:], [rows[0], rows[1]|dict(status='failed'),rows[2]],
                        rows[:2]+[dict(kind='source-error',id='',detail='late failure',status='')]+rows[2:]):
            with self.assertRaises(ValueError):assertions(changed)


class FtsPlanContracts(unittest.TestCase):
    def observe(self,plan,clauses):
        source='proc execsql {sql} {return {'+plan+'}}\n'+HELPER
        source+='\nm19_fts_plan {SELECT actual_plan} {'+' '.join('{'+x+'}' for x in clauses)+'}\n'
        return evaluate(source).strip()

    def test_constraint_and_sort_requirements_reject_unindexed_or_wrong_plans(self):
        self.assertEqual(self.observe('SCAN ft VIRTUAL TABLE INDEX 1:',PLANS['fts4min']['1.1.1']),'1 1')
        self.assertEqual(self.observe('SCAN ft VIRTUAL TABLE INDEX 0:DESC',PLANS['fts4min']['1.1.1']),'1 1')
        self.assertEqual(self.observe('SCAN ft VIRTUAL TABLE INDEX 0:',PLANS['fts4min']['1.1.1']),'0 1')
        clauses=PLANS['fts5plan']['1.3']
        self.assertEqual(self.observe('SCAN f1 VIRTUAL TABLE INDEX 0:1:12 USE TEMP B-TREE FOR ORDER BY',clauses),'1 1')
        self.assertEqual(self.observe('SCAN f1 VIRTUAL TABLE INDEX 0: USE TEMP B-TREE FOR ORDER BY',clauses),'0 1')
        self.assertEqual(self.observe('SCAN f1 VIRTUAL TABLE INDEX 0:1:12',clauses),'1 0')
        self.assertEqual(self.observe('SCAN f VIRTUAL TABLE INDEX 0:0:11',PLANS['fts5trigram']['6.1']),'0')
        self.assertEqual(self.observe('SCAN f VIRTUAL TABLE INDEX 0:0:10',PLANS['fts5trigram']['6.5']),'1 0')

    def test_plan_port_preserves_nested_sql_and_rejects_missing_assertions(self):
        root=Path(__file__).resolve().parents[2]/'vendor/sqlite/source'
        original=(root/'ext/fts5/test/fts5trigram.test').read_text()
        modern=port_plans('fts5trigram',original)
        self.assertEqual(modern.count('\n  m19_fts_plan {'),6)
        # A brace in the SQL literal must not truncate the replacement.
        source=original.replace('SELECT * FROM ci0 WHERE x LIKE ?',"SELECT * FROM ci0 WHERE x LIKE '%{abc}%'",1)
        self.assertIn("'%{abc}%'",port_plans('fts5trigram',source))
        with self.assertRaises(AssertionError):port_plans('fts5trigram',original.replace('do_eqp_test 6.1','do_eqp_test missing'))


class FtsCounterContracts(unittest.TestCase):
    def test_prefix_column_type_preserves_exact_source_and_other_bindings(self):
        source='ext/fts5/test/fts5prefix.test'
        identity='fts5prefix-3.3.0.1.a.highlight'
        expected=[dict(Name='$idx',Value=dict(Type='text-utf8',Value='30')),
                  dict(Name='$query',Value=dict(Type='text-utf8',Value='61203A2078612A'))]
        actual=[dict(Name='$idx',Value=dict(Type='integer',Value='0')),expected[1]]
        check=lambda a:fts_contracts.counter_bindings_match(source,identity,a,expected)
        self.assertTrue(check(actual))
        self.assertEqual(actual[0]['Value'],dict(Type='integer',Value='0'))
        for invalid in ([dict(Name='$idx',Value=dict(Type='integer',Value='1')),expected[1]],
                        [dict(Name='$idx',Value=dict(Type='real',Value='0')),expected[1]],
                        [actual[0],dict(Name='$query',Value=dict(Type='text-utf8',Value='wrong'))],
                        actual[::-1], actual[:1]):
            self.assertFalse(check(invalid))
        self.assertFalse(fts_contracts.counter_bindings_match('test/other.test',identity,actual,expected))
        self.assertFalse(fts_contracts.counter_bindings_match(source,identity.replace('highlight','rowid'),actual,expected))

    def test_corrupt2_keeps_every_query_and_requires_all_documents_on_success(self):
        source=(fts_contracts.ROOT/'vendor/sqlite/source/ext/fts5/test/fts5corrupt2.test').read_text()
        rows=[];call=0
        for section,marker,end,count,sql in (
            (2,'do_test 2.$i.3 {','} 1',22,"SELECT rowid FROM t1 WHERE t1 MATCH 'x*'"),
            (3,'do_test 3.$tn.$tn2.1 {','} {1}',3759,"SELECT rowid FROM x3 WHERE x3 MATCH 'x AND a'"),
            (4,'do_test 4.$tn.$tn2 {','} {1}',28,"\n        SELECT rowid FROM x4 WHERE x4 MATCH 'a' ORDER BY 1 DESC\n      "),
            (5,'do_test 5.$tn.$tn2 {','} {}',1102," INSERT INTO x5(x5) VALUES('integrity-check') ")):
            tail=source.split(marker,1)[1];indent='  ' if section==2 else '    '
            command=tail[:tail.index('\n'+indent+end)+len(indent)+1]
            for i in range(count):
                call+=1;id='fts5corrupt2-'+(f'2.{i}.3' if section==2 else f'3.1.{i}.1' if section==3 else f'{section}.1.{i}')
                assertion=json.dumps(dict(command=command,expected='' if section==5 else '1'))
                rows.extend([dict(kind='assertion-start',id=id,detail=assertion),
                    dict(kind='sql-start',id=id,detail=json.dumps(dict(call=call,connection='db',sql=sql,parameters=[]))),
                    dict(kind='sql-end',id=id,detail=json.dumps(dict(call=call,tclCode=1,extended=267,error='fts5: corruption found',changes=0))),
                    dict(kind='assertion-end',id=id,detail=assertion,status='passed')])
        run=fts_contracts.corrupt2_optional_results
        self.assertEqual(len(run(rows)),len(rows))
        for invalid in (rows[4:],rows+rows[-4:],rows[:2]+rows[3:]):
            with self.assertRaises(ValueError):run(invalid)
        for index,field,value in ((0,'command','catch {SELECT 1}'),(0,'expected','0'),
                (1,'parameters',[1]),(1,'sql','SELECT 1'),(2,'extended',7),(2,'error','out of memory')):
            bad=rows.copy();d=json.loads(bad[index]['detail']);d[field]=value;bad[index]=bad[index]|dict(detail=json.dumps(d))
            with self.assertRaises(ValueError):run(bad)
        success=dict(kind='sql-end',id=rows[2]['id'],detail=json.dumps(dict(call=1,tclCode=0,extended=0,error='',changes=0)))
        documents=[dict(kind='typed-row',id=rows[2]['id'],detail=json.dumps(dict(call=1,columns=['rowid'],row=[dict(Type='integer',Value=i)]))) for i in range(1,101)]
        self.assertEqual(len(run(rows[:2]+documents+[success]+rows[3:])),len(rows))
        with self.assertRaises(ValueError):run(rows[:2]+documents[:-1]+[success]+rows[3:])

    def test_discarded_corrupt_reads_keep_mutations_and_require_complete_safe_outcomes(self):
        rows=[]
        command="\n      catchsql { SELECT * FROM t2 WHERE t2 MATCH 'a*' }\n      set {} {}\n    "
        assertion=json.dumps(dict(command=command,expected=''))
        for i in range(3924):
            identity='fts3corrupt2-1.1.'+str(i)
            rows.extend([dict(kind='assertion-start',id=identity,detail=assertion),
                dict(kind='sql-start',id=identity,detail=json.dumps(dict(call=i,connection='db',parameters=[],sql=" SELECT * FROM t2 WHERE t2 MATCH 'a*' "))),
                dict(kind='typed-row',id=identity,detail=json.dumps(dict(call=i,row=['discarded']))),
                dict(kind='sql-end',id=identity,detail=json.dumps(dict(call=i,tclCode=1,extended=267,error='database disk image is malformed',changes=1,totalChanges=100))),
                dict(kind='assertion-end',id=identity,detail=assertion,status='passed')])
        run=lambda values:fts_contracts.discarded_corrupt_queries(values,'test/fts3corrupt2.test')
        result=run(rows);self.assertEqual(len(result),3924*4)
        self.assertEqual(json.loads(result[2]['detail'])['totalChanges'],100)
        for invalid in (rows[5:],rows+rows[:5],rows[:3]+rows[4:]):
            with self.assertRaises(ValueError):run(invalid)
        for index,field,value in ((0,'command','catch {SELECT 1}'),(0,'expected','1'),
                (1,'sql','SELECT 1'),(1,'parameters',[1]),(3,'extended',7),(3,'error','out of memory')):
            invalid=rows.copy();d=json.loads(invalid[index]['detail']);d[field]=value
            invalid[index]=invalid[index]|dict(detail=json.dumps(d))
            with self.assertRaises(ValueError):run(invalid)

    def test_unicode_flush_difference_requires_both_exact_original_calls(self):
        source = (fts_contracts.ROOT / 'vendor/sqlite/source/test/fts4unicode.test').read_text()
        rows = []
        for call, identity in ((35, '3.3'), (36, '3.4')):
            start = source.index('do_execsql_test '+identity+' {') + len('do_execsql_test '+identity+' {')
            sql = source[start:source.index('\n}', start)] + '\n'
            name = 'fts4unicode-'+identity
            rows += [dict(kind='sql-start', id=name, detail=json.dumps(dict(call=call, connection='db', sql=sql, parameters=[]))),
                     dict(kind='sql-end', id=name, detail=json.dumps(dict(call=call, connection='db', tclCode=0, error='', extended=0, changes=1, totalChanges=42, lastInsertRowId=65538)))]
        result = fts_contracts.unicode_commit_changes(rows, 'puma')
        self.assertEqual(json.loads(result[1]['detail'])['changes'], '${REVIEWED_FTS4_COMMIT_FLUSH_changes}')
        self.assertEqual(json.loads(result[1]['detail'])['totalChanges'], 42)
        for changed in (rows[:2], rows+rows[-2:], rows[1:]):
            with self.assertRaises(ValueError): fts_contracts.unicode_commit_changes(changed, 'puma')
        for index, key, value in ((0,'sql','COMMIT'),(0,'parameters',[1]),(0,'connection','other'),
                                  (1,'changes',2),(1,'extended',1),(1,'error','unexpected')):
            changed=copy.deepcopy(rows);d=json.loads(changed[index]['detail']);d[key]=value;changed[index]['detail']=json.dumps(d)
            with self.assertRaises(ValueError): fts_contracts.unicode_commit_changes(changed, 'puma')

    def test_source_partition_keeps_exact_hash_and_population(self):
        with tempfile.TemporaryDirectory() as temp:
            root=Path(temp);directory=root/'fts-counter-contracts';directory.mkdir()
            calls=[dict(call=1, id='case')]
            raw=(json.dumps(calls[0])+'\n').encode()
            (directory/'fts.jsonl').write_bytes(raw)
            profile=dict(callsFile='fts-counter-contracts/fts.jsonl',callsSha256=hashlib.sha256(raw).hexdigest(),callCount=1)
            with patch.object(fts_contracts,'STATE',root/'index.json'):
                self.assertEqual(fts_contracts.read_calls(profile),calls)
                for field,value in [('callsFile','../fts.jsonl'),('callsSha256','00'),('callCount',2)]:
                    with self.assertRaises(ValueError):fts_contracts.read_calls(profile|{field:value})

    def test_exact_counters_bind_to_source_sql_parameters_and_owner(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            source = root / 'vendor/sqlite/source/test/fts.test'
            source.parent.mkdir(parents=True)
            source.write_text('original source')
            start = dict(call=2, connection='db', sql='INSERT INTO f VALUES($x)', parameters=[dict(name='$x', type='text', value='abc')])
            end = dict(call=2, connection='db', changes=1, totalChanges=7, lastInsertRowId=5, tclCode=0, error='', extended=0)
            events = [dict(kind='sql-start', id='one', detail=json.dumps(start)), dict(kind='sql-end', id='one', detail=json.dumps(end))]
            review = dict(sourceSha256=hashlib.sha256(source.read_bytes()).hexdigest(), reason='Known batched stat write',
                calls=[dict(id='one', **start, values=dict(totalChanges=dict(native=8, puma=7)))])
            state = root / 'review.json'
            state.write_text(json.dumps(dict(sources={'test/fts.test': review})))
            with patch.object(fts_contracts, 'ROOT', root), patch.object(fts_contracts, 'STATE', state):
                run = lambda events: fts_contracts.apply(events, 'test/fts.test', 'puma')
                normalized = json.loads(run(events)[1]['detail'])
                self.assertEqual(normalized['totalChanges'], '${REVIEWED_FTS_totalChanges}')
                for key in end.keys() - {'totalChanges'}:
                    self.assertEqual(normalized[key], end[key])
                for index, field, bad in [(0, 'sql', 'SELECT 1'), (0, 'parameters', []), (0, 'connection', 'other'),
                                          (1, 'totalChanges', 8)]:
                    changed = copy.deepcopy(events)
                    value = json.loads(changed[index]['detail']); value[field] = bad
                    changed[index]['detail'] = json.dumps(value)
                    with self.assertRaises(ValueError): run(changed)
                changed = copy.deepcopy(events); changed[1]['id'] = 'other'
                with self.assertRaises(ValueError): run(changed)
                with self.assertRaises(ValueError): run(events[:1])
                with self.assertRaises(ValueError): run(events + events[1:])
                review['calls'][0]['values']['changes']=dict(native=2,puma=1)
                state.write_text(json.dumps(dict(sources={'test/fts.test':review})))
                with self.assertRaises(ValueError):run(events)
                source.write_text('changed source')
                with self.assertRaises(ValueError): run(events)




class FtsCorruptionCases(unittest.TestCase):
    def test_exact_corruption_outcomes_and_all_original_calls_are_required(self):
        import fts_corruption_cases as c
        directory=c.FILE.parent/'fts-corruption-controls'
        for fixture in json.loads((directory/'manifest.json').read_text()):
            with self.subTest(source=fixture['source'],backend=fixture['backend']):
                raw=(directory/fixture['file']).read_bytes()
                self.assertEqual(hashlib.sha256(raw).hexdigest(),fixture['sha256'])
                rows=[json.loads(line) for line in raw.splitlines()]
                source,backend=fixture['source'],fixture['backend']
                def check(e):return c.observed(c.apply(e,source,backend),source,backend)
                self.assertTrue(check(rows))
                for invalid in (rows[1:],rows[:-1],rows+rows):
                    with self.assertRaises(ValueError):check(invalid)
                for kind,field,value in [('sql-start','sql','SELECT 1'),('sql-start','connection','other'),
                        ('sql-start','parameters',[dict(Type='integer',Value='1')]),
                        ('sql-end','extended',999),('sql-end','error','unrelated error'),
                        ('sql-end','tclCode',99),('observation','value','wrong result')]:
                    index=next(i for i,e in enumerate(rows) if e['kind']==kind)
                    invalid=copy.deepcopy(rows);d=json.loads(invalid[index]['detail']);d[field]=value;invalid[index]['detail']=json.dumps(d)
                    with self.assertRaises(ValueError,msg=field):check(invalid)
                # Every exact native or managed partial row remains required.
                for index,e in enumerate(rows):
                    if e['kind']=='typed-row':
                        invalid=copy.deepcopy(rows);d=json.loads(invalid[index]['detail']);d['row'][0]['Value']='unexpected';invalid[index]['detail']=json.dumps(d)
                        with self.assertRaises(ValueError):check(invalid)
                        break
                # A source-owned successful COMMIT cannot survive removing its
                # preceding rejected REPLACE and mutation owner.
                if source.endswith('fts5corrupt5.test'):
                    invalid=[e for e in rows if e['id']!='fts5corrupt5-10.2']
                    with self.assertRaises(ValueError):check(invalid)

    def test_original_history_snapshot_provenance_and_population(self):
        import fts_corruption_cases as c
        c.validate_reader_images()
        original=json.loads((c.FILE.parent/'fts-native-images/fts5corrupt3.json').read_text())
        for field,value in [('originalAssertions',2020),('sourceSha256','0'*64),('captureEventsSha256','0'*64),
                ('captureSourceSha256','0'*64),('fixtures',original['fixtures'][:-1])]:
            invalid=copy.deepcopy(original);invalid[field]=value
            with self.assertRaises(ValueError,msg=field):c.validate_reader_images(invalid)
        for field,value in [('bytes',1),('sha256','0'*64),('md5','0'*32),('file','other.db'),('phase','other')]:
            invalid=copy.deepcopy(original);invalid['fixtures'][0][field]=value
            with self.assertRaises(ValueError,msg=field):c.validate_reader_images(invalid)

    def test_native_random_blob_inputs_preserve_bytes_lengths_and_capture(self):
        import fts_corruption_cases as c
        c.validate_blob_inputs()
        original=json.loads((c.FILE.parent/'fts-native-images/fts5corrupt3-31.1.json').read_text())
        for field,value in [('originalAssertions',2020),('rows',81),('lengths',[2829]*82),
                ('sourceSha256','0'*64),('captureSourceSha256','0'*64),('captureEventsSha256','0'*64),
                ('captureImageSha256','0'*64),('phase','other'),('file','other.blob'),('bytes',1),
                ('sha256','0'*64),('md5','0'*32)]:
            invalid=copy.deepcopy(original);invalid[field]=value
            with self.assertRaises(ValueError,msg=field):c.validate_blob_inputs(invalid)


class FtsNativePointer(unittest.TestCase):
    def test_pointer_requires_original_lookup_provenance_and_registration(self):
        from fts_native_contracts import tokenizer_pointer
        file = fts_contracts.ROOT/'tests/PumaDB.SqliteParityTests/UpstreamM19/fts3atoken2-native-pointer-control.jsonl'
        rows = [json.loads(line) for line in file.read_text().splitlines()]
        result = tokenizer_pointer(rows)
        self.assertEqual(sum(isinstance(e['detail'], str) and '${NATIVE_FTS3_SIMPLE_POINTER}' in e['detail'] for e in result), 2)
        for before, after in zip(rows, result):
            if before['id'] != 'fts3atoken2-1.4.1' or before['kind'] not in ('assertion-start','assertion-end'):
                self.assertEqual(before, after)
        def find(kind, call):
            return next(i for i,e in enumerate(rows) if e['kind']==kind and json.loads(e['detail'])['call']==call)
        first, blob, quote = find('sql-start',5), find('typed-row',6), find('typed-row',13)
        for invalid in ([e for i,e in enumerate(rows) if i!=first], [e for i,e in enumerate(rows) if i!=quote], rows+[rows[first]]):
            with self.assertRaises(ValueError):tokenizer_pointer(invalid)
        for index,field,value in [(first,'sql','SELECT 1'),(first,'sqlHex','00'),(first,'parameters',[]),
                (blob,'row',[dict(Type='blob',Value='0000000000000000')]),
                (quote,'row',[dict(Type='text-utf8',Value="X'0000000000000000'".encode().hex())]),
                (find('sql-start',15),'sql','SELECT 1'),(find('sql-end',15),'extended',1)]:
            invalid=copy.deepcopy(rows);d=json.loads(invalid[index]['detail']);d[field]=value;invalid[index]['detail']=json.dumps(d)
            with self.assertRaises(ValueError,msg=field):tokenizer_pointer(invalid)


if __name__ == '__main__':
    unittest.main()
