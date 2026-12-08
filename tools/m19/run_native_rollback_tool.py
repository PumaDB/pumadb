#!/usr/bin/env python3
"""Run the unchanged rollback-test tool's new/check/WAL-crash workflows."""
import argparse
import json
import subprocess
import sys
from admission import ROOT, sha
from host import compile_c, fixture, native_library


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--output', required=True)
    args = parser.parse_args()
    destination = (ROOT / args.output).resolve()
    assert destination.is_relative_to(ROOT / 'artifacts') and not destination.exists()
    destination.mkdir(parents=True)
    source = ROOT / 'vendor/sqlite/source/tool/rollback-test.c'
    library = native_library(ROOT)
    binary = fixture(destination, 'rollback-test')
    command = compile_c(ROOT, source, binary)
    report = dict(kind='original-native-rollback-tool-wal', completed=False,
                  sourceSha256=sha(source), nativeSha256=sha(library), binarySha256=sha(binary),
                  compileCommand=command, runs=[])
    for encoding in ('utf8', 'utf16le', 'utf16be'):
        path = destination/(encoding+'.db')
        commands = [['new', '-'+encoding, '-pagesize=1024'], ['check'], ['crash', '-wal'], ['check']]
        for i, arguments in enumerate(commands):
            log = destination/f'{encoding}-{i}.log'
            with log.open('w') as output:
                result = subprocess.run([str(binary), *arguments, str(path)], cwd=destination,
                                        stdout=output, stderr=subprocess.STDOUT, timeout=30)
            text = log.read_text()
            complete = result.returncode == 0 and (arguments[0] != 'check' or text.strip() == 'Ok')
            report['runs'].append(dict(encoding=encoding, arguments=arguments, exitCode=result.returncode,
                                      complete=complete, logSha256=sha(log)))
        header = path.read_bytes()[:100]
        assert int.from_bytes(header[56:60], 'big') == ('utf8','utf16le','utf16be').index(encoding)+1
        report.setdefault('actualPageSizes', {})[encoding] = int.from_bytes(header[16:18], 'big')
    report['completed'] = all(run['complete'] for run in report['runs'])
    report['boundary'] = 'Only rollback-journal crash selectors omitted; page-size option has original PRAGMA pagesize typo and does not select geometry.'
    (destination/'report.json').write_text(json.dumps(report, indent=2)+'\n', encoding='utf-8', newline='\n')
    print(json.dumps(dict(completed=report['completed'], runs=len(report['runs']))))
    if not report['completed']: raise SystemExit(1)


if __name__ == '__main__': main()
