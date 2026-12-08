#!/usr/bin/env python3
"""Original --all wordcount loops, both collations, complete pinned input."""
import argparse
import json
from pathlib import Path
import subprocess
from admission import ROOT, sha
from host import compile_c, fixture, native_library


def capture(folder):
    folder.mkdir(parents=True,exist_ok=False)
    original=ROOT/'vendor/sqlite/source/test/wordcount.c'
    source=original.read_text()
    marker='while( allLoop(iMode, &iLoopCnt, &iMode2, &useWithoutRowid) ){'
    assert source.count(marker)==1
    source=source.replace(marker,marker+'\n    printf("-- begin test %d wordcount mode=%d without_rowid=%d\\n",iLoopCnt,iMode2,useWithoutRowid);')
    marker='} /* End the --all loop */'
    assert source.count(marker)==1
    source=source.replace(marker,'printf("SELECT word,cnt FROM wordcount ORDER BY word;\\n-- end test %d\\n",iLoopCnt);\n  '+marker)
    observed=folder/'wordcount-observed.c';observed.write_text(source, encoding='utf-8', newline='\n')
    native=native_library(ROOT)
    executable=fixture(folder, 'wordcount')
    compile_c(ROOT, observed, executable)
    # wordcount accepts a caller-selected document. Keep every byte/word in
    # this official fixture (including Tcl text); no word/population sampling.
    document=ROOT/'vendor/sqlite/source/test/genesis.tcl'
    commands=[]
    for collation in ('binary','nocase'):
        command=[str(executable),'--all','--trace','--journal','WAL']
        if collation=='nocase':command.append('--nocase')
        command += [str(folder/(collation+'.db')),str(document)]
        with (folder/(collation+'.sql')).open('w') as output, (folder/(collation+'.log')).open('w') as log:
            subprocess.run(command,stdout=output,stderr=log,check=True)
        commands.append(command)
    script=folder/'wordcount.sql'
    script.write_bytes((folder/'binary.sql').read_bytes()+(folder/'nocase.sql').read_bytes())
    stages=[line for line in script.read_text().splitlines() if line.startswith('-- begin test ')]
    assert len(stages)==28
    result=dict(name='wordcount',source='test/wordcount.c',sourceSha256=sha(original),observerSha256=sha(observed),
        nativeSha256=sha(native),document='test/genesis.tcl',documentSha256=sha(document),commands=commands,
        script=script.name,scriptSha256=sha(script),stages=stages,coldOpens=0,
        boundary='Complete original seven modes x rowid/WITHOUT ROWID x BINARY/NOCASE. Original --all recreates tables before query/delete too. Trace captures actual bound SQL; full contents are additionally compared at each phase. This is correctness replay, not native prepared-loop timing parity.')
    (folder/'capture.json').write_text(json.dumps(result,indent=2)+'\n', encoding='utf-8', newline='\n')
    print(json.dumps(result,indent=2))


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('--output',type=Path,required=True)
    capture(parser.parse_args().output.resolve())
