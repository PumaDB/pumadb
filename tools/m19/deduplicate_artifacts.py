#!/usr/bin/env python3
"""Deduplicate immutable traces or frozen benchmark binaries, retaining all paths."""
import argparse
import collections
import hashlib
import json
import os
from pathlib import Path
import stat

ROOT=Path(__file__).resolve().parents[2]


def digest(path):
    value=hashlib.sha256()
    with path.open('rb')as f:
        while chunk:=f.read(8*1024*1024):value.update(chunk)
    return value.hexdigest()


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--receipt',required=True)
    parser.add_argument('--scope',choices=('traces','frozen-binaries'),default='traces')
    args=parser.parse_args()
    receipt=(ROOT/args.receipt).resolve();assert receipt.is_relative_to(ROOT/'artifacts')and not receipt.exists()
    groups=collections.defaultdict(list);seen=set()
    roots=[ROOT/'artifacts'] if args.scope=='traces'else [
        p for p in (ROOT/'artifacts/performance').iterdir()
        if p.is_dir()and not p.is_symlink()and (p/'provenance.json').is_file()and not p.name.endswith('-source')]
    for root in roots:
        for directory,dirs,files in os.walk(root):
            dirs[:]=[d for d in dirs if d not in('testdir','bin','obj','__pycache__')]
            for name in files:
                if args.scope=='traces'and name!='events.jsonl':continue
                if args.scope=='frozen-binaries'and Path(name).suffix not in('.dll','.pdb','.dylib'):continue
                path=Path(directory)/name;info=path.lstat()
                if not stat.S_ISREG(info.st_mode)or info.st_size<65536 or(info.st_dev,info.st_ino)in seen:continue
                seen.add((info.st_dev,info.st_ino))
                with path.open('rb')as f:
                    first=f.read(4096);f.seek(max(0,info.st_size-4096));last=f.read()
                key=(info.st_dev,info.st_size,stat.S_IMODE(info.st_mode),hashlib.sha256(first+last).hexdigest())
                groups[key].append((path,info))
    count=0;removed=0;checked=0
    with receipt.open('x')as output:
        for candidates in groups.values():
            if len(candidates)<2:continue
            canonical={}
            for path,before in candidates:
                value=digest(path);checked+=1
                after=path.stat();assert(after.st_size,after.st_mtime_ns)==(before.st_size,before.st_mtime_ns),'Artifact changed during cleanup'
                if value not in canonical:canonical[value]=path;continue
                first=canonical[value]
                if first.stat().st_nlink>=30000:canonical[value]=path;continue
                temporary=path.with_name(path.name+'.dedupe-tmp');assert not temporary.exists()
                os.link(first,temporary);os.replace(temporary,path)
                assert os.path.samefile(first,path)
                row=dict(path=path.relative_to(ROOT).as_posix(),canonical=first.relative_to(ROOT).as_posix(),sha256=value,
                    logicalBytes=before.st_size,physicalBytesBefore=before.st_blocks*512)
                output.write(json.dumps(row)+'\n');count+=1;removed+=before.st_blocks*512
                if count%100==0:output.flush();print(count,'duplicate artifacts replaced;',round(removed/1024**3,2),'GiB prior physical allocation',flush=True)
    summary=dict(action='SHA-256-verified hard links for immutable artifacts; all original content and paths retained',scope=args.scope,
        candidateFiles=sum(len(c)for c in groups.values()if len(c)>1),hashedFiles=checked,aliases=count,
        priorPhysicalBytes=removed,receipt=str(receipt.relative_to(ROOT)))
    receipt.with_suffix('.summary.json').write_text(json.dumps(summary,indent=2)+'\n');print(json.dumps(summary))


if __name__=='__main__':main()
