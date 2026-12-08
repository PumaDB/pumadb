#!/usr/bin/env python3
"""Pin every input and raw receipt behind the complete M19.13 campaign evidence."""
import argparse
import json
from pathlib import Path
from host import native_library
from admission import ROOT, STATE, sha

BASE = ROOT / 'artifacts/m19-reconcile'
CAMPAIGNS = {
    'campaign/soak/native': 'native-soak-qualified.json',
    'campaign/soak/Normal': 'soak-normal-final-qualified.json',
    'campaign/soak/Full': 'soak-full-final-qualified.json',
    'campaign/mallocAll/native': 'malloc-native-qualified.json',
    'campaign/mallocAll/Normal': 'malloc-normal-complete-qualified.json',
    'campaign/mallocAll/Full': 'malloc-full-complete-qualified.json',
}
COMPANIONS = {
    **{'tcl/' + name: name + '-qualified.json' for name in ('speed1', 'speed2', 'speed3', 'speed4')},
    'tcl/speed1p': 'speed-prepared-qualified.json', 'tcl/speed4p': 'speed-prepared-qualified.json',
    'sql/speedtest1': 'c-speed-qualified.json', 'sql/wordcount': 'wordcount-qualified.json',
    'sql/startup-atrc': 'startup-qualified.json', 'sql/json-monitor': 'json-monitor-qualified.json',
}


def freeze():
    entries = {}; campaigns = []; companions = []; hashed = {}
    for key, filename in (CAMPAIGNS | COMPANIONS).items():
        proof = BASE / filename; document = json.loads(proof.read_text())
        assert document['complete'], key
        report = ROOT / document['report']; folder = report.parent
        assert sha(report) == document['reportSha256']
        files = {report, proof}
        def tree(path): files.update(item for item in path.rglob('*') if item.is_file())
        if key.startswith('campaign/'):
            assert key.split('/')[1:] == [document['kind'], document['backend']]
            files.update(folder / name for name in ('events.jsonl', 'stdout.log.gz', 'testfixture', 'campaign_native.tcl'))
            files.add(ROOT / 'vendor/sqlite/source/test' / (document['kind'] + '.test'))
            files.add(STATE / 'permutations.json')
            if document['backend'] != 'native':
                managed = folder.parent; files.add(managed / 'selection.json')
                tree(managed / 'harness'); tree(managed / 'sources')
                selection = json.loads((managed / 'selection.json').read_text())
                files.update(ROOT / 'vendor/sqlite/source/test' / name for name in selection['sources'])
                for child in document['children']:
                    path = managed / 'children' / f"{child['ordinal']:06d}"
                    # Actual receipt directory names also retain the source.
                    matches = list((managed / 'children').glob(f"{child['ordinal']:06d}-*"))
                    if matches: assert len(matches) == 1; path = matches[0]
                    files.update((path / 'report.json', path / 'events.jsonl.gz'))
                    assert sha(path / 'report.json') == child['reportSha256']
                    assert sha(path / 'events.jsonl.gz') == child['compressedEventsSha256']
            campaigns.append(dict(key=key, qualification=str(proof.relative_to(ROOT)), qualificationSha256=sha(proof),
                **{name: value for name, value in document.items() if name not in ('children',)}))
        elif key.startswith('tcl/'):
            assert any(source['source'] == 'test/' + key.split('/')[1] + '.test' for source in document['sources'])
            tree(folder / 'harness')
            for source in document['sources']:
                files.add(ROOT / 'vendor/sqlite/source' / source['source'])
                name = Path(source['source'])
                files.add(folder / name.stem / name.name)
                files.update(ROOT / run['events'] for run in source['runs'])
            companions.append(dict(key=key, qualification=str(proof.relative_to(ROOT)), qualificationSha256=sha(proof), **document))
        else:
            assert document['source'] == ('speedtest1-mix1' if key == 'sql/speedtest1' else key.split('/')[1])
            tree(folder / 'bin')
            raw = json.loads(report.read_text())
            for run in raw['runs']:
                script = Path(run['script']); capture = json.loads((script.parent / 'capture.json').read_text())
                # Pin original C results, compiled observer, complete caller
                # inputs and generator output, as well as the replay script.
                files.update(item for item in script.parent.iterdir() if item.is_file() and not item.name.endswith(('.db', '-wal', '-shm')))
                for item in capture.get('inputs', []): files.add(ROOT / 'vendor/sqlite/source' / item['path'])
                for name in ('source', 'document'):
                    if name in capture: files.add(ROOT / 'vendor/sqlite/source' / capture[name])
                files.add(folder / run['mode'] / run['source'] / 'records.jsonl.gz')
            files.add(native_library(ROOT))
            companions.append(dict(key=key, qualification=str(proof.relative_to(ROOT)), qualificationSha256=sha(proof), **document))
        for path in files:
            if path not in hashed: hashed[path] = sha(path)
        entries[key] = dict(qualification=str(proof.relative_to(ROOT)), sha256=sha(proof),
            files=[dict(path=str(path.relative_to(ROOT)), sha256=hashed[path]) for path in sorted(files)])
    corpus = json.loads((STATE / 'corpus.json').read_text())
    common = []
    for item in corpus['sqlite']['files']:
        path = ROOT / 'vendor/sqlite/source' / item['path']
        assert sha(path) == item['sha256'], 'Original source drift: ' + item['path']
        common.append(dict(path=str(path.relative_to(ROOT)), sha256=item['sha256']))
    common.append(dict(path=str((STATE / 'corpus.json').relative_to(ROOT)), sha256=sha(STATE / 'corpus.json')))
    return dict(complete=True, commonFiles=common, entries=entries), campaigns, companions


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__); parser.add_argument('--output', type=Path, required=True)
    args = parser.parse_args(); evidence, campaigns, companions = freeze()
    args.output.write_text(json.dumps(evidence, indent=2) + '\n')
    boundary = ('Complete original campaigns/companions, with original and adapted contracts explicit. '
        'Timings are separate diagnostics. Raw native/managed receipts and executed engine hashes remain separate; '
        'frozen evidence verification is not a fresh execution of the currently loaded engine.')
    for name, records in [('campaign-qualification.json', campaigns), ('companion-qualification.json', companions)]:
        (STATE / name).write_text(json.dumps(dict(complete=True, boundary=boundary, records=records,
            evidence=dict(path=str(args.output.resolve().relative_to(ROOT)), sha256=sha(args.output))), indent=2) + '\n')
    print('Frozen', len(evidence['entries']), 'complete campaign/companion owners')
