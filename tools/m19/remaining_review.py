#!/usr/bin/env python3
"""Explicit dispositions for the final script/companion selection, without route credit."""
import argparse
import json
import re
from admission import ROOT, STATE, sha

SOURCE=ROOT/'vendor/sqlite/source'
VEC='aa ab ac alter binary binary2 blocksize cat cat2 config corrupt create delete error fault1 fault2 fault3 fault4 fault5 fault6 fault7 fault8 fault9 fixed flat func growth intck intck2 ivf join limit meta meta2 meta3 nan overflow pq query rollback rotate rotate2 round scalar stream stream2 train update update2 version'.split()
RECOVER='1 build clobber corrupt corrupt2 corrupt3 corrupt4 fault fault2 old pgsz rowid slowidx sql'.split()


def generate():
    files=[]
    def add(path,kind,review,owner=None,methods=(),guard=None):
        body=(SOURCE/path).read_text()
        templates=[dict(line=i,text=line.strip()) for i,line in enumerate(body.splitlines(),1)
                   if re.search(r'\bdo_\w*test\s|--testcase|\b(?:for|foreach|while|ifcapable)\b',line) and not line.lstrip().startswith('#')]
        row=dict(path=path,sourceSha256=sha(SOURCE/path),reviewedLines=len(body.splitlines()),disposition=kind,
            review=review,owner=owner,methods=list(methods),sourceAssertionAndExpansionTemplates=templates,
            originalAssertionCredit=0)
        if guard:row['guard']=dict(path=guard,sha256=sha(SOURCE/guard))
        if owner and owner.endswith('.cs'):
            text=(ROOT/owner).read_text()
            assert methods and all(method+'(' in text for method in methods),(path,methods)
        files.append(row)
    for folder,names,prefix,helper,reason in [
        ('ext/recover',RECOVER,'recover','ext/recover/recover_common.tcl',
         'All cases source recover_common.tcl first; its missing sqlite3_recover_init guard returns before fixtures/assertions. Optional sqlite3recover/dbdata repair, lost-and-found, output SQL, damaged-image and allocator schedules are outside the default+FTS4+FTS5+RTREE product. Ordinary CREATE/INSERT/PRAGMA statements form inputs to that gated repair module, not an unguarded default-engine lane.'),
        ('ext/vec1/test',VEC,'vec1','ext/vec1/test/vec1_common.tcl',
         'All cases source vec1_common.tcl first; it probes vec1_info/load_extension and returns before the test when unavailable. All vector training/search/scalar/configuration/corruption/fault/index assertions require the optional vec1 module. Helper random vectors and scalar reference models are module fixtures, not independent default-engine tests.')]:
        for name in names:
            path=f'{folder}/{prefix}{name}.test';body=(SOURCE/path).read_text()
            assert helper.split('/')[-1] in body.split('set testprefix')[0],path
            add(path,'excluded-optional-module',reason,guard=helper)
    add('ext/jni/src/tests/000-001-ignored.test','excluded-binding-parser',
        'Entire file is the SQLTester ignored-script sentinel: a literal | after its comment. No SQL, result or test ID exists. This checks Java interpreter file rejection, not an engine query.')
    remaining='tests/PumaDB.SqliteParityTests/Cases/M19RemainingSourceTests.cs'
    add('ext/jni/src/tests/900-001-fts.test','owned-original-sql',
        'The complete 1.0 SQL body and original three-column golden execute against native and PumaDB in both WAL modes. No JNI SQL case remains routed.',remaining,['JniFts5SanityRetainsItsOriginalSqlAndGolden'])
    add('test/amatch1.test','mixed-original-sql-and-optional-module',
        'Retain original amatch1-1.0/1.1/1.2 and 2.3a, including the entire Genesis fixture, FTS4 vocabulary and TEMP vocabulary copy. Every other assertion requires approximate_match or its edit-distance vocabulary/rules. Optional amatch extension semantics remain excluded by name; no FTS assertion is omitted with that module.',remaining,['ApproximateMatchFileRetainsIndependentFts4AndVocabularyCases'])
    add('test/tkt-bdc6bbbb38.test','mixed-original-sql-and-optional-grammar',
        'All 12 basic-grammar results execute: two insertion orders x two FTS4 tables x sections 1,2,5. The other 16 native results (sections 3,4,6,7 under both orders/tables) use optional enhanced FTS3 AND/OR grammar. The original 28-case native run is compared with every retained original body/golden. The ticket filename previously evaded the FTS router.',
        'tests/PumaDB.SqliteParityTests/Cases/M19RemainingTicketTests.cs',['NonFtsFilenameRetainsEveryDefaultFts4Case'])
    files[-1]['cases']=[dict(id=f'tkt-bdc6bbbb38-{order}.{table}.{stage}',occurrence=1,
        disposition='retained' if stage in (1,2,5) else 'excluded-optional-enhanced-fts-grammar',
        modes=['Normal','Full'] if stage in (1,2,5) else [])
        for order in (1,2) for table in (1,2) for stage in range(1,8)]
    for name in 'all extraquick full permutations quick rbu rtree session veryquick'.split():
        add('test/'+name+'.test','orchestration-selector',
            'Complete selector/build/source membership is pinned in permutations.json. This file delegates to child sources; all acquired child scripts resolve in corpus-reconciliation.json. Optional RBU/session selectors do not enable those excluded modules. Selector execution itself adds zero SQL assertions.',
            'tools/m19/permutation_review.py')
    add('test/memleak.test','excluded-obsolete-native-allocator-driver',
        'The 2007 metadriver repeats each selected file COUNT=3 and compares global C malloc LeakList values via memleak_check. That helper has no definition in this entire pin. There is no SQL of its own. The obsolete native global-allocator ABI is excluded, not replaced by a claimed three-round run. Actual owned file/connection/statement/BLOB/backup/B-tree cleanup is executed in the full-hour managed soak and complete mallocAll counterpart.')
    for name in ['soak','mallocAll']:
        add('test/'+name+'.test','executed-aggregate-campaign',
            'Original clock/order/selection and first-failure termination, actual per-child cleanup. Native default campaign plus managed NORMAL/FULL supervised children. Full receipts and independent raw-event qualification are in campaign-qualification.json; no standalone child grants aggregate completion.',
            'tools/m19/qualify_campaign.py')
    for name in ['speed1','speed1p','speed2','speed3','speed4','speed4p']:
        add('test/'+name+'.test','full-correctness-companion',
            'Complete original loops/populations and SQL; paired native/PumaDB NORMAL/FULL with every speed stage observed for rows/content/integrity. Native allocator tuning/counter ABI and final auto-extension restoration are explicitly adapted. Speed3 applies requested pointer-map layouts before measured work. Companions have separate diagnostic timing, never new 448 identities.',
            'tools/m19/run_speed_schedules.py')
    for path,owner,methods,review in [
        ('test/speedtest1.c','tools/m19/run_speed_corpus.py',[], 'Original default mix1 size=100 and all nine selected groups, 85 stages, 644440 expanded SQL calls and 300 cold opens. Native --verify run and actual statement capture remain separate from paired SQL replay. Replay prepares expanded SQL and uses a paired deterministic random function; it does not claim original C prepared-statement timings.'),
        ('test/wordcount.c','tools/m19/run_speed_corpus.py',[], 'Original --all seven modes x rowid/WITHOUT ROWID x BINARY/NOCASE. Full pinned genesis.tcl caller input. Original resets before empty query/delete phases are retained; complete ordered word/count outputs and integrity are checked. 28 phases and 1903962 statements per policy.'),
        ('test/kvtest.c','tests/PumaDB.SqliteParityTests/Cases/M19KeyValueWorkloadTests.cs',['FullDefaultPopulationRetainsSqlAndIncrementalBlobIo'],'Complete default 1000 records x 10000 bytes and 1000 operations, ascending/descending/original seeded random order, SQL/incremental BLOB, read/write, both WAL modes. Raw-file/export CLI modes and journal controls are tool/policy boundaries; no sampled database population.'),
        ('test/fp-speed-1.c','tests/PumaDB.SqliteParityTests/Cases/M19PublicPrimitiveWorkloadTests.cs',['EveryPublicFloatingPointGeneratorInputMatchesSQLite'],'All 100 original double constants through printf("%.17g"). Caller repetition count is diagnostic, not a fixed 10-million assertion population.'),
        ('test/fp-speed-2.c','tests/PumaDB.SqliteParityTests/Cases/M19PublicPrimitiveWorkloadTests.cs',['EveryPublicFloatingPointGeneratorInputMatchesSQLite'],'All 100 mantissas x 16 lengths x 401 exponents: 641600 native/managed double-bit comparisons in each WAL policy. No input class or exponent is sampled.')]:
        add(path,'full-correctness-companion',review,owner,methods)
    return dict(schemaVersion=1,files=sorted(files,key=lambda f:f['path']),
        boundary='Source reviews are not test passes or runtime expansion counts. Native optional-module guards exclude their complete conditional populations. Retained engine work has named executable owners; individual counterpart contracts do not manufacture original assertion credit.')


if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('--write',action='store_true');args=p.parse_args();result=generate();path=STATE/'remaining-source-reviews.json'
    if args.write:path.write_text(json.dumps(result,indent=2)+'\n')
    else:assert result==json.loads(path.read_text())
    print(len(result['files']),'complete source reviews')
