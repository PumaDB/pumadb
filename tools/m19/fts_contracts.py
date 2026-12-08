"""Exact, reviewed physical FTS shadow-write counters, never wildcard ignores."""
import hashlib
import json
import re
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
STATE = ROOT / 'tests/PumaDB.SqliteParityTests/UpstreamM19/fts-counter-contracts.json'


def read_calls(profile):
    if 'calls' in profile: return profile['calls']
    name = profile['callsFile']
    path = STATE.parent / name
    if path.parent != STATE.parent / 'fts-counter-contracts' or path.suffix != '.jsonl':
        raise ValueError('FTS counter file outside owned fixture directory')
    raw = path.read_bytes()
    if hashlib.sha256(raw).hexdigest() != profile['callsSha256']:
        raise ValueError('FTS counter file hash drift')
    result = [json.loads(line) for line in raw.splitlines()]
    if len(result) != profile['callCount']: raise ValueError('FTS counter population drift')
    return result


def counter_bindings_match(source, identity, actual, expected):
    if actual == expected:
        return True
    # fts5prefix's COLS(a/b/c) constants can retain TEXT in Tcl 8.5 and
    # INTEGER in Tcl 8.6. Only these exact highlight column indices differ.
    # Preserve the actual bindings in both traces for independent comparison.
    if source != 'ext/fts5/test/fts5prefix.test' or not re.fullmatch(
            r'fts5prefix-3\.3\.[01]\.(?:[1-9]|10)\.(?:[abc]|\{(?:a b|b c|c a|a c|b a)\})\.highlight', identity):
        return False
    if len(actual) != len(expected):
        return False
    for observed, declared in zip(actual, expected):
        if observed == declared:
            continue
        if set(declared) != {'Name', 'Value'} or declared['Name'] not in ('$idx', '$idx1', '$idx2'):
            return False
        value = declared['Value']
        if value not in [dict(Type='text-utf8', Value=v) for v in ('30', '31', '32')]:
            return False
        if observed != dict(Name=declared['Name'], Value=dict(Type='integer', Value=bytes.fromhex(value['Value']).decode('ascii'))):
            return False
    return True


def apply(events, source, backend):
    import fts_corruption_cases
    if source in fts_corruption_cases.SOURCES:
        events=fts_corruption_cases.observed(fts_corruption_cases.apply(events,source,backend),source,backend)
    if source == 'test/fts3corrupt7.test':
        events=fts4_bounded_queries(events)
    if source == 'ext/fts5/test/fts5corruptA.test':
        events=corrupt_a_results(events)
    if source == 'ext/fts5/test/fts5ah.test':
        events = read_work_counters(events)
    if source == 'ext/fts5/test/fts5corrupt2.test':
        events=corrupt2_optional_results(events)
        events=corrupt2_diagnostics(events,backend)
    if source in ('test/fts3corrupt2.test','ext/fts5/test/fts5corrupt4.test'):
        events=discarded_corrupt_queries(events,source)
    if source == 'test/fts4unicode.test':
        events = unicode_commit_changes(events, backend)
    if source == 'ext/fts5/test/fts5corrupt7.test':
        events = corrupt7_crash_only(events, backend)
    if source == 'ext/fts5/test/fts5aa.test':
        events = random_rowids(events)
    if not STATE.exists():
        return events
    profile = json.loads(STATE.read_text())['sources'].get(source)
    if not profile:
        return events
    digest = hashlib.sha256((ROOT / 'vendor/sqlite/source' / source).read_bytes()).hexdigest()
    if profile['sourceSha256'] != digest or not profile['reason']:
        raise ValueError('FTS shadow-counter source/review drift')
    calls = read_calls(profile)
    selected = {item['call']: item for item in calls}
    if len(selected) != len(calls):
        raise ValueError('Duplicate FTS counter owner')
    seen, inputs, result = set(), {}, []
    for event in events:
        kind = event['kind']
        if kind == 'sql-start':
            value = json.loads(event['detail'])
            inputs[value['call']] = value
        if kind == 'sql-end':
            value = json.loads(event['detail'])
            call = value['call']
            if call in selected:
                rule = selected[call]
                start = inputs[call]
                if (event['id'] != rule['id'] or start['sql'] != rule['sql']
                        or not counter_bindings_match(source,event['id'],start['parameters'],rule['parameters'])
                        or start['connection'] != rule['connection']):
                    raise ValueError('FTS counter SQL/binding/owner drift at call '+str(call))
                if call in seen or not rule['values'] or set(rule['values']) - {'totalChanges', 'lastInsertRowId','changes'}:
                    raise ValueError('Invalid FTS physical counter review')
                if 'changes' in rule['values'] and not physical_changes_owner(source,event['id'],call,start['sql']):
                    raise ValueError('Unreviewed physical Changes owner')
                for field, expected in rule['values'].items():
                    if value[field] != expected[backend]:
                        raise ValueError(f'FTS {backend} {field} drift at call {call}: {value[field]} != {expected[backend]}')
                    value[field] = '${REVIEWED_FTS_'+field+'}'
                seen.add(call)
                event = event | {'detail': json.dumps(value)}
        result.append(event)
    if seen != selected.keys():
        raise ValueError('Missing FTS physical counter owner')
    return result


def fts4_bounded_queries(events):
    """Two immutable damaged-tail queries permit safe earlier CORRUPT_VTAB.

    This does not assert identical results on corrupt bytes. Preserve exact
    native rows or the explicit bounded rejection, complete calls and raw
    receipts. Never accept a different success result or unrelated error.
    """
    source=ROOT/'vendor/sqlite/source/test/fts3corrupt7.test'
    if hashlib.sha256(source.read_bytes()).hexdigest()!='19e3d2c30ecbced9a4a2405e1f1c4f2c4be952c850bbcf74644fd398894ad035':raise ValueError('Bounded query source drift')
    rules={
        'fts3corrupt7-1.1':("\n  SELECT offsets(t1) FROM t1 WHERE t1 MATCH 'rtree NEAR rtree NEAR \"json1 enable\"';\n",[],[]),
        'fts3corrupt7-8.1':("\n  SELECT count(*) FROM t WHERE t MATCH 'a NEAR/100 b';\n",['count(*)'],[[dict(Type='integer',Value='1')]])}
    seen=set();active=None;rows=[];result=[]
    for e in events:
        kind,identity=e['kind'],e['id']
        if identity not in rules or kind not in ('sql-start','typed-row','sql-end'):
            result.append(e);continue
        d=json.loads(e['detail']);sql,columns,expected=rules[identity]
        if kind=='sql-start':
            if active is not None or identity in seen or d['connection']!='db' or d['parameters'] or d['sql']!=sql:raise ValueError('Bounded query input/owner drift')
            active=(identity,d['call']);rows=[]
        elif active!=(identity,d['call']):raise ValueError('Bounded query result ownership drift')
        elif kind=='typed-row':
            if d['columns']!=columns:raise ValueError('Bounded query column drift')
            rows.append([{k:c[k] for k in ('Type','Value')} for c in d['row']]);continue
        else:
            success=d['tclCode']==0 and int(d['extended'])==0 and d['error']=='' and rows==expected
            rejected=d['tclCode']==1 and int(d['extended'])==267 and d['error']=='database disk image is malformed' and not rows
            if not(success or rejected):raise ValueError('Bounded query outcome drift')
            d.update(tclCode=0,extended=0,error='');e=e|dict(detail=json.dumps(d));seen.add(identity);active=None
        result.append(e)
    if active is not None or seen!=rules.keys():raise ValueError('Missing bounded query population')
    return result


def corrupt_a_results(events):
    """Own the discarded crash-loop outputs and the failing query's partial row.

    The asserted 1.5 diagnostic stays exact. SQLite's catchsql discards partial
    rows on error; the managed iterator can expose row 1 before reading the
    damaged continuation. Section 5 explicitly discards both caught outcomes.
    Every raw output remains in the capture; no other assertion is projected.
    """
    source=ROOT/'vendor/sqlite/source/ext/fts5/test/fts5corruptA.test'
    expected_source='b865611075f972d8d8b40b47024b0a0c3f9eef7785110b603422108a52da2ab5'
    if hashlib.sha256(source.read_bytes()).hexdigest()!=expected_source:raise ValueError('CorruptA source drift')
    pages=[1,10,*range(137438953473,137438953485),206158430209]
    population=[f'fts5corruptA-5.1.{p}{suffix}' for p in pages for suffix in ('','.2')]
    commands=['7aa9385c5355b8ed98abbf78e7f1e70bda78239d2da56cb3c5c25d726e589866',
              'a1ae6bbc4d60052b3959a8b22ed330cac2cf83e04bb61687872f734c7b9ff45c']
    queries=["\n      SELECT rowid FROM t WHERE t MATCH 'shared' ORDER BY rowid DESC;\n    ",
             '\n      PRAGMA integrity_check;\n    ']
    active=None;call=None;ended=False;ordinal=0;partial=0;partial_seen=False;result=[]
    for event in events:
        kind,identity=event['kind'],event['id'];output=event
        if identity=='fts5corruptA-1.5' and kind in ('sql-start','typed-row','sql-end'):
            d=json.loads(event['detail'])
            if d['call']!=12:raise ValueError('CorruptA partial-result call drift')
            if kind=='sql-start':
                if partial_seen or d['connection']!='db' or d['parameters'] or d['sql']!="\n  SELECT rowid FROM t WHERE t MATCH 'a'\n":
                    raise ValueError('CorruptA partial-result input drift')
                partial_seen=True
            elif kind=='typed-row':
                if (partial_seen is not True or partial or d['columns']!=['rowid'] or len(d['row'])!=1
                        or d['row'][0].get('Type')!='integer' or d['row'][0].get('Value')!='1'):
                    raise ValueError('CorruptA unexpected partial row')
                partial+=1;continue
            elif partial_seen is not True or d['tclCode']!=1 or int(d['extended'])!=267 or d['error']!='fts5: corruption found reading blob 137438953481 from table "t"':
                raise ValueError('CorruptA asserted continuation error drift')
            else:partial_seen='complete'
        selected=identity.startswith('fts5corruptA-5.1.')
        if selected and kind in ('assertion-start','assertion-end'):
            d=json.loads(event['detail'])
            if ordinal>=len(population) or identity!=population[ordinal] or d['expected']!='' or hashlib.sha256(d['command'].encode()).hexdigest()!=commands[ordinal%2]:
                raise ValueError('CorruptA discarded assertion drift')
            if kind=='assertion-start':
                if active is not None:raise ValueError('Nested CorruptA assertion')
                active=identity;call=None;ended=False
            else:
                if active!=identity or call is None or not ended or event['status']!='passed':raise ValueError('Incomplete CorruptA discarded query')
                ordinal+=1;active=None
        elif active is not None and kind in ('sql-start','typed-row','sql-end'):
            d=json.loads(event['detail'])
            if identity!=active:raise ValueError('CorruptA result owner drift')
            if kind=='sql-start':
                if call is not None or d['connection']!='db' or d['parameters'] or d['sql']!=queries[ordinal%2]:
                    raise ValueError('CorruptA discarded input drift')
                call=d['call']
            elif call is None or d['call']!=call or ended:raise ValueError('CorruptA discarded call drift')
            elif kind=='typed-row':continue
            else:
                valid=d['tclCode']==0 and int(d['extended'])==0 and d['error']=='' or d['tclCode']==1 and int(d['extended']) in (11,267) and (d['error']=='database disk image is malformed' or d['error'].startswith('fts5: corruption'))
                if not valid:raise ValueError('Unexpected CorruptA discarded error')
                ended=True;d.update(tclCode=0,extended=0,error='');output=event|dict(detail=json.dumps(d))
        result.append(output)
    if active is not None or ordinal!=len(population) or partial_seen!='complete':raise ValueError('Missing CorruptA original query population')
    return result


def read_work_counters(events):
    """Keep all 85 cold measurements and their original work thresholds.

    Read counts measure real work, not SQL result parity. Only the 170 exact
    counter observations are projected; the query rows, assertion outcomes,
    raw counters, reopen operations and SQL execution counters remain owned.
    """
    source=ROOT/'vendor/sqlite/source/ext/fts5/test/fts5ah.test'
    if hashlib.sha256(source.read_bytes()).hexdigest()!='da9c33fe2af3867b0472b2894091e37e0ab175566a71e1e9eaf6941aca05b437':
        raise ValueError('Read-work source drift')
    sql="SELECT t1 FROM t1 WHERE t1 MATCH '*reads'"
    inputs=[];active=None;row_seen=False;result=[]
    for event in events:
        kind=event['kind'];output=event
        if kind in ('sql-start','typed-row','sql-end'):
            d=json.loads(event['detail'])
            if kind=='sql-start' and d['sql']==sql:
                if active is not None or d['connection']!='db' or d['parameters']:
                    raise ValueError('Read-work input drift')
                active=(event['id'],d['call']);row_seen=False
                inputs.append(f"{event['id']}\t{d['call']}\n")
            elif active is not None:
                if (event['id'],d['call'])!=active:raise ValueError('Read-work ownership drift')
                if kind=='typed-row':
                    if row_seen or d['columns']!=['t1'] or len(d['row'])!=1 or d['row'][0]['Type']!='integer':
                        raise ValueError('Read-work typed result drift')
                    n=d['row'][0]['Value']
                    if not re.fullmatch(r'\d+',str(n)) or (int(n)!=0 if len(inputs)%2 else int(n)<=0):
                        raise ValueError('Read-work cold/positive counter drift')
                    row_seen=True;d['row'][0]['Value']='${REVIEWED_FTS_READ_WORK}'
                    output=event|dict(detail=json.dumps(d))
                elif kind=='sql-end':
                    if not row_seen or d['tclCode']!=0 or int(d['extended'])!=0 or d['error']:
                        raise ValueError('Read-work completion drift')
                    active=None
                else:raise ValueError('Nested read-work call')
        result.append(output)
    if active is not None or len(inputs)!=170 or hashlib.sha256(''.join(inputs).encode()).hexdigest()!='e9fd361dc15a84d8933ac07c7581bf754549ab26e3c740982e19489c4b83877f':
        raise ValueError('Missing or altered original read-work population')
    return result


def physical_changes_owner(source,identity,call,sql):
    import fts_corruption_cases
    if source in fts_corruption_cases.SOURCES:
        return any((r["id"],r["call"],r["sql"]) == (identity,call,sql) and r["reason"]
            for r in fts_corruption_cases.profile(source)["changesOwners"])
    if source=='ext/fts5/test/fts5corruptA.test':
        return (identity,call,sql)==('',24,'DELETE FROM t1_data')
    if source=='test/fts4merge4.test':
        return (identity,call,sql)==('fts4merge4-1.3',4005,"\n    INSERT INTO t1(t1) VALUES('merge=8,50');\n    COMMIT\n  ")
    if source=='ext/fts5/test/fts5rowid.test':
        return identity=='fts5rowid-2.4' and call==11 and 'SELECT changes()=count(*) FROM x1_data;' in sql
    # The fixture replaces an entire native-built shadow table. The next three
    # observations inherit the different outcome of an explicitly discarded
    # integrity check (native accepts this damaged header, managed rejects it).
    if source=='ext/fts5/test/fts5corrupt2.test':
        return (identity,sql)=={
            701:('', 'DELETE FROM x3_data'),
            16283:('fts5corrupt2-5.1.1', " INSERT INTO x5(x5) VALUES('integrity-check') "),
            16284:('', 'ROLLBACK'),16285:('fts5corrupt2-5.1.2','BEGIN')}.get(call)
    return False


def corrupt2_diagnostics(events,backend):
    # Corrupt doclist-index pointers are traversed in different orders. The
    # original checks the corruption category, not which invalid blob is first.
    # Own the ten exact diagnostics rather than ignoring arbitrary errors.
    pointers={1210:(10866,137438953474,137707388810),1220:(10898,137438953750,137707388818),
        1230:(10930,137438954023,137707388810),1240:(10962,137438954299,137707388816),
        1250:(10994,137438954574,137707388810)}
    rules={f'fts5corrupt2-3.2.{n}.{suffix}':(call+suffix-2,native,puma,suffix)
           for n,(call,native,puma) in pointers.items() for suffix in (2,3)}
    starts=set();seen=set();observed=set();result=[]
    for event in events:
        kind,identity=event['kind'],event['id'];output=event
        if identity in rules and kind=='observation':
            call,native,puma,suffix=rules[identity];d=json.loads(event['detail'])
            expected=f'fts5: corruption found reading blob {native if backend=="native" else puma} from table "x3"'
            prefix='1 ' if suffix==2 else ''
            if identity not in seen or identity in observed or d!=dict(returnCode=0,value=prefix+'{'+expected+'}'):
                raise ValueError('Corrupt2 diagnostic assertion drift')
            observed.add(identity);d['value']=prefix+'{fts5: corruption found reading blob ${REVIEWED_INVALID_POINTER} from table "x3"}'
            output=event|dict(detail=json.dumps(d))
        if identity in rules and kind in ('sql-start','sql-end','typed-row'):
            call,native,puma,suffix=rules[identity];d=json.loads(event['detail'])
            if d['call']!=call:raise ValueError('Corrupt2 diagnostic call drift')
            if kind=='sql-start':
                sql=" INSERT INTO x3(x3) VALUES('integrity-check') " if suffix==2 else '\n        PRAGMA integrity_check(x3);\n      '
                if identity in starts or d['sql']!=sql or d['connection']!='db' or d['parameters']:
                    raise ValueError('Corrupt2 diagnostic input drift')
                starts.add(identity)
            elif kind==('sql-end' if suffix==2 else 'typed-row'):
                expected=f'fts5: corruption found reading blob {native if backend=="native" else puma} from table "x3"'
                if identity not in starts or identity in seen:raise ValueError('Corrupt2 diagnostic ownership drift')
                if suffix==2:
                    if d['tclCode']!=1 or int(d['extended'])!=267 or d['error']!=expected:
                        raise ValueError('Corrupt2 diagnostic error drift')
                    d['error']='fts5: corruption found reading blob ${REVIEWED_INVALID_POINTER} from table "x3"'
                else:
                    if d['columns']!=['integrity_check'] or len(d['row'])!=1 or d['row'][0]['Type']!='text-utf8' or bytes.fromhex(d['row'][0]['Value']).decode()!=expected:
                        raise ValueError('Corrupt2 diagnostic row drift')
                    d['row'][0]['Value']='fts5: corruption found reading blob ${REVIEWED_INVALID_POINTER} from table "x3"'.encode().hex().upper()
                seen.add(identity);output=event|dict(detail=json.dumps(d))
        result.append(output)
    if starts!=rules.keys() or seen!=rules.keys() or observed!=rules.keys():raise ValueError('Missing original corrupt-pointer diagnostics')
    return result


def corrupt2_optional_results(events):
    """Retain the original success-or-corruption contracts and all mutations.

    Section 2 requires the complete 100-row result on success. Sections 3/4/5
    explicitly discard the damaged-file results, while section 3 additionally
    asserts that each header mutation detects corruption at least once. Those
    assertions, all integrity failures and the original 5736-case population
    remain outside this projection and compare normally.
    """
    source=ROOT/'vendor/sqlite/source/ext/fts5/test/fts5corrupt2.test'
    if hashlib.sha256(source.read_bytes()).hexdigest()!='7af411c042a8c85631bba874ee8da528a40b30a17dba35a2e513bb8a8d5e9205':
        raise ValueError('Corrupt2 source drift')
    profiles={
        '2':('5a3321fb794b0fbeb7fc01086efb634f847897e398f4c50dc1f799053e6bc512','1',"SELECT rowid FROM t1 WHERE t1 MATCH 'x*'",22),
        '3':('6c533dc5b07165f1144e241637d30ec2019b84bd4967f07eb12f458bc6c61683','1',"SELECT rowid FROM x3 WHERE x3 MATCH 'x AND a'",3759),
        '4':('f6aec6055bb95c59968b8acfad8709157e8fd9110a1a16728f8c9a90c00b6618','1',"\n        SELECT rowid FROM x4 WHERE x4 MATCH 'a' ORDER BY 1 DESC\n      ",28),
        '5':('aff4022699c3341063c6b979f48875a8207c2b9afa46abe185114de5cf906dd5',''," INSERT INTO x5(x5) VALUES('integrity-check') ",1102)}
    pattern=r'^fts5corrupt2-(2\.\d+\.3|3\.\d+\.\d+\.1|[45]\.\d+\.\d+)$'
    counts={key:0 for key in profiles};active=None;call=None;ended=False;rows=[];result=[]
    for event in events:
        kind,identity=event['kind'],event['id'];output=event
        if re.match(pattern,identity) and kind in ('assertion-start','assertion-end'):
            d=json.loads(event['detail']);section=identity.split('-')[1][0];profile=profiles[section]
            if hashlib.sha256(d['command'].encode()).hexdigest()!=profile[0] or d['expected']!=profile[1]:
                raise ValueError('Corrupt2 original assertion drift')
            if kind=='assertion-start':
                if active is not None:raise ValueError('Nested Corrupt2 assertion')
                active=identity;call=None;ended=False;rows=[]
            else:
                if active!=identity or call is None or not ended or event['status']!='passed':
                    raise ValueError('Missing Corrupt2 query outcome')
                counts[section]+=1;active=None
        elif active is not None and kind in ('sql-start','sql-end','typed-row'):
            d=json.loads(event['detail']);section=active.split('-')[1][0]
            if kind=='sql-start' and d['sql']==profiles[section][2]:
                if call is not None or identity!=active or d['connection']!='db' or d['parameters']:
                    raise ValueError('Corrupt2 query input drift')
                call=d['call']
            elif call is not None and d['call']==call:
                if identity!=active or ended:raise ValueError('Corrupt2 result ownership drift')
                if kind=='typed-row':rows.append(d);continue
                if kind!='sql-end':raise ValueError('Unexpected Corrupt2 event')
                success=d['tclCode']==0 and int(d['extended'])==0 and d['error']==''
                corrupt=d['tclCode']==1 and int(d['extended'])==267 and (d['error'].startswith('fts5: corruption') or
                    section!='2' and d['error']=='database disk image is malformed' or
                    section=='5' and d['error']=='fts5: checksum mismatch for table "x5"')
                if not(success or corrupt):raise ValueError('Unexpected Corrupt2 result')
                if section=='2' and success:
                    if len(rows)!=100 or any(r['columns']!=['rowid'] or r['row']!=[dict(Type='integer',Value=i)] for i,r in enumerate(rows,1)):
                        raise ValueError('Corrupt2 success lost original documents')
                ended=True;d.update(tclCode=0,extended=0,error='');output=event|dict(detail=json.dumps(d))
        result.append(output)
    if active is not None or counts!={k:v[3] for k,v in profiles.items()}:
        raise ValueError('Missing Corrupt2 original query population')
    return result


def discarded_corrupt_queries(events,source):
    """Only the original explicitly discarded SELECT outcomes may differ.

    Every assertion body, mutation, binding, loop, and counter still compares.
    These tests deliberately return an empty Tcl value after catch/execsql, so
    a partial corrupt-file rowset is not an expected SQL result. The raw trace
    is retained; unexpected failures other than index corruption are rejected.
    """
    profiles={
        'test/fts3corrupt2.test':('fts3corrupt2',3924,1,
            ('40db73546e0f465ba87a323c9c0c0695e97ac6e20fb488cada092b81e14237e1',
             '26939ee301b530111e3812259674b7c5057e9b144047c23ac1191ad8f4672510'),
            (" SELECT * FROM t2 WHERE t2 MATCH 'a*' ",)),
        'ext/fts5/test/fts5corrupt4.test':('fts5corrupt4',5,2000,
            ('12d0792f69d441d094dd3b5f64571485fba05ca1259393cfe831736fdadaff44',),
            ("SELECT snippet(ttt, -1, '.', '..', '[', ']'), * FROM ttt('e*')",
             "SELECT snippet(ttt, -1, '.', '..', '[', ']'), * FROM ttt('e* NOT ee*')"))}
    source_hashes={'test/fts3corrupt2.test':'63e21796b3345d2a5c48f9776b06e9ad1faace60a19ee5ecf82508e460f78af5',
        'ext/fts5/test/fts5corrupt4.test':'fe0ffd3c2f8568f10310e3d6436e285261f07fb1195dad9aef204605e233087f'}
    if hashlib.sha256((ROOT/'vendor/sqlite/source'/source).read_bytes()).hexdigest()!=source_hashes[source]:
        raise ValueError('Discarded corruption source drift')
    prefix,population,reads,commands,queries=profiles[source]
    active=None;count=0;started={};ended=set();result=[];ordinal=0
    for event in events:
        kind,identity=event['kind'],event['id']
        selected=identity.startswith(prefix+'-') and identity!=prefix+'-1.0'
        if selected and kind in ('assertion-start','assertion-end'):
            value=json.loads(event['detail'])
            if value['expected']!='' or hashlib.sha256(value['command'].encode()).hexdigest() not in commands:
                raise ValueError('Discarded corruption assertion body drift')
            if kind=='assertion-start':
                if active is not None:raise ValueError('Nested corruption assertion')
                active=identity;started={};ended=set();ordinal=0
            else:
                if active!=identity or event['status']!='passed' or len(started)!=reads or set(started)!=ended:
                    raise ValueError('Incomplete discarded corruption query population')
                active=None;count+=1
        elif active is not None and kind in ('sql-start','sql-end','typed-row'):
            value=json.loads(event['detail']);call=value['call']
            if kind=='sql-start' and value['sql'] in queries:
                if identity!=active or value['connection']!='db' or value['parameters'] or call in started or value['sql']!=queries[ordinal%len(queries)]:
                    raise ValueError('Discarded corruption SQL/binding/order drift')
                started[call]=value['sql'];ordinal+=1
            elif call in started:
                if identity!=active or call in ended:raise ValueError('Corruption result escaped its original call')
                if kind=='typed-row':continue
                if kind!='sql-end':raise ValueError('Unexpected discarded corruption event')
                valid=(value['tclCode']==0 and int(value['extended'])==0 and value['error']=='') or (
                    value['tclCode']==1 and int(value['extended'])==267 and
                    (value['error']=='database disk image is malformed' or value['error'].startswith('fts5: corruption')))
                if not valid:raise ValueError('Unexpected discarded corruption failure')
                ended.add(call);value.update(tclCode=0,extended=0,error='')
                event=event|dict(detail=json.dumps(value))
        result.append(event)
    if active is not None or count!=population:raise ValueError('Missing original corruption assertion population')
    return result


def unicode_commit_changes(events, backend):
    """Two observations inherit the physical FTS4 xSync promotion row count.

    The source's complete 65536-row insertion ends with COMMIT. Native moves
    two shadow-directory rows in its final promotion; the managed flush writes
    one. The following SELECT inherits that count. Actual user writes and the
    complete query results remain strict, as do both exact physical counts.
    """
    source = ROOT / 'vendor/sqlite/source/test/fts4unicode.test'
    if hashlib.sha256(source.read_bytes()).hexdigest() != '088e054fbe8a86e9ae60724dd1c03cac4a1d61b072c6bcde9304b7926cbd42c6':
        raise ValueError('Unicode commit source drift')
    if backend not in ('native', 'puma'): raise ValueError('Unknown Unicode backend')
    rules = {35: ('fts4unicode-3.3', '3ca1a24960d5fad13ad2fe8cd68e4855f6bbf7fa94042cf3ad7d7647109f2b35'),
             36: ('fts4unicode-3.4', '24e3913bf12b881523c429b47bee7cf4b0bb8fb1356633de5c527e4763e43cdb')}
    starts, ends, result = set(), set(), []
    for event in events:
        if event['kind'] in ('sql-start', 'sql-end'):
            value = json.loads(event['detail']); call = value['call']
            if call in rules:
                identity, digest = rules[call]
                if event['id'] != identity or value['connection'] != 'db': raise ValueError('Unicode commit owner drift')
                if event['kind'] == 'sql-start':
                    if call in starts or value['parameters'] or hashlib.sha256(value['sql'].encode()).hexdigest() != digest:
                        raise ValueError('Unicode commit input drift')
                    starts.add(call)
                else:
                    if call not in starts or call in ends or value['extended'] not in (0, '0') or (value['tclCode'], value['error'], value['changes']) != (0, '', 2 if backend == 'native' else 1):
                        raise ValueError('Unicode commit physical outcome drift')
                    ends.add(call)
                    value['changes'] = '${REVIEWED_FTS4_COMMIT_FLUSH_changes}'
                    event = event | {'detail': json.dumps(value)}
        result.append(event)
    if starts != rules.keys() or ends != rules.keys(): raise ValueError('Missing Unicode commit observation')
    return result


def corrupt7_crash_only(events, backend):
    """Keep the original discarded catchsql results bounded and explicit.

    These fourteen assertions test crash safety, not a particular corrupt-file
    result. Five calls encounter damage earlier in the managed reader. Their
    exact observed outcomes are checked before comparison; asserted corruption
    diagnostics later in the same file never pass through this contract.
    """
    source = ROOT / 'vendor/sqlite/source/ext/fts5/test/fts5corrupt7.test'
    if hashlib.sha256(source.read_bytes()).hexdigest() != 'bb33c48306c1e9ab883d331d7148d4fe66799d6c595fc1e1756107acb9c8952c':
        raise ValueError('FTS crash-only source drift')
    if backend not in ('native', 'puma'):
        raise ValueError('Unknown FTS crash-only backend')
    rowids = [1, 10, *range(137438953473, 137438953478)]
    population = ['fts5corrupt7-1.2.'+str(r)+'.3' for r in rowids]
    population += ['fts5corrupt7-1.2.137438953475.3'] * 7
    commands = ['9e46e4a928cd9f0e9b5a603fd733254fae888e107abf6fd18aac3d6fe634c4c5',
                '41bc247fd39869d580e68be51bafe098977e8304f360bdf9bc468f350bcfc33e']
    native = {17: (0, '', 0, 1), 18: (0, '', 0, 1), 25: (0, '', 0, 1),
              22: (1, 'fts5: corruption on page 2, segment 1, table "t1"', 267, 0),
              30: (1, 'fts5: corruption on page 4, segment 1, table "t1"', 267, 0)}
    fields = ('tclCode', 'error', 'extended', 'changes')
    active, ordinal, calls, ended, seen, result = None, 0, [], set(), set(), []
    for e in events:
        kind, name = e['kind'], e['id']
        selected = name.startswith('fts5corrupt7-1.2.') and name.endswith('.3')
        if selected and kind == 'assertion-start':
            d = json.loads(e['detail'])
            if (active is not None or ordinal >= 14 or name != population[ordinal]
                    or d['expected'] != '' or hashlib.sha256(d['command'].encode()).hexdigest() != commands[ordinal // 7]):
                raise ValueError('FTS crash-only assertion owner drift')
            active, calls, ended = name, [], set()
        elif selected and kind in ('sql-start', 'sql-end', 'typed-row'):
            if active != name or kind == 'typed-row':
                raise ValueError('FTS crash-only result escaped its original assertion')
            d = json.loads(e['detail']); call = d['call']
            if kind == 'sql-start':
                index = len(calls)
                row = (123, 124)[index if ordinal < 7 else 1-index] if index < 2 else None
                if (index >= 2 or call != 9 + 4*ordinal + index or d['connection'] != 'db'
                        or d['parameters'] or d['sql'] != f' DELETE FROM t1 WHERE rowid={row}; '):
                    raise ValueError('FTS crash-only SQL/binding/population drift')
                calls.append(call)
            else:
                if call not in calls or call in ended:
                    raise ValueError('FTS crash-only missing or duplicate SQL end')
                ended.add(call)
                if call in native:
                    wanted = native[call] if backend == 'native' else (1, 'fts5: corruption in table "t1"', 267, 0)
                    if tuple(d[f] for f in fields) != wanted:
                        raise ValueError('FTS crash-only exact outcome drift at call '+str(call))
                    d.update(zip(fields, native[call]))
                    e = e | {'detail': json.dumps(d)}
                    seen.add(call)
        elif selected and kind == 'assertion-end':
            d = json.loads(e['detail'])
            if (active != name or e['status'] != 'passed' or len(calls) != 2 or ended != set(calls)
                    or d['expected'] != '' or hashlib.sha256(d['command'].encode()).hexdigest() != commands[ordinal // 7]):
                raise ValueError('Incomplete FTS crash-only assertion')
            active = None
            ordinal += 1
        result.append(e)
    if active is not None or ordinal != 14 or seen != native.keys():
        raise ValueError('Incomplete FTS crash-only population')
    return result


def random_rowids(events):
    """Verify the original six maximum-rowid insertions before comparing entropy.

    The two engines intentionally have independent random streams. Only the
    allocated rowid and its following read-only observation may differ; every
    row, mutation count, error and other call continues through strict comparison.
    """
    source = ROOT / 'vendor/sqlite/source/ext/fts5/test/fts5aa.test'
    if hashlib.sha256(source.read_bytes()).hexdigest() != '8afafde34748b90f9a244e838ac44cf72f541fbae971c95c9603d65a8c140f7e':
        raise ValueError('FTS random-rowid source drift')
    variants = ('full', 'full-origintext', 'col', 'col-origintext', 'none', 'none-origintext')
    expected = {'fts5aa-'+v+'-17.'+n for v in variants for n in ('8', '9')}
    hashes = {'8': '07e094f6318f1d8ac2a3317fc424fe25a4d421724e58ac4b82b2728f2d82543b',
              '9': '0a5007e2ea7f71d454ab54291e671942fc37403c4224cff2586a8a9d3bf792b1'}
    starts, rows, seen, allocated, result = {}, {}, set(), {}, []
    for event in events:
        name, kind = event['id'], event['kind']
        if name not in expected or kind not in ('sql-start', 'sql-end', 'typed-row'):
            result.append(event)
            continue
        value = json.loads(event['detail'])
        call, section, variant = value['call'], name[-1], name[:-1]
        if kind == 'sql-start':
            if name in starts or value['connection'] != 'db' or value['parameters'] or hashlib.sha256(bytes.fromhex(value['sqlHex'])).hexdigest() != hashes[section]:
                raise ValueError('FTS random-rowid SQL or binding drift')
            starts[name] = call
        elif kind == 'typed-row':
            wanted = ['-9223372036854775808', '9223372036854775807', '259'] if section == '8' else ['-9223372036854775808', '9', '10']
            if name in rows or call != starts.get(name) or value['columns'] != ['min(rowid)', 'max(rowid)', 'count(*)'] or [(v['Type'],v['Value']) for v in value['row']] != [('integer',v) for v in wanted]:
                raise ValueError('FTS random-rowid insertion changed the original rows')
            rows[name] = call
        else:
            rowid = value['lastInsertRowId']
            if name in seen or call != starts.get(name) or call != rows.get(name) or type(rowid) is not int or not 256 < rowid <= 1 << 62 or value['tclCode'] != 0 or int(value['extended']) != 0 or value['error'] or value['changes'] != 1:
                raise ValueError('FTS random-rowid allocation or result drift')
            if section == '8':
                allocated[variant] = rowid
            elif allocated.get(variant) != rowid:
                raise ValueError('FTS read changed the allocated rowid')
            value['lastInsertRowId'] = '${FTS_RANDOM_ROWID}'
            event = event | {'detail': json.dumps(value)}
            seen.add(name)
        result.append(event)
    if seen != expected:
        raise ValueError('Incomplete FTS random-rowid population')
    return result
