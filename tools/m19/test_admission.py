#!/usr/bin/env python3
"""Negative controls for M19's coverage and differential evidence gate."""
import copy
import hashlib
import json
import unittest

from admission import reconcile, error_number, validate_selection, normalized, FIXTURE_ADAPTATIONS, imposter_root_inputs, original_row_orders, sort4_runtime_prelude


def event(kind, detail, name="one", status=""):
    return dict(kind=kind, id=name, detail=json.dumps(detail), status=status)


def fixture():
    assertion = dict(command="execsql {SELECT 1}", expected="1", line=20)
    return [event("assertion-start", assertion),
            event("sql-start", dict(call=2, connection="db", sql="SELECT 1")),
            event("typed-row", dict(call=2, columns=["v"], row=[dict(Type="integer", Value="1")])),
            event("sql-end", dict(call=2, connection="db", tclCode=0, error="", extended=0,
                                  changes=0, totalChanges=1, lastInsertRowId=1)),
            event("observation", dict(returnCode=0, value="1")),
            event("assertion-end", assertion, status="passed"),
            event("complete", 0, "", "passed")]


class AdmissionContracts(unittest.TestCase):
    def test_mixed_fts_lock_geometry_is_scoped_to_its_interoperability_fixture(self):
        detail = 'Mixed FTS writers use matching production lock and reserved-page offsets; the independent native original keeps the tester.tcl geometry'
        adaptation = dict(kind='adaptation', id='', detail=detail, status='')
        rows = [adaptation] + fixture()
        self.assertEqual(len(reconcile(rows, rows, source='test/fts4merge3.test')), 1)
        with self.assertRaises(ValueError):
            reconcile(rows, rows, source='test/other.test')
        with self.assertRaises(ValueError):
            reconcile([dict(adaptation, detail=detail+' changed')] + fixture(), rows,
                      source='test/fts4merge3.test')

    def test_windows_owned_roots_preserve_relative_paths_and_nonmatching_bytes(self):
        root = r'C:\owned\native'
        for prefix, separator in ((root, '\\'), (root.replace('\\', '/'), '/'),
                                  (root.replace('\\', '\\\\'), '\\\\')):
            value = prefix + separator + 'test.db'
            self.assertEqual(normalized(value, root), '${FIXTURE}/test.db')
            self.assertEqual(normalized(dict(Type='text-utf8', Value=value.encode().hex()), root)['Value'],
                             b'${FIXTURE}/test.db'.hex().upper())
            outside = prefix + '-other' + separator + 'test.db'
            self.assertEqual(normalized(outside, root), outside)
        raw = root.encode() + b'\\invalid\xff\x00'
        cell = normalized(dict(Type='text-utf8', Value=raw.hex()), root)
        self.assertEqual(bytes.fromhex(cell['Value']), b'${FIXTURE}/invalid\xff\x00')
        self.assertNotEqual(normalized(root + r'\a.db', root), normalized(root + r'\b.db', root))

    def test_savepoint_policy_mapping_checks_raw_sql_before_normalizing_it(self):
        rule = dict(normalizations=['savepoint6-wal-durability'], ids=['one'], reason='Reviewed original setup only')
        def schedule(policy):
            sql = f' PRAGMA synchronous = {policy} '
            return [event('sql-start', dict(call=1,connection='db',sql=sql,
                        sqlHex=sql.encode().hex().upper(),parameters=[]), ''),
                    event('sql-end', dict(call=1,connection='db',tclCode=0,error='',extended=0,
                        changes=0,totalChanges=0,lastInsertRowId=0), '')] + fixture()
        native, managed = schedule('off'), schedule('normal')
        self.assertEqual(len(reconcile(native,managed,[rule],source='test/savepoint6.test')),1)
        for change in ({'sqlHex':'53454C4543542031'}, {'parameters':[1]}, {'connection':'other'},
                       {'sql':' PRAGMA synchronous = OFF '}, {'sql':' PRAGMA synchronous = normal; DROP TABLE t1; '}):
            bad=copy.deepcopy(managed);detail=json.loads(bad[0]['detail']);detail.update(change)
            bad[0]['detail']=json.dumps(detail)
            with self.assertRaises(ValueError):
                reconcile(native,bad,[rule],source='test/savepoint6.test')
        with self.assertRaises(ValueError):
            reconcile(native,managed,[rule],source='test/other.test')

    def test_sort4_build_and_clock_guard_preserves_complete_branch(self):
        cases=[dict(id=n) for n in ['sort4-init001','sort4-init002','sort4-1']+['sort4-2.'+str(i) for i in range(2,9)]]
        rule=dict(normalizations=['sort4-runtime-prelude'])
        def fixture(extra='COMPILER=clang',start=1790000000):
            trace=[]
            for call,sql,values in [(1,'PRAGMA compile_options',[extra,'MAX_WORKER_THREADS=8']),
                                    (2,"SELECT strftime('%s')",[str(start)]),
                                    (3,"SELECT strftime('%s')",[str(start+10)])]:
                trace.append(('sql-start','',dict(call=call,connection='db',sql=sql,parameters=[])))
                for value in values:
                    trace.append(('typed-row','',dict(call=call,columns=['compile_options' if call==1 else "strftime('%s')"],
                        row=[dict(Type='text-utf8',Value=value.encode().hex())])))
                trace.append(('sql-end','',dict(call=call,tclCode=0)))
            return trace
        check=lambda trace,source='test/sort4.test':sort4_runtime_prelude(trace,cases,[rule],source)
        self.assertEqual(check(fixture()),check(fixture('PUMADB_MANAGED',1791000000)))
        with self.assertRaises(ValueError):check(fixture(),'test/other.test')
        for mutate in [lambda t:t[0][2].update(sql='PRAGMA other'),
                       lambda t:t[0][2].update(parameters=[1]),
                       lambda t:t[1][2]['row'][0].update(Value='MAX_WORKER_THREADS=0'.encode().hex()),
                       lambda t:t[2][2]['row'][0].update(Type='integer'),
                       lambda t:t[5][2]['row'][0].update(Value='0'.encode().hex()),
                       lambda t:t[8][2]['row'][0].update(Value='1780000000'.encode().hex())]:
            bad=fixture();mutate(bad)
            with self.assertRaises(ValueError):check(bad)
        cases.pop()
        with self.assertRaises(ValueError):check(fixture())

    def test_sort4_retains_ten_repeats_both_sequences_and_complete_payload_shapes(self):
        name='sort4-2.2';command='original ten-repeat loop'
        rule=dict(ids=[name],normalizations=['sort4-random-payloads'],commandSha256={name:hashlib.sha256(command.encode()).hexdigest()})
        cases=[dict(id=name,line=174,command=command,expected='')]
        def trace(byte='00'):
            result=[]
            for call in range(1,11):
                result.append(('sql-start',name,dict(call=call,connection='db',parameters=[],
                    sql='SELECT a, c0,c3,c4, b FROM t1 WHERE rowid<=1000 ORDER BY a;\nSELECT a FROM t1 WHERE rowid<=1000 ORDER BY a LIMIT 100')))
                for i in range(100):
                    integer=dict(Type='integer',Value=str(i))
                    result.append(('typed-row',name,dict(call=call,columns=['a','c0','c3','c4','b'],
                        row=[dict(integer)]+[dict(Type='blob',Value=byte*n) for n in [4,32,64]]+[dict(integer)])))
                result.extend(('typed-row',name,dict(call=call,columns=['a'],row=[dict(Type='integer',Value=str(i))])) for i in range(100))
            return result
        def check(t,source='test/sort4.test'):return original_row_orders(t,cases,[rule],source)
        original=trace();self.assertEqual(check(copy.deepcopy(original)),check(trace('FF')))
        for mutate in [lambda t:t.pop(),lambda t:t.__delitem__(slice(0,201)),
                       lambda t:t[1][2]['row'][1].update(Value='00'),lambda t:t[1][2]['row'][-1].update(Value='7'),
                       lambda t:t[101][2]['row'][0].update(Value='7'),lambda t:t[0][2].update(sql='SELECT 1'),
                       lambda t:t[1][2]['row'][0].update(Type='real'),lambda t:t[1][2].update(columns=['wrong'])]:
            bad=copy.deepcopy(original);mutate(bad)
            with self.assertRaises(ValueError):check(bad)
        with self.assertRaises(ValueError):check(original,'test/other.test')

    def test_checksummed_sort_keeps_all_payloads_order_and_configuration_identity(self):
        ids=['sort3-1.1','sort3-1.2'];command='original checksum loop';setup='original 256-row population'
        rule=dict(ids=ids,normalizations=['checksummed-random-sort-rows'],commandSha256=hashlib.sha256(command.encode()).hexdigest(),
                  setupSqlSha256=hashlib.sha256(setup.encode()).hexdigest())
        cases=[dict(id=n,line=56,command=command,expected='') for n in ids]
        def trace(seed=0):
            rows=[]
            for i in range(256):
                data=bytes(4996)+(i+seed).to_bytes(4,'big');a,b=1,2
                for at in range(0,len(data),2):
                    x,y=data[at:at+2];a=((b<<3)+(x if x<128 else x-256))&0x7fffffff;b=((a<<3)+(y if y<128 else y-256))&0x7fffffff
                value=f'{a} {b}';rows.append((value,data.hex().upper()))
            rows.sort();result=[('sql-start','sort3-1.0',dict(call=1,connection='db',sql=setup,parameters=[]))]
            for call,name in enumerate(ids,2):
                result.append(('sql-start',name,dict(call=call,connection='db',sql=' SELECT * FROM t11 ORDER BY b ',parameters=[])))
                result.extend(('typed-row',name,dict(call=call,columns=['a','b'],row=[dict(Type='blob',Value=blob),
                    dict(Type='text-utf8',Value=value.encode().hex().upper())])) for value,blob in rows)
            return result
        def check(t,source='test/sort3.test'):return original_row_orders(t,cases,[rule],source)
        original=trace()
        self.assertEqual(check(copy.deepcopy(original)),check(trace(1024)))
        for mutate in [lambda t:t.pop(),lambda t:t[2][2]['row'][0].update(Value='00'),
                       lambda t:t[2][2]['row'][1].update(Value='30'),lambda t:t[2][2].update(columns=['a','wrong']),
                       lambda t:t[1][2].update(sql='SELECT 1'),lambda t:t[0][2].update(sql='different setup'),
                       lambda t:t.__setitem__(slice(2,4),list(reversed(t[2:4]))),
                       lambda t:t[259][2]['row'][0].update(Value='FF'*10+t[259][2]['row'][0]['Value'][20:])]:
            bad=copy.deepcopy(original);mutate(bad)
            with self.assertRaises(ValueError):check(bad)
        with self.assertRaises(ValueError):check(original,'test/other.test')

    def test_original_random_permutations_preserve_full_population_and_entropy(self):
        name='where2-2.4';command='original complete setup and three random queries'
        sql=['original setup']+['SELECT * FROM x1, x2 WHERE x=1 ORDER BY random()']*3
        rule=dict(ids=[name],normalizations=['random-row-permutations'],commandSha256=hashlib.sha256(command.encode()).hexdigest(),
                  sqlCallsSha256=[hashlib.sha256(s.encode()).hexdigest() for s in sql])
        cases=[dict(id=name,command=command,expected='1')]
        def trace(reverse=False):
            result=[]
            for call,text in enumerate(sql,1):
                result.append(('sql-start',name,dict(call=call,connection='db',sql=text,parameters=[])))
                if call>1:
                    values=list(range(1,51));offset=(call-2)*7+(3 if reverse else 0)
                    values=values[offset:]+values[:offset]
                    for value in values:
                        result.append(('typed-row',name,dict(call=call,columns=['a','b','x'],
                            row=[dict(Type='integer',Value=str(n)) for n in (value,1,1)])))
            return result
        def check(rows,source='test/where2.test'):
            return original_row_orders(rows,cases,[rule],source)
        self.assertEqual(check(trace()),check(trace(True)))
        with self.assertRaises(ValueError):check(trace(),'test/other.test')
        with self.assertRaises(ValueError):check(trace()[:-1])
        for key,value in [('columns',['a','b','changed']),('row',[dict(Type='integer',Value='1')]*3),('call',9)]:
            bad=trace();bad[3][2][key]=value
            with self.subTest(key=key),self.assertRaises(ValueError):check(bad)
        bad=trace();bad[1][2]['parameters']=[dict(Name='$a',Value=1)]
        with self.assertRaises(ValueError):check(bad)
        bad=trace();first=[d['row'] for k,n,d in bad if k=='typed-row' and d['call']==2]
        for row,cells in zip([d for k,n,d in bad if k=='typed-row' and d['call']==3],first):row['row']=cells
        with self.assertRaises(ValueError):check(bad)

    def test_original_integer_sort_helper_preserves_duplicates_types_and_sql(self):
        name='where7-2.2.1';sql='\n SELECT a FROM t2 WHERE b=2 OR c=3\n'
        cases=[dict(id=name,command='\n count_steps_sort {'+sql+'}\n',expected='1 2 2 scan 0 sort 0')]
        rule=dict(ids=[name],normalizations=['helper-sorted-select-rows'])
        def trace(values):
            return [('sql-start',name,dict(call=1,connection='db',sql=sql,parameters=[]))]+[
                ('typed-row',name,dict(call=1,columns=['a'],row=[dict(Type='integer',Value=str(n))])) for n in values]
        def check(rows,source='test/where7.test'):
            return original_row_orders(rows,cases,[rule],source)
        self.assertEqual(check(trace([2,1,2])),check(trace([2,2,1])))
        for values in [[1,2],[1,2,3],[1,1,2]]:
            with self.subTest(values=values),self.assertRaises(ValueError):check(trace(values))
        with self.assertRaises(ValueError):check(trace([1,2,2]),'test/other.test')
        bad=trace([1,2,2]);bad[1][2]['row'][0]['Type']='real'
        with self.assertRaises(ValueError):check(bad)
        bad=trace([1,2,2]);bad[0][2]['sql']+=' ORDER BY a'
        with self.assertRaises(ValueError):check(bad)
        cases[0]['expected']=' scan 0 sort 0'
        self.assertEqual(check(trace([])),trace([]))
        with self.assertRaises(ValueError):check(trace([1]))

    def test_original_random_blob_sort_keeps_population_order_and_duplicates(self):
        name='orderby1-8.3';command='\n  db eval { SELECT * FROM t1 ORDER BY a, b } { incr res $a }\n  set res\n'
        setup='INSERT INTO t1 SELECT i%2,randomblob(500) FROM cnt'
        rule=dict(ids=[name],normalizations=['random-blob-sorted-rows'],commandSha256=hashlib.sha256(command.encode()).hexdigest(),
                  setupSqlSha256=hashlib.sha256(setup.encode()).hexdigest())
        cases=[dict(id=name,command=command,expected='5000')]
        def trace(seed=0):
            return [('sql-start','orderby1-8.2',dict(call=1,connection='db',sql=setup,parameters=[])),
                    ('sql-start',name,dict(call=2,connection='db',sql=' SELECT * FROM t1 ORDER BY a, b ',parameters=[]))]+[
                ('typed-row',name,dict(call=2,columns=['a','b'],row=[dict(Type='integer',Value=str(i//5000)),
                    dict(Type='blob',Value=(i+seed).to_bytes(4,'big').hex().upper()+'00'*496)])) for i in range(10000)]
        def check(rows,source='test/orderby1.test'):
            return original_row_orders(rows,cases,[rule],source)
        self.assertEqual(check(trace()),check(trace(20000)))
        with self.assertRaises(ValueError):check(trace()[:-1])
        with self.assertRaises(ValueError):check(trace(),'test/other.test')
        for mutate in [lambda t:t[0][2].update(sql='SELECT 1'),
                       lambda t:t[1][2].update(parameters=[dict(Name='$n',Value=10000)]),
                       lambda t:t[2][2].update(columns=['a','different']),
                       lambda t:t[2][2]['row'][0].update(Value='1'),
                       lambda t:t[2][2]['row'][1].update(Type='text'),
                       lambda t:t[2][2]['row'][1].update(Value='00'),
                       lambda t:t[2][2]['row'][1].update(Value='FF'*500)]:
            bad=trace();mutate(bad)
            with self.assertRaises(ValueError):check(bad)
        duplicate=trace();duplicate[3][2]['row'][1]['Value']=duplicate[2][2]['row'][1]['Value']
        self.assertNotEqual(check(duplicate),check(trace()),'Duplicate multiplicity must survive normalization')

    def test_non_sql_schema_finalize_requires_exact_legacy_body_and_owner(self):
        name='schema-1.2';source='test/schema.test'
        command='\n  sqlite3_finalize $::STMT\n'
        body=dict(command=command,expected='SQLITE_SCHEMA',line=51)
        native=[event('assertion-start',body,name),event('observation',dict(returnCode=0,value='SQLITE_SCHEMA'),name),
                event('assertion-end',body,name,'passed'),event('complete',0,'','passed')]
        managed=[native[0],event('assertion-end',body,name,'excluded'),native[-1]]
        digest=lambda s:hashlib.sha256(s.encode()).hexdigest()
        review=dict(id=name,occurrence=1,line=51,reason='Modern API equivalent owns the complete statement lifetime',
                    commandSha256=digest(command),expectedSha256=digest('SQLITE_SCHEMA'),executeBody=True,sqlCallsSha256=[],
                    nonSqlBody='schema-legacy-finalize',manualOwner='tests/PumaDB.SqliteParityTests/Cases/M19SchemaReprepareTests.cs')
        self.assertEqual(reconcile(native,managed,exclusions=[review],source=source)[0]['disposition'],'excluded')
        for bad in [review|dict(nonSqlBody='other'),review|dict(manualOwner=''),review|dict(executeBody=False),
                    {k:v for k,v in review.items() if k!='nonSqlBody'},review|dict(sqlCallsSha256=[digest('SELECT 1')])]:
            with self.assertRaises(ValueError):reconcile(native,managed,exclusions=[bad],source=source)
        with self.assertRaises(ValueError):reconcile(native,managed,exclusions=[review],source='test/other.test')
        changed=copy.deepcopy(native);replacement=command.replace('finalize','reset')
        for e in changed:
            if e['kind'] in ('assertion-start','assertion-end'):
                d=json.loads(e['detail']);d['command']=replacement;e['detail']=json.dumps(d)
        with self.assertRaises(ValueError):reconcile(changed,managed,exclusions=[review|dict(commandSha256=digest(replacement))],source=source)

    def test_imposter_roots_require_all_exact_queries_and_consumers(self):
        ids=['expridx1-1.0.2','expridx1-2.1','expridx1-3.1','expridx1-4.1']
        fixtures={name:dict(rootSql="SELECT rootpage FROM sqlite_schema WHERE name='i1'",
                            createSql='CREATE TABLE x1(b,r,PRIMARY KEY(b,r)) WITHOUT ROWID') for name in ids}
        rule=dict(ids=ids,normalizations=['imposter-root-inputs'],fixtures=fixtures)
        cases=[dict(id=name) for name in ids]
        def rows(root):
            result=[]
            for i,name in enumerate(ids):
                call=i*2+1
                result.extend([('sql-start','',dict(call=call,connection='db',sql=fixtures[name]['rootSql'],parameters=[])),
                    ('typed-row','',dict(call=call,columns=['rootpage'],row=[dict(Type='integer',Value=str(root+i))])),
                    ('sql-end','',dict(call=call,tclCode=0,extended=0,error='')),
                    ('sql-start',name,dict(call=call+1,connection='db',sql=fixtures[name]['createSql'],parameters=[]))])
            return result
        def check(trace,source='test/expridx1.test'):
            return imposter_root_inputs(trace,cases,[rule],source)
        self.assertEqual(check(rows(2)),check(rows(200)))
        with self.assertRaises(ValueError):check(rows(2),source='test/other.test')
        with self.assertRaises(ValueError):check(rows(2)[:-4])
        for at,key,value in [(0,'sql','SELECT rootpage FROM sqlite_schema'),(0,'parameters',[1]),
            (1,'row',[dict(Type='integer',Value='0')]),(1,'row',[dict(Type='text',Value='2')]),
            (1,'columns',['different']),(1,'call',9),(2,'tclCode',1),(3,'sql','different CREATE')]:
            bad=rows(2);bad[at][2][key]=value
            with self.subTest(at=at,key=key),self.assertRaises(ValueError):check(bad)

    def test_random_rowids_require_all_iterations_values_counters_and_exhaustion(self):
        ids = ['rowid-12.2'] + ['rowid-12.3.' + str(i) for i in range(1, 100)] + ['rowid-12.4']
        digest = lambda value: hashlib.sha256(value.encode()).hexdigest()
        rule = dict(ids=ids, normalizations=['random-rowid-invariant'], reason='Original collision-loop invariants',
                    commandSha256={}, sqlCallsSha256={})

        def rows(first):
            result = []
            call = 0
            for i, name in enumerate(ids):
                expected = r'/\d+ b 9223372036854775807 a/' if i == 0 else str(i) if i < 100 else '1 {database or disk is full}'
                body = dict(command='original ' + name, expected=expected, line=i + 1)
                rule['commandSha256'][name] = digest(body['command'])
                queries = ['initial INSERT;SELECT x,y ORDER BY x'] if i == 0 else ['prime WAL', 'INSERT;SELECT count']
                rule['sqlCallsSha256'][name] = [digest(sql) for sql in queries]
                result.append(event('assertion-start', body, name))
                for j, sql in enumerate(queries):
                    call += 1
                    result.append(event('sql-start', dict(call=call, connection='db', sql=sql, parameters=[]), name))
                    prime = i > 0 and j == 0
                    failed = i == 100 and not prime
                    value = first + i
                    if i == 0:
                        for cells in [[dict(Type='integer', Value=str(value)), dict(Type='text-utf8', Value='62')],
                                      [dict(Type='integer', Value=str((1 << 63) - 1)), dict(Type='text-utf8', Value='61')]]:
                            result.append(event('typed-row', dict(call=call, columns=['x', 'y'], row=cells), name))
                    elif not prime and not failed:
                        result.append(event('typed-row', dict(call=call, columns=['count(*)'], row=[dict(Type='integer', Value=str(i))]), name))
                    result.append(event('sql-end', dict(call=call, connection='db', tclCode=int(failed),
                        error='database or disk is full' if failed else '', extended=13 if failed else 0,
                        changes=0 if failed else 1, totalChanges=3*i + (0 if prime or failed else 1),
                        lastInsertRowId=1 if prime or failed else value), name))
                observation = str(first) + ' b 9223372036854775807 a' if i == 0 else expected
                result.extend([event('observation', dict(returnCode=0, value=observation), name),
                               event('assertion-end', body, name, 'passed')])
            return result + [event('complete', 0, '', 'passed')]

        native, managed = rows(1000), rows(2000)
        def check(actual, rules=None, source='test/rowid.test'):
            return reconcile(native, actual, [rule] if rules is None else rules, source=source)
        self.assertEqual(len(check(managed)), 101)
        with self.assertRaises(ValueError): check(managed, [])
        with self.assertRaises(ValueError): check(managed, source='test/other.test')
        with self.assertRaises(ValueError): check(managed, [rule | dict(ids=ids[:-1])])
        for name, kind, occurrence, key, value in [
            (ids[0], 'typed-row', 0, 'row', [dict(Type='real', Value='2000'), dict(Type='text-utf8', Value='62')]),
            (ids[0], 'typed-row', 1, 'columns', ['other', 'y']),
            (ids[0], 'observation', 0, 'value', '999 b 9223372036854775807 a'),
            (ids[1], 'sql-start', 1, 'sql', 'different insert'),
            (ids[1], 'sql-start', 1, 'parameters', [dict(Name='?1', Value=dict(Type='integer', Value='1'))]),
            (ids[1], 'sql-end', 0, 'lastInsertRowId', 2),
            (ids[1], 'sql-end', 1, 'lastInsertRowId', 2000),
            (ids[1], 'sql-end', 1, 'lastInsertRowId', (1 << 62) + 1),
            (ids[1], 'sql-end', 1, 'lastInsertRowId', 0),
            (ids[1], 'sql-end', 1, 'lastInsertRowId', 2),
            (ids[1], 'typed-row', 0, 'row', [dict(Type='integer', Value='0')]),
            (ids[50], 'sql-end', 1, 'changes', 0),
            (ids[50], 'sql-end', 1, 'totalChanges', 150),
            (ids[99], 'observation', 0, 'value', '98'),
            (ids[100], 'sql-end', 1, 'extended', 1),
            (ids[100], 'sql-end', 1, 'changes', 1),
            (ids[100], 'sql-end', 1, 'lastInsertRowId', 2099),
            (ids[100], 'observation', 0, 'value', '0 {}')]:
            bad = copy.deepcopy(managed)
            target = [e for e in bad if e['kind'] == kind and e['id'] == name][occurrence]
            detail = json.loads(target['detail']); detail[key] = value; target['detail'] = json.dumps(detail)
            with self.subTest(name=name, kind=kind, key=key, value=value), self.assertRaises(ValueError): check(bad)
        with self.assertRaises(ValueError): check([e for e in managed if e['id'] != ids[50]])

    def test_window_sort_counts_require_both_original_graphs_inputs_and_results(self):
        name='window1-23.2';sql='EXPLAIN QUERY PLAN SELECT sum(c) OVER(ORDER BY a) FROM t5'
        digest=lambda value:hashlib.sha256(value.encode()).hexdigest()
        helper='proc do_ordercount_test {tn sql nOrderBy} {\n  set plan [execsql "EXPLAIN QUERY PLAN $sql"]\n  uplevel [list do_test $tn [list regexp -all ORDER $plan] $nOrderBy]\n}\n'
        def rows(graph):
            body=dict(command='regexp -all ORDER {'+graph+'}',expected='1',line=992)
            return [event('sql-start',dict(call=1,connection='db',sql=sql,parameters=[]),''),
                    event('sql-end',dict(call=1,connection='db',tclCode=0,error='',extended=0,changes=0,totalChanges=0,lastInsertRowId=0),''),
                    event('assertion-start',body,name),event('observation',dict(returnCode=0,value='1'),name),
                    event('assertion-end',body,name,'passed'),event('complete',0,'','passed')]
        native=rows('3 0 0 {SCAN t5} 4 0 0 {USE TEMP B-TREE FOR ORDER BY}')
        managed=rows('1 0 0 {SCAN t5} 2 0 0 {USE TEMP B-TREE FOR ORDER BY} 3 0 0 {WINDOW PARTITION}')
        rule=dict(ids=[name],normalizations=['equivalent-order-count'],reason='Original window helper invariant',
                  testedSqlSha256=digest(sql),helperSha256=digest(helper),
                  backendCommandSha256={b:digest(json.loads(r[2]['detail'])['command']) for b,r in [('native',native),('puma',managed)]})
        def check(a,b,r=rule,source='test/window1.test'):return reconcile(a,b,[r],source=source)
        self.assertEqual(len(check(native,managed)),1)
        with self.assertRaises(ValueError):reconcile(native,managed)
        with self.assertRaises(ValueError):check(native,managed,source='test/other.test')
        for index,key,value in [(0,'sql','EXPLAIN QUERY PLAN SELECT 2'),(0,'connection','db2'),(0,'parameters',[1]),
                                (1,'error','failed'),(1,'changes',1),(2,'command','regexp -all ORDER {}'),(2,'line',993),
                                (2,'expected','2'),(3,'value','2'),(3,'returnCode',1)]:
            bad=copy.deepcopy(managed);detail=json.loads(bad[index]['detail']);detail[key]=value;bad[index]['detail']=json.dumps(detail)
            with self.assertRaises(ValueError):check(native,bad)
        for key in ['testedSqlSha256','helperSha256']:
            with self.assertRaises(ValueError):check(native,managed,rule|{key:digest('changed')})
        with self.assertRaises(ValueError):check(native,managed,rule|dict(backendCommandSha256={}))
        with self.assertRaises(ValueError):check(native,managed[2:])

    def test_opcode_equality_retains_both_lists_and_exact_original_inputs(self):
        name='selectB-1.2.transform';sql='explain SELECT * FROM (SELECT 1)';reference='explain SELECT 1'
        digest=lambda value:hashlib.sha256(value.encode()).hexdigest()
        rule=dict(ids=[name],normalizations=['equivalent-opcode-sequence'],reason='Original helper equality',
                  testedSqlSha256=digest(sql),referenceSqlSha256=digest(reference))
        def rows(program):
            result=[]
            for call,query in [(1,sql),(2,reference)]:
                result += [event('sql-start',dict(call=call,connection='db',sql=query,parameters=[]),''),
                           event('sql-end',dict(call=call,connection='db',tclCode=0,error='',extended=0,
                                               changes=0,totalChanges=0,lastInsertRowId=0),'')]
            body=dict(command='\n    set ::vdbe1\n  ',expected=program,line=29)
            return result+[event('assertion-start',body,name),event('observation',dict(returnCode=0,value=program),name),
                           event('assertion-end',body,name,'passed'),event('complete',0,'','passed')]
        native=rows('Init Integer ResultRow Halt Goto');managed=rows('Init InitCoroutine Yield Halt')
        def check(a,b,r=rule,source='test/selectB.test'):return reconcile(a,b,[r],source=source)
        self.assertNotEqual(check(native,managed)[0]['backendExpectedSha256']['native'],
                            check(native,managed)[0]['backendExpectedSha256']['puma'])
        with self.assertRaises(ValueError):reconcile(native,managed)
        with self.assertRaises(ValueError):check(native,managed,source='test/other.test')
        for index,key,value in [(0,'sql','explain SELECT 2'),(2,'sql','explain SELECT 2'),
                                (0,'parameters',[dict(Name='p',Value=1)]),(2,'connection','db2'),
                                (1,'tclCode',1),(3,'error','failed'),(3,'changes',1),
                                (4,'command','set x'),(4,'line',30),(4,'expected','Init Halt'),
                                (5,'value','Init Halt'),(5,'returnCode',1)]:
            bad=copy.deepcopy(managed);detail=json.loads(bad[index]['detail']);detail[key]=value;bad[index]['detail']=json.dumps(detail)
            with self.assertRaises(ValueError):check(native,bad)
        for bad in [managed[2:],managed[:1]+managed[2:]]:
            with self.assertRaises(ValueError):check(native,bad)
        for key in ['testedSqlSha256','referenceSqlSha256']:
            with self.assertRaises(ValueError):check(native,managed,rule|{key:digest('changed')})

    def test_non_sql_alter_reopen_requires_exact_body_and_real_helper_receipts(self):
        name='alter2-6.1';source='test/alter2.test'
        command='\n  db close\n  set_file_format 2\n  sqlite3 db test.db\n  get_file_format\n'
        body=dict(command=command,expected='2',line=312)
        native=[event('assertion-start',body,name),event('observation',dict(returnCode=0,value='2'),name),
                event('assertion-end',body,name,'passed'),event('complete',0,'','passed')]
        helpers=[
            'alter2 raw legacy format writes retain modern format 4 and increment the actual schema cookie; original SQL and short-record/default/callback goldens remain unchanged',
            'alter2 header reads inspect actual checkpointed WAL bytes; native original format goldens are retained and legacy-only boundaries have separate modern owners']
        managed=[native[0]]+[dict(kind='adaptation',id=name,detail=h,status='') for h in helpers]+[event('assertion-end',body,name,'excluded'),native[-1]]
        digest=lambda s:hashlib.sha256(s.encode()).hexdigest()
        review=dict(id=name,occurrence=1,line=312,reason='Reviewed modern reopen with real file/schema operations',
                    commandSha256=digest(command),expectedSha256=digest('2'),executeBody=True,sqlCallsSha256=[],
                    nonSqlBody='alter2-modern-header-reopen',manualOwner='tests/PumaDB.SqliteParityTests/Cases/M19AlterFormatBoundaryTests.cs')
        self.assertEqual(reconcile(native,managed,exclusions=[review],source=source)[0]['disposition'],'excluded')
        for bad in [review|dict(nonSqlBody='other'),review|dict(manualOwner=''),review|dict(executeBody=False),
                    {k:v for k,v in review.items() if k!='nonSqlBody'},review|dict(sqlCallsSha256=[digest('SELECT 1')])]:
            with self.assertRaises(ValueError):reconcile(native,managed,exclusions=[bad],source=source)
        for bad in [managed[:1]+managed[2:],managed[:2]+managed[3:],managed[:2]+[managed[1]]+managed[2:]]:
            with self.assertRaises(ValueError):reconcile(native,bad,exclusions=[review],source=source)
        with self.assertRaises(ValueError):reconcile(native,managed,exclusions=[review],source='test/other.test')

    def test_legacy_name_reset_requires_exact_pure_sql_anchors_and_observations(self):
        sql='\n  PRAGMA short_column_names=ON;\n  PRAGMA full_column_names=OFF;\n'
        digest=lambda value:hashlib.sha256(value.encode()).hexdigest()
        left=fixture()[:-1];right=fixture()
        for rows,name in [(left,'select1-6.9.16'),(right,'select1-6.10')]:
            for row in rows:
                if row['id']:row['id']=name
                if rows is right and row['kind'] in ('sql-start','sql-end','typed-row'):
                    detail=json.loads(row['detail']);detail['call']=4;row['detail']=json.dumps(detail)
        begin=event('sql-start',dict(call=3,connection='db',sql=sql,sqlHex=sql.encode().hex(),parameters=[]),'')
        end=event('sql-end',dict(call=3,connection='db',tclCode=0,error='',extended=0,
                               changes=0,totalChanges=1,lastInsertRowId=1),'')
        native=left+[begin,end]+right;managed=copy.deepcopy(native)
        detail=json.loads(managed[len(left)]['detail']);detail['sql']='';detail['sqlHex']='';managed[len(left)]['detail']=json.dumps(detail)
        rule=dict(ids=['select1-6.9.16','select1-6.10'],normalizations=['legacy-default-name-reset'],
                  reason='Reviewed default-name reset only',sql=sql,sqlSha256=digest(sql),manualOwner='M19Equivalent[select1]')
        def check(a,b,r=rule,source='test/select1.test'):return reconcile(a,b,[r],source=source)
        self.assertEqual(len(check(native,managed)),2)
        for bad in [rule|dict(manualOwner=''),rule|dict(sqlSha256=digest(sql+' ')),
                    rule|dict(sql=sql+'DELETE FROM t;',sqlSha256=digest(sql+'DELETE FROM t;')),
                    rule|dict(ids=['select1-6.9.15','select1-6.10'])]:
            with self.assertRaises(ValueError):check(native,managed,bad)
        with self.assertRaises(ValueError):check(native,managed,source='test/other.test')
        for index,key,value in [(len(left),'sql','SELECT 1'),(len(left),'connection','other'),
                                (len(left),'sqlHex','53454C4543542031'),
                                (len(left),'parameters',[dict(Name='p',Value=1)]),
                                (len(left)+1,'tclCode',1),(len(left)+1,'totalChanges',2),
                                (len(left)+1,'changes',1),(len(left)+1,'lastInsertRowId',2)]:
            bad=copy.deepcopy(managed);detail=json.loads(bad[index]['detail']);detail[key]=value;bad[index]['detail']=json.dumps(detail)
            with self.assertRaises(ValueError):check(native,bad)
        for bad in [managed[:len(left)]+managed[len(left)+2:],
                    managed[:len(left)+1]+[event('typed-row',dict(call=3,columns=['v'],row=[dict(Type='integer',Value='1')]),'')]+managed[len(left)+1:],
                    managed[:len(left)+2]+managed[len(left):len(left)+2]+managed[len(left)+2:]]:
            with self.assertRaises(ValueError):check(native,bad)

    def test_legacy_count_reset_rejects_other_sources_sql_observations_and_counters(self):
        sql='PRAGMA count_changes=off;'
        digest=lambda value:hashlib.sha256(value.encode()).hexdigest()
        left=fixture()[:-1];right=fixture()
        for rows,name in [(left,'insert2-1.3.2'),(right,'insert2-1.4')]:
            for row in rows:
                if row['id']:row['id']=name
                if rows is right and row['kind'] in ('sql-start','sql-end','typed-row'):
                    detail=json.loads(row['detail']);detail['call']=4;row['detail']=json.dumps(detail)
        begin=event('sql-start',dict(call=3,connection='db',sql=sql,parameters=[]),'')
        end=event('sql-end',dict(call=3,connection='db',tclCode=0,error='',extended=0,
                               changes=0,totalChanges=1,lastInsertRowId=1),'')
        native=left+[begin,end]+right;managed=copy.deepcopy(native)
        detail=json.loads(managed[len(left)]['detail']);detail['sql']='';managed[len(left)]['detail']=json.dumps(detail)
        rule=dict(ids=['insert2-1.3.2','insert2-1.4'],normalizations=['legacy-count-reset'],
                  reason='Exact reviewed legacy default reset',sql=sql,sqlSha256=digest(sql),manualOwner='M19Equivalent[insert2]')
        def check(a,b,r=rule,source='test/insert2.test'):return reconcile(a,b,[r],source=source)
        self.assertEqual(len(check(native,managed)),2)
        for bad in [rule|dict(manualOwner=''),rule|dict(sqlSha256=digest(sql+' ')),
                    rule|dict(sql=sql+'DELETE FROM t;',sqlSha256=digest(sql+'DELETE FROM t;')),
                    rule|dict(ids=['insert2-1.3.1','insert2-1.4'])]:
            with self.assertRaises(ValueError):check(native,managed,bad)
        with self.assertRaises(ValueError):check(native,managed,source='test/update.test')
        for index,key,value in [(len(left),'sql','SELECT 1'),(len(left),'connection','other'),
                                (len(left),'parameters',[dict(Name='p',Value=1)]),
                                (len(left)+1,'tclCode',1),(len(left)+1,'error','unexpected'),
                                (len(left)+1,'totalChanges',2),(len(left)+1,'changes',1),(len(left)+1,'lastInsertRowId',2)]:
            bad=copy.deepcopy(managed);detail=json.loads(bad[index]['detail']);detail[key]=value;bad[index]['detail']=json.dumps(detail)
            with self.assertRaises(ValueError):check(native,bad)
        for bad in [managed[:len(left)]+managed[len(left)+2:],
                    managed[:len(left)+1]+[event('typed-row',dict(call=3,columns=['v'],row=[dict(Type='integer',Value='1')]),'')]+managed[len(left)+1:],
                    managed[:len(left)+2]+managed[len(left):len(left)+2]+managed[len(left)+2:]]:
            with self.assertRaises(ValueError):check(native,bad)

    def test_stateful_fixture_replacement_requires_both_exact_sql_traces_and_an_owner(self):
        native=fixture();managed=copy.deepcopy(native);del managed[4];managed[-2]['status']='excluded'
        body=json.loads(native[0]['detail']);digest=lambda s:hashlib.sha256(s.encode()).hexdigest()
        detail=json.loads(managed[1]['detail']);detail['sql']='SELECT 1 FROM (VALUES(0))';managed[1]['detail']=json.dumps(detail)
        calls=dict(native=[digest('SELECT 1')],puma=[digest(detail['sql'])])
        rule=dict(id='one',occurrence=1,line=20,reason='Reviewed stateful fixture with original/retained native and managed owners',
                  commandSha256=digest(body['command']),expectedSha256=digest(body['expected']),executeBody=True,
                  sqlCallsSha256=calls['native'],backendSqlCallsSha256=calls,manualOwner='M19Equivalent[one]')
        self.assertEqual(reconcile(native,managed,exclusions=[rule])[0]['disposition'],'excluded')
        for bad in [rule|dict(executeBody=False),rule|dict(manualOwner=''),rule|dict(sqlCallsSha256=[]),
                    rule|dict(backendSqlCallsSha256=dict(native=calls['native'],puma=[])),
                    rule|dict(backendSqlCallsSha256=dict(native=calls['native'],puma=['not-a-hash']))]:
            with self.assertRaises(ValueError):reconcile(native,managed,exclusions=[bad])
        for bad in [native,managed[:1]+managed[2:],managed[:2]+[managed[1]]+managed[2:]]:
            with self.assertRaises(ValueError):reconcile(native,bad,exclusions=[rule])
        # A replacement cannot hide a changed state observed after the case.
        follow=event('sql-start',dict(call=3,connection='db',sql='SELECT changes()'),name='')
        finish=event('sql-end',dict(call=3,connection='db',tclCode=0,error='',extended=0,changes=0,totalChanges=1,lastInsertRowId=1),name='')
        original=native[:-1]+[follow,finish,native[-1]]
        adapted=managed[:-1]+[follow,finish,managed[-1]]
        self.assertEqual(len(reconcile(original,adapted,exclusions=[rule])),1)
        bad=copy.deepcopy(adapted);detail=json.loads(bad[-2]['detail']);detail['totalChanges']=2;bad[-2]['detail']=json.dumps(detail)
        with self.assertRaises(ValueError):reconcile(original,bad,exclusions=[rule])

    def test_native_vmstep_equivalent_preserves_both_bodies_and_the_original_bound(self):
        digest=lambda value:hashlib.sha256(value.encode()).hexdigest()
        def command(steps):return f'if {{{steps}<+1000}} {{\n      error "got {steps}, expected more than 1000"\n    }}'
        def events(steps,backend):
            body=dict(command=command(steps),expected='',line=42)
            return [event('assertion-start',body),*([event('observation',dict(returnCode=0,value=''))] if backend=='native' else []),
                    event('assertion-end',body,status='passed' if backend=='native' else 'excluded'),event('complete',0,'','passed')]
        native,managed=events(3007,'native'),events(6,'puma')
        rule=dict(id='one',occurrence=1,line=42,reason='Native VM-step count; actual-work equivalent',
                  commandSha256=digest(command(3007)),expectedSha256=digest(''),nativeVmStepLimit='+1000',
                  backendCommandSha256=dict(native=digest(command(3007)),puma=digest(command(6))),manualOwner='M19Equivalent[one]')
        result=reconcile(native,managed,exclusions=[rule])
        self.assertEqual(result[0]['disposition'],'excluded')
        self.assertEqual(result[0]['backendCommandSha256'],rule['backendCommandSha256'])
        for bad in [rule|dict(nativeVmStepLimit='1000'),rule|dict(nativeVmStepLimit='+1001'),rule|dict(executeBody=True),
                    rule|dict(manualOwner=''),rule|dict(backendCommandSha256={}),rule|dict(commandSha256=digest(command(6)))]:
            with self.assertRaises(ValueError):reconcile(native,managed,exclusions=[bad])
        for bad in [events(7,'puma'),events(6,'native'),managed[:1]+[event('observation',dict(returnCode=0,value=''))]+managed[1:]]:
            with self.assertRaises(ValueError):reconcile(native,bad,exclusions=[rule])
        bad=copy.deepcopy(managed)
        for index in [0,1]:
            body=json.loads(bad[index]['detail']);body['command']=body['command'].replace('got 6','got 7');bad[index]['detail']=json.dumps(body)
        altered=rule|dict(backendCommandSha256=rule['backendCommandSha256']|dict(puma=digest(json.loads(bad[0]['detail'])['command'])))
        with self.assertRaises(ValueError):reconcile(native,bad,exclusions=[altered])

    def test_sorted_setup_requires_adjacent_reviewed_sql_and_original_helper(self):
        base = fixture()
        body = dict(command=' lsort -integer $result ', expected='1 2', line=124)
        sql = 'SELECT d FROM t2 WHERE (a,b,c)<(2,2,2)'
        native = [copy.deepcopy(e) for e in base[1:4]]
        for e in native:
            e['id'] = ''
        start = json.loads(native[0]['detail']); start.update(sql=sql, parameters=[])
        native[0]['detail'] = json.dumps(start)
        row = json.loads(native[1]['detail']); row['columns'] = ['d']
        native[1]['detail'] = json.dumps(row)
        second = copy.deepcopy(native[1]); row['row'][0]['Value'] = '2'
        second['detail'] = json.dumps(row); native.insert(2, second)
        native.extend([event('assertion-start', body), event('observation', dict(returnCode=0, value='1 2')),
                       event('assertion-end', body, status='passed'), base[-1]])
        managed = copy.deepcopy(native); managed[1], managed[2] = managed[2], managed[1]
        rule = dict(ids=['one'], normalizations=['sorted-setup-select-rows'], reason='Original integer lsort',
                    line=124, columns=['d'], sqlSha256={'one': hashlib.sha256(sql.encode()).hexdigest()})
        self.assertEqual(len(reconcile(native, managed, [rule])), 1)
        with self.assertRaises(ValueError): reconcile(native, managed)
        for index, key, value in [(0, 'parameters', [dict(Name='x', Value=1)]), (0, 'sql', sql+' LIMIT 1'),
                                   (0, 'call', 9), (1, 'columns', ['x']),
                                   (1, 'row', [dict(Type='integer', Value='1')]),
                                   (1, 'row', [dict(Type='real', Value='4000000000000000')]),
                                   (3, 'totalChanges', 2), (3, 'extended', 1),
                                   (4, 'command', 'set result'), (4, 'line', 125)]:
            bad = copy.deepcopy(managed); detail = json.loads(bad[index]['detail']); detail[key] = value
            bad[index]['detail'] = json.dumps(detail)
            with self.assertRaises(ValueError): reconcile(native, bad, [rule])
        for bad in [managed[:1]+managed[2:], managed[:2]+[managed[1]]+managed[2:],
                    managed[:4]+[event('observation', dict(returnCode=0, value=''), '')]+managed[4:]]:
            with self.assertRaises(ValueError): reconcile(native, bad, [rule])
        for bad in [rule | dict(ids=['one','missing']), rule | dict(sqlSha256={}), rule | dict(columns=['x'])]:
            with self.assertRaises(ValueError): reconcile(native, managed, [bad])

    def test_excluded_opcode_body_error_is_exact_and_keeps_every_sql_call(self):
        native=fixture();managed=copy.deepcopy(native);del managed[4];managed[-2]['status']='excluded'
        body=json.loads(native[0]['detail']);digest=lambda s:hashlib.sha256(s.encode()).hexdigest()
        message='can\'t read "A(NotExists)": no such element in array'
        rule=dict(id='one',occurrence=1,line=20,reason='Missing native opcode array has a managed work owner',
                  commandSha256=digest(body['command']),expectedSha256=digest(body['expected']),
                  executeBody=True,sqlCallsSha256=[digest('SELECT 1')],executeBodyError=message)
        error=dict(kind='adaptation',id='one',detail='Reviewed excluded body error: '+message,status='')
        managed.insert(4,error)
        self.assertEqual(reconcile(native,managed,exclusions=[rule])[0]['disposition'],'excluded')
        for events in [managed[:4]+managed[5:],managed[:4]+[error]+managed[4:],
                       managed[:4]+[error|dict(detail='Reviewed excluded body error: different')]+managed[5:],
                       [managed[0],*managed[4:]]]:
            with self.assertRaises(ValueError):reconcile(native,events,exclusions=[rule])
        with self.assertRaises(ValueError):reconcile(native,managed,exclusions=[rule|dict(executeBody=False)])
        with self.assertRaises(ValueError):reconcile(native,managed,exclusions=[rule|dict(executeBodyError='')])

    def test_architecture_exclusion_keeps_the_original_executed_sql(self):
        native=fixture();managed=copy.deepcopy(native);del managed[4];managed[-2]['status']='excluded'
        body=json.loads(native[0]['detail']);digest=lambda s:hashlib.sha256(s.encode()).hexdigest()
        rule=dict(id='one',occurrence=1,line=20,reason='Native representation with a separate real-work owner',
                  commandSha256=digest(body['command']),expectedSha256=digest(body['expected']),
                  executeBody=True,sqlCallsSha256=[digest('SELECT 1')])
        self.assertEqual(reconcile(native,managed,exclusions=[rule])[0]['disposition'],'excluded')
        for changed in ['SELECT 2','EXPLAIN SELECT 1']:
            bad=copy.deepcopy(managed);d=json.loads(bad[1]['detail']);d['sql']=changed;bad[1]['detail']=json.dumps(d)
            with self.assertRaises(ValueError):reconcile(native,bad,exclusions=[rule])
        with self.assertRaises(ValueError):reconcile(native,[managed[0],*managed[-2:]],exclusions=[rule])
        with self.assertRaises(ValueError):reconcile(native,managed,exclusions=[rule|dict(sqlCallsSha256=[])])

    def test_database_content_equality_keeps_both_hashes_and_rejects_drift(self):
        def rows(digest):
            result=fixture();body=json.loads(result[0]['detail']);body.update(command='set x '+digest,expected=digest)
            result[0]['detail']=result[5]['detail']=json.dumps(body)
            result[4]['detail']=json.dumps(dict(returnCode=0,value=digest))
            return result
        native=rows('0123456789abcdef'*2);managed=rows('fedcba9876543210'*2)
        rule=[dict(ids=['one'],normalizations=['equal-database-content'],line=20,reason='Original within-engine content equality')]
        result=reconcile(native,managed,rule)
        self.assertNotEqual(result[0]['backendCommandSha256']['native'],result[0]['backendCommandSha256']['puma'])
        self.assertNotEqual(result[0]['backendExpectedSha256']['native'],result[0]['backendExpectedSha256']['puma'])
        for index,key,value in [(0,'line',21),(0,'command','set x 1'),(4,'value','different'),(4,'returnCode',1),(3,'totalChanges',2)]:
            bad=copy.deepcopy(managed);d=json.loads(bad[index]['detail']);d[key]=value;bad[index]['detail']=json.dumps(d)
            with self.assertRaises(ValueError):reconcile(native,bad,rule)
        bad=copy.deepcopy(managed);d=json.loads(bad[2]['detail']);d['row'][0]['Value']='2';bad[2]['detail']=json.dumps(d)
        with self.assertRaises(ValueError):reconcile(native,bad,rule)
        for digest in ['ok','0'*31,'G'*32]:
            with self.assertRaises(ValueError):reconcile(native,rows(digest),rule)
        bad=copy.deepcopy(managed);bad[-2]['status']='failed'
        with self.assertRaises(ValueError):reconcile(native,bad,rule)

    def test_integrity_invariant_requires_reviewed_diagnostics_and_all_side_effects(self):
        command='string equal ok [execsql {PRAGMA integrity_check}]'
        def rows(diagnostics):
            result=fixture();body=json.loads(result[0]['detail']);body.update(command=command,expected='0')
            result[0]['detail']=result[5]['detail']=json.dumps(body)
            d=json.loads(result[1]['detail']);d['sql']='PRAGMA integrity_check';result[1]['detail']=json.dumps(d)
            result[4]['detail']=json.dumps(dict(returnCode=0,value='0'))
            result[2:3]=[event('typed-row',dict(call=2,columns=['integrity_check'],row=[dict(Type='text-utf8',Value=v.encode().hex().upper())])) for v in diagnostics]
            return result
        native_messages=['non-unique entry in index idx','row 2 missing from index idx']
        managed_messages=['idx: Index keys are not strictly ordered.']
        rules=[dict(ids=['one'],normalizations=['integrity-error-invariant'],reason='Original corruption detection',
                    index='idx',commandSha256=hashlib.sha256(command.encode()).hexdigest(),
                    diagnostics=dict(native=native_messages,puma=managed_messages))]
        native=rows(native_messages);managed=rows(managed_messages)
        self.assertEqual(len(reconcile(native,managed,rules)),1)
        for messages in [[],['ok'],['other: Index keys are not strictly ordered.'],managed_messages*2,['idx: unknown error']]:
            with self.assertRaises(ValueError):reconcile(native,rows(messages),rules)
        with self.assertRaises(ValueError):reconcile(rows(native_messages[:1]),managed,rules)
        for index,key,value in [(1,'sql','PRAGMA quick_check'),(1,'parameters',[{}]),(2,'columns',['other']),
                                (3,'changes',99),(4,'value','1')]:
            bad=copy.deepcopy(managed);d=json.loads(bad[index]['detail']);d[key]=value;bad[index]['detail']=json.dumps(d)
            with self.assertRaises(ValueError):reconcile(native,bad,rules)
        bad=copy.deepcopy(managed);bad[-2]['status']='failed'
        with self.assertRaises(ValueError):reconcile(native,bad,rules)
        with self.assertRaises(ValueError):reconcile(native,managed,[rules[0]|dict(commandSha256='changed')])

    def test_random_order_requires_full_typed_population_order_and_duplicate_pattern(self):
        def rows(values):
            result=fixture();body=json.loads(result[0]['detail']);body['command']='original random-order assertion'
            result[0]['detail']=result[5]['detail']=json.dumps(body)
            detail=json.loads(result[1]['detail']);detail['sql']='SELECT random() AS y FROM t ORDER BY random()';result[1]['detail']=json.dumps(detail)
            result[2:3]=[event('typed-row',dict(call=2,columns=['y'],row=[dict(Type='integer',Value=str(v))])) for v in values]
            return result
        rule=[dict(ids=['one'],normalizations=['random-order-invariant'],reason='Original volatile ordering relation',
                   commandSha256=hashlib.sha256(b'original random-order assertion').hexdigest(),
                   sqlSha256=hashlib.sha256(b'SELECT random() AS y FROM t ORDER BY random()').hexdigest(),rows=3,ordered=True)]
        native=rows([-4,0,8]);managed=rows([-100,1,99])
        self.assertEqual(len(reconcile(native,managed,rule)),1)
        for values in [[1,0,2],[0,0,2],[0,1],[-(1<<63),0,1],[0,1,1<<63]]:
            with self.assertRaises(ValueError):reconcile(native,rows(values),rule)
        for index,key,value in [(1,'sql','SELECT 1'),(1,'parameters',[{}]),(2,'columns',['wrong']),
                                (5,'changes',99),(6,'value','0')]:
            bad=copy.deepcopy(managed);d=json.loads(bad[index]['detail']);d[key]=value;bad[index]['detail']=json.dumps(d)
            with self.assertRaises(ValueError):reconcile(native,bad,rule)
        for kind in ['null','real','text']:
            bad=copy.deepcopy(managed);d=json.loads(bad[2]['detail']);d['row'][0]['Type']=kind;bad[2]['detail']=json.dumps(d)
            with self.assertRaises(ValueError):reconcile(native,bad,rule)
        bad=copy.deepcopy(managed);bad[-2]['status']='failed'
        with self.assertRaises(ValueError):reconcile(native,bad,rule)
        with self.assertRaises(ValueError):reconcile(native,managed,[rule[0]|dict(commandSha256='changed')])
        with self.assertRaises(ValueError):reconcile(native,managed,[rule[0]|dict(ordered=False)])

    def test_bounded_timer_retains_rows_counters_and_the_strict_original_limit(self):
        native=fixture();command=json.loads(native[0]['detail'])['command']
        detail=json.loads(native[1]['detail']);detail['parameters']=[dict(Name='$microsec',Value=dict(Type='integer',Value='12'))]
        native[1]['detail']=json.dumps(detail)
        managed=copy.deepcopy(native);detail['parameters'][0]['Value']['Value']='345';managed[1]['detail']=json.dumps(detail)
        rule=[dict(ids=['one'],normalizations=['bounded-timer-parameter'],reason='Original timer has a strict bound',
                   commandSha256=hashlib.sha256(command.encode()).hexdigest(),sqlSha256=hashlib.sha256(b'SELECT 1').hexdigest(),
                   parameter='$microsec',upperExclusive=1000)]
        self.assertEqual(len(reconcile(native,managed,rule)),1)
        for value in ['-1','1000','1001','1.0','NaN']:
            bad=copy.deepcopy(managed);d=json.loads(bad[1]['detail']);d['parameters'][0]['Value']['Value']=value;bad[1]['detail']=json.dumps(d)
            with self.assertRaises(ValueError):reconcile(native,bad,rule)
        for index,key,value in [(1,'sql','SELECT 2'),(1,'parameters',[]),(3,'changes',1),(4,'value','2')]:
            bad=copy.deepcopy(managed);d=json.loads(bad[index]['detail']);d[key]=value;bad[index]['detail']=json.dumps(d)
            with self.assertRaises(ValueError):reconcile(native,bad,rule)
        bad=copy.deepcopy(managed);d=json.loads(bad[2]['detail']);d['row'][0]['Value']='2';bad[2]['detail']=json.dumps(d)
        with self.assertRaises(ValueError):reconcile(native,bad,rule)
        bad=copy.deepcopy(managed);bad[-2]['status']='failed'
        with self.assertRaises(ValueError):reconcile(native,bad,rule)

    def test_program_equality_preserves_both_expectations_and_rejects_changed_inputs(self):
        sql='EXPLAIN SELECT 1';reference='EXPLAIN SELECT 1 ORDER BY 1'
        def rows(program):
            result=fixture();body=json.loads(result[0]['detail']);body.update(command='execsql {'+sql+'}',expected=program)
            result[0]['detail']=result[5]['detail']=json.dumps(body)
            result[4]['detail']=json.dumps(dict(returnCode=0,value=program))
            detail=json.loads(result[1]['detail']);detail['sql']=sql;result[1]['detail']=json.dumps(detail)
            setup=copy.deepcopy([result[1],result[3]])
            for e in setup:
                e['id']='';d=json.loads(e['detail']);d['call']=1
                if e['kind']=='sql-start':d['sql']=reference
                e['detail']=json.dumps(d)
            del result[2]
            return setup+result
        native=rows('0 Init 0 1 0 1 Halt 0 0 0');managed=rows('0 Init 0 2 0 2 Halt 0 0 0')
        rule=[dict(ids=['one'],normalizations=['equivalent-program'],reason='Original complete program equality',
                   referenceSqlSha256=hashlib.sha256(reference.encode()).hexdigest(),testedSqlSha256=hashlib.sha256(sql.encode()).hexdigest())]
        with self.assertRaises(ValueError):reconcile(native,managed)
        result=reconcile(native,managed,rule)
        self.assertNotEqual(result[0]['backendExpectedSha256']['native'],result[0]['backendExpectedSha256']['puma'])
        for index,key,value in [(0,'sql','EXPLAIN SELECT 2'),(3,'sql','EXPLAIN SELECT 2'),(5,'value','0 Init 0 3 0 3 Halt 0 0 0'),(4,'changes',99)]:
            bad=copy.deepcopy(managed);d=json.loads(bad[index]['detail']);d[key]=value;bad[index]['detail']=json.dumps(d)
            with self.assertRaises(ValueError):reconcile(native,bad,rule)
        bad=copy.deepcopy(managed);bad[-2]['status']='failed'
        with self.assertRaises(ValueError):reconcile(native,bad,rule)

    def test_trace_prefix_program_equality_is_limited_to_exact_original_helpers(self):
        sql='EXPLAIN SELECT 1';reference='EXPLAIN SELECT 1 ORDER BY 1';command='explain_no_trace {SELECT 1}'
        digest=lambda text:hashlib.sha256(text.encode()).hexdigest()
        def rows(program):
            result=fixture();body=dict(command=command,expected=program,line=49)
            result[0]['detail']=result[5]['detail']=json.dumps(body)
            result[4]['detail']=json.dumps(dict(returnCode=0,value=program))
            d=json.loads(result[1]['detail']);d['sql']=sql;result[1]['detail']=json.dumps(d)
            setup=copy.deepcopy([result[1],result[3]])
            for e in setup:
                e['id']='';d=json.loads(e['detail']);d['call']=1
                if e['kind']=='sql-start':d['sql']=reference
                e['detail']=json.dumps(d)
            del result[2]
            for e in result:
                if e['id']:e['id']='where3-1.1.1'
            return setup+result
        native=rows('{} 1 OpenRead 1 1 0 2 Halt 0 0 0');managed=rows('{} 1 Transaction 0 0 0 2 Halt 0 0 0')
        rule=dict(ids=['where3-1.1.1'],normalizations=['equivalent-program'],helper='explain_no_trace',reason='Original prefix omission',
                  commandSha256=digest(command),referenceSqlSha256=digest(reference),testedSqlSha256=digest(sql))
        def check(a,b,r=rule,source='test/where3.test'):return reconcile(a,b,[r],source=source)
        self.assertNotEqual(check(native,managed)[0]['backendExpectedSha256']['native'],digest(''))
        for bad in [rule|dict(helper='unknown'),rule|dict(commandSha256=digest(command+' ')),
                    rule|dict(referenceSqlSha256=digest(sql)),rule|dict(testedSqlSha256=digest(reference))]:
            with self.assertRaises(ValueError):check(native,managed,bad)
        with self.assertRaises(ValueError):check(native,managed,source='test/other.test')
        for index,key,value in [(2,'line',50),(2,'command','set {} ok'),(3,'sql','EXPLAIN SELECT 2'),
                                (4,'changes',99),(5,'value','{} 1 Halt 0 0 0')]:
            bad=copy.deepcopy(managed);d=json.loads(bad[index]['detail']);d[key]=value;bad[index]['detail']=json.dumps(d)
            with self.assertRaises(ValueError):check(native,bad)

    def test_foreign_key_multiset_retains_types_duplicates_and_original_sort(self):
        native=fixture();body=json.loads(native[0]['detail']);body['command']='db eval {PRAGMA foreign_key_check;} {lappend res [list $table $rowid $fkid $parent]}; lsort $res'
        native[0]['detail']=native[5]['detail']=json.dumps(body)
        d=json.loads(native[1]['detail']);d['sql']='PRAGMA foreign_key_check';native[1]['detail']=json.dumps(d)
        d=json.loads(native[2]['detail']);d['columns']=['table','rowid','parent','fkid'];d['row']=[dict(Type='text',Value='child'),dict(Type='integer',Value='1'),dict(Type='text',Value='parent'),dict(Type='integer',Value='0')];native[2]['detail']=json.dumps(d)
        second=copy.deepcopy(native[2]);d['row'][1]['Value']='2';second['detail']=json.dumps(d);native.insert(3,second)
        managed=copy.deepcopy(native);managed[2],managed[3]=managed[3],managed[2]
        rule=[dict(ids=['one'],normalizations=['unordered-foreign-key-check'],reason='Original lsort preserves full multiset')]
        self.assertEqual(len(reconcile(native,managed,rule)),1)
        for field,value in [('Type','real'),('Value','1')]:
            bad=copy.deepcopy(managed);d=json.loads(bad[2]['detail']);d['row'][1][field]=value;bad[2]['detail']=json.dumps(d)
            with self.assertRaises(ValueError):reconcile(native,bad,rule)
        bad=copy.deepcopy(managed);body['command']=body['command'].replace('lsort $res','set res');bad[0]['detail']=bad[-2]['detail']=json.dumps(body)
        with self.assertRaises(ValueError):reconcile(native,bad,rule)

    def test_page_count_review_requires_two_equal_positive_counts_and_the_original_golden(self):
        def rows(value):
            result=fixture();body=json.loads(result[0]['detail'])
            body['command']='set before [db one {PRAGMA page_count}]; execsql {ALTER TABLE t DROP COLUMN b}; set after [db one {PRAGMA page_count}]; expr $before==$after'
            result[0]['detail']=result[5]['detail']=json.dumps(body)
            for index in [1,2]:
                detail=json.loads(result[index]['detail'])
                if index==1:detail['sql']='PRAGMA page_count'
                else:detail.update(columns=['page_count'],row=[dict(Type='integer',Value=str(value))])
                result[index]['detail']=json.dumps(detail)
            second=copy.deepcopy(result[1:4])
            for item in second:
                detail=json.loads(item['detail']);detail['call']=3;item['detail']=json.dumps(detail)
            result[4:4]=second
            return result
        native=rows(654);managed=rows(248)
        rules=[dict(ids=['one'],normalizations=['stable-page-count'],reason='Original DROP COLUMN page count equality')]
        with self.assertRaises(ValueError):reconcile(native,managed)
        self.assertEqual(len(reconcile(native,managed,rules)),1)
        for value in ['0','249']:
            bad=copy.deepcopy(managed);detail=json.loads(bad[5]['detail']);detail['row'][0]['Value']=value;bad[5]['detail']=json.dumps(detail)
            with self.assertRaises(ValueError):reconcile(native,bad,rules)
        bad=copy.deepcopy(managed);bad[-2]['status']='failed'
        with self.assertRaises(ValueError):reconcile(native,bad,rules)
        bad=copy.deepcopy(managed);detail=json.loads(bad[3]['detail']);detail['changes']=99;bad[3]['detail']=json.dumps(detail)
        with self.assertRaises(ValueError):reconcile(native,bad,rules)

    def test_corrupt_image_adaptation_keeps_its_reviewed_source_scope(self):
        prior = next(k for k in FIXTURE_ADAPTATIONS if k.startswith('Corrupt FTS images use'))
        current = prior.replace('Corrupt FTS images', 'Corrupt images', 1)
        expected = {'test/fts3fuzz001.test', 'test/fts3corrupt4.test', 'test/fts3corrupt7.test',
                    'ext/fts5/test/fts5corrupt3.test', 'ext/fts5/test/fts5corrupt5.test',
                    'ext/fts5/test/fts5corruptB.test'}
        self.assertEqual(FIXTURE_ADAPTATIONS[current], expected)
        self.assertEqual(FIXTURE_ADAPTATIONS[prior], expected)
        rows = fixture()
        rows.insert(0, dict(kind='adaptation', id='', detail=current, status=''))
        self.assertEqual(len(reconcile(rows, rows, source='test/fts3corrupt4.test')), 1)
        with self.assertRaises(ValueError):
            reconcile(rows, rows, source='test/select1.test')
        with self.assertRaises(ValueError):
            reconcile(rows, rows)

    def test_generator_adaptation_is_limited_to_reviewed_sources(self):
        rows=fixture()
        rows.insert(0,dict(kind='adaptation',id='',detail=next(k for k in FIXTURE_ADAPTATIONS if k.startswith('randstr fixture:')),status=''))
        self.assertEqual(len(reconcile(rows,rows,source='test/insert3.test')),1)
        with self.assertRaises(ValueError):reconcile(rows,rows,source='test/select1.test')
        with self.assertRaises(ValueError):reconcile(rows,rows)
        changed=copy.deepcopy(rows);changed[6]['status']='failed'
        with self.assertRaises(ValueError):reconcile(rows,changed,source='test/insert3.test')

    def test_text_bytes_preserve_invalid_utf8_and_nuls_while_normalizing_only_fixture_roots(self):
        data=b'/owned/native/db\x00\xff'
        cell=dict(Type='text-utf8',Value=data.hex().upper(),Bytes=99)
        self.assertEqual(normalized(cell,'/owned/native'),dict(Type='text-utf8',Value=b'${FIXTURE}/db\x00\xff'.hex().upper()))
        other=dict(Type='text-utf8',Value=b'/owned/native-other/db\x00\xff'.hex().upper())
        self.assertEqual(normalized(other,'/owned/native'),other)
        native=fixture();actual=copy.deepcopy(native)
        for records,raw in ((native,b'abc\x00\xff'),(actual,b'abc\x00\xfe')):
            row=json.loads(records[2]['detail']);row['row']=[dict(Type='text-utf8',Value=raw.hex().upper())];records[2]['detail']=json.dumps(row)
        with self.assertRaises(ValueError):reconcile(native,actual)

    def test_exclusion_requires_native_golden_and_exact_review_without_managed_execution(self):
        native=fixture();managed=[copy.deepcopy(native[i]) for i in (0,5,6)];managed[1]['status']='excluded'
        assertion=json.loads(native[0]['detail'])
        rule=dict(id='one',occurrence=1,line=assertion['line'],reason='Explicit out-of-scope contract',
                  **{key+'Sha256':hashlib.sha256(assertion[key].encode()).hexdigest() for key in ('command','expected')})
        self.assertEqual(reconcile(native,managed,exclusions=[rule])[0]['disposition'],'excluded')
        with self.assertRaises(ValueError):reconcile(native,managed)
        with self.assertRaises(ValueError):reconcile(native,native,exclusions=[rule])
        for key,value in (('line',99),('commandSha256','wrong'),('expectedSha256','wrong'),('reason','')):
            with self.assertRaises(ValueError):reconcile(native,managed,exclusions=[rule|{key:value}])
        failed=copy.deepcopy(native);failed[5]['status']='failed'
        with self.assertRaises(ValueError):reconcile(failed,managed,exclusions=[rule])

    def test_exclusion_does_not_hide_later_side_effects_or_missing_retained_cases(self):
        first=fixture();assertion=json.loads(first[0]['detail'])
        rule=dict(id='one',occurrence=1,line=assertion['line'],reason='Explicit out-of-scope contract',
                  **{key+'Sha256':hashlib.sha256(assertion[key].encode()).hexdigest() for key in ('command','expected')})
        second=fixture()
        for e in second[:-1]:
            e['id']='two';d=json.loads(e['detail'])
            if 'call' in d:d['call']=3
            e['detail']=json.dumps(d)
        native=first[:-1]+second
        managed=[copy.deepcopy(first[0]),copy.deepcopy(first[5])]+copy.deepcopy(second);managed[1]['status']='excluded'
        self.assertEqual(len(reconcile(native,managed,exclusions=[rule])),2)
        bad=copy.deepcopy(managed);d=json.loads(bad[5]['detail']);d['totalChanges']=99;bad[5]['detail']=json.dumps(d)
        with self.assertRaises(ValueError):reconcile(native,bad,exclusions=[rule])
        with self.assertRaises(ValueError):reconcile(native,managed[:2]+managed[-1:],exclusions=[rule])

    def test_original_unordered_helper_keeps_types_duplicates_and_counters(self):
        expected=fixture()
        start=json.loads(expected[1]['detail']);start.update(sql='SELECT * FROM t',parameters=[])
        expected[1]['detail']=json.dumps(start)
        second=copy.deepcopy(expected[2]);row=json.loads(second['detail']);row['row']=[dict(Type='integer',Value='2')];second['detail']=json.dumps(row)
        expected.insert(3,second)
        actual=copy.deepcopy(expected);actual[2],actual[3]=actual[3],actual[2]
        rule=[dict(ids=['one'],normalizations=['unordered-prepared-select-rows'],reason='Original helper explicitly sorts complete typed datasets')]
        with self.assertRaises(ValueError):reconcile(expected,actual)
        self.assertEqual(len(reconcile(expected,actual,rule)),1)
        for replacement in (dict(Type='real',Value='4000000000000000'),dict(Type='integer',Value='1')):
            bad=copy.deepcopy(actual);value=json.loads(bad[2]['detail']);value['row']=[replacement];bad[2]['detail']=json.dumps(value)
            with self.assertRaises(ValueError):reconcile(expected,bad,rule)
        ordered=copy.deepcopy(expected);other=copy.deepcopy(actual)
        for records in (ordered,other):
            value=json.loads(records[1]['detail']);value['sql']+=' ORDER BY rowid';records[1]['detail']=json.dumps(value)
        with self.assertRaises(ValueError):reconcile(ordered,other,rule)
        bad=copy.deepcopy(actual);value=json.loads(bad[4]['detail']);value['totalChanges']=99;bad[4]['detail']=json.dumps(value)
        with self.assertRaises(ValueError):reconcile(expected,bad,rule)

    def test_original_golden_and_independent_typed_result_both_required(self):
        expected = fixture()
        self.assertEqual(len(reconcile(expected, copy.deepcopy(expected))), 1)
        for row in (dict(Type="text", Value="1"), dict(Type="null", Value=""), dict(Type="integer", Value="2")):
            actual = copy.deepcopy(expected)
            detail = json.loads(actual[2]["detail"])
            detail["row"] = [row]
            actual[2]["detail"] = json.dumps(detail)
            with self.assertRaises(ValueError):
                reconcile(expected, actual)

    def test_rowid_multiset_profile_is_separate_and_preserves_projection_and_order(self):
        native=fixture();start=json.loads(native[1]['detail']);start.update(sql='SELECT rowid FROM t WHERE x IN (1,2)',parameters=[])
        native[1]['detail']=json.dumps(start)
        second=copy.deepcopy(native[2]);detail=json.loads(second['detail']);detail['row'][0]['Value']='2';second['detail']=json.dumps(detail)
        native.insert(3,second);managed=copy.deepcopy(native);managed[2],managed[3]=managed[3],managed[2]
        rule=[dict(ids=['one'],normalizations=['unordered-rowid-select-rows'],reason='Original lsort -integer helper')]
        self.assertEqual(len(reconcile(native,managed,rule)),1)
        for sql in ('SELECT x FROM t','SELECT rowid FROM t ORDER BY rowid'):
            n=copy.deepcopy(native);m=copy.deepcopy(managed)
            for rows in (n,m):
                start=json.loads(rows[1]['detail']);start['sql']=sql;rows[1]['detail']=json.dumps(start)
            with self.assertRaises(ValueError):reconcile(n,m,rule)
        bad=copy.deepcopy(managed);row=json.loads(bad[2]['detail']);row['row'][0]['Type']='text';bad[2]['detail']=json.dumps(row)
        with self.assertRaises(ValueError):reconcile(native,bad,rule)

    def test_real_bits_duplicates_columns_order_and_counters_are_not_discarded(self):
        expected = fixture()
        for index, key, value in ((2, "row", [dict(Type="real", Value="8000000000000000")]),
                                  (2, "columns", ["wrong"]), (3, "extended", 19),
                                  (3, "totalChanges", 2), (3, "tclCode", 1),
                                  (4, "returnCode", 1), (4, "value", "different callback")):
            actual = copy.deepcopy(expected)
            detail = json.loads(actual[index]["detail"])
            detail[key] = value
            actual[index]["detail"] = json.dumps(detail)
            with self.assertRaises(ValueError):
                reconcile(expected, actual)
        for actual in (expected[:3] + [expected[2]] + expected[3:], expected[:2] + expected[3:]):
            with self.assertRaises(ValueError):
                reconcile(expected, actual)

    def test_unmapped_helpers_and_failed_workers_cannot_become_passes(self):
        expected = fixture()
        for kind in ("unsupported", "source-error", "transport-error", "unknown", "adaptation"):
            actual = expected[:-1] + [event(kind, "failure")] + expected[-1:]
            with self.assertRaises(ValueError):
                reconcile(expected, actual)
        actual = copy.deepcopy(expected)
        actual[5]["status"] = "failed"
        with self.assertRaises(ValueError):
            reconcile(expected, actual)
        for actual in (expected[:-1], expected[:5] + expected[-1:], expected[1:]):
            with self.assertRaises(ValueError):
                reconcile(expected, actual)

    def test_parameter_and_source_expectation_drift_is_rejected(self):
        expected = fixture()
        for property, value in (("expected", "2"), ("command", "execsql {SELECT 2}"), ("line", 21)):
            actual = copy.deepcopy(expected)
            for index in (0, 5):
                detail = json.loads(actual[index]["detail"])
                detail[property] = value
                actual[index]["detail"] = json.dumps(detail)
            with self.assertRaises(ValueError):
                reconcile(expected, actual)

    def test_native_extended_error_names_use_the_pinned_header(self):
        self.assertEqual(error_number("SQLITE_CONSTRAINT_UNIQUE"), 2067)
        self.assertEqual(error_number("SQLITE_BUSY_SNAPSHOT"), 517)
        with self.assertRaises(KeyError):
            error_number("SQLITE_MADE_UP")

    def test_partial_retried_and_missing_shards_cannot_look_complete(self):
        report = dict(completed=True, selected=["test/a.test"], runs=[dict(path="test/a.test")], shard="0/1")
        validate_selection(report)
        for edit in (dict(completed=False), dict(runs=[]), dict(selected=[]),
                     dict(runs=report["runs"] * 2), dict(selected=report["selected"] * 2),
                     dict(shard="0/2"), dict(population=["test/a.test", "test/b.test"]), dict(shard="2/2")):
            with self.assertRaises(ValueError):
                validate_selection(report | edit)

    def test_generated_labels_profile_is_narrow_and_preserves_every_cell(self):
        expected = fixture()
        actual = copy.deepcopy(expected)
        row = json.loads(actual[2]["detail"])
        row["columns"] = ["v:123456"]
        actual[2]["detail"] = json.dumps(row)
        rules = [dict(ids=["one"], normalizations=["generated-column-labels"], reason="Reviewed native-generated duplicate label")]
        self.assertEqual(len(reconcile(expected, actual, rules)), 1)
        with self.assertRaises(ValueError):
            reconcile(expected, actual, [rules[0] | dict(ids=["different"])])
        row["row"] = [dict(Type="real", Value="3ff0000000000000")]
        actual[2]["detail"] = json.dumps(row)
        with self.assertRaises(ValueError):
            reconcile(expected, actual, rules)

    def test_parameter_values_are_observations(self):
        expected = fixture()
        detail = json.loads(expected[1]["detail"])
        detail["parameters"] = [dict(Name="$p", Value=dict(Type="integer", Value="1"))]
        expected[1]["detail"] = json.dumps(detail)
        actual = copy.deepcopy(expected)
        detail["parameters"][0]["Value"]["Value"] = "2"
        actual[1]["detail"] = json.dumps(detail)
        with self.assertRaises(ValueError):
            reconcile(expected, actual)

    def test_legacy_column_prefixes_require_exact_sql_and_both_label_arrays(self):
        native=fixture();managed=copy.deepcopy(native)
        for rows,label in [(native,'t.x'),(managed,'x')]:
            value=json.loads(rows[2]['detail']);value['columns']=[label];rows[2]['detail']=json.dumps(value)
        sql=json.loads(native[1]['detail'])['sql']
        rule=dict(ids=['one'],normalizations=['legacy-qualified-column-labels'],reason='Reviewed persistent naming mode',
                  backendColumns={'one':{'native':['t.x'],'puma':['x']}},sqlSha256={'one':hashlib.sha256(sql.encode()).hexdigest()})
        self.assertEqual(len(reconcile(native,managed,[rule],source='test/misc1.test')),1)
        with self.assertRaises(ValueError):reconcile(native,managed,[rule],source='test/other.test')
        for field,replacement in [('columns',['y']),('row',[dict(Type='integer',Value='2')])]:
            bad=copy.deepcopy(managed);value=json.loads(bad[2]['detail']);value[field]=replacement;bad[2]['detail']=json.dumps(value)
            with self.assertRaises(ValueError):reconcile(native,bad,[rule],source='test/misc1.test')
        badrule=copy.deepcopy(rule);badrule['sqlSha256']['one']='0'*64
        with self.assertRaises(ValueError):reconcile(native,managed,[badrule],source='test/misc1.test')

    def test_owned_roots_are_normalized_without_losing_relative_paths(self):
        expected, actual = fixture(), fixture()
        for rows, root in ((expected, "/owned/native"), (actual, "/owned/puma")):
            detail = json.loads(rows[2]["detail"])
            detail["row"] = [dict(Type="text", Value=root + "/test.db")]
            rows[2]["detail"] = json.dumps(detail)
        with self.assertRaises(ValueError):
            reconcile(expected, actual)
        self.assertEqual(len(reconcile(expected, actual, fixture_roots=("/owned/native", "/owned/puma"))), 1)
        actual[2]["detail"] = actual[2]["detail"].replace("test.db", "wrong.db")
        with self.assertRaises(ValueError):
            reconcile(expected, actual, fixture_roots=("/owned/native", "/owned/puma"))

    def test_plan_profile_requires_original_invariant_and_successful_execution(self):
        expected = fixture()
        for index in (0, 5):
            detail = json.loads(expected[index]["detail"])
            detail["expected"] = "~/SCAN/"
            expected[index]["detail"] = json.dumps(detail)
        expected[1] = event("sql-start", dict(call=2, connection="db", sql="EXPLAIN QUERY PLAN SELECT 1"))
        expected[4] = event("observation", dict(returnCode=0, value="SEARCH native index"))
        actual = copy.deepcopy(expected)
        actual[4] = event("observation", dict(returnCode=0, value="SEARCH managed index"))
        rules = [dict(ids=["one"], normalizations=["query-plan-text"], reason="Reviewed work invariant")]
        self.assertEqual(len(reconcile(expected, actual, rules)), 1)
        for edit in (event("observation", dict(returnCode=1, value="failed")),):
            bad = actual.copy(); bad[4] = edit
            with self.assertRaises(ValueError):
                reconcile(expected, bad, rules)
        bad = copy.deepcopy(actual); bad[5]["status"] = "failed"
        with self.assertRaises(ValueError):
            reconcile(expected, bad, rules)
        with self.assertRaises(ValueError):
            reconcile(fixture(), fixture(), rules)
        with self.assertRaises(ValueError):
            reconcile(fixture(), fixture(), [rules[0] | dict(normalizations=["arbitrary"] )])
    def test_saved_plan_invariants_require_the_same_executed_graph_and_sql(self):
        sql='EXPLAIN QUERY PLAN SELECT * FROM part,lineitem'
        digest=lambda s:hashlib.sha256(s.encode()).hexdigest()
        def rows(graph):
            result=fixture()[:-1]
            for e in result:e['id']='tpch01-1.1'
            for i in (0,5):
                body=json.loads(result[i]['detail']);body['expected']='/SEARCH/'
                result[i]['detail']=json.dumps(body)
            result[1]=event('sql-start',dict(call=2,connection='db',sql=sql,parameters=[]),'tpch01-1.1')
            result[4]=event('observation',dict(returnCode=0,value=graph),'tpch01-1.1')
            for name,line in [('tpch01-1.1b',170),('tpch01-1.1c',173)]:
                body=dict(command='\n  set ::eqpres\n',expected='/SEARCH/',line=line)
                result.extend([event('assertion-start',body,name),event('observation',dict(returnCode=0,value=graph),name),
                               event('assertion-end',body,name,'passed')])
            return result+[event('complete',0,'','passed')]
        native,managed=rows('SEARCH native'),rows('SEARCH managed')
        rules=[dict(ids=['tpch01-1.1'],normalizations=['query-plan-text'],reason='Original first graph'),
               dict(ids=['tpch01-1.1b','tpch01-1.1c'],normalizations=['query-plan-text'],reason='Two original saved-graph invariants',
                    sharedPlanFrom='tpch01-1.1',lines={'tpch01-1.1b':170,'tpch01-1.1c':173},sqlSha256=digest(sql))]
        self.assertEqual(len(reconcile(native,managed,rules,source='test/tpch01.test')),3)
        with self.assertRaises(ValueError):reconcile(native,managed,rules,source='test/other.test')
        for index,key,value in [(7,'value','SEARCH different'),(10,'returnCode',1),(6,'command','set other'),
                                (6,'line',171),(1,'sql',sql+' WHERE 0')]:
            bad=copy.deepcopy(managed);detail=json.loads(bad[index]['detail']);detail[key]=value;bad[index]['detail']=json.dumps(detail)
            with self.assertRaises(ValueError):reconcile(native,bad,rules,source='test/tpch01.test')
        bad=copy.deepcopy(managed);bad[8]['status']='failed'
        with self.assertRaises(ValueError):reconcile(native,bad,rules,source='test/tpch01.test')
        with self.assertRaises(ValueError):reconcile(native,managed,rules[1:],source='test/tpch01.test')

    def test_nested_callback_order_is_observed(self):
        expected = fixture()
        nested = [event("sql-start", dict(call=3, connection="db", sql="SELECT 2")),
                  event("sql-end", dict(call=3, connection="db", tclCode=0, extended=0))]
        expected = expected[:2] + nested + expected[2:]
        self.assertEqual(len(reconcile(expected, copy.deepcopy(expected))), 1)
        actual = expected[:2] + list(reversed(nested)) + expected[4:]
        with self.assertRaises(ValueError):
            reconcile(expected, actual)


if __name__ == "__main__":
    unittest.main()
