#!/usr/bin/env python3
"""Profile every original FTS lookup and assigned extension read in separate processes."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
from datetime import datetime, timezone

ROOT = Path(__file__).resolve().parents[1]


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--engine', required=True, help='WORK-only instrumented engine directory')
    parser.add_argument('--summary', required=True, help='Complete clean original summary prefix')
    parser.add_argument('--prefix', required=True)
    args = parser.parse_args()
    results = ROOT / 'benchmarks/results'
    summary_path = results / (args.summary + '-summary.json')
    summary = json.loads(summary_path.read_text())
    ledger = json.loads((results / 'm17-inventory-ledger.json').read_text())
    target = ROOT / 'artifacts/performance' / args.prefix
    assert not target.exists(), target
    shutil.copytree(ROOT / 'benchmarks/PumaDB.SqlBench/bin/Release/net10.0', target)
    for name in ('PumaDB.dll', 'PumaDB.pdb'):
        shutil.copy2(ROOT / args.engine / name, target / name)
    cases = [(row['scenario'], '--fts-lookup', {'PUMADB_FTS_LOOKUP_ONLY': row['scenario']})
             for row in summary['measurements'] if row['family'] == 'fts-lookup']
    assert len(cases) == 49
    for row in ledger['measurements']:
        if row['family'] == 'extensions' and row['primaryOwner'] == 'M17.6' and row['initialTarget']:
            module, workload, *_ = row['scenario'].split(' / ')
            cases.append((module + '-' + workload, '--extensions',
                          {'PUMADB_EXTENSIONS_ONLY': module, 'PUMADB_EXTENSION_CASES': workload}))
    assert len(cases) == 60
    cases += [('contentless-maintenance', '--fts-maintenance', {'PUMADB_FTS_MEMORY_INFO': '1'}),
              ('fts4-completion', '--m16-fts4-diagnostics', {}),
              ('fts5-completion', '--m15-merge-diagnostics', {}),
              ('large-update', '--m15-extensions-diagnostics', {'PUMADB_M15_DIAGNOSTIC_ONLY': 'fts5_large_update'}),
              ('complete-phrase', '--m15-extensions-diagnostics', {'PUMADB_M15_DIAGNOSTIC_ONLY': 'phrase_cold_complete,phrase_warm_history'})]
    proof = dict(kind='m17-fts-instrumented-work', engineSha256=digest(target / 'PumaDB.dll'),
                 cleanSummary=dict(path=str(summary_path.relative_to(ROOT)), sha256=digest(summary_path)),
                 sourceFiles={str(p.relative_to(ROOT)): digest(p) for p in (ROOT / 'src/PumaDB').rglob('*.cs')
                              if not {'obj', 'bin'}.intersection(p.parts)},
                 archiveFiles={str(p.relative_to(ROOT)): digest(p) for p in target.iterdir() if p.is_file()},
                 nativeFiles={str(p.relative_to(ROOT)): digest(p) for p in (ROOT / 'artifacts/native').rglob('*.dylib')},
                 scope='WORK-only process totals include setup, warmups, preparation and cleanup. Timing is diagnostic only. Lookup fixtures are native-written; extension/maintenance totals include managed fixture ingestion. No phase SQL retention.', runs=[])
    manifest = results / (args.prefix + '-manifest.json')
    assert not manifest.exists(), manifest
    for name, flag, selection in cases:
        output = results / (args.prefix + '-' + name + '.json')
        work = results / (args.prefix + '-' + name + '-work.json')
        assert not output.exists() and not work.exists()
        env = {k: v for k, v in os.environ.items() if not k.startswith('PUMADB_')}
        env.update(DOTNET_TieredCompilation='0', PUMADB_WORK_DIAGNOSTICS=str(work), **selection)
        command = ['dotnet', str(target / 'PumaDB.SqlBench.dll'), flag, str(output)]
        with (target / (name + '.log')).open('x') as log:
            subprocess.run(command, cwd=ROOT, env=env, stdout=log, stderr=subprocess.STDOUT, check=True)
        raw = json.loads(output.read_text())
        assert raw['managedAssemblySha256'] == proof['engineSha256'] and work.exists()
        proof['runs'].append(dict(case=name, command=command, selection=selection,
                                 reports={str(p.relative_to(ROOT)): digest(p) for p in (output, work)}))
        manifest.write_text(json.dumps(proof, indent=2) + '\n')
        print(name, 'complete', flush=True)
    for name, sha in proof['archiveFiles'].items():
        assert digest(ROOT / name) == sha
    lines = ['# M17 FTS work attribution', '', proof['scope'], '',
             'Counters accumulate over the entire process. They are not per-query values,',
             'native VM steps, physical disk traffic, heap peaks, or acceptance timings.', '',
             '| Scenario | Structure reads | B-tree seeks | Decoded payload B | Segment decoded position B | Short leaf advances / single positions | Content reads | Document token B / tokens | Merged rows / output B |',
             '| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |']
    for run in proof['runs']:
        path = next(ROOT / p for p in run['reports'] if p.endswith('-work.json'))
        counts = json.loads(path.read_text())['counters']
        def cell(*keys):
            return ' / '.join(f'{counts.get(k, 0):,}' for k in keys)
        lines.append('| ' + run['case'] + ' | ' + ' | '.join([
            cell('FtsStructureReads'), cell('CursorSeeks'), cell('DecodedPayloadBytes'), cell('FtsPositionBytes'),
            cell('FtsShortLeafAdvances', 'FtsShortPositions'), cell('FtsContentReads'),
            cell('FtsTokenBytes', 'FtsTokens'), cell('FtsMergedRows', 'MergeOutputBytes')]) + ' |')
    lines += ['', 'All 49 original lookup controls are profiled, including the original 26 misses',
              'and the 23 initial ledger lookup targets assigned to M17.6. The 11 assigned',
              'extension read targets retain their setup-inclusive scope. Counts alone do not',
              'establish exclusive latency shares; clean paired timings and ownership/GC reports',
              'remain the acceptance evidence. MergeOutputBytes counts published data leaves;',
              'Position bytes cover FTS5 SegmentCursor.DecodePositions, not every FTS decoder.',
              'Token bytes/counts cover document ingestion, not query/auxiliary tokenization.',
              'FTS4 inline roots and separate directory/doclist-index metadata are excluded.',
              'The completion reports retain total index geometry separately.', '',
              f'[Hashed manifest](../../benchmarks/results/{manifest.name})', '']
    (ROOT / 'docs/performance' / ('performance-' + args.prefix + '.md')).write_text('\n'.join(lines))
    proof['completedUtc'] = datetime.now(timezone.utc).isoformat()
    manifest.write_text(json.dumps(proof, indent=2) + '\n')


if __name__ == '__main__':
    main()
