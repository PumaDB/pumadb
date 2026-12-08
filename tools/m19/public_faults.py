#!/usr/bin/env python3
"""Qualify original fuzzy inputs and all reached managed resource-fault positions."""
import argparse
from collections import Counter
import json
from pathlib import Path
import subprocess
from host import environment, fixture
from public_tcl import ROOT, SUITE, events, filehash


GENERATOR_START = 'Original fuzzy generator disables allocation failure before choosing input; managed resource injector is verified inactive'


def generated_sql(counts):
    """Recreate every attempted seed with SQLite's unchanged Tcl generator."""
    native = ROOT / 'artifacts/native/m19-testfixture'
    result = subprocess.run(
        [str(fixture(native)), str(ROOT/'tools/m19/fuzzy_candidates.tcl'), str(ROOT),
         *(str(count) for count in counts)],
        cwd=ROOT, env=environment(native), capture_output=True, text=True,
        encoding='utf-8', check=True, timeout=60)
    rows = [json.loads(line) for line in result.stdout.splitlines()]
    expected = [(family, seed) for family, count in enumerate(counts, 1) for seed in range(count)]
    assert [(row['family'], row['seed']) for row in rows] == expected, 'Native generator sequence drift'
    return {(row['family'], row['seed']): row['sql'] for row in rows}


def accepted_inputs(trace, selected):
    """Join each successful selection to both original fault schedules.

    A generated SELECT can succeed or raise datatype mismatch depending on its
    SQL RANDOMBLOB result. Verify all attempted seeds and the original acceptance
    rule, rather than treating one historical accepted population as universal.
    The historical 120 inputs remain independently owned by PublicCorpusPorts.
    """
    family = 0
    groups = []
    block = None
    pending_call = None
    accepted = None
    expected_blocks = {}

    def finish_group():
        assert pending_call is None and block is None and accepted is None, 'Incomplete fuzzy selection'
        assert groups[-1]['accepted'] == 40 and groups[-1]['blocks'] == 80, 'Incomplete fuzzy population'

    for event in events(trace):
        kind = event['kind']
        if kind == 'adaptation' and event['detail'] == GENERATOR_START:
            if family:
                finish_group()
            family += 1
            assert family <= 3, 'Repeated fuzzy family'
            groups.append(dict(attempts=[], accepted=0, blocks=0, prepared=False))
        elif kind == 'fts-fault-block-start':
            assert family and block is None and pending_call is None and accepted is not None, 'Fault without accepted input'
            mode = event['id'].removeprefix(accepted['id']+'-oom-')
            assert mode in accepted['remaining'], 'Missing, repeated or misidentified fuzzy fault schedule'
            block = event['id']
            expected_blocks[block] = accepted['sql']
        elif kind == 'fts-fault-block-end':
            assert block == event['id'] and event['detail'] == '0', 'Incomplete fuzzy fault block'
            accepted['remaining'].remove(block.removeprefix(accepted['id']+'-oom-'))
            groups[-1]['blocks'] += 1
            if not accepted['remaining']:
                accepted = None
            block = None
        elif kind == 'sql-start' and block is None and family:
            assert pending_call is None and accepted is None, 'Unfinished selection or omitted fuzzy schedule'
            pending_call = json.loads(event['detail'])
            assert pending_call['connection'] == 'db', 'Unexpected fuzzy connection'
        elif kind == 'sql-end' and block is None and family:
            end = json.loads(event['detail'])
            assert pending_call is not None and end['call'] == pending_call['call'], 'Unpaired fuzzy SQL result'
            assert end['connection'] == 'db' and end['tclCode'] in (0, 1), 'Invalid fuzzy SQL result'
            group = groups[-1]
            if not group['prepared']:
                assert pending_call['sql'] == selected[f'fuzzy_malloc-{family}-0']['prep'] and end['tclCode'] == 0, 'Original fuzzy setup drift'
                group['prepared'] = True
            else:
                group['attempts'].append(pending_call['sql'])
                if end['tclCode'] == 0:
                    accepted = dict(id=f"fuzzy_malloc-{family}-{group['accepted']}",
                                    sql=pending_call['sql'], remaining={'persistent', 'transient'})
                    group['accepted'] += 1
            pending_call = None
    assert family == 3, 'Missing fuzzy family'
    finish_group()
    counts = [max(len(group['attempts']), max(row['seed'] for row in selected.values()
              if row['id'].startswith(f'fuzzy_malloc-{index}-')) + 1)
              for index, group in enumerate(groups, 1)]
    original = generated_sql(counts)
    for index, group in enumerate(groups, 1):
        for seed, sql in enumerate(group['attempts']):
            assert sql == original[index, seed], f'Original fuzzy candidate drift: family {index}, seed {seed}'
    for row in selected.values():
        index = int(row['id'].split('-')[1])
        assert row['sql'] == original[index, row['seed']], 'Historical fuzzy seed drift'
    assert len(expected_blocks) == 240
    return expected_blocks, [len(group['attempts']) for group in groups]


def qualify(folder,configuration):
    report=json.loads((folder/'report-0-of-1.json').read_text())
    assert report['completed'] and report['configuration']==configuration
    run=report['runs'][0];assert run['path']=='test/fuzz_malloc.test'
    assert run['sha256']==filehash(ROOT/'vendor/sqlite/source/test/fuzz_malloc.test')
    engine=ROOT/f'tests/PumaDB.SqliteParityTests/Worker/bin/{configuration}/net10.0/PumaDB.dll'
    assert report['engineSha256']==filehash(engine),'Stale managed engine'
    back=run['backends'][0];assert back['complete'] and back['failed']==0 and not back['limit'] and not back.get('protocolError')
    selected={x['id']:x for x in json.loads((SUITE/'public-seeds/fuzz-malloc-inputs.json').read_text())}
    trace=folder/'test/fuzz_malloc.test/puma/events.jsonl'
    expected_blocks,attempts=accepted_inputs(trace,selected)
    blocks={};current=None;counts=Counter();faults=0;zero=0;complete=False
    for e in events(trace):
        assert not complete,'Events after source completion'
        if e['kind'] in ('unsupported','source-error'):raise AssertionError(e)
        if e['kind']=='fts-fault-block-start':
            assert e['id'] not in blocks
            current=e['id'];blocks[current]=dict(start=True,sql=None,end=False,positions=0,active=False,terminal=False)
        elif e['kind']=='sql-start' and current:
            sql=json.loads(e['detail'])['sql'];assert sql==expected_blocks[current],'Original accepted fuzzy input drift'
            blocks[current]['sql']=sql
        elif e['kind']=='fts-fault-start':
            assert current is not None
            assert not blocks[current]['active'] and not blocks[current]['terminal'],'Repeated or nested fault position'
            fields=e['detail'].split();position=int(fields[-1]);blocks[current]['positions']+=1
            assert position==blocks[current]['positions'],'Fault schedule sampled or repeated'
            blocks[current]['active']=True
        elif e['kind']=='fts-fault-stop':
            assert current is not None and blocks[current]['active'],'Unpaired fault stop'
            hits,visited=map(int,e['detail'].split());faults+=hits>0;zero+=hits==0
            assert 0<=hits<=visited,'Invalid fault counters'
            blocks[current]['active']=False;blocks[current]['terminal']=hits==0
        elif e['kind']=='fts-fault-block-end':
            assert current==e['id'] and e['detail']=='0'
            assert blocks[current]['terminal'] and not blocks[current]['active'],'Missing terminal no-fault execution'
            blocks[current]['end']=True;current=None
        elif e['kind']=='assertion-end':assert e['status']=='passed';counts['passed']+=1
        elif e['kind']=='complete':assert e['status']=='passed';complete=True
    assert complete and current is None,'Incomplete public fault source'
    assert len(blocks)==240 and all(v['end'] and v['sql'] is not None for v in blocks.values())
    assert zero==240,'Every transient/persistent schedule must reach its no-fault completion'
    original=ROOT/'artifacts/m19-public/fuzz-malloc-original/report.json'
    native=json.loads(original.read_text());n=native['runs'][0]
    assert native['completed'] and native['observer'] is False and n['complete'] and n['errors']==0 and n['exitCode']==0 and not n['limit']
    assert n['sourceSha256']==run['sha256'] and filehash(ROOT/n['log'])==n['logSha256']
    return dict(originalInputs=120,managedFaultBlocks=len(blocks),managedAssertions=counts['passed'],positionsWithFault=faults,positionsWithoutFault=zero,
                generatedCandidates=attempts,historicalInputDifferences=sum(sql!=selected[identity.split('-oom-')[0]]['sql'] for identity,sql in expected_blocks.items())//2,
                nativeAssertions=n['tests'],traceSha256=filehash(trace),nativeReportSha256=filehash(original))


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('folder',type=Path);parser.add_argument('--configuration',choices=['Debug','Release'],default='Release')
    args=parser.parse_args();print(json.dumps(qualify(args.folder,args.configuration),indent=2))
