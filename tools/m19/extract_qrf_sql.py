#!/usr/bin/env python3
"""Extract every QRF SQL input using Tcl's actual variables and loop semantics.

This extracts inputs only: it does not execute SQLite or grant upstream renderer
assertion credit. M19RendererSqlTests independently executes the resulting complete
SQL stream on both engines, including every one of qrf04's 59 loop iterations.
"""
import argparse
import hashlib
import json
from pathlib import Path
import subprocess

ROOT = Path(__file__).resolve().parents[2]
OUTPUT = ROOT / 'tests/PumaDB.SqliteParityTests/UpstreamM19/qrf-sql-inputs.json'
CAPTURE = r'''
set argv0 $::env(M19_QRF_INPUT)
set current setup
rename puts original_puts
proc puts args {}
rename source original_source
proc source args {}
proc finish_test {} {}
proc hex {text} {binary scan [encoding convertto utf-8 $text] H* result; return $result}
proc save_sql {sql} {
  original_puts "SQL\t[hex $::current]\t[hex $sql]"
}
proc db {method args} {
  if {$method eq "close"} return
  if {$method eq "eval"} {save_sql [lindex $args 0]; return ""}
  if {$method ne "format"} {error "Unreviewed QRF method: $method"}
  set found 0
  foreach arg $args {
    if {[regexp -nocase {^\s*(SELECT|WITH|INSERT|EXPLAIN)\s+\S} $arg]} {save_sql $arg; incr found}
  }
  if {$found != 1} {error "Expected exactly one QRF SQL input: $args"}
  return ""
}
proc do_execsql_test {id sql args} {set ::current $id; save_sql $sql}
proc do_test {id script expected} {
  set ::current $id
  uplevel 1 $script
}
if {[catch {original_source -encoding utf-8 $argv0} message options]} {
  original_puts stderr [dict get $options -errorinfo]
  exit 1
}
'''


def extract():
    import os
    files = []
    for number in range(1, 7):
        path = f'test/qrf0{number}.test'
        source = ROOT / 'vendor/sqlite/source' / path
        completed = subprocess.run(['tclsh'], input=CAPTURE, text=True, capture_output=True,
            env={**os.environ, 'M19_QRF_INPUT': str(source)}, check=True)
        rows = []
        for line in completed.stdout.splitlines():
            marker, identity, sql = line.split('\t')
            assert marker == 'SQL'
            text = bytes.fromhex(sql).decode()
            # The macOS system Tcl 8.5 source decoder treats four-byte UTF-8
            # as Latin-1 bytes. Preserve the pinned SQL source's actual Unicode
            # scalars rather than importing that old interpreter limitation.
            for scalar in set(source.read_text()) :
                if ord(scalar) > 0xffff:
                    text = text.replace(scalar.encode().decode('latin1'), scalar)
            rows.append(dict(id=bytes.fromhex(identity).decode(), sql=text))
        files.append(dict(path=path, sourceSha256=hashlib.sha256(source.read_bytes()).hexdigest(),
                          sqlInputs=len(rows), commands=rows))
    return dict(schemaVersion=1, boundary=__doc__.strip(), files=files)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--check', action='store_true')
    args = parser.parse_args()
    data = json.dumps(extract(), ensure_ascii=False, indent=2) + '\n'
    if args.check:
        assert OUTPUT.read_text() == data, 'Original QRF input population drift'
    else:
        OUTPUT.write_text(data)
    print([(f['path'], f['sqlInputs']) for f in json.loads(data)['files']])


if __name__ == '__main__':
    main()
