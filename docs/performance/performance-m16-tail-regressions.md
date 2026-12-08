# M16.11–M16.15 regression and history dispositions

The final C10 qualification contains **49 repeated increases above 5%**, including
**16 above 10%**, in managed elapsed time, native slowdown ratio or preparation.
The [complete movement table](performance-m16-tail-c10-overview.md#retained-movements-requiring-disposition)
retains every row and both pairs. The following follow-ups supplement those
original results; they do not replace them or change the 448 threshold counts.
All runs are serial and retain their original runtime, population, warmups and
history unless explicitly labelled as an attribution experiment.

## Original 448 scenarios

There are four repeated native-ratio flags and no repeated >10% managed-time
flag in the original sweep. The 133-case foundation repeat (`docs/performance/performance-m16-tail-c10-foundation-followup-scenarios.md`)
reruns all M1 codec/value, M3 pager, M5 prepare and M6 execution cases.

| Original flag | Follow-up evidence | Disposition |
| --- | --- | --- |
| Declared integer affinity: ratio +25.0/+13.6% | Managed time 0.0/−0.0%, ratio 0.698/0.700×; zero allocation | Original increase does not repeat. Value conversion source is unchanged. Preserve the original and the follow-up's separate decimal-affinity flag below. |
| Growing WAL, FULL/native-default: ratio +112.4/+126.9% | Managed 131.891/129.256 → 129.286/131.027 ms, −2.0/+1.4%; current ratio 1.034/1.020×, but relative ratio still +87.9/+100.6% | Native FULL timing changed. Pager/WAL code and 80.45 B/transaction are unchanged; conservative-PSOW=0 does not repeat the increase. This is not evidence of a twofold managed slowdown or permission to combine FULL contracts. |
| Held-read, first statement with owned long UTF-8 tail: ratio +10.4/+14.0% | Managed −0.8/+0.3%, ratio 2.588/2.613× | Increase does not repeat. The full-tail decoding/ownership parity gap remains. |
| Sparse parameter name/index: ratio +10.8/+34.4% | Managed +0.2/0.0%, ratio 0.333/0.313×; zero allocation | Increase does not repeat. No name/index lookup optimization is admitted from this timing change alone. |

The 5–10% original movements remain visible too: integer/numeric affinity,
unordered narrow execution, B-tree insert, nullable-column DDL, batched insert,
short FTS, common-limit lookup, filtered JSON and generated transfer. Affinity
and narrow execution are covered by the full foundation repeat; prepared narrow
scan changes +1.7/+0.9% there. The B-tree/pager/value implementations are unchanged.
DDL/DML retain measured ownership/preparation costs; their original ratios and
samples are not waived by a subsystem's unchanged source. No universal
no-regression claim is made for these controls.

The foundation follow-up introduces a separate UTF-16 decimal-affinity time flag:
**+12.6/+13.1%**, 2.625/2.751 → 2.956/3.111 ms, **1.083/1.102×**, with zero
allocation. It was not a flag in the original qualification. Conversion source
and the original harness are unchanged; runtime/code-placement attribution
remains open rather than modifying an unrelated value primitive speculatively.

## Preparation and runtime history

The 70-case default preparation repeat (`docs/performance/performance-m16-tail-c10-preparation-followup-layers-default.md`)
does not repeat the original numeric-mixed 1k preparation flag: it changes
−51.9/−20.4%. Broad RTREE 10k preparation changes +24.3/−22.8%, also failing to
repeat in both pairs. Numeric-point, RTREE LIMIT and full-sort movements remain
visible in both complete tables. The repeat introduces a 1k expression-group
preparation flag of +19.1/+16.8%; its execution is +0.1/+0.1%. Short preparation
and method-promotion history still need work; longer warmups do not close them.

The exact eight-case startup repeat (`docs/performance/performance-m16-tail-c10-default-followup-startup8.md`)
has no repeated >10% flag. Shared-reader/writer NORMAL time changes −1.6/+3.1%,
after the original +58.2/+25.2% increase. The full retained coverage repeat is
−0.7/+4.2%, while its native ratio still changes +72.8/+28.8%. Thread scheduling,
native timing and writer latency must remain separate; neither a whole-cohort
average nor a warmed result closes the startup gate. The C12 one-row UPDATE
pilot did not establish a repeatable improvement and was removed.

The 22-case default front-end repeat (`docs/performance/performance-m16-tail-c10-default-followup-front-default.md`)
has no repeated >10% flag. Its 1k changing-JSON control improves 4.6/6.1%, at
1.559/1.530×, rather than repeating the original +14.4/+13.0%. C12's removal of
the identity cache lookup was essentially flat against C10 and is rejected;
it did not explain the original flag. Constant/multiple JSON consumers retain
their separate allocation and full-validation controls.

The 5–10% preparation movements for derived inputs, miss joins and BETWEEN,
alongside tiny-cache RTREE LIMIT and spill sorting, retain their original raw
samples. Current changes add eight bytes to several private projection owners
to retain schema encoding. No query budget is increased and no callback or
parameter is moved into shared metadata. These minor allocation changes are
explicit costs; they do not explain away a large time flag.

## Complete FTS and maintenance families

The 80-case retained-family repeat (`docs/performance/performance-m16-tail-c10-retained-followup.md`)
includes complete maintenance, extension and ownership families. NORMAL rebuild
time changes +4.5/+6.0%; FULL changes +4.6/−22.2%. Their original repeated ratio
flags do not repeat. Source/pager budgets, final images and integrity checks are
preserved. The separate FULL/fullfsync result is retained too.

Managed-written reverse FTS is an **unresolved confirmed measurement concern**.
The original managed change is +219.0/+33.7%; the full-family repeat is
**+24.1/+21.3%**, with native-ratio change **+17.7/+18.3%**. In the latter run,
managed time is 0.494/0.486 → 0.613/0.590 ms. Geometry remains **931,904 bytes,
1,826 leaf pages and 64 doclist pages**; allocation is 116,040 → 116,136 B and
timed GC pause is zero. The no-index reverse control also retains a repeated
ratio flag (+30.6/+15.4%) with opposite managed-time movements (−10.5/+47.8%).
Its geometry remains 929,931 bytes, 1,826 leaves and zero doclist pages.

The resident-leaf optimization is forward-only. Reverse seek, reverse-offset
decoding, cache budgets and output geometry are unchanged. Ordered segment
metadata changes setup allocation, but 96 extra bytes do not account for the
observed increase. File access, setup/code shape and writer-created history need
a same-image, work-attributed investigation. The original increase cannot be
called fixed on the strength of geometry or an isolated warm read. M16.15's
regression gate remains open.

The retained repeat also flags cold NEAR (+30.4/+26.9% managed), cold AND
(+25.9/+21.2%) and warm AND native ratio (+17.6/+34.9%). The
68-case default repeat (`docs/performance/performance-m16-tail-c10-default-followup-default-retained.md`)
introduces cold NEAR/OR and native-written seek managed-time flags, warm phrase/
complete AND ratio flags and legacy-contentless insertion time. These are
additional observations, not exclusions from the original cohort. Cold setup and
full process history remain acceptance controls for any next FTS change.

The original default prefix-complete and FTS4 phrase ratio flags do not repeat:
prefix time is −10.0/−1.8%, FTS4 phrase +1.9/+0.5%. Default complete FTS5 phrase
does retain the gain: the follow-up is **10.322/9.884×**, time **−39.5/−33.2%**.
The remaining distance to 1.2× is large. C11's five-method compilation pilot
improved an isolated phrase history but worsened seek controls in the full
family, so none of its attributes is retained.

The original 5–10% large-insert, cold LIMIT, default NOT/prefix, RTREE changing,
BLOB-write and startup FTS movements all remain in the audit and these complete
family repeats. RTREE changing becomes +1.4/+6.8% in the default repeat; no
RTREE algorithm changed in this batch. Separate native/managed elapsed times,
first-row cost and allocations are required to interpret every ratio movement.

## Write and FTS4 completion tradeoffs

The complete 44-case write family has no repeated >10% time or ratio flag. Its
FULL prepared composite-parent probe has a repeated >5% ratio movement despite
managed time −12.5/+7.0%; allocation rises 218 → 306 B. The additional immutable
layout/private ownership cost is retained explicitly. Ordinary generated-index
updates also allocate more, as detailed in the completion report; prepared
execution gains do not erase that cost.

FTS4 optimize increases **10.3/6.0%**, about 14.5 KB additional allocation. The
new single-segment no-work check queries level groups before a needed whole
optimize. That guard avoids the much larger redundant final rewrite in bounded
completion but is extra setup for a multi-segment optimize. A cheaper shared
segment-directory proof is a future target. Complete16 allocation also rises
about 18%; reducing individual merge-step latency is not a completion-parity
claim. These less frequent maintenance tradeoffs are documented, not granted
automatic exceptions from the numerical target.

## Inherited M15/M16 obligations

These runs deliberately compare with the original older frozen engines, rather
than C24: pre-M16 C6 `f4ecadb4` for query histories and M15 `ed91d13f` for FTS.
The contentless run also freezes the original M15 harness. Their populations,
runtime histories and denominators remain separate from final C10 qualification.

| Inherited population | Cases | Current cumulative <1.2 / <1.6 / <2× | Result |
| --- | ---: | ---: | --- |
| Long query history (`docs/performance/performance-m16-tail-c10-inherited-long-history.md`), 100 query / 2,000 prepare warmups | 26 | 2 / 4 / 6 | 10k clustered remains +35.1/+36.4% time at 5.674/5.600×. This preserves the C14 long-history concern. |
| Control-only history (`docs/performance/performance-m16-tail-c10-inherited-control-history.md`), original three warmups | 20 | 2 / 2 / 3 | 1k automatic join improves 31.1/12.2%; 1k materialization still increases 13.9/12.7%, at 3.549/3.474×. |
| Original default query population (`docs/performance/performance-m16-tail-c10-inherited-original-default.md`), original three warmups | 74 | 14 / 14 / 17 | 10k clustered increases 268.1/270.1%, at 13.857/13.530×; 1k materialization increases 42.0/38.4%, at 3.676/3.680×. Earlier removal of unrelated scan work changes subsequent promotion history. The complete table retains preparation flags too. |
| Original contentless maintenance family (`docs/performance/performance-m16-tail-c10-inherited-contentless-family-scenarios.md`), original 500-delete contract | 12 | 0 / 1 / 2 | No repeated >10% flag. Threshold deletion improves 23.7/5.1%, at 3.367/3.309×; the historical regression is not repeated. |
| Full default FTS family (`docs/performance/performance-m16-tail-c10-inherited-fts-default-family.md`) | 52 | 14 / 17 / 29 | Complete phrase improves 37.6/42.4%, at 9.701/9.432×. No-index managed-written seek/reverse still have managed-time flags while native also slows. |

The inherited query histories show why warmed results cannot replace original
startup acceptance. The long/control/original populations all remain available,
including the longer run's JIT counters. M16.12's history-resolution task is
still open; an improvement to this batch's C24 comparison does not erase it.

The original contentless family's threshold-delete allocation falls
11,351.6/11,359.8 → **10,786.1 B/op**. Median timed GC pause changes
0.951/0 → **0/0 ms**; none of its 14 C10 timed samples collects. No forced GC is
added to that acceptance harness or production. The final 448's newer harness
independently records **3.353/3.409×**, time −3.1/−3.3% versus C24,
11,262.4/11,254.2 → **10,794.3 B/op**, with median GC pause zero in both engines
and one collection in each C10 process's last sample. Harness histories and the
eight-byte per-operation reporting difference are retained separately.

This supports resolving the observed contentless timing regression in the
defined full family, but not its 1.2× parity gate or all future GC histories.
Default phrase remains far from parity even after resident-leaf alignment, so
M16.13's combined resolution task remains open. The unchanged full-family
populations are required again for the next pending/merge or compilation change.

The [checkpoint log](performance-m16-tail-transfers.md) preserves the rejected
SELECT iterator, automatic FTS4 reread, broad compilation and single-row/JSON
pilots. The [pending experiment](performance-m16-tail-pending.md) remains
test-only because its complete producer/consumer ownership costs do not justify
production integration.
