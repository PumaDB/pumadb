#!/usr/bin/env python3
"""Build fixed-ABI wrappers plus verbatim pinned fuzzcheck decoder functions."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[2]


def function(source, signature):
    begin = source.index(signature)
    # Each selected upstream definition closes at column zero. Nested blocks
    # are indented; reject source drift instead of extracting a partial body.
    end = source.index('\n}', begin) + 2
    return source[begin:end] + '\n'


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--output', type=Path, required=True)
    args = parser.parse_args(); output = args.output.resolve(); output.mkdir(parents=True, exist_ok=True)
    source = (ROOT/'vendor/sqlite/source/test/fuzzcheck.c').read_text()
    fragments = ['#define MX_FILE_SZ 10000000\nstatic int eVerbosity = 0;\n']
    for signature in ['static unsigned char hexToInt(', 'static int isOffset(', 'static int decodeDatabase(', 'static int isDbSql(']:
        fragments.append(function(source, signature))
    generated = output/'public-fuzz-decode.inc'; generated.write_text('\n'.join(fragments), encoding='utf-8', newline='\n')
    native = ROOT/'artifacts/native/enabled'
    original = ROOT/'tools/m19/fixtures/public-fuzz.c'
    includes = [str(ROOT/'vendor/sqlite/amalgamation'), str(output)]
    if os.name == 'nt':
        command = ['clang', '-O2', '-shared', *['-I'+p for p in includes], str(original),
                   str(native/'sqlite3.dll'), '-o', str(output/'pumadb_public_fuzz.dll')]
    else:
        mac = sys.platform == 'darwin'
        command = ['clang' if mac else 'cc', '-O2', '-dynamiclib' if mac else '-shared', '-fPIC',
                   *['-I'+p for p in includes], str(original), str(native/('libsqlite3.dylib' if mac else 'libsqlite3.so')),
                   '-o', str(output/('libpumadb_public_fuzz.dylib' if mac else 'libpumadb_public_fuzz.so'))]
    subprocess.run(command, check=True, cwd=output)
    (output/'public-fuzz-build.json').write_text(json.dumps(dict(command=command,
        sourceSha256=hashlib.sha256(source.encode()).hexdigest(), decoderSha256=hashlib.sha256(generated.read_bytes()).hexdigest()), indent=2)+'\n', encoding='utf-8', newline='\n')


if __name__ == '__main__': main()
