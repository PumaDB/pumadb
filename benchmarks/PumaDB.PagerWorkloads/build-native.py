#!/usr/bin/env python3
"""Build the separate workload shim without changing the baseline helper."""
import hashlib
import json
import subprocess
from pathlib import Path

root = Path(__file__).resolve().parents[2]
output = root / 'artifacts/native/pager-workloads'
output.mkdir(parents=True, exist_ok=True)
flags = ['-O3', '-DNDEBUG', '-DSQLITE_ENABLE_FTS4', '-DSQLITE_ENABLE_FTS5', '-DSQLITE_ENABLE_RTREE', '-dynamiclib']
source = root / 'tools/native/pager-workloads.c'
subprocess.run(['xcrun', 'clang', *flags, str(source), '-o', str(output / 'libpumadb_pager_workloads.dylib')], check=True)
metadata = {
    'sourceId': json.loads((root / 'vendor/sqlite/upstream.json').read_text())['source_id'],
    'compiler': subprocess.check_output(['xcrun', 'clang', '--version'], text=True).strip(),
    'flags': flags,
    'helpersSha256': {name: hashlib.sha256((root / 'tools/native' / name).read_bytes()).hexdigest()
                      for name in ['pager-workloads.c', 'pager-investigation.c', 'pager-benchmark.c']},
}
(output / 'metadata.json').write_text(json.dumps(metadata, indent=2) + '\n')
print(output)
