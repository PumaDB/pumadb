#!/usr/bin/env python3
"""Reject missing RTREE sources, guards, original assertions or execution proof."""
import argparse
import gzip
import json
import re
from pathlib import Path
from admission import ROOT, STATE, require, sha
from qualify_rtree import OWNER, stable_identity

SOURCE = ROOT / 'vendor/sqlite/source'
HELPERS = {'test/tester.tcl', 'test/permutations.test', 'test/malloc_common.tcl',
           'test/lock_common.tcl', 'ext/rtree/rtree_util.tcl', 'src/test_rtree.c',
           'ext/rtree/test_rtreedoc.c', 'ext/rtree/rtree_perf.tcl',
           'ext/rtree/viewrtree.tcl', 'ext/rtree/visual01.txt', 'ext/rtree/util/randomshape.tcl'}


def candidates(root):
    return {p.relative_to(root).as_posix() for p in (root / 'ext/rtree').glob('*.test')}


def guards(text):
    pattern = re.compile(r'\bifcapable\b|\brtree_int_only\b|G\(isquick\)|tcl_platform\(|\[permutation\]')
    return [dict(line=i, text=line.strip()) for i, line in enumerate(text.splitlines(), 1)
            if not line.lstrip().startswith('#') and pattern.search(line)]


def review_population(expected, reviews):
    seen = set()
    for item in reviews:
        path = item['path']
        require(path in expected and path not in seen, 'Unknown or duplicate RTREE source: ' + path)
        seen.add(path)
        require(item['status'] == 'complete' and item['remaining'] == [] and item['review'].strip(),
                'Unreviewed RTREE source: ' + path)
        require([dict(line=g['line'], text=g['text']) for g in item['guardReviews']] == item['guards'],
                'Unreviewed RTREE guard: ' + path)
        for guard in item['guardReviews']:
            require(guard['disposition'] in ('retained', 'excluded-profile', 'fixture') and guard['reason'].strip(),
                    'Unexplained RTREE guard: ' + path)
    require(seen == expected, 'Missing RTREE source: ' + ', '.join(sorted(expected - seen)))


def owned_population(owner):
    path = STATE / owner['populationFile']
    require(sha(path) == owner['populationSha256'], 'Original population file changed')
    with gzip.open(path, 'rt') as stream:
        data = json.load(stream)
    keys = {m + '/' + b for m in ('Normal', 'Full') for b in ('native', 'puma')}
    require(set(data['modern']) == keys and set(owner['profiles']) == keys | {'original/native'},
            'Missing unique WAL backend population')
    original = [(stable_identity(c[0]), c[1]) for c in data['original']]
    require(original and len(original) == len(set(original)), 'Missing/duplicate original occurrence')
    require(len(original) == owner['profiles']['original/native']['assertions'], 'Original count changed')
    for key, population in data['modern'].items():
        require([(stable_identity(c[0]), c[1]) for c in population] == original and
                len(population) == owner['profiles'][key]['assertions'], 'Lost/reordered original assertions')
    return len(original)


def receipt(item):
    path = ROOT / item['path']
    require(sha(path) == item['sha256'], 'Qualification receipt drift: ' + str(path))
    value = json.loads(path.read_text())
    require(value['complete'] is True, 'Incomplete qualification')
    source = ROOT / value['sourceReport']
    require(sha(source) == value['sourceReportSha256'], 'Execution receipt drift')
    return value, source


def check():
    reviews = json.loads((STATE / 'rtree-reviews.json').read_text())
    expected = candidates(SOURCE)
    review_population(expected, reviews['files'])
    owners = json.loads((STATE / 'rtree-schedules.json').read_text())['files']
    require(len(owners) == len(expected) - 1 and {o['path'] for o in owners} == expected - {'ext/rtree/rtree3.test'},
            'RTREE owner population mismatch')
    total = 0
    by_path = {o['path']: o for o in owners}
    for item in reviews['files']:
        path = SOURCE / item['path']
        require(sha(path) == item['sha256'] and len(path.read_text().splitlines()) == item['lines'], 'Source drift: ' + str(path))
        require(guards(path.read_text()) == item['guards'], 'Source guard drift: ' + str(path))
        if item['path'] in by_path:
            owner = by_path[item['path']]
            require(owner['sourceSha256'] == item['sha256'] and owner['owner'] == OWNER, 'Missing source owner')
            count = owned_population(owner)
            require(count == item['assertions'], 'Reviewed count drift')
            total += count
            for proof in owner['receipts'].values():
                require(sha(ROOT / proof['events']) == proof['sha256'], 'Execution events drift')
    require({h['path'] for h in reviews['helpers']} == HELPERS, 'Missing RTREE helper review')
    for helper in reviews['helpers']:
        require(sha(SOURCE / helper['path']) == helper['sha256'] and helper['review'].strip(), 'Helper review drift')
    driver = reviews['driver']
    require(driver['path'] == 'test/rtree.test' and sha(SOURCE / driver['path']) == driver['sha256'] and
            set(driver['children']) == expected, 'Suite driver lost children')
    schedule, source = receipt(reviews['schedules'])
    require({s['path']: s['assertions'] for s in schedule['sources']} ==
            {o['path']: o['profiles']['original/native']['assertions'] for o in owners}, 'Qualified source population differs')
    require(all(s['modes'] == ['Normal', 'Full'] for s in schedule['sources']), 'Missing durability')
    faults, fault_source = receipt(reviews['faults'])
    from run_rtree_faults import verify
    require(verify(fault_source) == faults, 'Fault population drift')
    require(schedule['engineSha256'] == faults['engineSha256'], 'Mixed final engines')
    return dict(complete=True, sources=len(expected), originalAssertions=total,
                managedWalAssertions=2*total, nativeFaultTests=faults['nativeTests'],
                managedFaultAssertions=sum(r['assertions'] for r in faults['managed']),
                sourceReport=str(source.relative_to(ROOT)), engineSha256=schedule['engineSha256'])


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--output', required=True)
    args = parser.parse_args()
    output = ROOT / args.output
    require(not output.exists(), 'Preserve audit receipts')
    result = check()
    output.write_text(json.dumps(result, indent=2) + '\n')
    print(json.dumps(result, indent=2))
