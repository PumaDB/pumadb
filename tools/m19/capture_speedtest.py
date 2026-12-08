#!/usr/bin/env python3
"""Capture the complete default public C workload, including cold opens."""
import argparse
import hashlib
import json
from pathlib import Path
import subprocess
from admission import ROOT, sha
from host import compile_c, fixture, native_library


def capture(folder):
    folder.mkdir(parents=True, exist_ok=False)
    original = ROOT/'vendor/sqlite/source/test/speedtest1.c'
    source = original.read_text()
    # Expanded SQL is sometimes unterminated or ends in a line comment.
    # These are observer-only additions, with no SQL or loop-count changes.
    assert source.count('fprintf(g.pScript,"%s\\n",z);') == 2
    source = source.replace('fprintf(g.pScript,"%s\\n",z);', 'fprintf(g.pScript,"%s\\n;\\n",z);')
    assert source.count('g.db = dbAux;') == source.count('sqlite3_close(dbAux);') == 1
    source = source.replace('g.db = dbAux;', 'g.db = dbAux; if(g.pScript) fprintf(g.pScript,"-- m19-open-app\\n");')
    source = source.replace('sqlite3_close(dbAux);', 'sqlite3_close(dbAux); if(g.pScript) fprintf(g.pScript,"-- m19-close-app\\n");')
    observed = folder/'speedtest1-observed.c'
    observed.write_text(source, encoding='utf-8', newline='\n')
    native = native_library(ROOT)
    executable = fixture(folder, 'speedtest1')
    command = compile_c(ROOT, observed, executable, ['-DSQLITE_ENABLE_RTREE'])
    run = [str(executable),'--journal','WAL','--verify','--script',str(folder/'mix1.sql'),
           '--output',str(folder/'mix1.rows'),str(folder/'mix1.db')]
    with (folder/'native.log').open('w') as log: subprocess.run(run, stdout=log, stderr=subprocess.STDOUT, check=True)
    lines = (folder/'mix1.sql').read_text().splitlines()
    stages = [line for line in lines if line.startswith('-- begin test ')]
    assert len(stages) == sum(line.startswith('-- end test ') for line in lines)
    assert lines.count('-- m19-open-app') == lines.count('-- m19-close-app') == 300
    result = dict(source='test/speedtest1.c', sourceSha256=sha(original), observerSha256=sha(observed),
        nativeSha256=sha(native), compile=command, command=run, defaultSize=100,
        scriptSha256=sha(folder/'mix1.sql'), originalRowsSha256=sha(folder/'mix1.rows'),
        logSha256=sha(folder/'native.log'), stages=stages, coldOpens=300,
        replayBoundary='Full expanded SQL and cold opens; replay prepares each expanded call. It is a correctness companion, not native C prepared-loop timing parity. SQL random/randomblob use a paired deterministic fixture; native original verification is separate.')
    (folder/'capture.json').write_text(json.dumps(result,indent=2)+'\n', encoding='utf-8', newline='\n')
    return result


if __name__ == '__main__':
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--output',type=Path,required=True)
    args=parser.parse_args()
    print(json.dumps(capture(args.output.resolve()),indent=2))
