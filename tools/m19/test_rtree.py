"""Negative controls for complete RTREE sources and execution contracts."""
import copy
import gzip
import json
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch
from audit_rtree import guards, review_population, owned_population
from admission import sha
from qualify_rtree import inspect, overflow_rowid
from qualify_fts_faults import fault_blocks


class RtreeContracts(unittest.TestCase):
    def test_auxiliary_fault_population_requires_both_delete_paths(self):
        from run_rtree_faults import AUX
        expected=[f'rtree3-aux{op}-oom-{kind}' for op in ('','-delete-rollback','-delete-commit')
                  for kind in ('persistent','transient')]
        self.assertEqual(AUX,expected)
        rows=[]
        for name in expected:
            rows.append(dict(kind='fts-fault-block-start',id=name,detail='auxiliary ownership'))
            for i,stop in ((1,'1 1'),(2,'0 1')):
                rows.extend([dict(kind='fts-fault-start',id=f'{name}.{i}',detail=f'memory 0 {i}'),
                    dict(kind='fts-fault-stop',id=f'{name}.{i}',detail=stop),
                    dict(kind='assertion-end',id=f'{name}.{i}',status='passed')])
            rows.append(dict(kind='fts-fault-block-end',id=name,detail='0'))
        fault_blocks(rows,AUX)
        for missing in expected:
            with self.assertRaises(ValueError):
                fault_blocks([r for r in rows if not r['id'].startswith(missing)],AUX)

    def events(self):
        assertion = dict(command='execsql {SELECT 1}', expected='1')
        values = [
            ('assertion-start', assertion),
            ('sql-start', dict(call=1, connection='db', sql='SELECT 1', parameters=[])),
            ('typed-row', dict(call=1, columns=['1'], row=[dict(Type='integer', Value='1')])),
            ('sql-end', dict(call=1, connection='db', tclCode=0, error='', extended=0,
                             changes=0, totalChanges=0, lastInsertRowId=0)),
            ('observation', dict(result='1')), ('assertion-end', assertion), ('complete', {})]
        return [dict(sequence=i, kind=k, id='test', status='passed', detail=json.dumps(d))
                for i, (k, d) in enumerate(values, 1)]

    def inspect(self, rows):
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / 'events.jsonl'
            path.write_text(''.join(json.dumps(e)+'\n' for e in rows))
            return inspect(path)

    def test_missing_duplicate_observation_sql_or_completion_fails(self):
        rows = self.events()
        self.assertEqual(self.inspect(rows)[0]['assertions'], 1)
        for indices in ([0], [1], [2], [3], [4], [5], [6]):
            # A removed row changes the exact contract; structural omissions
            # fail immediately even before comparing the approved digest.
            bad = [r for i,r in enumerate(rows) if i not in indices]
            with self.assertRaises(ValueError): self.inspect(bad)
        for bad in (rows+rows[-1:], rows[:4]+rows[4:5]+rows[4:]):
            with self.assertRaises(ValueError): self.inspect(bad)
        for index,kind in ((4,'unsupported'),(4,'source-error'),(4,'transport-error')):
            bad=copy.deepcopy(rows);bad[index]['kind']=kind
            with self.assertRaises(ValueError):self.inspect(bad)
        bad=copy.deepcopy(rows);bad[5]['status']='failed'
        with self.assertRaises(ValueError):self.inspect(bad)

    def test_changed_rows_inputs_and_counters_cannot_keep_exact_contract(self):
        rows=self.events();reference=self.inspect(rows)[0]
        for index,field,value in ((1,'sql','SELECT 2'),(1,'parameters',[1]),
                (2,'row',[dict(Type='integer',Value='2')]),(3,'changes',1),
                (3,'totalChanges',2),(3,'lastInsertRowId',3),(4,'result','2')):
            bad=copy.deepcopy(rows);d=json.loads(bad[index]['detail']);d[field]=value
            bad[index]['detail']=json.dumps(d)
            self.assertNotEqual(reference['traceSha256'],self.inspect(bad)[0]['traceSha256'])

    def test_source_and_guard_review_cannot_omit_or_duplicate(self):
        g=guards('ifcapable !rtree {return}\nif {$G(isquick)} {set N 10}\nifcapable geopoly {test}\n')
        item=dict(path='ext/rtree/example.test',status='complete',remaining=[],review='Full source',guards=g,
                  guardReviews=[v|dict(disposition='retained',reason='Explicit profile') for v in g])
        expected={item['path']}
        review_population(expected,[item])
        for bad in ([],[item,item],[item|dict(remaining=['tail'])],
                    [item|dict(guardReviews=item['guardReviews'][:-1])],[item|dict(status='open')]):
            with self.assertRaises(ValueError):review_population(expected,bad)

    def test_population_keeps_duplicate_original_names_as_distinct_occurrences(self):
        original=[['same',1,'a'*64,'1'],['same',2,'b'*64,'2']]
        keys=[m+'/'+b for m in ('Normal','Full') for b in ('native','puma')]
        data=dict(original=original,modern={k:copy.deepcopy(original) for k in keys})
        with tempfile.TemporaryDirectory() as folder,patch('audit_rtree.STATE',Path(folder)):
            path=Path(folder)/'population.json.gz'
            owner=dict(populationFile=path.name,profiles={k:dict(assertions=2) for k in ['original/native',*keys]})
            def write(d):
                path.write_bytes(gzip.compress(json.dumps(d).encode()));owner['populationSha256']=sha(path)
            write(data);self.assertEqual(owned_population(owner),2)
            for bad in (data|dict(original=original[:1]),data|dict(original=[original[0],original[0]]),
                        data|dict(modern={k:v for k,v in data['modern'].items() if k!=keys[0]})):
                write(bad)
                with self.assertRaises(ValueError):owned_population(owner)

    def test_fault_schedule_cannot_lose_terminal_or_failure_position(self):
        name='rtree3-1-oom-transient'
        rows=[dict(kind='fts-fault-block-start',id=name,detail='legacy-read')]
        for i,stop in ((1,'1 1'),(2,'0 1')):
            rows.extend([dict(kind='fts-fault-start',id=f'{name}.{i}',detail=f'memory 0 {i}'),
                         dict(kind='fts-fault-stop',id=f'{name}.{i}',detail=stop),
                         dict(kind='assertion-end',id=f'{name}.{i}',status='passed')])
        rows.append(dict(kind='fts-fault-block-end',id=name,detail='0'))
        fault_blocks(rows,[name])
        for bad in (rows[:-1],rows[:1]+rows[4:],rows[:4]+rows[-1:]):
            with self.assertRaises(ValueError):fault_blocks(bad,[name])

    def test_overflow_entropy_contract_requires_unused_positive_and_unchanged_rowid(self):
        source='ext/rtree/rtreedoc.test'
        d=dict(call=47,lastInsertRowId=12345)
        value=overflow_rowid(source,'rtreedoc-1-5.3',d,None)
        self.assertEqual(d['lastInsertRowId'],'unique-positive-overflow-rowid')
        self.assertEqual(overflow_rowid(source,'rtreedoc-1-5.4',dict(call=48,lastInsertRowId=value),value),value)
        for rowid in (0,-1,100,101,9223372036854775807):
            with self.assertRaises(ValueError):overflow_rowid(source,'rtreedoc-1-5.3',dict(call=47,lastInsertRowId=rowid),None)
        with self.assertRaises(ValueError):overflow_rowid(source,'rtreedoc-1-5.4',dict(call=48,lastInsertRowId=23456),value)
        untouched=dict(call=47,lastInsertRowId=0)
        overflow_rowid('other','rtreedoc-1-5.3',untouched,None)
        self.assertEqual(untouched['lastInsertRowId'],0)


if __name__ == '__main__':unittest.main()
