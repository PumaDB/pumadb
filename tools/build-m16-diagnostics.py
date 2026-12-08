#!/usr/bin/env python3
"""Build the isolated macOS M16 batch timer, leaving M15 libraries unchanged."""
import hashlib,json,subprocess
from pathlib import Path
root=Path(__file__).resolve().parents[1]
source=root/'tools/native/m16-diagnostics.c';directory=root/'artifacts/native/m16-diagnostics';directory.mkdir(parents=True,exist_ok=True)
library=directory/'libpumadb_m16_diagnostics.dylib'
flags=['-O3','-DNDEBUG','-DSQLITE_ENABLE_FTS4','-DSQLITE_ENABLE_FTS5','-DSQLITE_ENABLE_RTREE','-DSQLITE_ENABLE_MATH_FUNCTIONS','-DSQLITE_ENABLE_PERCENTILE','-dynamiclib']
subprocess.run(['xcrun','clang',*flags,str(source),'-o',str(library)],check=True)
paths=[source,root/'tools/native/m15-diagnostics.c',root/'tools/native/benchmark-clock.h',root/'vendor/sqlite/amalgamation/sqlite3.c',library]
(directory/'metadata.json').write_text(json.dumps({'flags':flags,'compiler':subprocess.check_output(['xcrun','clang','--version'],text=True),'hashes':{str(p.relative_to(root)):hashlib.sha256(p.read_bytes()).hexdigest() for p in paths}},indent=2)+'\n')
