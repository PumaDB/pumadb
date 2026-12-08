# M17.6–M17.8 regression and history review

[Implementation](performance-m17-fts.md) · [Complete overview](performance-m17-fts-c16-overview.md)

Positive changes mean slower. Flags require >10% in both observations. They are
investigation triggers, not statistical confidence claims. Final populations and
historical experiments are labelled separately; no blanket no-regression claim is made.

| Population / scope | Cases | Flagged time, ratio or preparation |
| --- | ---: | ---: |
| m17-fts-c16-layers (`benchmarks/results/m17-fts-c16-layers-summary.json`) / supplemental | 70 | 0 |
| m17-fts-c16-layers-default (`benchmarks/results/m17-fts-c16-layers-default-summary.json`) / supplemental | 70 | 2 |
| m17-fts-c16-spill (`benchmarks/results/m17-fts-c16-spill-summary.json`) / supplemental | 15 | 0 |
| m17-fts-c16-tiny (`benchmarks/results/m17-fts-c16-tiny-summary.json`) / supplemental | 21 | 0 |
| m17-fts-c16-overflow (`benchmarks/results/m17-fts-c16-overflow-summary.json`) / supplemental | 6 | 0 |
| m17-fts-c16-rtree-scale (`benchmarks/results/m17-fts-c16-rtree-scale-summary.json`) / supplemental | 6 | 0 |
| m17-fts-c16-rtree-zero (`benchmarks/results/m17-fts-c16-rtree-zero-summary.json`) / supplemental | 6 | 0 |
| m17-fts-c16-rtree-tiny (`benchmarks/results/m17-fts-c16-rtree-tiny-summary.json`) / supplemental | 6 | 0 |
| m17-fts-c16-reads (`benchmarks/results/m17-fts-c16-reads-summary.json`) / supplemental | 74 | 0 |
| m17-fts-c16-default (`benchmarks/results/m17-fts-c16-default-summary.json`) / supplemental | 74 | 0 |
| m17-fts-c16-wal (`benchmarks/results/m17-fts-c16-wal-summary.json`) / supplemental | 12 | 1 |
| m17-fts-c16-qualification (`benchmarks/results/m17-fts-c16-qualification-summary.json`) / immediate-original448 | 448 | 6 |
| m17-fts-c16-retained (`benchmarks/results/m17-fts-c16-retained-summary.json`) / supplemental | 120 | 4 |
| m17-fts-c16-default-retained (`benchmarks/results/m17-fts-c16-default-retained-summary.json`) / supplemental | 68 | 2 |
| m17-fts-c16-startup8 (`benchmarks/results/m17-fts-c16-startup8-summary.json`) / supplemental | 8 | 0 |
| m17-fts-c16-UTF-8 (`benchmarks/results/m17-fts-c16-UTF-8-summary.json`) / supplemental | 6 | 0 |
| m17-fts-c16-UTF-16le (`benchmarks/results/m17-fts-c16-UTF-16le-summary.json`) / supplemental | 6 | 0 |
| m17-fts-c16-UTF-16be (`benchmarks/results/m17-fts-c16-UTF-16be-summary.json`) / supplemental | 6 | 0 |
| m17-fts-c16-front (`benchmarks/results/m17-fts-c16-front-summary.json`) / supplemental | 22 | 0 |
| m17-fts-c16-front-default (`benchmarks/results/m17-fts-c16-front-default-summary.json`) / supplemental | 22 | 0 |
| m17-fts-c16-writes (`benchmarks/results/m17-fts-c16-writes-summary.json`) / supplemental | 44 | 0 |
| m17-fts-c16-fts4 (`benchmarks/results/m17-fts-c16-fts4-summary.json`) / supplemental | 4 | 0 |
| m17-fts-c16-fixed (`benchmarks/results/m17-fts-c16-fixed-summary.json`) / fixed-original448 | 448 | 4 |
| m17-fts-c16-images-default (`benchmarks/results/m17-fts-c16-images-default-summary.json`) / shared-image-follow-up | 52 | 1 |
| m17-fts-c16-images (`benchmarks/results/m17-fts-c16-images-summary.json`) / shared-image-follow-up | 52 | 0 |
| m17-fts-c10-merge-order (`benchmarks/results/m17-fts-c10-merge-order-summary.json`) / checkpoint-against-C9 | 4 | 0 |
| m17-fts-c1 (`benchmarks/results/m17-fts-c1-summary.json`) / checkpoint-not-final-qualification | 88 | 2 |
| m17-fts-c2 (`benchmarks/results/m17-fts-c2-summary.json`) / checkpoint-not-final-qualification | 111 | 2 |
| m17-fts-c3 (`benchmarks/results/m17-fts-c3-summary.json`) / checkpoint-not-final-qualification | 88 | 1 |
| m17-fts-c4 (`benchmarks/results/m17-fts-c4-summary.json`) / checkpoint-not-final-qualification | 62 | 9 |
| m17-fts-c5 (`benchmarks/results/m17-fts-c5-summary.json`) / checkpoint-not-final-qualification | 111 | 11 |
| m17-fts-c6 (`benchmarks/results/m17-fts-c6-summary.json`) / checkpoint-not-final-qualification | 12 | 1 |
| m17-fts-c7 (`benchmarks/results/m17-fts-c7-summary.json`) / checkpoint-not-final-qualification | 51 | 5 |
| m17-fts-c8 (`benchmarks/results/m17-fts-c8-summary.json`) / checkpoint-not-final-qualification | 12 | 3 |
| m17-fts-c9 (`benchmarks/results/m17-fts-c9-summary.json`) / checkpoint-not-final-qualification | 111 | 0 |
| m17-fts-c3-images-default (`benchmarks/results/m17-fts-c3-images-default-summary.json`) / checkpoint-follow-up-not-final | 52 | 3 |
| m17-fts-c9-fts4 (`benchmarks/results/m17-fts-c9-fts4-summary.json`) / checkpoint-follow-up-not-final | 4 | 0 |
| m17-fts-c10-layers (`benchmarks/results/m17-fts-c10-layers-summary.json`) / complete-C10-checkpoint | 70 | 0 |
| m17-fts-c10-layers-default (`benchmarks/results/m17-fts-c10-layers-default-summary.json`) / complete-C10-checkpoint | 70 | 1 |
| m17-fts-c10-spill (`benchmarks/results/m17-fts-c10-spill-summary.json`) / complete-C10-checkpoint | 15 | 0 |
| m17-fts-c10-tiny (`benchmarks/results/m17-fts-c10-tiny-summary.json`) / complete-C10-checkpoint | 21 | 0 |
| m17-fts-c10-overflow (`benchmarks/results/m17-fts-c10-overflow-summary.json`) / complete-C10-checkpoint | 6 | 0 |
| m17-fts-c10-rtree-scale (`benchmarks/results/m17-fts-c10-rtree-scale-summary.json`) / complete-C10-checkpoint | 6 | 0 |
| m17-fts-c10-rtree-zero (`benchmarks/results/m17-fts-c10-rtree-zero-summary.json`) / complete-C10-checkpoint | 6 | 0 |
| m17-fts-c10-rtree-tiny (`benchmarks/results/m17-fts-c10-rtree-tiny-summary.json`) / complete-C10-checkpoint | 6 | 0 |
| m17-fts-c10-reads (`benchmarks/results/m17-fts-c10-reads-summary.json`) / complete-C10-checkpoint | 74 | 0 |
| m17-fts-c10-default (`benchmarks/results/m17-fts-c10-default-summary.json`) / complete-C10-checkpoint | 74 | 0 |
| m17-fts-c10-wal (`benchmarks/results/m17-fts-c10-wal-summary.json`) / complete-C10-checkpoint | 12 | 0 |
| m17-fts-c10-qualification (`benchmarks/results/m17-fts-c10-qualification-summary.json`) / complete-C10-checkpoint | 448 | 2 |
| m17-fts-c10-retained (`benchmarks/results/m17-fts-c10-retained-summary.json`) / complete-C10-checkpoint | 120 | 4 |
| m17-fts-c10-default-retained (`benchmarks/results/m17-fts-c10-default-retained-summary.json`) / complete-C10-checkpoint | 68 | 4 |
| m17-fts-c10-startup8 (`benchmarks/results/m17-fts-c10-startup8-summary.json`) / complete-C10-checkpoint | 8 | 0 |
| m17-fts-c10-UTF-8 (`benchmarks/results/m17-fts-c10-UTF-8-summary.json`) / complete-C10-checkpoint | 6 | 0 |
| m17-fts-c10-UTF-16le (`benchmarks/results/m17-fts-c10-UTF-16le-summary.json`) / complete-C10-checkpoint | 6 | 0 |
| m17-fts-c10-UTF-16be (`benchmarks/results/m17-fts-c10-UTF-16be-summary.json`) / complete-C10-checkpoint | 6 | 0 |
| m17-fts-c10-front (`benchmarks/results/m17-fts-c10-front-summary.json`) / complete-C10-checkpoint | 22 | 0 |
| m17-fts-c10-front-default (`benchmarks/results/m17-fts-c10-front-default-summary.json`) / complete-C10-checkpoint | 22 | 0 |
| m17-fts-c10-writes (`benchmarks/results/m17-fts-c10-writes-summary.json`) / complete-C10-checkpoint | 44 | 0 |
| m17-fts-c10-fts4 (`benchmarks/results/m17-fts-c10-fts4-summary.json`) / complete-C10-checkpoint | 4 | 0 |
| m17-fts-c10-fixed (`benchmarks/results/m17-fts-c10-fixed-summary.json`) / complete-C10-checkpoint | 448 | 3 |
| m17-fts-c10-images-default (`benchmarks/results/m17-fts-c10-images-default-summary.json`) / complete-C10-checkpoint | 52 | 3 |
| m17-fts-c10-images (`benchmarks/results/m17-fts-c10-images-summary.json`) / complete-C10-checkpoint | 52 | 1 |
| m17-fts-c11 (`benchmarks/results/m17-fts-c11-summary.json`) / C11-RTREE-cursor-checkpoint | 180 | 5 |
| m17-fts-c11-images (`benchmarks/results/m17-fts-c11-images-summary.json`) / C11-RTREE-cursor-checkpoint | 52 | 1 |
| m17-fts-c11-images-default (`benchmarks/results/m17-fts-c11-images-default-summary.json`) / C11-RTREE-cursor-checkpoint | 52 | 2 |
| m17-fts-c12 (`benchmarks/results/m17-fts-c12-summary.json`) / C12-NEAR-checkpoint | 180 | 0 |
| m17-fts-c12-images (`benchmarks/results/m17-fts-c12-images-summary.json`) / C12-NEAR-checkpoint | 52 | 1 |
| m17-fts-c12-images-default (`benchmarks/results/m17-fts-c12-images-default-summary.json`) / C12-NEAR-checkpoint | 52 | 0 |
| m17-fts-c12-near-order (`benchmarks/results/m17-fts-c12-near-order-summary.json`) / C12-NEAR-checkpoint | 52 | 1 |
| m17-fts-c13-transfer (`benchmarks/results/m17-fts-c13-transfer-summary.json`) / C13-against-C12 | 4 | 0 |
| m17-fts-c13-near-order (`benchmarks/results/m17-fts-c13-near-order-summary.json`) / C13-against-C12 | 52 | 1 |
| m17-fts-c13-merge-writer (`benchmarks/results/m17-fts-c13-merge-writer-summary.json`) / C13-against-C12 | 11 | 1 |
| m17-fts-c14-layers (`benchmarks/results/m17-fts-c14-layers-summary.json`) / rejected-C14-incomplete-qualification | 70 | 0 |
| m17-fts-c14-layers-default (`benchmarks/results/m17-fts-c14-layers-default-summary.json`) / rejected-C14-incomplete-qualification | 70 | 6 |
| m17-fts-c14-spill (`benchmarks/results/m17-fts-c14-spill-summary.json`) / rejected-C14-incomplete-qualification | 15 | 0 |
| m17-fts-c14-tiny (`benchmarks/results/m17-fts-c14-tiny-summary.json`) / rejected-C14-incomplete-qualification | 21 | 0 |
| m17-fts-c15-layers (`benchmarks/results/m17-fts-c15-layers-summary.json`) / C15-incomplete-correctness-follow-up-required | 70 | 0 |
| m17-fts-c15-layers-default (`benchmarks/results/m17-fts-c15-layers-default-summary.json`) / C15-incomplete-correctness-follow-up-required | 70 | 1 |
| m17-fts-c15-spill (`benchmarks/results/m17-fts-c15-spill-summary.json`) / C15-incomplete-correctness-follow-up-required | 15 | 0 |
| m17-fts-c15-tiny (`benchmarks/results/m17-fts-c15-tiny-summary.json`) / C15-incomplete-correctness-follow-up-required | 21 | 0 |
| m17-fts-c15-qualification (`benchmarks/results/m17-fts-c15-qualification-summary.json`) / C15-incomplete-correctness-follow-up-required | 448 | 1 |
| m17-fts-c15-default-retained (`benchmarks/results/m17-fts-c15-default-retained-summary.json`) / C15-incomplete-correctness-follow-up-required | 68 | 1 |
| m17-fts-c15-startup8 (`benchmarks/results/m17-fts-c15-startup8-summary.json`) / C15-incomplete-correctness-follow-up-required | 8 | 1 |
| m17-fts-c16-near-eof (`benchmarks/results/m17-fts-c16-near-eof-summary.json`) / C16-empty-NEAR-correction-against-C15 | 52 | 3 |
| m17-fts-c16-regression-followup (`benchmarks/results/m17-fts-c16-regression-followup-summary.json`) / complete-FTS-and-codec-family-follow-up | 180 | 6 |
| m17-fts-c16-wal-followup (`benchmarks/results/m17-fts-c16-wal-followup-summary.json`) / complete-WAL-family-follow-up | 12 | 0 |
| m17-fts-c16-retained-followup (`benchmarks/results/m17-fts-c16-retained-followup-summary.json`) / complete-supplemental-family-follow-up | 120 | 3 |
| m17-fts-c16-maintenance-followup (`benchmarks/results/m17-fts-c16-maintenance-followup-summary.json`) / fixed-reference-complete-maintenance-family-follow-up | 12 | 1 |
| m17-fts-c10-cursor-ablation-default (`benchmarks/results/m17-fts-c10-cursor-ablation-default-summary.json`) / one-change-cursor-ablation | 52 | 1 |
| m17-fts-c10-cursor-ablation-untiered (`benchmarks/results/m17-fts-c10-cursor-ablation-untiered-summary.json`) / one-change-cursor-ablation | 52 | 0 |
| m17-fts-c10-cursor-ablation-original (`benchmarks/results/m17-fts-c10-cursor-ablation-original-summary.json`) / one-change-cursor-ablation | 111 | 8 |

## Dispositions

- **assigned-M17.6 — open.** 5 of 34 assigned original misses pass both complete qualification histories. Supplemental/default gates remain separate.
- **assigned-M17.7 — open.** 1 of 18 assigned original misses pass both complete qualification histories. Supplemental/default gates remain separate.
- **assigned-M17.8 — open.** 0 of 5 assigned original misses pass both complete qualification histories. Supplemental/default gates remain separate.
- **allocation-and-GC — rejected-pilots-retained.** C4/C5 ownership reductions repeatedly moved Gen0 collections into original maintenance timing. C6 restored the old number producer; C7/C8 canonical tokens and exact encoders still failed. C9 restores the prior normalization, token-key and number representations; all 111 original controls then have no repeated flag, and the 12 maintenance Gen0 medians match the immediate anchor. C10 retains that source and only changes explicit FTS4 merge ordering. Final qualification is independent evidence, not a replacement for these failures.
- **reverse-and-cold-reads — review-required.** C3 default shared images retain cold-NEAR +13.9/+11.8% managed time and native-written reverse 1.150/4.968x (one +340.6% observation). C9 original cold phrase has +23/-7% managed time. Both complete final original histories and full shared-image/default families remain separate below; a later pass does not prove the CPU cause or erase an earlier spike.
- **fts4-small-step — recorded-tradeoff.** The term-at-a-time C10 versus C9 comparison improves complete16 by 18–20% and optimize by 18–19%. request1 records +29.5/+8.7% managed time, 1.125/1.150x SQLite, and +216 B. This one-pair >10% observation remains; request/complete/optimize endpoints are never pooled.
- **merge-working-bound — retained-explicit-limit.** FTS4 explicit requests select at most sixteen siblings; optimize holds one encoded leaf per input plus one complete output term/doclist and root directory. FTS5 still finishes a term before pausing. Finer persisted continuation is not implemented; row-level trimming, origin/deletion accounting and output doclist indexes require one complete design.
- **packed-pending — rejected-until-complete-consumers.** The M16 append prototype and C7/C8 token representation experiments remain rejected. Direct span producers alone do not remove conversion at query/flush, bounded dead-byte reclamation or savepoint/flush undo obligations.
- **unrelated-and-default-flags — review-required.** All repeated >10% managed-time, ratio and preparation flags remain listed. A native-denominator flag is distinct from managed elapsed time. Unchanged non-FTS source is not evidence that its observed change is harmless; inherited default JSON/mixed-read and first-use gates are not closed by this batch.
- **first-complete-execution — recorded-history.** Cold values embedded in supplemental query families are one first complete execution per process after preparation/plan extraction. Paired >10% increases are retained below, separately from medians of repeated throughput and reopened FTS cold cases.
- **independent-cursor-routing — broader-routes-rejected.** The C10 one-change ablation ties default FTS-family RTREE history to the shared iterator tier. C11 routes RTREE through the reusable iterator and improves that family, but C14 default execution repeats selective +59/+56%, broad +110/+124% and LIMIT +31/+33%. C14 stops after four complete cohorts. C15 restores RTREE source exactly and restricts FTS pooling to dependent filters. This gives up some independent FTS scan gains. The C15 default execution pair still has 1.1x/2.8x broad-scan states in both engines, so a missing repeated flag is not a universal no-regression claim.
- **near-hit-ownership — native-monotone-writer-implemented.** C12 replaces repeated IReadOnlyList access and a hit hash with concrete private lists and a last-accepted position per phrase, following fts5ExprNearIsMatch. The complete C11 comparison reduces untiered NEAR completion 52%; default completion improves 32–35% against the immediate anchor. C13 local position/lookahead reuse adds 3–5%. Final C16 controls remain separate from those checkpoint timings.
- **whole-doclist-and-writer-pilots — rejected-source-restored.** C13 validated FTS4 whole-doclist transfer does not improve complete16/optimize repeatably. The FTS5 term-array identity shortcut improves completion only 0–4% and retains a +10/+14% tombstone-step time flag. C14–C16 restore exact C12 FTS4 and FTS5 merge source. Four native-format/late-corruption tests remain; no pilot gain is credited to final source.
- **empty-NEAR-correctness — fixed-and-differentially-tested.** C15 review finds EOF must precede the first phrase rowid access. Four new cases reproduce three exceptions and an inherited mismatch: native sqlite3Fts5ParseNearset removes empty phrases from mixed groups. C16 preserves that rule and contiguous auxiliary phrase numbers. Six differential cases plus two auxiliary cases cover the boundary; all 3912 engine and 13611 parity cases pass. The separate complete 52-case comparison against C15 retains all timing/ratio flags. C15 has seven complete populations and an interrupted overflow population, not a complete qualification.
- **C16-original-family-follow-up — unresolved-time-flags-retained.** The complete 180-case FTS/codec follow-up does not repeat decimal UTF-16LE (+5.9/-14.2%), rare-cold (+11.3/0.0%) or resume-native (-1.2/+10.4%) managed-time flags. It retains contentless-deleted (+29.4/+17.3%), common-desc-none (+12.7/+10.4%) and step-column (+10.1/+27.7%). Three codec affinity rows have ratio-only flags. common-desc-none is a descending detail=none LIMIT 1, not a full scan; its reverse path does not use the new forward short-position decoder. Reduced allocation alone does not resolve the cause. Earlier original observations remain acceptance evidence.
- **C16-maintenance-follow-up — mixed-follow-up-not-a-waiver.** All 12 WAL follow-up cases pass <2x with no repeated flags. The 120-case supplemental repeat does not repeat FULL/fullfsync backup, FULL blob, skewed RTREE or NEAR LIMIT time flags, but flags NORMAL backup (+12.9/+16.3%) and native-written seek/reverse. Seek rises from 0.198/0.214 to 0.510/0.720 ms while native rises from 0.167/0.159 to 0.438/0.636 ms; ratios improve to 1.164/1.132x. Reverse ratios also improve to 1.216/1.140x despite +19/+102% managed time. The separate identical-image families retain no repeated managed-time flag; that does not establish exclusive CPU attribution or erase these histories. Fixed-reference maintenance repeats VACUUM INTO at +1.9/+3.1% and nonempty transfer at -9.3/-1.7%; no repeated time flag, but no-index transfer has a ratio flag. Default RTREE runtime-history attribution remains open.

## Same-anchor complete-family follow-ups

The table retains every flag in either history for the repeated families.
A follow-up without a repeated flag does not erase the original observation
or establish its cause. New flags remain investigation targets. Neither
history changes the primary 448 counts. Changes compare managed time or
native slowdown with the same anchor, not the follow-up with its first run.

| Scenario / follow-up | Original managed change % → follow-up | Original ratio change % → follow-up |
| --- | ---: | ---: |
| m1-codecs-values / decimal_affinity_utf16le / m17-fts-c16-regression-followup | 10.6 / 12.5 → 5.9 / -14.2 | 18.0 / 10.8 → 2.6 / -13.2 |
| m1-codecs-values / declared_affinity_integer / m17-fts-c16-regression-followup | 0.0 / 0.0 → 11.9 / 0.9 | -0.2 / -10.2 → 14.3 / 44.5 |
| m1-codecs-values / declared_affinity_varchar / m17-fts-c16-regression-followup | -3.2 / -0.3 → -2.1 / -0.2 | -26.3 / -0.3 → 48.6 / 18.3 |
| m1-codecs-values / declared_affinity_blob / m17-fts-c16-regression-followup | -8.5 / 10.0 → 10.0 / -2.6 | -15.7 / -6.9 → 10.5 / 14.3 |
| fts-lookup / rare-cold / m17-fts-c16-regression-followup | 15.0 / 28.0 → 11.3 / 0.0 | -1.4 / 14.6 → 11.3 / -5.9 |
| fts-lookup / contentless-deleted / m17-fts-c16-regression-followup | 20.4 / 3.4 → 29.4 / 17.3 | -3.6 / 9.5 → 10.0 / 10.7 |
| fts-lookup / common-desc-none / m17-fts-c16-regression-followup | -1.0 / 13.7 → 12.7 / 10.4 | -3.4 / 1.6 → 7.6 / 10.4 |
| fts-merge / step-none / WAL/NORMAL / m17-fts-c16-regression-followup | -28.9 / -6.6 → 54.9 / -40.7 | 35.2 / 33.3 → -32.7 / 27.7 |
| fts-merge / step-column / WAL/NORMAL / m17-fts-c16-regression-followup | 8.9 / 4.4 → 10.1 / 27.7 | 8.2 / -6.5 → 16.7 / 98.3 |
| fts-merge / resume-native / WAL/NORMAL / m17-fts-c16-regression-followup | 14.2 / 14.0 → -1.2 / 10.4 | 14.5 / 68.1 → 6.5 / 23.6 |
| affected / Normal / False / m17-fts-c16-wal-followup | 17.1 / 17.5 → -3.4 / -1.5 | 10.3 / -4.9 → 1.2 / 2.5 |
| maintenance / backup_same / NORMAL / m17-fts-c16-retained-followup | -26.2 / 20.9 → 12.9 / 16.3 | -28.1 / 11.6 → 6.0 / 1.9 |
| maintenance / backup_same / FULL / fullfsync / m17-fts-c16-retained-followup | 18.8 / 14.5 → -9.8 / 0.7 | 17.0 / 7.7 → -4.9 / -5.1 |
| extensions / near_cold_limit / m17-fts-c16-retained-followup | 21.5 / 132.3 → -20.4 / -35.3 | 156.8 / 0.2 → 56.5 / 5.0 |
| extensions / written_native_seek / m17-fts-c16-retained-followup | 10.1 / -50.7 → 157.0 / 236.8 | 1.5 / 10.5 → -2.0 / -15.8 |
| extensions / written_native_reverse / m17-fts-c16-retained-followup | 1.8 / -10.7 → 19.4 / 102.0 | 1.8 / 3.0 → -15.2 / -13.8 |
| extensions / skewed5_range / m17-fts-c16-retained-followup | 16.0 / 21.6 → -5.8 / -1.2 | -10.1 / -12.0 → -2.1 / 0.3 |
| coverage / blob_write_64k_FULL / m17-fts-c16-retained-followup | 28.0 / 12.6 → -13.3 / -2.2 | 33.7 / 14.1 → -4.6 / -4.7 |
| parity-maintenance / vacuum_into_4096 / m17-fts-c16-maintenance-followup | 29.1 / 16.9 → 1.9 / 3.1 | -0.6 / 7.9 → -8.4 / 4.9 |
| parity-maintenance / generated_transfer_no_index / m17-fts-c16-maintenance-followup | 3.7 / -9.2 → 13.4 / 2.5 | 3.9 / -5.6 → 70.9 / 29.4 |
| parity-maintenance / generated_transfer_nonempty / m17-fts-c16-maintenance-followup | 14.3 / 17.5 → -9.3 / -1.7 | 8.1 / -0.9 → -11.4 / 0.0 |

## Retained repeated flags

| Population / scenario | Managed time change % | Ratio change % | Preparation change % |
| --- | ---: | ---: | ---: |
| m17-fts-c16-layers-default / numeric-small / 1000 / 256 / 16777216 | 3.5 / 1.5 | 6.5 / 2.5 | 31.1 / 10.2 |
| m17-fts-c16-layers-default / rtree-selective / 10000 / 256 / 16777216 | -1.2 / 63.0 | 2.7 / 62.7 | 12.0 / 13.7 |
| m17-fts-c16-wal / affected / Normal / False | 17.1 / 17.5 | 10.3 / -4.9 | — / — |
| m17-fts-c16-qualification / m1-codecs-values / decimal_affinity_utf16le | 10.6 / 12.5 | 18.0 / 10.8 | — / — |
| m17-fts-c16-qualification / m3-pager / growing_wal_3000_commits / FULL / native-default | -5.5 / -7.7 | 161.7 / 194.6 | — / — |
| m17-fts-c16-qualification / fts-lookup / rare-cold | 15.0 / 28.0 | -1.4 / 14.6 | — / — |
| m17-fts-c16-qualification / fts-merge / step-none / WAL/NORMAL | -28.9 / -6.6 | 35.2 / 33.3 | — / — |
| m17-fts-c16-qualification / fts-merge / resume-native / WAL/NORMAL | 14.2 / 14.0 | 14.5 / 68.1 | — / — |
| m17-fts-c16-qualification / parity-maintenance / vacuum_into_4096 | -0.5 / -1.1 | 17.6 / 14.1 | — / — |
| m17-fts-c16-retained / maintenance / backup_same / FULL / fullfsync | 18.8 / 14.5 | 17.0 / 7.7 | — / — |
| m17-fts-c16-retained / extensions / near_cold_limit | 21.5 / 132.3 | 156.8 / 0.2 | — / — |
| m17-fts-c16-retained / extensions / skewed5_range | 16.0 / 21.6 | -10.1 / -12.0 | — / — |
| m17-fts-c16-retained / coverage / blob_write_64k_FULL | 28.0 / 12.6 | 33.7 / 14.1 | — / — |
| m17-fts-c16-default-retained / extensions / phrase_cold_limit | -57.8 / -42.0 | 43.8 / 23.3 | — / — |
| m17-fts-c16-default-retained / extensions / written_native_reverse | 36.1 / 133.8 | -1.1 / -5.7 | — / — |
| m17-fts-c16-fixed / fts-lookup / common-desc-none | 2.8 / 13.2 | 12.6 / 10.6 | — / — |
| m17-fts-c16-fixed / fts-merge / step-16 / WAL/NORMAL | 14.7 / -2.9 | 17.5 / 15.8 | — / — |
| m17-fts-c16-fixed / parity-maintenance / vacuum_into_4096 | 29.1 / 16.9 | -0.6 / 7.9 | — / — |
| m17-fts-c16-fixed / parity-maintenance / generated_transfer_nonempty | 14.3 / 17.5 | 8.1 / -0.9 | — / — |
| m17-fts-c16-images-default / extensions / not_cold_limit | 8.0 / 0.1 | 25.9 / 13.3 | — / — |
| m17-fts-c1 / extensions / rtree / update-changing / memory / one batch transaction | 16.4 / 16.5 | 13.4 / 20.9 | — / — |
| m17-fts-c1 / fts-lookup / common-rowid-segments | 12.5 / 10.7 | 10.4 / 12.8 | — / — |
| m17-fts-c2 / fts-merge / step-16 / WAL/NORMAL | 69.2 / 10.1 | -18.1 / -3.3 | — / — |
| m17-fts-c2 / fts-merge / step-column / WAL/NORMAL | 8.7 / -4.1 | 33.8 / 13.5 | — / — |
| m17-fts-c3 / fts-lookup / rare-cold | 5.5 / 4.2 | 11.7 / 10.4 | — / — |
| m17-fts-c4 / fts-maintenance / insert-commits / memory | 65.4 / 80.4 | 57.1 / 79.2 | — / — |
| m17-fts-c4 / fts-maintenance / update-commits / memory | 52.1 / 69.3 | 34.7 / 48.2 | — / — |
| m17-fts-c4 / fts-maintenance / delete-commits / memory | 145.8 / 109.8 | 128.7 / 103.5 | — / — |
| m17-fts-c4 / fts-maintenance / detail-none / memory | 52.1 / 36.0 | 26.9 / 37.4 | — / — |
| m17-fts-c4 / fts-maintenance / detail-column / memory | 57.7 / 35.2 | 51.1 / 38.6 | — / — |
| m17-fts-c4 / fts-maintenance / wal-update-batch / WAL/NORMAL | 49.7 / 28.7 | 27.4 / 28.9 | — / — |
| m17-fts-c4 / fts-maintenance / wal-update-commits / WAL/NORMAL | 120.6 / 65.1 | 78.7 / 68.0 | — / — |
| m17-fts-c4 / fts-maintenance / wal-update-batch / WAL/FULL | 50.6 / 27.3 | 30.3 / 25.7 | — / — |
| m17-fts-c4 / fts-maintenance / wal-update-commits / WAL/FULL | 81.4 / 12.4 | 44.0 / 19.4 | — / — |
| m17-fts-c5 / fts-maintenance / insert-commits / memory | 42.5 / 42.7 | 45.1 / 41.0 | — / — |
| m17-fts-c5 / fts-maintenance / update-commits / memory | 28.8 / 28.5 | 27.9 / 27.7 | — / — |
| m17-fts-c5 / fts-maintenance / delete-commits / memory | 89.4 / 89.9 | 91.7 / 88.0 | — / — |
| m17-fts-c5 / fts-maintenance / detail-none / memory | 28.3 / 31.7 | 29.9 / 31.2 | — / — |
| m17-fts-c5 / fts-maintenance / detail-column / memory | 28.0 / 29.2 | 30.2 / 29.7 | — / — |
| m17-fts-c5 / fts-maintenance / wal-update-batch / WAL/NORMAL | 25.8 / 25.3 | 24.7 / 26.9 | — / — |
| m17-fts-c5 / fts-maintenance / wal-update-commits / WAL/NORMAL | 55.2 / 62.2 | 67.2 / 59.2 | — / — |
| m17-fts-c5 / fts-maintenance / wal-update-batch / WAL/FULL | 24.0 / 23.6 | 21.4 / 20.2 | — / — |
| m17-fts-c5 / fts-maintenance / wal-update-commits / WAL/FULL | 13.7 / 11.1 | 15.3 / 12.2 | — / — |
| m17-fts-c5 / fts-lookup / phrase-cold | 26.4 / 16.0 | 13.7 / 8.0 | — / — |
| m17-fts-c5 / fts-merge / step-none / WAL/NORMAL | -37.1 / 4.5 | 13.6 / 18.2 | — / — |
| m17-fts-c6 / fts-maintenance / detail-none / memory | 31.9 / 30.7 | 32.1 / 29.4 | — / — |
| m17-fts-c7 / fts-maintenance / update-commits / memory | 30.4 / 31.0 | 31.2 / 28.5 | — / — |
| m17-fts-c7 / fts-maintenance / detail-none / memory | 26.0 / 25.0 | 28.9 / 24.0 | — / — |
| m17-fts-c7 / fts-maintenance / detail-column / memory | 28.6 / 31.2 | 28.9 / 28.0 | — / — |
| m17-fts-c7 / fts-maintenance / wal-update-batch / WAL/NORMAL | 29.8 / 28.2 | 29.6 / 28.9 | — / — |
| m17-fts-c7 / fts-maintenance / wal-update-batch / WAL/FULL | 30.3 / 31.6 | 27.8 / 33.6 | — / — |
| m17-fts-c8 / fts-maintenance / update-commits / memory | 28.7 / 32.0 | 27.0 / 35.0 | — / — |
| m17-fts-c8 / fts-maintenance / detail-column / memory | 33.1 / 33.1 | 32.4 / 36.9 | — / — |
| m17-fts-c8 / fts-maintenance / wal-update-batch / WAL/FULL | 34.5 / 31.5 | 40.3 / 27.3 | — / — |
| m17-fts-c3-images-default / extensions / near_cold_limit | 13.9 / 11.8 | 2.0 / -38.7 | — / — |
| m17-fts-c3-images-default / extensions / clustered3_range | 41.6 / 26.8 | 75.6 / 28.8 | — / — |
| m17-fts-c3-images-default / extensions / clustered3_point | 43.1 / 10.9 | 10.6 / 7.7 | — / — |
| m17-fts-c10-layers-default / group-high / 10000 / 256 / 16777216 | 0.1 / -0.9 | -1.1 / -0.7 | 14.2 / 13.7 |
| m17-fts-c10-qualification / m1-codecs-records / record_wide_numeric_encode_owned | 17.8 / 15.4 | 25.5 / 13.3 | — / — |
| m17-fts-c10-qualification / fts-merge / step-column / WAL/NORMAL | 14.0 / 24.7 | -17.1 / -11.4 | — / — |
| m17-fts-c10-retained / extensions / near_cold_complete | -4.4 / -3.8 | 26.0 / 14.0 | — / — |
| m17-fts-c10-retained / extensions / and_cold_limit | -29.8 / 0.4 | 36.6 / 60.3 | — / — |
| m17-fts-c10-retained / extensions / or_cold_limit | -22.3 / 11.1 | 13.5 / 21.9 | — / — |
| m17-fts-c10-retained / extensions / written_native_seek | 15.2 / 92.7 | 11.3 / -8.8 | — / — |
| m17-fts-c10-default-retained / extensions / near_warm_history | 1.7 / -9.0 | 28.1 / 15.1 | — / — |
| m17-fts-c10-default-retained / extensions / written_managed_no_index_reverse | 30.1 / -19.8 | 13.1 / 18.0 | — / — |
| m17-fts-c10-default-retained / extensions / clustered3_range | 35.7 / 35.1 | 39.5 / 37.9 | — / — |
| m17-fts-c10-default-retained / extensions / clustered3_point | 12.6 / 9.5 | 14.9 / 10.6 | — / — |
| m17-fts-c10-fixed / fts-maintenance / delete-threshold / memory | 10.6 / 18.4 | 13.6 / 19.2 | — / — |
| m17-fts-c10-fixed / fts-lookup / rare-small | 58.2 / 47.8 | -11.4 / 37.2 | — / — |
| m17-fts-c10-fixed / fts-merge / step-tombstones / WAL/NORMAL | -47.9 / -12.6 | 44.0 / 10.9 | — / — |
| m17-fts-c10-images-default / extensions / not_cold_limit | 14.0 / 1.2 | 24.4 / 30.7 | — / — |
| m17-fts-c10-images-default / extensions / clustered3_range | 36.8 / 30.0 | 38.0 / 30.1 | — / — |
| m17-fts-c10-images-default / extensions / clustered3_point | 10.7 / 16.5 | 9.0 / 16.5 | — / — |
| m17-fts-c10-images / extensions / near_cold_complete | 13.2 / 10.5 | 12.5 / 9.1 | — / — |
| m17-fts-c11 / m1-codecs-records / record_wide_alternating_nulls_encode_owned | 9.4 / 11.7 | 19.6 / 13.3 | — / — |
| m17-fts-c11 / m1-codecs-values / declared_affinity_integer | 14.3 / -0.0 | 43.3 / 25.3 | — / — |
| m17-fts-c11 / m1-codecs-values / declared_affinity_varchar | -0.0 / -3.1 | 46.0 / 34.9 | — / — |
| m17-fts-c11 / fts-lookup / common-desc-column | 14.3 / 12.1 | 10.6 / 12.1 | — / — |
| m17-fts-c11 / fts-merge / step-1 / WAL/NORMAL | 15.0 / 13.5 | 14.9 / 16.0 | — / — |
| m17-fts-c11-images / extensions / near_cold_complete | 15.8 / 13.2 | 13.2 / 8.6 | — / — |
| m17-fts-c11-images-default / extensions / fts4_large_delete | 12.3 / 4.0 | 15.9 / 10.5 | — / — |
| m17-fts-c11-images-default / extensions / external_large_insert | 18.1 / -3.1 | 50.6 / 45.0 | — / — |
| m17-fts-c12-images / extensions / or_cold_limit | 13.2 / -1.2 | 10.4 / 19.9 | — / — |
| m17-fts-c12-near-order / extensions / near_cold_limit | -1.5 / 3.6 | 33.1 / 26.8 | — / — |
| m17-fts-c13-near-order / extensions / contentless_large_delete | 0.2 / 5.4 | 14.1 / 19.3 | — / — |
| m17-fts-c13-merge-writer / fts-merge / step-tombstones / WAL/NORMAL | 10.0 / 14.4 | 2.9 / 18.2 | — / — |
| m17-fts-c14-layers-default / numeric-point / 10000 / 256 / 16777216 | 25.0 / 20.7 | 20.1 / 13.8 | 1.0 / 0.3 |
| m17-fts-c14-layers-default / sort-full / 10000 / 256 / 16777216 | 6.0 / 12.1 | 10.6 / 12.9 | -1.4 / 0.6 |
| m17-fts-c14-layers-default / rtree-selective / 10000 / 256 / 16777216 | 58.8 / 56.0 | 60.5 / 86.9 | 6.8 / 7.5 |
| m17-fts-c14-layers-default / rtree-empty / 10000 / 256 / 16777216 | 9.2 / 8.1 | 10.2 / 12.3 | 9.6 / 9.1 |
| m17-fts-c14-layers-default / rtree-broad / 10000 / 256 / 16777216 | 110.2 / 124.4 | 114.8 / 123.2 | 5.6 / 8.3 |
| m17-fts-c14-layers-default / rtree-limit / 10000 / 256 / 16777216 | 31.1 / 33.3 | 39.0 / 34.1 | 5.3 / 13.0 |
| m17-fts-c15-layers-default / numeric-dense / 1000 / 256 / 16777216 | -0.8 / -6.1 | -0.1 / -4.1 | 65.7 / 29.0 |
| m17-fts-c15-qualification / m1-codecs-records / record_wide_alternating_nulls_decode_owned | 17.5 / 14.2 | 16.5 / 16.2 | — / — |
| m17-fts-c15-default-retained / extensions / phrase_cold_limit | 46.1 / 71.8 | -28.9 / -24.3 | — / — |
| m17-fts-c15-startup8 / coverage / eight_readers_one_writer_NORMAL | 23.9 / 1.6 | 31.8 / 12.5 | — / — |
| m17-fts-c16-near-eof / extensions / near_cold_limit | 9.7 / 4.4 | 52.8 / 12.8 | — / — |
| m17-fts-c16-near-eof / extensions / not_cold_limit | 7.9 / 5.1 | 53.9 / 15.3 | — / — |
| m17-fts-c16-near-eof / extensions / phrase_offset | -0.9 / 0.9 | 27.6 / 40.3 | — / — |
| m17-fts-c16-regression-followup / m1-codecs-values / declared_affinity_integer | 11.9 / 0.9 | 14.3 / 44.5 | — / — |
| m17-fts-c16-regression-followup / m1-codecs-values / declared_affinity_varchar | -2.1 / -0.2 | 48.6 / 18.3 | — / — |
| m17-fts-c16-regression-followup / m1-codecs-values / declared_affinity_blob | 10.0 / -2.6 | 10.5 / 14.3 | — / — |
| m17-fts-c16-regression-followup / fts-lookup / contentless-deleted | 29.4 / 17.3 | 10.0 / 10.7 | — / — |
| m17-fts-c16-regression-followup / fts-lookup / common-desc-none | 12.7 / 10.4 | 7.6 / 10.4 | — / — |
| m17-fts-c16-regression-followup / fts-merge / step-column / WAL/NORMAL | 10.1 / 27.7 | 16.7 / 98.3 | — / — |
| m17-fts-c16-retained-followup / maintenance / backup_same / NORMAL | 12.9 / 16.3 | 6.0 / 1.9 | — / — |
| m17-fts-c16-retained-followup / extensions / written_native_seek | 157.0 / 236.8 | -2.0 / -15.8 | — / — |
| m17-fts-c16-retained-followup / extensions / written_native_reverse | 19.4 / 102.0 | -15.2 / -13.8 | — / — |
| m17-fts-c16-maintenance-followup / parity-maintenance / generated_transfer_no_index | 13.4 / 2.5 | 70.9 / 29.4 | — / — |
| m17-fts-c10-cursor-ablation-default / extensions / fts4_lookup_token19990 | 8.3 / 0.1 | 13.1 / 14.1 | — / — |
| m17-fts-c10-cursor-ablation-original / extensions / fts4 / term / memory / one batch transaction | 9.5 / 9.4 | 10.8 / 10.2 | — / — |
| m17-fts-c10-cursor-ablation-original / extensions / fts4 / prefix-indexed / memory / one batch transaction | 10.1 / 10.3 | 8.7 / 8.3 | — / — |
| m17-fts-c10-cursor-ablation-original / fts-lookup / rare-small | 24.9 / 11.4 | 5.2 / 11.4 | — / — |
| m17-fts-c10-cursor-ablation-original / fts-lookup / rare-cold | 2.2 / 24.3 | 21.4 / 17.4 | — / — |
| m17-fts-c10-cursor-ablation-original / fts-lookup / common-large-cold | 9.4 / 11.6 | 15.1 / 53.1 | — / — |
| m17-fts-c10-cursor-ablation-original / fts-lookup / common-large-warm | 9.3 / 10.1 | 12.3 / 70.3 | — / — |
| m17-fts-c10-cursor-ablation-original / fts-lookup / common-limit-offset | 12.2 / 15.0 | 9.4 / 11.3 | — / — |
| m17-fts-c10-cursor-ablation-original / fts-lookup / cached-desc-scan | 10.0 / 13.4 | 12.5 / 10.0 | — / — |

## First complete execution

| Population / scenario | Managed change % |
| --- | ---: |
| m17-fts-c16-layers / rtree-limit / 1000 / 256 / 16777216 | 59.6 / 10.7 |
| m17-fts-c16-layers-default / numeric-dense / 10000 / 256 / 16777216 | 10.6 / 14.9 |
| m17-fts-c16-layers-default / group-mixed / 10000 / 256 / 16777216 | 21.2 / 19.7 |
| m17-fts-c16-layers-default / sort-wide / 10000 / 256 / 16777216 | 15.8 / 11.7 |
| m17-fts-c16-layers-default / rtree-empty / 10000 / 256 / 16777216 | 16.7 / 12.5 |
| m17-fts-c16-layers-default / rtree-coordinates / 10000 / 256 / 16777216 | 129.9 / 22.4 |
| m17-fts-c16-default / singleton-join / 10000 / 0 / 16777216 | 25.4 / 17.6 |
| m17-fts-c16-default / early-join / 10000 / 0 / 16777216 | 14.3 / 19.4 |
| m17-fts-c10-layers / sort-hidden / 1000 / 256 / 16777216 | 49.7 / 12.0 |
| m17-fts-c10-reads / mixed-distinct / 1000 / 0 / 16777216 | 12.6 / 55.9 |
| m17-fts-c10-reads / derived / 10000 / 0 / 16777216 | 135.0 / 15.8 |
| m17-fts-c10-default / update-control / 1000 / 0 / 16777216 | 19.7 / 11.6 |
| m17-fts-c14-layers / record-owned / 1000 / 256 / 16777216 | 13.5 / 31.3 |
| m17-fts-c14-layers / numeric-small / 10000 / 256 / 16777216 | 15.7 / 14.1 |
| m17-fts-c14-layers-default / rtree-selective / 10000 / 256 / 16777216 | 46.6 / 65.1 |
| m17-fts-c14-layers-default / rtree-broad / 10000 / 256 / 16777216 | 49.3 / 108.3 |
| m17-fts-c14-layers-default / rtree-coordinates / 10000 / 256 / 16777216 | 159.5 / 136.3 |
| m17-fts-c15-tiny / sort-descending / 1000 / 256 / 1024 | 11.5 / 12.5 |

## Verified source snapshots

- **m17-fts-c5** (`0072914c`): Rejected broad write/number ownership changes with maintenance GC regressions.
- **m17-fts-c6** (`df0af967`): Diagnostic restoration of prior docsize/totals producer; remaining detail-none regression.
- **m17-fts-c7** (`ae00a630`): Rejected canonical token strings despite fewer owned term copies.
- **m17-fts-c8** (`aa8b94ee`): Rejected combined exact encoder and canonical-token candidate; three repeated maintenance flags.
- **m17-fts-c9** (`33c41e19`): Accepted narrower write ownership; pre-C10 term/row heap checkpoint.
- **m17-fts-c10** (`e832ec24`): Term-at-a-time FTS4 merge checkpoint; complete C10 qualification retained.
- **m17-fts-c11** (`8bae3f3e`): RTREE private cursor; NEAR regression retained.
- **m17-fts-c12** (`5aee789f`): Native monotone NEAR hit handling; 180 original controls have no repeated flags.
- **m17-fts-c13** (`9c223943`): Local NEAR values retained; FTS4 whole-doclist transfer and FTS5 writer identity are rejected after paired controls.
- **m17-fts-c14** (`d4088413`): Correctness passes, but default RTREE execution regresses; qualification stopped after four complete populations.
- **m17-fts-c15** (`19c70cb3`): Restore RTREE source and restrict FTS cursor pooling to dependent filters. Qualification stops after seven complete populations; the overflow cohort is interrupted for an empty-phrase NEAR correctness follow-up.
- **m17-fts-c16** (`4215c6c2`): Empty-token NEAR phrases follow sqlite3Fts5ParseNearset, with EOF checked before rowid and contiguous auxiliary phrase numbers. Retain narrower routing and measured FTS changes.

Machine-readable evidence (`benchmarks/results/m17-fts-c16-regression-dispositions.json`) includes hashes, all flags,
checkpoint GC medians and absolute first-use observations.
