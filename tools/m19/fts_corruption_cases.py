"""Individually reviewed corrupted-image timing/diagnostic equivalents.

These contracts never apply to healthy inputs or accept arbitrary errors.
The unchanged native originals retain their exact goldens separately.
"""
import collections
import ctypes
from tcl_runtime import library as tcl_library
import hashlib
import json
import re
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
FILE = ROOT / 'tests/PumaDB.SqliteParityTests/UpstreamM19/fts-corruption-cases.json'
SOURCES = {'test/fts3corrupt4.test', 'ext/fts5/test/fts5corrupt3.test', 'ext/fts5/test/fts5corrupt5.test'}


def require(value, message):
    if not value:
        raise ValueError(message)


def profile(source):
    require(source in SOURCES, 'Unreviewed corruption equivalent source')
    item = json.loads(FILE.read_text())['sources'][source]
    require(item['sourceSha256'] == hashlib.sha256((ROOT/'vendor/sqlite/source'/source).read_bytes()).hexdigest(),
            'Corruption equivalent source drift')
    require(item['review'] and item['cases'], 'Missing corruption review')
    for case in item['cases']:
        require(case['reason'] and case['calls'] and set(case['outcomes']) == {'native', 'puma'}, 'Incomplete corruption case')
        if 'batch' in case:
            batch = case['batch']
            require(''.join(batch['parts']) == batch['sql'] and all(part.strip() for part in batch['parts']),
                    'Corruption batch input drift')
    return item


def port(source, text):
    """Replace only source-hashed assertion occurrences; retain their commands."""
    rules = {(c['id'], c['occurrence']): c for c in profile(source)['cases']}
    require(len(rules) == len(profile(source)['cases']), 'Duplicate corruption owner')
    prefix = Path(source).stem+'-'
    tcl = tcl_library()
    tcl.Tcl_CommandComplete.argtypes = [ctypes.c_char_p]
    tcl.Tcl_CommandComplete.restype = ctypes.c_int
    lines, counts, seen = text.splitlines(keepends=True), collections.Counter(), set()
    i = 0
    while i < len(lines):
        match = re.match(r'do_(?:catchsql|execsql)_test\s+(\S+)|do_test\s+(\S+)', lines[i])
        if not match:
            i += 1
            continue
        suffix = match[1] or match[2]
        identity = prefix+suffix
        counts[identity] += 1
        key = identity, counts[identity]
        j = i+1
        while not tcl.Tcl_CommandComplete(''.join(lines[i:j]).encode()):
            j += 1
        if key in rules:
            case = rules[key]
            require(hashlib.sha256(''.join(lines[i:j]).encode()).hexdigest() == case['statementSha256'],
                    'Corruption assertion source drift: '+str(key))
            replacement = 'do_test '+suffix+' {m19_fts_corrupt_case {'+case['command']+'}} 1\n'
            require(tcl.Tcl_CommandComplete(replacement.encode()), 'Invalid owned Tcl command')
            lines[i:j] = [replacement]+['\n']*(j-i-1)
            seen.add(key)
        i = j
    require(seen == rules.keys(), 'Missing corruption assertion occurrence')
    return ''.join(lines)


def apply(events, source, backend):
    """Validate every raw result before projecting reviewed differences."""
    cases = profile(source)['cases']
    rules = {(c['id'], c['occurrence']): c for c in cases}
    require(len(rules) == len(cases) and backend in ('native','puma'), 'Invalid corruption owner')
    counts, seen, result = collections.Counter(), set(), []
    active = None
    call = None
    ordinal = 0
    rows = []
    observed = False
    for event in events:
        kind, identity = event['kind'], event['id']
        output = event
        if kind == 'assertion-start':
            require(active is None, 'Nested corruption assertion')
            counts[identity] += 1
            key = identity, counts[identity]
            if key in rules:
                case = rules[key]
                require(key not in seen and all(tuple(d) in seen for d in case['dependencies']),
                        'Missing corruption predecessor or repeated occurrence')
                d = json.loads(event['detail'])
                require(d['command'] == 'm19_fts_corrupt_case {'+case['command']+'}' and d['expected'] == '1',
                        'Corruption assertion body drift')
                active = key
                ordinal = 0
                observed = False
        elif active is not None:
            require(identity == active[0], 'Corruption event owner drift')
            case = rules[active]
            if kind in ('sql-start','typed-row','sql-end'):
                require(ordinal < len(case['calls']) and not observed, 'Additional corruption SQL call')
                rule = case['calls'][ordinal]
                expected = rule[backend]
                d = json.loads(event['detail'])
                if kind == 'sql-start':
                    require(call is None and all(d[k] == rule[k] for k in ('sql','connection','parameters')),
                            'Corruption SQL/binding/connection drift')
                    call = d['call']
                    rows = []
                else:
                    require(call is not None and d['call'] == call, 'Corruption result call drift')
                    if kind == 'typed-row':
                        rows.append(dict(columns=d['columns'],row=[{k:c[k] for k in ('Type','Value')} for c in d['row']]))
                        continue
                    require(rows == expected['rows'] and all((int(d[k]) if k == 'extended' else d[k]) == expected[k]
                            for k in ('tclCode','extended','error')), 'Corruption result/code/diagnostic drift: '+str(active))
                    d.update(tclCode=0, extended=0, error='')
                    output = event | dict(detail=json.dumps(d))
                    ordinal += 1
                    call = None
            elif kind == 'observation':
                require(call is None and ordinal == len(case['calls']) and not observed and
                        json.loads(event['detail']) == dict(returnCode=0,value='1'), 'Corruption assertion outcome drift')
                observed = True
            elif kind == 'assertion-end':
                require(call is None and ordinal == len(case['calls']) and observed and event['status'] == 'passed',
                        'Incomplete corruption equivalent')
                seen.add(active)
                active = None
        result.append(output)
    require(active is None and seen == rules.keys(), 'Missing corruption equivalent population')
    return result


def validate_blob_inputs(manifest=None):
    """Bind the complete random input population to an original native capture."""
    from contextlib import closing
    import sqlite3
    directory = FILE.parent/'fts-native-images'
    manifest = manifest or json.loads((directory/'fts5corrupt3-31.1.json').read_text())
    original = ROOT/'vendor/sqlite/source/ext/fts5/test/fts5corrupt3.test'
    require(manifest['source'] == 'ext/fts5/test/fts5corrupt3.test' and
            manifest['sourceSha256'] == hashlib.sha256(original.read_bytes()).hexdigest() and
            manifest['originalAssertions'] == 2021 and manifest['phase'] == '31.1' and
            manifest['rows'] == 82 and manifest['lengths'] == [2829]*72+[3000]*10,
            'Native FTS blob input source/population drift')
    capture = ROOT/manifest['capture']
    script = (capture/'fts5corrupt3.test').read_text()
    marker = 'do_catchsql_test 31.2 {'
    # The immutable capture records its original machine's absolute path.
    # Validate the exact inserted statement without requiring this checkout
    # to occupy that same path on another development or validation host.
    paths = re.findall(r'db backup \{([^\n{}]+/phase-31\.1\.db)\}\n\n'+re.escape(marker), script)
    require(len(paths) == 1, 'Native FTS blob capture boundary drift')
    expected = original.read_text().replace(marker, 'db backup {'+paths[0]+'}\n\n'+marker)
    require(script == expected and hashlib.sha256(script.encode()).hexdigest() == manifest['captureSourceSha256'],
            'Native FTS blob capture changed original setup')
    for filename, field in (('events.jsonl','captureEventsSha256'),('phase-31.1.db','captureImageSha256')):
        require(hashlib.sha256((capture/filename).read_bytes()).hexdigest() == manifest[field],
                'Native FTS blob capture receipt drift')
    require(manifest['file'] == 'fts5corrupt3-31.1.blob', 'Native FTS blob filename drift')
    raw = (directory/manifest['file']).read_bytes()
    require(len(raw) == manifest['bytes'] == 233688 and hashlib.sha256(raw).hexdigest() == manifest['sha256'] and
            hashlib.md5(raw).hexdigest() == manifest['md5'], 'Native FTS blob byte provenance drift')
    with closing(sqlite3.connect((capture/'phase-31.1.db').as_uri()+'?mode=ro', uri=True)) as connection:
        rows = connection.execute('SELECT id,typeof(c0),c0,c1,c2 FROM t1_content ORDER BY id').fetchall()
    require(len(rows) == 82 and all(row[0] == i+1 and row[1] == 'blob' and
            len(row[2]) == manifest['lengths'][i] and row[3:] == (None,None) for i,row in enumerate(rows)) and
            raw == b''.join(row[2] for row in rows), 'Native FTS blob original row drift')
    from qualify_fts_schedules import assertions
    with (capture/'events.jsonl').open() as stream:
        require(len(assertions([json.loads(line) for line in stream])) == 2021,
                'Incomplete native FTS blob capture')


def validate_reader_images(manifest=None):
    """Verify original-history snapshots, not reconstructions from live rows."""
    directory = FILE.parent/'fts-native-images'
    manifest = manifest or json.loads((directory/'fts5corrupt3.json').read_text())
    original = ROOT/'vendor/sqlite/source/ext/fts5/test/fts5corrupt3.test'
    require(manifest['source'] == 'ext/fts5/test/fts5corrupt3.test' and
            manifest['sourceSha256'] == hashlib.sha256(original.read_bytes()).hexdigest() and
            manifest['originalAssertions'] == 2021, 'Native FTS image source/population drift')
    capture = ROOT/manifest['capture']
    script = (capture/'fts5corrupt3.test').read_text()
    require(hashlib.sha256(script.encode()).hexdigest() == manifest['captureSourceSha256'], 'Native FTS image capture source drift')
    require(hashlib.sha256((capture/'events.jsonl').read_bytes()).hexdigest() == manifest['captureEventsSha256'],
            'Native FTS image capture receipt drift')
    expected = original.read_text()
    for phase, marker in (('3.6','do_3_test 3.6'), ('3.10','do_3_test 3.10'), ('4.0','set nErr 0')):
        matches = re.findall(r'db backup \{([^\n{}]+/phase-'+re.escape(phase)+r'\.db)\}\n\n'+re.escape(marker), script)
        require(len(matches) == 1, 'Native FTS image boundary drift')
        expected = expected.replace(marker, 'db backup {'+matches[0]+'}\n\n'+marker)
    require(script == expected, 'Native FTS image capture changed original setup')
    fixtures = manifest['fixtures']
    require([f['phase'] for f in fixtures] == ['3.6','3.10','4.0'], 'Native FTS image phase population drift')
    for entry in fixtures:
        require(entry['file'] == 'fts5corrupt3-'+entry['phase']+'.db', 'Native FTS image filename drift')
        raw = (directory/entry['file']).read_bytes()
        require(len(raw) == entry['bytes'] and hashlib.sha256(raw).hexdigest() == entry['sha256'] and
                hashlib.md5(raw).hexdigest() == entry['md5'] and raw == (capture/('phase-'+entry['phase']+'.db')).read_bytes(),
                'Native FTS image byte provenance drift')
    # Complete original execution, including all 304/497 mutation assertions.
    from qualify_fts_schedules import assertions
    with (capture/'events.jsonl').open() as stream:
        events = [json.loads(line) for line in stream]
    require(len(assertions(events)) == 2021, 'Incomplete native FTS image capture')


def observed(events, source, backend):
    """Validate discarded/regex-accepted outputs without altering the goldens."""
    review = profile(source)['observed']
    rules = {r['call']: r for r in review['calls']}
    owners = {(r['id'],r['occurrence']):r for r in review['assertions']}
    require(len(rules)==len(review['calls']) and len(owners)==len(review['assertions']), 'Duplicate observed corruption owner')
    counts, seen, ended = collections.Counter(), set(), set()
    active = None
    pending = None
    row_values = []
    observation = 0
    result = []
    for e in events:
        kind, identity = e['kind'],e['id']
        output = e
        if kind=='assertion-start':
            counts[identity]+=1
            key=identity,counts[identity]
            require(active is None, 'Nested observed corruption assertion')
            if key in owners:
                d=json.loads(e['detail']);rule=owners[key]
                require(hashlib.sha256(d['command'].encode('utf-8','surrogatepass')).hexdigest()==rule['commandSha256'] and
                        d['expected']==rule['expected'], 'Observed corruption golden/input drift')
                active=key;observation=0
        if kind in ('sql-start','typed-row','sql-end'):
            d=json.loads(e['detail']);call=d['call']
            if call in rules:
                rule=rules[call];expected=rule[backend]
                require(active==(rule['id'],rule['occurrence']) and identity==rule['id'], 'Observed corruption call owner drift')
                if kind=='sql-start':
                    require(pending is None and call not in seen and all(d[k]==rule[k] for k in ('sql','parameters','connection')),
                            'Observed corruption SQL/binding drift')
                    pending=call;row_values=[]
                else:
                    require(pending==call, 'Observed corruption result ownership drift')
                    if kind=='typed-row':
                        row_values.append(dict(columns=d['columns'],row=[{k:c[k] for k in ('Type','Value')} for c in d['row']]))
                        continue
                    require(row_values==expected['rows'] and all((int(d[k]) if k=='extended' else d[k])==expected[k]
                        for k in ('tclCode','extended','error')), 'Observed corruption result drift: '+str(active))
                    d.update(tclCode=0,extended=0,error='');output=e|dict(detail=json.dumps(d));seen.add(call);pending=None
            else:
                require(pending is None, 'Missing observed corruption completion')
        if active is not None and kind=='observation':
            rule=owners[active];values=rule['observations'][backend]
            require(identity==active[0] and observation<len(values) and json.loads(e['detail'])==values[observation],
                    'Observed corruption assertion value drift')
            observation+=1
            output=e|dict(detail=json.dumps(dict(returnCode=0,value='${REVIEWED_CORRUPTION_OBSERVATION}')))
        if active is not None and kind=='assertion-end':
            require(pending is None and identity==active[0] and observation==len(owners[active]['observations'][backend]) and
                    e['status']=='passed', 'Incomplete observed corruption assertion')
            ended.add(active);active=None
        result.append(output)
    require(active is None and pending is None and seen==rules.keys() and ended==owners.keys(), 'Missing observed corruption population')
    return result
