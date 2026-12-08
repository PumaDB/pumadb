#!/usr/bin/env python3
"""Compile and execute the unchanged, source-pinned standalone C regression."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[2]
SOURCE = 'test/c/snprintf1.c'
SOURCE_SHA = '95194cabf9dd369023ae32fc8ae2fac64401b63aff9953e69f8c9e3434de020b'


def run(output):
    output.mkdir(parents=True, exist_ok=False)
    source = ROOT/'vendor/sqlite/source'/SOURCE
    digest = lambda p: hashlib.sha256(p.read_bytes()).hexdigest()
    assert digest(source) == SOURCE_SHA, 'Original snprintf regression changed'
    native = ROOT/'artifacts/native/enabled'
    library = native/('sqlite3.dll' if os.name=='nt' else 'libsqlite3.dylib' if sys.platform=='darwin' else 'libsqlite3.so')
    executable = output/('snprintf1.exe' if os.name=='nt' else 'snprintf1')
    # Use the same native compiler/runtime as the reference build. LLVM-MinGW
    # links the reference DLL directly; it does not produce an MSVC import lib.
    compiler = 'clang' if os.name=='nt' or sys.platform=='darwin' else 'cc'
    command = [compiler, '-O2', str(source), '-I', str(ROOT/'vendor/sqlite/amalgamation'),
               str(library), '-o', str(executable)]
    with (output/'build.log').open('w') as log:
        subprocess.run(command, check=True, stdout=log, stderr=subprocess.STDOUT, timeout=120)
    if os.name=='nt':
        shutil.copy2(library, executable.parent/library.name)
    result = subprocess.run([str(executable)], capture_output=True, text=True, timeout=30, check=True)
    expected = "size 17: '2023.000'\nsize 16: '2023.000'\n"
    assert result.stdout==expected and not result.stderr, (result.stdout,result.stderr)
    report = dict(source=SOURCE, sourceSha256=digest(source), nativeSha256=digest(library),
                  executableSha256=digest(executable), capacities=[17,16], passed=2, exitCode=result.returncode, stdout=result.stdout)
    (output/'report.json').write_text(json.dumps(report,indent=2)+'\n', encoding='utf-8', newline='\n')
    return report


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--output', type=Path, required=True)
    print(json.dumps(run(parser.parse_args().output.resolve())))
