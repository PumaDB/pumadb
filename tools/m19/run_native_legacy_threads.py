#!/usr/bin/env python3
"""Run every workload in the legacy threadtest1/2 drivers against pinned SQLite 3."""
import argparse
import json
import re
import subprocess
import time

from admission import ROOT, sha
from host import native_library
from port_reopened_schedules import patches


def modern_driver(number, text):
    if number == 1:
        for pointer in ('zErrMsg','zSql','zJournal'):
            text=text.replace(f'free({pointer});',f'sqlite3_free({pointer});')
        # Avoid changing existing sqlite3_free spellings in that replacement.
        text=text.replace('sqlite3_sqlite3_free(', 'sqlite3_free(')
        assert text.count('az, "101", 0')==text.count('az, "51", 0')==1
        text=text.replace('az, "101", 0','az, "101.0", 0').replace('az, "51", 0','az, "51.0", 0')
        # The 2002 driver allows ~2.5 ms for read contention. The first
        # compatibility run genuinely exhausted that budget (receipt 706).
        # Keep the same callback and ten competing workers, with a bounded
        # two-second allowance for the current filesystem and scheduler.
        assert text.count('return iCount<25;') == 1
        text=text.replace('return iCount<25;', 'return iCount<20000;')
        text=text.replace('db, db_is_locked, zFilename);', 'db, db_is_locked, (void*)zFilename);')
        assert text.count('  pthread_t id;')==1
        text=text.replace('  pthread_t id;','  pthread_t *ids;')
        marker='  if( argc<2 || (n=atoi(argv[1]))<1 ) n = 10;'
        assert text.count(marker)==1
        text=text.replace(marker,marker+'\n  ids = calloc(n, sizeof(*ids));\n  if( !ids ) return 2;')
        marker='    pthread_create(&id, 0, worker_bee, (void*)zFile);\n    pthread_detach(id);'
        assert text.count(marker)==1
        text=text.replace(marker,'    if( pthread_create(&ids[i], 0, worker_bee, (void*)zFile) ) return 2;')
        marker='  pthread_mutex_lock(&lock);\n  while( thread_cnt>0 )'
        assert text.count(marker)==1
        text=text.replace(marker,'  for(i=0; i<n; i++) pthread_join(ids[i], 0);\n  free(ids);\n'+marker)
    else:
        text=text.replace('#include "sqlite.h"','#include "sqlite.h"\n#include <stdint.h>')
        text=text.replace('(int)pid','(int)(intptr_t)pid').replace('(int)workerArg','(int)(intptr_t)workerArg')
        text=text.replace('(void*)i','(void*)(intptr_t)i')
    return text


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--output',required=True)
    args=parser.parse_args()
    folder=(ROOT/args.output).resolve()
    assert folder.is_relative_to(ROOT/'artifacts') and not folder.exists()
    folder.mkdir(parents=True)
    header=folder/'sqlite.h'
    header.write_text('#include "sqlite3.h"\ntypedef sqlite3 sqlite;\n', encoding='utf-8', newline='\n')
    library=native_library(ROOT)
    report=dict(kind='legacy-thread-drivers-sqlite3-reference',completed=False,
        nativeSha256=sha(library),compatibilityHeaderSha256=sha(header),runs=[])
    for number in (1,2):
        relative=f'test/threadtest{number}.c'
        original=ROOT/'vendor/sqlite/source'/relative
        text=original.read_text(); modern=modern_driver(number,text)
        source=folder/f'threadtest{number}.c';source.write_text(modern, encoding='utf-8', newline='\n')
        binary=folder/f'threadtest{number}'
        command=['cc','-O2','-I'+str(folder),'-I'+str(ROOT/'vendor/sqlite/amalgamation'),
            str(source),str(library),'-lpthread','-o',str(binary)]
        with (folder/f'build-{number}.log').open('w') as output:
            subprocess.run(command,stdout=output,stderr=subprocess.STDOUT,check=True)
        work=folder/f'run-{number}';work.mkdir()
        start=time.monotonic();log=work/'run.log'
        with log.open('w') as output:
            result=subprocess.run([str(binary)],cwd=work,stdout=output,stderr=subprocess.STDOUT,timeout=240)
        output=log.read_text()
        row=dict(source=relative,sourceSha256=sha(original),modernSourceSha256=sha(source),
            patches=patches(text,modern),binarySha256=sha(binary),compileCommand=command,
            exitCode=result.returncode,seconds=time.monotonic()-start,logSha256=sha(log),completed=False)
        if number==1:
            starts=re.findall(r'^(\d\.testdb-\d): START$',output,re.M)
            ends=re.findall(r'^(\d\.testdb-\d): END$',output,re.M)
            expected=[f'{i%2+1}.testdb-{(i+2)//2}' for i in range(10)]
            row.update(starts=starts,ends=ends)
            row['completed']=result.returncode==0 and sorted(starts)==sorted(ends)==sorted(expected)
        else:
            row['completed']=result.returncode==0 and 'Everything seems ok.' in output and all(
                f'Worker {i} finished' in output and f'{i}: 10000' in output for i in range(5))
            check=subprocess.run([str(ROOT/'artifacts/native/enabled/sqlite3'),str(work/'test.db'),
                "PRAGMA integrity_check; SELECT count(*),sum(x IS NOT 'bogus data') FROM t1;"],
                capture_output=True,text=True,check=True)
            row['finalNativeRows']=check.stdout.strip().splitlines()
            assert row['finalNativeRows'][0]=='ok'
            count,bad=map(int,row['finalNativeRows'][1].split('|'))
            assert 0<count<=50000 and bad==0
        report['runs'].append(row)
        (folder/'report.json').write_text(json.dumps(report,indent=2)+'\n', encoding='utf-8', newline='\n')
        assert row['completed'],row
    report['completed']=True
    report['boundary']='SQLite-2 header/type spelling is aliased to SQLite 3. Threadtest1 uses SQLite-owned frees, modern AVG text (101.0/51.0), and joins all ten originally detached workers to prevent an early main-thread exit. Its original ~2.5 ms busy allowance failed a read in receipt 706; the same callback now permits two seconds, without changing workers, SQL, loops or assertions. Threadtest2 pointer/integer casts are made width-safe. Native synchronous settings remain. This is an explicit compatibility-corrected reference, not unchanged-source execution.'
    (folder/'report.json').write_text(json.dumps(report,indent=2)+'\n', encoding='utf-8', newline='\n')
    print(json.dumps(dict(completed=True,seconds=[r['seconds'] for r in report['runs']])))


if __name__=='__main__': main()
