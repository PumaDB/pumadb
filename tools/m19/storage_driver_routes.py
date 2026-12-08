"""Pin original driver contracts and link separately qualified aggregate execution."""
import argparse
import json
from admission import ROOT, STATE, sha


def routes():
    records = []
    for stem, consumers, review, requirements in (
        ('soak', ['fuzz.test', 'fuzz_malloc.test', 'trans.test', 'corruptC.test'],
         'All 90 lines are orchestration, with no independent SQL or do_test assertion. The default campaign '
         'lasts at least 3600 seconds, cycles these four sources in order, closes db and checks the actual '
         'open-file count after each source, and stops on the first error. Individual admitted trans/corruptC '
         'executions are not a completed soak campaign. Fuzz inputs remain M19.12; whole-corpus orchestration is M19.13.',
         ['Retain the 3600-second default and explicit -timeout override.',
          'Cycle the exact four sources in order until the deadline or first failure.',
          'Check actual zero open files after each source and final aggregated failures.']),
        ('mallocAll', sorted(p.name for p in (ROOT/'vendor/sqlite/source/test').glob('*malloc*.test')
                             if p.name != 'mallocAll.test') + ['misuse.test'],
         'All 66 lines are a suite driver, with no independent SQL assertion. It selects every *malloc*.test '
         'in Tcl dictionary order except itself, checks actual leaked files after every child, then runs misuse.test. '
         'The optional -sharedpagercache flag selects an unsupported native shared arena. Individual allocator '
         'owners remain in their proper feature/storage milestones; executing the complete aggregate driver belongs '
         'to M19.13. The original final counter reset is not evidence of leak freedom.',
         ['Use Tcl dictionary ordering and all pinned allocator consumers, then misuse.test.',
          'Retain per-source close and actual zero open-file checks without resetting away a leak.',
          'Document the native shared-pager flag separately from private managed WAL policies.'])):
        source = ROOT/'vendor/sqlite/source/test'/(stem+'.test')
        records.append(dict(path='test/'+stem+'.test', sourceSha256=sha(source),
            reviewedSpan=dict(startLine=1, endLine=len(source.read_bytes().splitlines()), sha256=sha(source)),
            disposition='reviewed-orchestration-route', ownerMilestone='M19.13', review=review,
            consumers=[dict(path='test/'+name, sourceSha256=sha(ROOT/'vendor/sqlite/source/test'/name)) for name in consumers],
            requirements=requirements, independentAssertions=0, executionCredit=0, campaignComplete=False))
    qualification = STATE/'campaign-qualification.json'
    if qualification.exists():
        proof=json.loads(qualification.read_text());assert proof['complete']
        for record in records:
            selected=[row for row in proof['records'] if row['kind']+'.test'==record['path'].split('/')[-1]]
            assert len(selected)==3 and {row['backend'] for row in selected}=={'native','Normal','Full'}
            for row in selected:
                assert row['complete'] and row['sourceSha256']==record['sourceSha256']
                assert sha(ROOT/row['report'])==row['reportSha256']
            record.update(campaignComplete=True,
                disposition='reviewed-orchestration-with-qualified-campaign',
                executionQualification=dict(path='campaign-qualification.json',sha256=sha(qualification)))
    return dict(schemaVersion=1, milestone='M19.10', files=records,
        boundary='The source-only M19.10 review still grants zero execution credit. M19.13 aggregate completion, where present, links separate full native and managed NORMAL/FULL qualification; individual consumer tests never substitute for the driver.')


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--check', action='store_true')
    args = parser.parse_args()
    path = STATE/'storage-driver-routes.json'
    result = routes()
    if args.check: assert json.loads(path.read_text()) == result, 'Driver/consumer route drift'
    else: path.write_text(json.dumps(result, indent=2)+'\n')
    print('2 source-only driver reviews;',sum(row['campaignComplete'] for row in result['files']),
          'drivers have separately qualified M19.13 aggregate executions')


if __name__ == '__main__': main()
