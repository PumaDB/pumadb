"""Validate dynamic original and exhaustive WAL savepoint crash populations."""
import argparse
import json
from admission import ROOT, STATE, sha
from qualify_fts_faults import fault_events
from qualify_storage import assertions
from savepoint_crash_schedule import record, positions


def qualify(path):
    report = json.loads(path.read_text())
    assert report['completed'] and report['kind'] == 'storage-complete-schedules'
    owner = record()
    for name, digest in report['harnessFiles'].items():
        assert sha(path.parent/'harness'/name) == digest
    runs = [run for run in report['runs'] if run['path'] == owner['path']]
    assert len(runs) == 3 and {r['mode'] for r in runs} == {'original','Normal','Full'}
    populations = []
    for run in runs:
        assert run['path'] == owner['path']
        original = run['mode'] == 'original'
        assert run['sourceSha256'] == owner['sourceSha256' if original else 'modernSourceSha256']
        assert [b['backend'] for b in run['backends']] == (['native'] if original else ['native','puma'])
        for backend in run['backends']:
            assert backend['complete'] and backend['exitCode'] == 0
            assert backend['discovered'] == backend['executed'] == backend['passed'] > 0
            assert not any(backend.get(k) for k in ('failed','excluded','unsupported','limit','protocolError'))
            events = ROOT/backend['events']
            assert sha(events) == backend['eventsSha256']
            assert sha(events.parent.parent/'savepoint4.test') == run['sourceSha256']
            population = assertions(events)
            assert len(population) == backend['passed']
            for phase, rounds in ((1,25),(2,13)):
                assert (f'savepoint4-{phase}',1) in population
                assert all((f'savepoint4-{phase}.{r}.2',1) in population for r in range(1,rounds+1))
            proof = {} if original else positions(fault_events(events),backend['backend']=='puma')
            populations.append(dict(profile=run['mode']+'/'+backend['backend'], assertions=len(population),
                events=backend['events'], eventsSha256=sha(events), **proof))
    assert {r['profile'] for r in populations} == {'original/native','Normal/native','Full/native','Normal/puma','Full/puma'}
    owner['evidence'] = dict(report=path.relative_to(ROOT).as_posix(),reportSha256=sha(path),
        engineSha256=report['engineSha256'],populations=populations)
    return owner


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('report')
    parser.add_argument('--admit',action='store_true')
    args = parser.parse_args()
    result = qualify(ROOT/args.report)
    if args.admit: (STATE/'storage-savepoint-crash.json').write_text(json.dumps(result,indent=2)+'\n')
    print(json.dumps(result['evidence'],indent=2))
