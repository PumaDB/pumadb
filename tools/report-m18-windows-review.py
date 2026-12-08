#!/usr/bin/env python3
"""Publish every Windows loss and keep runtime follow-ups separate."""
import hashlib,json
from pathlib import Path
ROOT=Path(__file__).resolve().parents[1]
PREFIX='m18-final-windows-'
NOTES={
 'm5-prepare :: table_point_query / held_read / string':'Primary +14.2/+9.9%; follow-up +16.1/-6.2%. Identical final binaries change -8.4/-6.9%, and an identical UTF-8 point control flags +23.2/+9.3%. Allocation rises 2520 to 2528 B/prepare and collection placement changes. Preserve this measured small ownership cost; no stable >10% throughput regression is established.',
 'm5-prepare :: table_query_24_indexes / autocommit / preencoded_utf8':'One-process +39.2%, other -6.1%; full preparation follow-up has no repeated >10% flag. Keep the lost 1.2x pass.',
 'builtins :: core_numeric / execute':'Primary +8.3/+0.5%, a one-pair boundary crossing. Numeric implementation is unchanged; preserve the 1.2x loss.',
 'builtins :: unicode / execute':'Primary +17.4/-0.2%, no repeated increase; preserve the 2x loss and original samples.',
 'builtins :: json_validate / execute':'Primary +9.9/+3.0%, below the repeated-significant rule. Preserve the 2x loss; other JSON gains do not restore it.',
 'builtins :: json_aggregate / execute':'Primary +9.95/+2.0%, below the repeated-significant rule. Preserve the 2x loss and original allocation/GC evidence.',
 'builtins :: jsonb_each / execute':'Primary +8.0/+5.0% (second unrounded value 4.96%), with repeated native-relative +5.3/+7.7%. Keep this smaller watchpoint.',
 'extensions :: fts5 / snippet / memory / one batch transaction':'Managed -0.15/+0.79%, a small native-relative crossing of 1.6x. Full extension follow-up remains separate; keep the lost pass.',
 'fts-merge :: step-column / WAL/NORMAL':'Primary +24.0/+3.0%, not repeated; request geometry and completion retain separate controls. Keep the 1.6x loss.',
 'fts-merge :: default-inserts-full / WAL/FULL':'Primary +8.3/+8.7%, then +0.3/-1.5% in the full-family follow-up. Keep the primary 2x loss and FULL commit watchpoint; no durability policy changes.',
}

def main():
 folder=ROOT/'benchmarks/results';sources={}
 def load(name):
  p=folder/(PREFIX+name+'.json');sources[p.relative_to(ROOT).as_posix()]=hashlib.sha256(p.read_bytes()).hexdigest();return json.loads(p.read_text())
 ledger=load('full-ledger');reviews=[]
 for r in ledger['measurements']:
  lost=[t for t,s in r['thresholdStatus'].items() if s['baseline'] and not s['current']]
  if lost or r['reviewRepeated5Percent']:reviews.append(dict(r,lost=lost,assessment=NOTES[r['identity']]))
 histories={name:load(name+'-summary') for name in ('review','prepare-identical','common-untiered','common-default','common-review-default','common-identical-default')}
 result=dict(kind='m18-windows-regression-review',sourceFiles=sources,originalReviews=reviews,histories=histories,
  limitations=['Original 447 measured plus one unavailable identity, denominator 448. No follow-up restores a lost pass.',
   'Default RTREE changing update is +20.8/+57.7% in the primary common history, +1.3/+5.7% in the full watchlist follow-up. Identical final binaries show +11.2/-3.3%. Runtime-history variation is observed; no specific tiering event is inferred without tracing.',
   'Untiered common FULL commits have managed -1.1/+2.9% but native-relative +5.6/+6.9%; preserve the ratio flag. Point reads and indexed writes have no repeated >5% flag under either runtime.',
   'The native-input audit proves the two Linux-only helper edits preprocess identically on Windows; exact archived input and library hashes are retained. No oracle rebuild or production source change was needed.'])
 (folder/(PREFIX+'qualification.json')).write_text(json.dumps(result,indent=2)+'\n')
 lines=['# M18 Windows regression review','','[Final report](performance-m18.md). Original counts remain **76 / 135 / 231 / 320 / 441**, with Windows `HAS_MOVED` unavailable in the denominator of 448.','',
 '| Identity | Lost thresholds | Managed change % | Native-ratio change % | Assessment |','| --- | --- | ---: | ---: | --- |']
 pair=lambda v:' / '.join(f'{x:+.2f}' for x in v)
 for r in reviews:lines.append('| '+r['identity']+' | '+(', '.join(r['lost']) or 'None; flag')+' | '+pair(r['managedChangePercent'])+' | '+pair(r['slowdownChangePercent'])+' | '+r['assessment']+' |')
 lines+=['',*result['limitations'],'', 'The [machine review](../../benchmarks/results/m18-final-windows-qualification.json) retains full times, ratios, allocations and all separate histories.']
 (ROOT/'docs/performance/performance-m18-final-windows-regressions.md').write_text('\n'.join(lines)+'\n')
 print(len(reviews),'Windows identities reviewed')

if __name__=='__main__':main()
