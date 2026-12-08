#!/usr/bin/env python3
"""Verify the M16 frozen engine, tests, cohorts and retained experiments."""
import argparse
import collections
import hashlib
import json
from pathlib import Path
import xml.etree.ElementTree as ET

ROOT=Path(__file__).resolve().parents[1]
RESULTS=ROOT/'benchmarks/results'
COHORTS={'layers':70,'layers-default':70,'spill':15,'tiny':21,'overflow':6,
         'rtree-scale':6,'rtree-zero':6,'rtree-tiny':6,'reads':74,'default':74,
         'wal':12,'qualification':448,'retained':120,'default-retained':68,'startup8':8,
         'UTF-8':6,'UTF-16le':6,'UTF-16be':6}
def read(p):return json.loads(p.read_text())
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
def verify(p,digest):assert sha(p)==digest,f'Changed evidence: {p}'
def counts(rows,key):return {f'below{t:.1f}x':sum(max(r[key])<t for r in rows) for t in (1.0,1.2,1.6,2.0,5.0)}
def test_results(p):
    root=ET.parse(p).getroot();ns={'t':root.tag.split('}')[0][1:]}
    rows=root.findall('.//t:UnitTestResult',ns)
    return dict(collections.Counter(r.attrib['outcome'] for r in rows)),sorted(r.attrib['testName'] for r in rows if r.attrib['outcome']=='NotExecuted')

def main():
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument('--archive',required=True);p.add_argument('--prefix',required=True)
    p.add_argument('--test-stamp',required=True);p.add_argument('--work-prefix',required=True)
    p.add_argument('--baseline',default='artifacts/performance/m16-qualified-c14')
    p.add_argument('--series',default='m16-execution');p.add_argument('--title',default='M16.6–M16.10')
    p.add_argument('--explicit-tests',type=int,default=2);p.add_argument('--tail',action='store_true')
    p.add_argument('--pager-prefix',help='Separate eight-case pager I/O/phase attribution manifest.')
    p.add_argument('--lock-prefix',help='Separate own-process Darwin kernel/public-dispatch observation.')
    a=p.parse_args();archive=ROOT/a.archive;frozen=read(archive/'provenance.json');engine=frozen['engineSha256']
    for name,digest in frozen['archiveFiles'].items():verify(archive/name,digest)
    for group in ('sourceFiles','nativeFiles'):
        for name,digest in frozen[group].items():verify(ROOT/name,digest)
    projects={Path(name).parts[0] for name in frozen['archiveFiles'] if name.endswith('/PumaDB.dll')}
    for project in projects:verify(ROOT/'benchmarks'/project/'bin/Release/net10.0/PumaDB.dll',engine)
    validation={'engineSha256':engine,'outcomes':{},'reports':{}}
    for kind,project in [('engine','PumaDB.Tests'),('parity','PumaDB.SqliteParityTests')]:
        verify(ROOT/'tests'/project/'bin/Release/net10.0/PumaDB.dll',engine)
        report=ROOT/'tests'/project/'TestResults'/(a.test_stamp+'.trx')
        outcomes,skips=test_results(report);validation['outcomes'][kind]=outcomes
        validation['reports'][str(report.relative_to(ROOT))]=sha(report)
        assert outcomes.get('Passed',0)>0 and set(outcomes)<= {'Passed','NotExecuted'}
        if kind=='parity':
            previous=read(RESULTS/'m16-validation.json')
            old=ROOT/next(name for name in previous['reports'] if 'Parity' in name)
            assert outcomes=={'Passed':13611,'NotExecuted':188} and skips==test_results(old)[1]
            validation['comparedSkipReport']=str(old.relative_to(ROOT))
            validation['paritySkipNamesSha256']=hashlib.sha256('\n'.join(skips).encode()).hexdigest()
        else:
            assert outcomes.get('NotExecuted')==a.explicit_tests
            previous_file=RESULTS/(Path(a.baseline).name+'-evidence.json')
            if previous_file.exists():
                previous=read(previous_file)['validation']['reports']
                old=ROOT/next(name for name in previous if '/PumaDB.Tests/' in name and name.endswith('.trx'))
                verify(old,previous[str(old.relative_to(ROOT))])
                assert skips==test_results(old)[1]
                validation['comparedEngineSkipReport']=str(old.relative_to(ROOT))
                validation['engineSkipNamesSha256']=hashlib.sha256('\n'.join(skips).encode()).hexdigest()
        validation['reports'][str((ROOT/'tests'/project/'bin/Release/net10.0'/(project+'.dll')).relative_to(ROOT))]=sha(ROOT/'tests'/project/'bin/Release/net10.0'/(project+'.dll'))
    workfile=RESULTS/(a.work_prefix+'-manifest.json');work=read(workfile)
    profiles={'m16-instrumented-work':13,'m17-fts-instrumented-work':65,'m17-late-instrumented-work':28}[work['kind']]
    assert len(work['runs'])==profiles and work['engineSha256']!=engine
    verify(ROOT/'artifacts/performance'/a.work_prefix/'PumaDB.dll',work['engineSha256'])
    if 'maintenanceEngine' in work:
        verify(ROOT/work['maintenanceEngine']['path'],work['maintenanceEngine']['sha256'])
        assert work['maintenanceEngine']['sha256'] not in (engine,work['engineSha256'])
    for name,digest in work['sourceFiles'].items():assert frozen['sourceFiles'][name]==digest,name
    if 'buildProof' in work:
        receipt=ROOT/work['buildProof']['path'];verify(receipt,work['buildProof']['sha256']);build=read(receipt)
        assert build['engineSha256']==work['engineSha256'] and build['cleanEngineSha256']==engine
        assert build['sourceFiles']==frozen['sourceFiles']
        for name,digest in build['sourceOverrides'].items():verify(ROOT/name,digest)
    for name,digest in work['nativeFiles'].items():verify(ROOT/name,digest)
    pager=None
    if a.tail:assert a.pager_prefix,'Tail qualification requires fresh pager attribution.'
    if a.pager_prefix:
        pagerfile=RESULTS/(a.pager_prefix+'-manifest.json');pager=read(pagerfile)
        assert pager['kind']=='m15-pager-counts-and-phases' and pager.get('completedUtc') and len(pager['runs'])==2
        for run in pager['runs']:
            expected=engine if run['role']=='current' else read(ROOT/a.baseline/'provenance.json')['engineSha256']
            assert run['engineSha256']==expected
            verify(ROOT/run['report'],run['reportSha256'])
            data=read(ROOT/run['report']);assert data['engineSha256']==expected and len(data['measurements'])==8
    cohorts={}
    populations=COHORTS|({'front':22,'front-default':22,'writes':44,'fts4':4} if a.tail else {})
    for suffix,n in populations.items():
        prefix=a.prefix+'-'+suffix;file=RESULTS/(prefix+'-summary.json');summary=read(file)
        manifest=read(ROOT/summary['manifest']);verify(ROOT/summary['manifest'],summary['manifestSha256'])
        assert manifest.get('completedUtc') and summary['scenarios']==len(summary['measurements'])==n
        actual=manifest['provenance']['current']['engineSha256'] if 'provenance' in manifest else manifest['files']['candidate']['PumaDB.dll']
        assert actual==engine
        control=manifest['provenance']['baseline']['engineSha256'] if 'provenance' in manifest else manifest['files']['baseline']['PumaDB.dll']
        assert control==read(ROOT/a.baseline/'provenance.json')['engineSha256']
        current=counts(summary['measurements'],'slowdown')
        if 'thresholdCounts' in summary:assert all(current[k]==v for k,v in summary['thresholdCounts'].items())
        cohorts[prefix]={'scenarios':n,'thresholdCounts':current,'baselineThresholdCounts':counts(summary['measurements'],'baselineSlowdown'),
                        'population':'original448' if suffix=='qualification' else 'supplemental',
                        'runtime':manifest['configuration'].get('runtime','untiered'),'summarySha256':sha(file)}
    fixed_qualification=None
    fixed_file=RESULTS/(a.prefix+'-fixed-summary.json')
    if fixed_file.exists():
        fixed=read(fixed_file);fixed_manifest=read(ROOT/fixed['manifest'])
        verify(ROOT/fixed['manifest'],fixed['manifestSha256'])
        assert fixed_manifest.get('completedUtc') and fixed['scenarios']==len(fixed['measurements'])==448
        assert fixed_manifest['provenance']['current']['engineSha256']==engine
        immediate=read(RESULTS/(a.prefix+'-qualification-summary.json'))
        identities=lambda data:{(r['family'],r['scenario']) for r in data['measurements']}
        assert len(identities(fixed))==448 and identities(fixed)==identities(immediate)
        thresholds=counts(fixed['measurements'],'slowdown')
        assert thresholds==fixed['thresholdCounts']
        fixed_qualification={'scenarios':448,'thresholdCounts':thresholds,
                             'baselineThresholdCounts':counts(fixed['measurements'],'baselineSlowdown'),
                             'baselineEngineSha256':fixed_manifest['provenance']['baseline']['engineSha256'],
                             'summary':str(fixed_file.relative_to(ROOT)),'summarySha256':sha(fixed_file),
                             'population':'original448-separate-fixed-anchor'}
    manifests={}
    for file in sorted(RESULTS.glob(a.series+'*-manifest.json')):
        manifest=read(file);verified=0
        for run in manifest.get('runs',[]):
            if isinstance(run.get('path'),str) and 'sha256' in run:verify(ROOT/run['path'],run['sha256']);verified+=1
            if isinstance(run.get('report'),str) and 'reportSha256' in run:verify(ROOT/run['report'],run['reportSha256']);verified+=1
            if isinstance(run.get('trace'),str) and 'traceSha256' in run:verify(ROOT/run['trace'],run['traceSha256']);verified+=1
            reports=run.get('reports',[])
            if isinstance(reports,dict):reports=[dict(path=k,sha256=v) for k,v in reports.items()]
            for report in [*reports,*run.get('companions',[])]:verify(ROOT/report['path'],report['sha256']);verified+=1
        prefix=file.name.removesuffix('-manifest.json')
        category='qualification' if prefix in cohorts else 'instrumented-not-acceptance' if prefix==a.work_prefix else 'ablation-not-acceptance' if 'ablation' in prefix else 'checkpoint-or-follow-up'
        manifests[prefix]={'category':category,'sha256':sha(file),'recordedRuns':len(manifest.get('runs',[])),
                           'verifiedRawReports':verified,'hasCompletionMarker':bool(manifest.get('completedUtc'))}
    generated_code={}
    for file in sorted(RESULTS.glob(a.series+'*-codegen.json')):
        report=read(file)
        if report.get('kind')=='m17-validated-generated-code':
            for name,digest in report['evidence'].items():verify(ROOT/name,digest)
            for run in report['runs']:verify(ROOT/run['log'],run['logSha256'])
            generated_code[file.name]={'sha256':sha(file),'verifiedRuns':len(report['runs']),
                                      'supersedesEarlierParsedSizesAndNormalizedHashes':True,'timingIsAcceptance':False}
            continue
        if report.get('kind')!='m17-generated-code-diagnostic':continue
        assert report.get('completedUtc'),file
        for run in report['runs']:
            verify(ROOT/run['report'],run['reportSha256'])
            verify(ROOT/run['log'],run['logSha256'])
            if 'consoleLog' in run:verify(ROOT/run['consoleLog'],run['consoleLogSha256'])
            raw=read(ROOT/run['report'])
            assert raw['managedAssemblySha256']==report[run['role']]['engineSha256']
            if 'reports' in run:
                total=0
                for part in run['reports']:
                    verify(ROOT/part['path'],part['sha256'])
                    data=read(ROOT/part['path'])
                    assert data['managedAssemblySha256']==report[run['role']]['engineSha256']
                    assert len(data['measurements'])==part['scenarios']
                    total+=part['scenarios']
                assert total==run['scenarios']
            else:assert len(raw['measurements'])==run['scenarios']
        generated_code[file.name]={'sha256':sha(file),'verifiedRuns':len(report['runs']),'timingIsAcceptance':False}
    lock_observation=None
    if a.lock_prefix:
        path=RESULTS/(a.lock_prefix+'-manifest.json');observation=read(path)
        assert observation['kind']=='m17-lock-dispatch-and-kernel-observer' and observation.get('completedUtc')
        assert len(observation['runs'])==2
        for name,digest in observation['sources'].items():verify(ROOT/name,digest)
        verify(Path(observation['sdkCounterHeader']),observation['sdkCounterHeaderSha256'])
        for run in observation['runs']:
            expected=engine if run['role']=='current' else read(ROOT/a.baseline/'provenance.json')['engineSha256']
            assert run['engineSha256']==expected
            verify(Path(run['command'][-1]),observation['nativeHelperSha256'])
            verify(ROOT/run['report'],run['reportSha256']);verify(ROOT/run['log'],run['logSha256'])
            data=read(ROOT/run['report']);assert data['engineSha256']==expected and len(data['measurements'])==7
            for name,digest in run['files'].items():verify(ROOT/name,digest)
        lock_observation=dict(manifest=str(path.relative_to(ROOT)),sha256=sha(path),casesPerEngine=7,timingIsAcceptance=False)
    code_comparison=None
    code_file=RESULTS/(a.prefix+'-code-comparison.json')
    if code_file.exists():
        code=read(code_file)
        assert code['kind']=='m17-finish-code-comparison' and code['engineSha256']==engine
        for name,digest in code['evidence'].items():verify(ROOT/name,digest)
        code_comparison=dict(path=str(code_file.relative_to(ROOT)),sha256=sha(code_file),timingIsAcceptance=False)
    risk_file=RESULTS/(a.prefix+'-regression-dispositions.json')
    risk_ledger=None
    if risk_file.exists():
        risk_ledger=read(risk_file)
        assert risk_ledger['productionEngine']==engine
        for name,digest in risk_ledger['evidence'].items():verify(ROOT/name,digest)
        risk_ledger={'path':str(risk_file.relative_to(ROOT)),'sha256':sha(risk_file),
                     'dispositions':len(risk_ledger['risks']),'recordedFlags':len(risk_ledger['recordedFlags'])}
    failed_experiments={};experiment_files=[]
    for file in sorted((ROOT/'artifacts/performance').glob(a.series+'*/**/receipt.json')):
        receipt=read(file)
        if not {'purpose','files','log','trx'}<=receipt.keys():continue
        for name,digest in receipt['files'].items():verify(file.parent/name,digest)
        references={name:sha(ROOT/receipt[name]) for name in ('log','trx')}
        failed_experiments[str(file.relative_to(ROOT))]=dict(
            sha256=sha(file),purpose=receipt['purpose'],verifiedFiles=len(receipt['files']),
            references={receipt[name]:digest for name,digest in references.items()},
            acceptance=False)
        experiment_files.extend([file,ROOT/receipt['log'],ROOT/receipt['trx']])
    output=RESULTS/(a.prefix+'-evidence.json')
    files=[*RESULTS.glob(a.series+'*.json'),*RESULTS.glob(a.series+'*.patch'),*(ROOT/'docs/performance').glob('performance-'+a.series+'*.md'),
           ROOT/'docs/performance/performance-status.md',ROOT/'docs/todo.md',ROOT/'docs/README.md',ROOT/'docs/design/architecture.md',ROOT/'docs/reference/api-contract.md',
           *([ROOT/'docs/performance/performance-m17-qualification.md'] if a.series=='m17-finish' else []),
           *(ROOT/'tools').glob('*m16*.py'),*(ROOT/'tools').glob('*'+a.series+'*.py'),
           *(ROOT/'tests/PumaDB.Tests').glob('M16*.cs'),*(ROOT/'tests/PumaDB.Tests').glob(a.series.split('-')[0].upper()+'*.cs'),
           *(ROOT/'tests/PumaDB.Tests/Native').glob('*.cs'),
           ROOT/'tests/PumaDB.Tests/VfsProcessTests.cs',
           *(ROOT/'benchmarks/PumaDB.SqlBench').glob('*.cs'),
           *(ROOT/'tools').glob('*m15*.py'),*(ROOT/'tools').glob('*'+a.series.split('-')[0]+'*.py'),
           *(ROOT/'tools/PumaDB.FtsOwnership').glob('*.cs'),*(ROOT/'tools/PumaDB.FtsOwnership').glob('*.csproj'),
           *(ROOT/'tools/PumaDB.LockDiagnostics').glob('*.cs'),*(ROOT/'tools/PumaDB.LockDiagnostics').glob('*.csproj'),*(ROOT/'tools/PumaDB.LockDiagnostics').glob('*.c'),
           ROOT/'tools/PumaDB.LockDiagnostics/README.md',
           *(ROOT/'tools/PumaDB.PreparationProfile').glob('*.cs'),*(ROOT/'tools/PumaDB.PreparationProfile').glob('*.csproj'),ROOT/'tools/PumaDB.PreparationProfile/README.md',
           *(ROOT/'benchmarks/PumaDB.SqlBench').glob('M16*.cs'),ROOT/'benchmarks/Fixtures/M16ExecutionFixtures.cs',
           *(ROOT/'artifacts/performance').glob(a.series+'*/**/provenance.json'),
           *(ROOT/'artifacts/performance').glob(a.series+'*/**/*.cs'),
           *(ROOT/'artifacts/performance').glob(a.series+'*/**/*.py'),
           *(ROOT/'artifacts/performance').glob(a.series+'*.stop'),
           *(ROOT/'tests/PumaDB.Tests/TestResults').glob(a.series+'*.trx'),
           *(ROOT/'tests/PumaDB.SqliteParityTests/TestResults').glob(a.series+'*.trx'),
           *experiment_files]
    inventory={str(f.relative_to(ROOT)):sha(f) for f in sorted(set(files)) if f!=output}
    result=dict(kind='m16-execution-evidence',engineSha256=engine,baselineEngineSha256=read(ROOT/a.baseline/'provenance.json')['engineSha256'],
                qualification=a.title+' implementation and assessment. Unmet numerical performance gates remain open.',
                thresholdRule='Both unrounded pairs strictly below each threshold; cumulative and unweighted. Supplemental cohorts do not change original448.',
                validation=validation,finalCohorts=cohorts,fixedQualification=fixed_qualification,manifests=manifests,generatedCode=generated_code,regressionDispositions=risk_ledger,failedExperiments=failed_experiments,files=inventory,
                instrumentedWork={'manifest':str(workfile.relative_to(ROOT)),'engineSha256':work['engineSha256'],'profiles':profiles,'timingIsAcceptance':False},
                pagerAttribution=None if pager is None else {'manifest':str(pagerfile.relative_to(ROOT)),'casesPerEngine':8,'timingIsAcceptance':False},
                lockObservation=lock_observation,
                nativeAndManagedCodeComparison=code_comparison,
                verificationScope='Current source/native/archive/test hashes; final cohort identities, counts and raw hashes; unchanged 188 parity skip names; instrumented source identity. Historical failing/prototype/incomplete receipts are retained without claiming qualification.')
    output.write_text(json.dumps(result,indent=2)+'\n')
    print(json.dumps({'engineSha256':engine,'tests':validation['outcomes'],'original448':cohorts[a.prefix+'-qualification'],
                      'fixedOriginal448':fixed_qualification,'cohorts':len(cohorts),'files':len(inventory)},indent=2))

if __name__=='__main__':main()
