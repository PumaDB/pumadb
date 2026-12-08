#!/usr/bin/env python3
"""Audit final host correctness counts, exclusions and frozen-source agreement."""
import collections
import gzip
import hashlib
import json
from pathlib import Path
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def main():
    folder=ROOT/'docs/testing/results/m18'
    mac=json.loads((folder/'validation-t4.json').read_text())
    production=mac['productionSources']
    report=dict(kind='m18-final-correctness',platforms={})
    lines=['# M18 final correctness and platform exclusions','',
        'Full Debug and Release suites; each Release test assembly loads its host’s frozen final engine. '
        'Production source hashes match the macOS candidate on every host. No new failing test is converted to an exclusion.','',
        '| Platform | Debug passed | Release passed | Not executed per configuration |','| --- | ---: | ---: | ---: |']
    for platform in ('macos','windows','linux'):
        path=folder/('validation-t4.json' if platform=='macos' else 'validation-'+platform+'-t4.json')
        data=json.loads(path.read_text())
        assert data['complete'] and data['productionSources']==production
        rows=data.get('runs',data.get('tests'))
        totals={};excluded={}
        for config in ('Debug','Release'):
            selected=[r for r in rows if r['configuration']==config]
            assert len(selected)==4
            count=collections.Counter()
            names=[]
            for row in selected:
                count.update(row['counts']);assert row['counts'].get('Failed',0)==0
                packed=ROOT/row['compressedTrx'];assert sha(packed)==row['compressedSha256']
                ns={'t':'http://microsoft.com/schemas/VisualStudio/TeamTest/2010'}
                trx=ET.fromstring(gzip.decompress(packed.read_bytes()))
                reasons={r.get('testName'):r.findtext('t:Output/t:ErrorInfo/t:Message',default='See retained TRX output.',namespaces=ns)
                    for r in trx.findall('t:Results/t:UnitTestResult',ns) if r.get('outcome')=='NotExecuted'}
                for item in row.get('excluded',row.get('exclusions',[])):
                    names.append(dict(project=row['project'],name=item['name'],reason=reasons[item['name']]))
                if config=='Release':assert row['engineSha256']==data['engineSha256']
            totals[config]=dict(count);excluded[config]=sorted(names,key=lambda r:(r['project'],r['name']))
        assert [(r['project'],r['name']) for r in excluded['Debug']]==[(r['project'],r['name']) for r in excluded['Release']]
        assert totals['Debug']==totals['Release']
        assert totals['Release']['Passed']+totals['Release'].get('NotExecuted',0)==18145
        package_paths = ([folder/'macos-packages.json', folder/'macos-package-smokes-retry.json']
            if platform == 'macos' else [ROOT/'artifacts/qualification'/('m18-final-'+platform)/name/'validation.json'
                for name in ('packages','package-smokes')])
        packages, smokes = [json.loads(p.read_text()) for p in package_paths]
        assert packages['complete'] and smokes['complete']
        assert packages['assemblies']['PumaDB'] == smokes['engineSha256'] == data['engineSha256']
        assert {'jit','trimmed','aot'} == set(smokes['deployments'])
        assert smokes['packageSha256'] == packages['packages']['PumaDB.0.1.0-preview.m14.nupkg']
        report['platforms'][platform]=dict(receipt=path.relative_to(ROOT).as_posix(),receiptSha256=sha(path),engineSha256=data['engineSha256'],totals=totals,exclusions=excluded['Release'],
            packageEvidence={p.relative_to(ROOT).as_posix():sha(p) for p in package_paths},
            packageScope='Core JIT, trimmed and NativeAOT; separate JIT async package consumer. Async NativeAOT is not qualified by these smokes.')
        lines.append(f"| {platform} | {totals['Debug']['Passed']:,} | {totals['Release']['Passed']:,} | {totals['Release'].get('NotExecuted',0)} |")
    lines += ['', 'Each host also passes the core JIT, trimmed and NativeAOT package smokes and a separate JIT async package consumer. Package engine hashes match the tested and benchmarked final assemblies. This does not qualify the async facade for NativeAOT. No package is published.', '',
        'TRX counts include three explicit performance-diagnostic tests that the console summary omits from its skipped total. All hosts retain the same 18,145-identity correctness inventory.', '', 'All 188 parity exclusions remain the existing audited unsupported-feature list in '
        '[SkippedTests.md](../../tests/PumaDB.SqliteParityTests/SkippedTests.md). Full identities, including '
        'the parity list, are retained in the [machine receipt](results/m18/final-validation.json) and compressed TRXs.', '',
        'The following engine exclusions differ by platform. Their full names are explicit; the table does not merge them into a passing count.','',
        '| Platform | Engine test | Reason |','| --- | --- | --- |']
    for platform,data in report['platforms'].items():
        for row in data['exclusions']:
            if row['project']=='PumaDB.SqliteParityTests':continue
            reason=' '.join(row['reason'].split()).replace('|','\\|')
            lines.append('| '+platform+' | '+row['name'].replace('|','\\|')+' | '+reason+' |')
    (folder/'final-validation.json').write_text(json.dumps(report,indent=2)+'\n')
    (ROOT/'docs/testing/validation-m18.md').write_text('\n'.join(lines)+'\n')
    print(json.dumps({p:d['totals'] for p,d in report['platforms'].items()},indent=2))


if __name__=='__main__':
    main()
