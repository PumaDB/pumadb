#!/usr/bin/env python3
"""Compress completed M19.12 traces, verifying a lossless round trip first."""
import argparse
import gzip
import hashlib
import json
from pathlib import Path
import shutil

ROOT=Path(__file__).resolve().parents[2]


def digest(stream):return hashlib.file_digest(stream,'sha256').hexdigest()


def archive(folder):
    assert folder.resolve().is_relative_to(ROOT/'artifacts/m19-public')
    reports=list(folder.glob('report-*-of-*.json'))
    assert len(reports)==1
    report=json.loads(reports[0].read_text());assert report['completed'],'Active evidence cannot be archived'
    receipts=[]
    for run in report['runs']:
        for backend in run['backends']:
            path=folder/run['path']/backend['backend']/'events.jsonl'
            if not path.exists() or path.stat().st_size<64*1024**2:continue
            zipped=path.with_suffix('.jsonl.gz');assert not zipped.exists()
            with path.open('rb')as stream:original=digest(stream)
            with path.open('rb')as source,gzip.open(zipped,'wb',compresslevel=3)as destination:shutil.copyfileobj(source,destination,8*1024**2)
            with gzip.open(zipped,'rb')as stream:assert digest(stream)==original,'Archive verification failure'
            with zipped.open('rb')as stream:compressed=digest(stream)
            receipts.append(dict(path=str(path.relative_to(ROOT)),archive=str(zipped.relative_to(ROOT)),originalSha256=original,
                archiveSha256=compressed,originalBytes=path.stat().st_size,archiveBytes=zipped.stat().st_size))
            path.unlink()
    (folder/'trace-archives.json').write_text(json.dumps(receipts,indent=2)+'\n')
    return receipts


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('folders',type=Path,nargs='+');args=parser.parse_args()
    for path in args.folders:print(json.dumps(archive(path.resolve())),flush=True)
