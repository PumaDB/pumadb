#!/usr/bin/env python3
"""Build an isolated SQLite query/maintenance diagnostic reference on macOS."""
import hashlib
import json
from pathlib import Path
import subprocess

root=Path(__file__).resolve().parents[1]
source=root/'tools/native/m15-diagnostics.c'
directory=root/'artifacts/native/m15-diagnostics'
directory.mkdir(parents=True,exist_ok=True)
library=directory/'libpumadb_m15_diagnostics.dylib'
flags=['-O3','-DNDEBUG','-DSQLITE_ENABLE_FTS4','-DSQLITE_ENABLE_FTS5','-DSQLITE_ENABLE_RTREE',
       '-DSQLITE_ENABLE_MATH_FUNCTIONS','-DSQLITE_ENABLE_PERCENTILE','-dynamiclib']
subprocess.run(['xcrun','clang',*flags,str(source),'-o',str(library)],check=True)
digest=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
proof=dict(compiler=subprocess.check_output(['xcrun','clang','--version'],text=True).strip(),flags=flags,
           sourceSha256=digest(source),amalgamationSha256=digest(root/'vendor/sqlite/amalgamation/sqlite3.c'),
           librarySha256=digest(library),sqliteSourceId=json.loads((root/'artifacts/native/enabled/metadata.json').read_text())['sourceId'])
(directory/'metadata.json').write_text(json.dumps(proof,indent=2)+'\n')
