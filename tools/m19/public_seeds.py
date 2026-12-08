#!/usr/bin/env python3
"""Retain original dbfuzz/optfuzz seeds and deterministic additional SQL inputs."""
import hashlib
import json
from pathlib import Path
import re
import sqlite3
from contextlib import closing
import subprocess
import tempfile

ROOT = Path(__file__).resolve().parents[2]
SUITE = ROOT/'tests/PumaDB.SqliteParityTests/UpstreamM19'
SOURCE = ROOT/'vendor/sqlite/source'


def sha(data): return hashlib.sha256(data).hexdigest()


def generate(write=True):
    source = SOURCE/'test/optfuzz-db01.c'
    body = source.read_text().split('unsigned char data001[] = {', 1)[1].split('}', 1)[0]
    image = bytes(map(int, re.findall(r'\d+', body)))
    folder = SUITE/'public-seeds'; folder.mkdir(exist_ok=True)
    if write: (folder/'optfuzz.db').write_bytes(image)
    else: assert (folder/'optfuzz.db').read_bytes()==image,'Embedded optfuzz image drift'
    with closing(sqlite3.connect(':memory:')) as db:
        db.deserialize(image)
        objects = [r[0] for r in db.execute("SELECT name FROM sqlite_schema WHERE type IN ('table','view') ORDER BY name")]
    queries = []
    for name in objects:
        queries.extend([f'SELECT * FROM "{name}"', f'SELECT DISTINCT * FROM "{name}"',
                        f'SELECT count(*),min(a),max(b) FROM "{name}"',
                        f'SELECT a,b FROM "{name}" WHERE a IS NOT NULL AND b BETWEEN -10 AND 80',
                        f'SELECT a,count(*),sum(b) FROM "{name}" GROUP BY a HAVING count(*)>0',
                        f'SELECT a,b FROM "{name}" WHERE a IN (SELECT b FROM t1) OR b IS NULL',
                        f'SELECT a,b FROM "{name}" ORDER BY a,b LIMIT 7'])
    # Fixed LCG: stable across Python/.NET versions and platforms.
    seed = 1912
    for i in range(256):
        seed = (1664525*seed+1013904223)&0xffffffff
        name = objects[seed % len(objects)]; cutoff = (seed>>8)%110-15
        queries.append(f'SELECT a,b FROM "{name}" WHERE a {"<" if seed&1 else ">="} {cutoff} ORDER BY a,b LIMIT {1+(seed>>16)%20}')
    files = []
    def entry(path, image_path, driver, sqls, review):
        cases = [dict(id=f'{driver}-{i+1}', sql=sql, sha256=sha(sql.encode())) for i,sql in enumerate(sqls)]
        files.append(dict(path=path, sha256=sha((SOURCE/path).read_bytes()), disposition='execute',
                          image=image_path, imageSha256=sha((ROOT/image_path).read_bytes()) if image_path else None,
                          driver=driver, review=review, cases=cases))
    entry('test/optfuzz-db01.c',str((folder/'optfuzz.db').relative_to(ROOT)),'optfuzz',queries,
          'Original embedded bytes, not regenerated random data; all 27 original tables/views. Additional deterministic queries compare typed row multisets with optimizations enabled/disabled on both engines, as optfuzz.c does.')
    seed_path='vendor/sqlite/source/test/dbfuzz2-seed1.db'
    commands=['PRAGMA integrity_check;', 'SELECT * FROM sqlite_schema;',
              'UPDATE t1 SET b=a,a=b WHERE a<b;',
              'ALTER TABLE t1 RENAME TO alkjalkjdfiiiwuer987lkjwer82mx97sf98788s9789s;',
              'INSERT INTO t3 SELECT * FROM t2;', 'DELETE FROM t3 WHERE x IN (SELECT x FROM t4);',
              'REINDEX;', 'DROP TABLE t3;', 'VACUUM;']
    entry('test/dbfuzz2-seed1.db',seed_path,'dbfuzz2',commands,
          'All nine applicable original commands in order; only optional dbstat SELECT excluded. PRNG seed 1, 100 MiB image ceiling, progress every 10 operations/250000 callbacks reset for each command. Both engines retain original image independently.')
    entry('test/dbfuzz.c',seed_path,'dbfuzz',['PRAGMA integrity_check;'],
          'Original dbfuzz2 seed has no autoexec table; dbfuzz.c therefore executes its mandatory final integrity_check. No other public standalone dbfuzz seed exists in the pinned tree.')
    original=(SOURCE/'test/fuzz-oss1.test').read_text()
    sql=original.split('do_test fuzz-oss1-gnomeshell {\n  db eval {',1)[1].split('\n  }\n} {/.* Goto .*/}',1)[0]
    assert sql.count('strftime("%s",')==1 and sql.count('EXPLAIN SELECT ')==1
    sql=sql.replace('strftime("%s",',"strftime('%s',").replace('EXPLAIN SELECT ','SELECT ')
    entry('test/fuzz-oss1.test',None,'gnomeshell',[sql],
          'Entire original schema and nested SELECT. Only EXPLAIN opcode oracle removed and one DQS format literal made strict. Independent native original retains exact Goto regex; strict counterpart compares all result cells and schema integrity.')
    if write:
        from host import environment, fixture
        native = ROOT/'artifacts/native/m19-testfixture'
        with tempfile.TemporaryDirectory(prefix='puma-fuzzy-inputs-') as temporary:
            capture = Path(temporary)/'inputs.jsonl'
            subprocess.run([str(fixture(native)), str(ROOT/'tools/m19/collect_fuzz_malloc.tcl'),
                            str(ROOT), str(capture)], env=environment(native),
                           cwd=temporary, check=True, timeout=60, capture_output=True)
            selected = [json.loads(line) for line in capture.read_text().splitlines()]
        for x in selected:
            x['sql']=bytes.fromhex(x.pop('sqlHex')).decode('utf8')
            x['prep']=bytes.fromhex(x.pop('prepHex')).decode('utf8')
            if re.search(r'\brandom(?:blob)?\(',x['sql'],re.I): x.pop('expectedHex')
    else:
        # Preserve the captured original population. SQL randomness can change
        # which candidates a later execution accepts; Tcl seed-to-SQL identity
        # remains exact and is independently regenerated here.
        from public_faults import generated_sql
        selected = json.loads((folder/'fuzz-malloc-inputs.json').read_text())
        counts = [max(row['seed'] for row in selected if row['id'].startswith(f'fuzzy_malloc-{family}-')) + 1
                  for family in range(1, 4)]
        original = generated_sql(counts)
        prep = (SOURCE/'test/fuzz_malloc.test').read_text().split('set ::SQLPREP {', 1)[1].split('\n}\n', 1)[0]+'\n'
        for family in range(1, 4):
            population = [row for row in selected if row['id'].startswith(f'fuzzy_malloc-{family}-')]
            assert [row['id'] for row in population] == [f'fuzzy_malloc-{family}-{i}' for i in range(40)]
            assert all(a['seed'] < b['seed'] for a,b in zip(population, population[1:]))
            for row in population:
                assert row['sql'] == original[family,row['seed']], 'Original fuzzy seed drift'
                assert row['prep'] == (prep if family == 3 else ''), 'Original fuzzy setup drift'
    assert len(selected)==120 and len({x['id'] for x in selected})==120
    selected_text=json.dumps(selected,indent=2)+'\n'
    if write: (folder/'fuzz-malloc-inputs.json').write_text(selected_text)
    else: assert (folder/'fuzz-malloc-inputs.json').read_text()==selected_text,'Original fuzzy generator drift'
    sqls = [x['sql'] for x in selected]
    sqls[80] = selected[80]['prep']+';'+sqls[80]
    entry('test/fuzz_malloc.test',None,'fuzz-malloc',sqls,
          'All 120 accepted original native inputs, with original seeds, setup and scalar result text retained in public-seeds/fuzz-malloc-inputs.json. Separate unchanged native allocator campaign and complete managed resource campaign retain independent failure positions.')
    for case in files[-1]['cases']:
        sql=case['sql']
        if re.search(r'\brandom(?:blob)?\(',sql,re.I):
            case['nondeterministic']=True
            if ';SELECT' in sql: sql=sql[sql.rindex(';SELECT')+1:]
            case['controlSql']=re.sub(r'\brandomblob\(', 'zeroblob(', re.sub(r'\brandom\(\)', '42', sql, flags=re.I), flags=re.I)
            case['controlReview']='Original RANDOM/RANDOMBLOB input still executes on both engines with the upstream completion/error contract. This additional deterministic expression control replaces only those volatile calls; no random result equality is claimed.'
    return dict(schemaVersion=1,root='vendor/sqlite/source',seed=1912,files=files,
                exclusions=[dict(source='test/dbfuzz2.c',sql='SELECT sum(length(name)) FROM dbstat;',reason='SQLITE_ENABLE_DBSTAT_VTAB is disabled by default and outside product profile.')])


if __name__=='__main__':
    result=generate();(SUITE/'public-seeds.json').write_text(json.dumps(result,indent=2)+'\n')
    print({f['path']:len(f['cases']) for f in result['files']})
