#!/usr/bin/env python3
"""Serial M16 clean qualification; never overlap timing jobs."""
import argparse,json,subprocess
from pathlib import Path

ROOT=Path(__file__).resolve().parents[1]
def main():
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument('--archive',required=True);p.add_argument('--prefix',required=True)
    p.add_argument('--baseline',default='artifacts/performance/m16-qualified-c14')
    p.add_argument('--overview',help='Overview document for a later milestone reusing these unchanged populations.')
    p.add_argument('--title-prefix',default='M16')
    p.add_argument('--tail',action='store_true',help='Add M16.11–.14 front-end, writes and FTS4 completion populations.')
    p.add_argument('--only',nargs='+');args=p.parse_args()
    baseline=args.baseline
    reads=['python3','tools/run-m16.py','--baseline',baseline+'/PumaDB.SqlBench','--candidate',args.archive+'/PumaDB.SqlBench']
    extension=['python3','tools/run-m15-query-diagnostics.py','--baseline',baseline,'--current',args.archive]
    group='group-low,group-high,group-expression,group-mixed,group-desc,group-range'
    sort='sort-ascending,sort-descending,sort-ties,sort-mixed,sort-expression,sort-hidden,sort-offset,sort-wide,sort-full'
    rtree='rtree-selective,rtree-empty,rtree-broad,rtree-limit,rtree-coordinates,rtree-aux-control'
    jobs=[
        ('layers',reads+['--suite','execution','--rows','1000,10000','--width','256'],'m16'),
        ('layers-default',reads+['--suite','execution','--rows','1000,10000','--width','256','--runtime','default'],'m16'),
        ('spill',reads+['--suite','execution','--rows','1000','--width','256','--budget','65536','--only',group+','+sort],'m16'),
        ('tiny',reads+['--suite','execution','--rows','1000','--width','256','--budget','1024','--only',group+','+sort+','+rtree],'m16'),
        ('overflow',reads+['--suite','execution','--rows','1000','--width','8192','--only','record-length,record-type,record-owned,numeric-long,sort-wide,group-low'],'m16'),
        *[(encoding,reads+['--suite','execution','--rows','1000','--encoding',encoding,'--text-width','512','--only',
            'record-length,record-type,record-owned,record-projection,group-mixed,sort-mixed'],'m16') for encoding in ['UTF-8','UTF-16le','UTF-16be']],
        ('rtree-scale',reads+['--suite','execution','--rows','100000','--only',rtree],'m16'),
        ('rtree-zero',reads+['--suite','execution','--rows','10000','--cache','0','--only',rtree],'m16'),
        ('rtree-tiny',reads+['--suite','execution','--rows','10000','--cache','1','--budget','4096','--only',rtree],'m16'),
        ('reads',reads+['--rows','1000,10000'],'m16'),
        ('default',reads+['--rows','1000,10000','--runtime','default'],'m16'),
        ('wal',reads+['--family','wal'],'m16'),
        ('qualification',['python3','tools/run-m15-foundations.py','--baseline',baseline,'--current',args.archive],'foundations'),
        ('retained',extension+['--only','query','maintenance','extensions','coverage','merge','rtree'],'query'),
        ('default-retained',extension+['--runtime','default','--only','extensions','coverage'],'query'),
        ('startup8',extension+['--runtime','default','--only','extensions','coverage','--query-only',
            'phrase_cold_limit,phrase_warm_history,fts5_large_update,external_large_insert,skewed5_changing,blob_read_64k,blob_write_64k_NORMAL,eight_readers_one_writer_NORMAL'],'query'),
    ]
    if args.tail:
        jobs += [('front',reads+['--suite','tail','--rows','1000,10000'],'m16'),
                 ('front-default',reads+['--suite','tail','--rows','1000,10000','--runtime','default'],'m16'),
                 ('writes',reads+['--suite','tail','--family','wal'],'m16'),
                 ('fts4',extension+['--only','fts4'],'query')]
    if args.only:
        assert set(args.only)<=set(j[0] for j in jobs)
        jobs=[j for j in jobs if j[0] in args.only]
    for name,command,report in jobs:
        # A long qualification may be superseded by a new candidate. Stop
        # only between whole cohorts, preserving every completed manifest.
        # Remove this explicit marker to resume; missing cohorts never count
        # as qualified in the evidence verifier.
        stop=ROOT/'artifacts/performance'/(args.prefix+'.stop')
        if stop.exists():
            print('STOP requested before',name,':',stop.read_text().strip(),flush=True)
            return
        prefix=args.prefix+'-'+name;manifest=ROOT/'benchmarks/results'/(prefix+'-manifest.json')
        if manifest.exists():
            data=json.loads(manifest.read_text())
            assert data.get('completedUtc'),f'Incomplete cohort requires inspection: {manifest}'
        else:
            print('START',prefix,flush=True)
            subprocess.run(command+['--prefix',prefix],cwd=ROOT,check=True)
        if report=='m16':summarize=['python3','tools/report-m16.py','--prefix',prefix]
        elif report=='query':summarize=['python3','tools/report-m15-query-diagnostics.py','--prefix',prefix,'--title',args.title_prefix+' retained and extension qualification: '+args.prefix]
        else:summarize=['python3','tools/report-m15-foundations.py','--prefix',prefix,'--allow-plan-changes','--title',args.title_prefix+' execution qualification: '+args.prefix,'--overview',args.overview or ('performance-m16-tail-completion.md' if args.tail else 'performance-'+prefix+'.md')]
        subprocess.run(summarize,cwd=ROOT,check=True)
        print('COMPLETE',prefix,flush=True)

if __name__=='__main__':main()
