#!/usr/bin/env python3
"""Join final source/case ledgers without treating old milestone routes as owners."""
import argparse
from collections import Counter, defaultdict
import json
from pathlib import Path
import re
from admission import ROOT, STATE, sha

SOURCE=ROOT/'vendor/sqlite/source'
LEDGERS=('admission','manual-equivalents','source-guards','source-boundaries',
    'fts-reviews','rtree-reviews','storage-schedules','storage-dynamic-schedules',
    'storage-resource-faults','storage-reconciliation','storage-host-owners',
    'mixed-source-reviews','query-schema-reviews','builtins-api-reviews','public-review',
    'remaining-source-reviews','binding-source-reviews','support-reviews')


def generate(require_complete=True):
    corpus=json.loads((STATE/'corpus.json').read_text())
    inventory=json.loads((ROOT/'tests/PumaDB.SqliteParityTests/UpstreamAudit/inventory.json').read_text())
    support={r['path'] for r in inventory['sqliteSupportingFiles']}
    scripts={r['path'] for r in inventory['sqliteScripts']}
    assert len(support)==len(inventory['sqliteSupportingFiles']), 'Duplicate support inventory entry'
    references=defaultdict(list);inputs=[]
    for name in LEDGERS:
        path=STATE/(name+'.json')
        assert path.exists(), 'Missing final ledger: '+name
        doc=json.loads(path.read_text());inputs.append(dict(path=path.name,sha256=sha(path)))
        seen=set()
        for i,row in enumerate(doc.get('files',doc.get('sourceFiles',[]))):
            # Manual ports deliberately split some sources between owners.
            # Their case/parameter uniqueness is checked by audit_execution.
            identity=(row['path'],row['owner']) if name=='manual-equivalents' else row['path']
            assert identity not in seen, ('Duplicate source owner within ledger',name,identity)
            seen.add(identity)
            if row.get('status') in ('later','open','pending'):continue
            source=row['path']
            assert (SOURCE/source).is_file(),source
            digest=row.get('sourceSha256',row.get('sha256'))
            assert digest==sha(SOURCE/source),(name,source,'source hash drift')
            if name=='mixed-source-reviews':
                assert not any(a['disposition']=='routed' for a in row['assertions']), 'Unresolved mixed assertions: '+source
            references[source].append(dict(ledger=path.name,record=i,
                contract=row.get('disposition',row.get('status','case-owner'))))
        if name=='support-reviews':assert seen==support, 'Support review is missing or adds an inventory entry'
    # This owner uses a singular source rather than the common files array.
    backcompat=json.loads((STATE/'storage-backcompat.json').read_text())
    assert sha(SOURCE/backcompat['source'])==backcompat['sourceSha256'], 'Backcompat source hash drift'
    references[backcompat['source']].append(dict(ledger='storage-backcompat.json',record=None,contract='complete-peer-version-schedule'))
    inputs.append(dict(path='storage-backcompat.json',sha256=sha(STATE/'storage-backcompat.json')))
    missing=[];files=[]
    for item in corpus['sqlite']['files']:
        assert sha(SOURCE/item['path'])==item['sha256'], 'Frozen corpus source hash drift: '+item['path']
        path=item['path'];refs=references[path]
        if refs: role='reviewed-source'
        elif path.endswith('.test') or path in scripts:
            role='UNOWNED';missing.append(path)
        elif path in support:
            # Support files are not independent test passes. Preserve their
            # own text hash and every in-archive caller reference. Standalone
            # executables and language tests require the separate review.
            role='support-dependency'
        else:role='archive-implementation-build-documentation'
        files.append(dict(**item,role=role,owners=refs))
    assert len({f['path'] for f in files})==len(files)
    if require_complete:assert not missing,dict(unowned=missing)
    counts=Counter(f['role'] for f in files)
    return dict(schemaVersion=1,corpusSha256=sha(STATE/'corpus.json'),inputs=inputs,files=files,
        summary=dict(archiveFiles=len(files),scriptFiles=sum(f['path'].endswith('.test') for f in files),
            inventoriedScripts=len(scripts),
            originalSupportingFiles=len(support),roles=dict(sorted(counts.items())),unowned=missing),
        boundary='This is a source-to-case-ledger join, not a file-count coverage score. Each referenced ledger retains its exact case identities, exclusions, expansion, ownership and execution evidence. Multiple supplemental contracts are explicit; they are never added together as distinct original cases. Historical routing ledgers grant no completion credit. M19.14 owns fresh full-suite and final cross-host qualification.')


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('--write',action='store_true');parser.add_argument('--diagnostic',action='store_true')
    args=parser.parse_args();result=generate(not args.diagnostic)
    path=STATE/'corpus-reconciliation.json'
    if args.write:path.write_text(json.dumps(result,indent=2)+'\n')
    elif not args.diagnostic:assert json.loads(path.read_text())==result,'Corpus reconciliation drift'
    print(json.dumps(result['summary'],indent=2))
