#!/usr/bin/env python3
"""Retain a separate, completed M18 platform follow-up archive."""
import argparse,hashlib,json,tarfile
from pathlib import Path
ROOT=Path(__file__).resolve().parents[1]

def main():
 p=argparse.ArgumentParser();p.add_argument('--platform',required=True);p.add_argument('--suffixes',nargs='+',required=True);a=p.parse_args()
 prefix='m18-final-'+a.platform;files={}
 sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
 for suffix in a.suffixes:
  name=prefix+'-'+suffix
  manifest=json.loads((ROOT/'benchmarks/results'/(name+'-manifest.json')).read_text())
  assert manifest['completedUtc']
  for directory,pattern in [('benchmarks/results',name+'*.json'),('docs/performance','performance-'+name+'*.md'),('artifacts/performance',name+'*.log')]:
   for f in (ROOT/directory).glob(pattern):files[f.relative_to(ROOT).as_posix()]=sha(f)
 for f in (ROOT/'artifacts/qualification'/prefix).glob('*review*'):
  if f.is_file():files[f.relative_to(ROOT).as_posix()]=sha(f)
 for f in (Path(__file__),ROOT/'tools'/('m18-'+a.platform+'-review.py')):
  files[f.relative_to(ROOT).as_posix()]=sha(f)
 archive=ROOT.parent/(prefix+'-review-evidence.tar.gz');assert not archive.exists()
 with tarfile.open(archive,'w:gz') as saved:
  for name,digest in files.items():
   assert sha(ROOT/name)==digest
   saved.add(ROOT/name,arcname=name,recursive=False)
 receipt=dict(platform=a.platform,files=files,archiveSha256=sha(archive),suffixes=a.suffixes)
 (ROOT.parent/(prefix+'-review-evidence-manifest.json')).write_text(json.dumps(receipt,indent=2)+'\n')
 print('Archived',len(files),'follow-up files')

if __name__=='__main__':main()
