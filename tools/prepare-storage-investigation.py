#!/usr/bin/env python3
"""Make benchmark-only source variants. Never edits the production source tree."""
import argparse
import hashlib
import json
import subprocess
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
parser = argparse.ArgumentParser()
parser.add_argument('variant', choices=['baseline', 'lazy-cleanup', 'lazy-cleanup-locks'])
parser.add_argument('--source-ref', default='9658032c69a92698f8ff5a6ee5e36d40d887e602', help='Historical baseline commit, or workspace for current production')
args = parser.parse_args()
if args.source_ref == 'workspace' and args.variant != 'baseline':
    parser.error('Workspace production already contains the optimizations; use variant baseline with --source-ref workspace.')
target = ROOT / 'artifacts/investigation/storage' / args.variant / 'src'
source = ROOT / 'src/PumaDB'
original = hashlib.sha256()
if args.source_ref == 'workspace':
    names = [str(p.relative_to(ROOT)) for p in sorted(source.rglob('*.cs')) if not any(part in ('obj','bin') for part in p.relative_to(source).parts)]
else:
    names = subprocess.check_output(['git', 'ls-tree', '-r', '--name-only', args.source_ref, 'src/PumaDB'], cwd=ROOT, text=True).splitlines()
    names = sorted(name for name in names if name.endswith('.cs'))
expected = {target / Path(name).relative_to('src/PumaDB') for name in names}
for stale in target.rglob('*.cs'):
    if stale not in expected:
        stale.unlink()
for name in names:
    relative = Path(name).relative_to('src/PumaDB')
    content = (ROOT / name).read_text() if args.source_ref == 'workspace' else subprocess.check_output(['git','show', args.source_ref + ':' + name], cwd=ROOT, text=True)
    original.update(str(relative).encode()); original.update(content.encode())
    if args.variant != 'baseline' and str(relative) == 'Storage/WalLog.cs':
        before = '            Index.Cleanup(_writing.Frames);'
        after = '            if (Index.PageNumber(_writing.Frames + 1) != 0) Index.Cleanup(_writing.Frames);'
        assert content.count(before) == 1
        content = content.replace(before, after)
    if args.variant == 'lazy-cleanup-locks' and str(relative) == 'Platform/MacOsVfs.cs':
        before = '''            var points = new SortedSet<long> { start, end };'''
        after = '''            bool overlap = false;
            foreach (FileLock item in entry.Locks)
                if (item.Start < end && start < item.End) { overlap = true; break; }
            if (!overlap)
            {
                SetNativeLock(start, end - start, 2, allowBusy: false);
                return;
            }
            var points = new SortedSet<long> { start, end };'''
        assert content.count(before) == 1
        content = content.replace(before, after)
    destination = target / relative
    destination.parent.mkdir(parents=True, exist_ok=True)
    destination.write_text(content)
(target.parent / 'source.json').write_text(json.dumps({'variant': args.variant, 'originalSourceSha256': original.hexdigest(), 'productionUnchanged': True, 'sourceRef': args.source_ref}, indent=2)+'\n')
print(target)
