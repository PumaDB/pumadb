# M19.7–M19.8 final macOS performance and validation

The final candidate is C197, engine SHA-256
`702beee9d81e805cc1ef38827e55b1f30093dc4f01d10df7f05d9047e5c20d98`.
Its complete FTS source reconciliation and correctness results are recorded in
[the implementation evidence](../testing/m19-fts-implementation.md).
The final 448-scenario run has **71 / 163 / 263 / 332 / 441** scenarios below
**1 / 1.2 / 1.6 / 2 / 5×**. Point reads and ordinary indexed writes have no
repeated regression flag. An owned wide-record encoding regression remains;
FTS default-runtime warmup and RTREE process-history effects are separated
from steady-state measurements below.

## Complete 448-scenario results

| Cumulative threshold | Matched C162 baseline | C197 current |
| --- | ---: | ---: |
| <1× | 71 / 448 | 71 / 448 |
| <1.2× | 167 / 448 | 163 / 448 |
| <1.6× | 261 / 448 | 263 / 448 |
| <2× | 330 / 448 | 332 / 448 |
| <5× | 440 / 448 | 441 / 448 |

Compared with this matched baseline, four fewer scenarios satisfy <1.2×,
two more satisfy <1.6×, two more satisfy <2×, and one more satisfies <5×.
The feature/correctness milestone is complete; the overall <1.2× performance
goal is not met. All 448 rows, allocation figures and before/after timings are
in the complete scenario inventory (`docs/performance/performance-m19-fts-1102-scenarios.md`).

| Scenario | Baseline slowdown × | Current slowdown × | Managed time change % |
| --- | ---: | ---: | ---: |
| prepare_finalize / NORMAL | 1.127 / 1.108 | 1.071 / 1.084 | 1.420 / -4.045 |
| prepared_primary_key_lookup / NORMAL | 1.101 / 1.116 | 1.111 / 1.077 | 0.615 / 0.022 |
| batched_insert / NORMAL | 1.191 / 1.236 | 1.181 / 1.185 | 5.119 / 3.749 |
| batched_insert / FULL | 0.796 / 1.192 | 0.854 / 1.458 | 4.949 / 20.523 |
| single_insert_commits / NORMAL | 1.221 / 1.252 | 1.296 / 1.294 | 3.169 / 5.667 |
| single_insert_commits / FULL | 1.096 / 1.163 | 1.166 / 1.074 | 3.093 / -6.439 |
| indexed_update_same_rowid / NORMAL | 1.166 / 1.146 | 1.158 / 1.128 | -4.358 / -0.957 |
| indexed_update_changed_rowid / NORMAL | 1.239 / 1.212 | 1.247 / 1.243 | 0.046 / 0.921 |
| indexed_update_interior_pages / NORMAL | 1.088 / 1.094 | 1.115 / 1.138 | 1.191 / 3.583 |
| indexed_update_moving_rowids / NORMAL | 1.049 / 1.056 | 1.062 / 1.057 | 2.255 / 1.696 |
| fts4 / term / memory / one batch transaction | 1.884 / 1.928 | 1.988 / 1.961 | 5.844 / 1.300 |
| fts5 / term / memory / one batch transaction | 2.550 / 2.451 | 2.541 / 2.478 | 1.568 / 1.059 |
| rtree / update-changing / memory / one batch transaction | 1.873 / 1.771 | 2.000 / 2.105 | 11.398 / 17.072 |

The complete seven-case indexed-update family changes managed time by
−4.4% to +3.6% across the pairs. Prepared point reads change +0.6% / +0.0%.
FULL batched insert changes +4.9% / +20.5%; it does not repeat as a >10%
regression, but its durability/native-latency variation remains visible.

## FTS reads, writes and complete merges

| Scenario | Baseline slowdown × | Current slowdown × | Current allocated B/op |
| --- | ---: | ---: | ---: |
| fts-lookup: rare-cold | 2.665 / 2.825 | 2.837 / 2.156 | 52152.000 / 52152.000 |
| fts-lookup: absent-cold | 2.494 / 2.700 | 2.306 / 2.187 | 44672.000 / 44672.000 |
| fts-lookup: rare-warm | 0.290 / 0.280 | 0.286 / 0.317 | 5558.664 / 5558.664 |
| fts-lookup: common-limit | 2.029 / 2.159 | 1.942 / 1.996 | 52624.000 / 52624.000 |
| fts-lookup: common-limit-warm | 0.154 / 0.160 | 0.155 / 0.157 | 6286.384 / 6286.384 |
| fts-lookup: phrase-warm | 0.165 / 0.163 | 0.168 / 0.178 | 7129.096 / 7129.096 |
| fts-lookup: detail-column | 2.794 / 2.544 | 2.800 / 1.906 | 45920.000 / 45920.000 |
| fts-merge: step-16 | 1.131 / 1.175 | 1.415 / 1.351 | 283696.000 / 283696.000 |
| fts-merge: complete-16 | 2.076 / 2.225 | 2.136 / 2.096 | 9323896.000 / 9323896.000 |
| fts-merge: optimize | 2.047 / 2.160 | 2.032 / 2.093 | 4329680.000 / 4329680.000 |
| fts-merge: resume-native | 1.496 / 1.261 | 1.118 / 0.986 | 482832.000 / 482832.000 |
| fts-merge: default-inserts-normal | 3.646 / 3.677 | 3.595 / 3.530 | 121521.812 / 121521.812 |
| fts-merge: default-inserts-full | 2.624 / 2.713 | 2.731 / 2.548 | 121521.812 / 121521.812 |
| fts-merge: crisis-inserts | 3.710 / 4.398 | 4.511 / 4.443 | 306744.250 / 306744.250 |

## Method and scope

The established 448 scenarios compare C162 (before M19.7–M19.8) with C197 on
local macOS arm64 / Apple M4 Max, .NET 10.0.12. Both use the frozen C162
benchmark harness and pinned SQLite 3.54.0 native binaries. Receipt 1102 uses
two reversed pairs with tiered compilation disabled, serially, after builds
and tests finish. Result checksums, row counts, native plans, operations and
binary hashes remain checked. Intentional managed plan changes are recorded.
The changed Tcl parity observer is explicitly recorded and is not loaded by
any benchmark. Timing includes original fixture sizes and FULL durability.

Slowdown is the managed median divided by the matching native median. Every
cumulative threshold requires **both unrounded ratios** to be strictly below
it; the five counts overlap and retain all 448 scenarios, including diagnostic
and ownership-contract controls. These are not workload-frequency-weighted
production estimates. Default-runtime controls are reported separately and
never pooled into this population. Only macOS is remeasured for this work.

Focused receipt 1101 compares C195 with C197 using the same frozen harness,
checking column-detail, rare/absent cold lookup, common LIMIT 1, default NORMAL
and FULL inserts, and crisis inserts in separate processes. This answers the
late diagnostic/reader changes and preceding regression flags; it does not
replace the complete C162 comparison.

## Regression investigation and remaining targets

The complete run flags seven rows. The 124-scenario reversed repeat (`docs/performance/performance-m19-fts-1160-scenarios.md`)
retains all affected codec, maintenance, extension and merge families. Neither
that repeat nor any isolated control replaces a row in the 448 denominator.

| Original flag | Confirmation and disposition |
| --- | --- |
| Packed-header bounded varint decode | Repeat managed change −14.5% / +7.6%; original flag does not repeat. |
| Owned 143-column alternating-NULL encode | **Persists.** Family repeat +18.6% / +11.5%; isolated record-only control +25.1% / +12.2%, **1.351 / 1.341×** native. Allocation remains **312 B/record**. |
| Owned all-NULL encode | Repeat managed +3.0% / −0.0%; ratio flag does not repeat in both pairs. |
| CREATE INDEX with two existing indexes | Repeat −2.1% / +56.0%; ratio +3.0% / +12.1%. Timing/native variation remains visible, with no repeated >10% flag. |
| RTREE changing update | Full-family repeat +19.0% / +17.2%. Isolated ordinary control is **0.888 / 0.887 ms**, versus **0.901 / 0.882 ms** baseline, **1.688 / 1.670×** native. The separate pre-timing-GC diagnostic also has no repeated regression. Full-family GC/history effects remain recorded. |
| FTS4 NORMAL update commits | Repeat +7.5% / +7.8%, **1.926 / 1.899×** native. Physical allocation rises **52,644→58,912.5 B/op** after the corrected segment/merge/savepoint work; reducing this cost is a follow-up. |
| FTS5 step-16 merge | Repeat managed −8.9% / +4.8%, **1.210 / 1.336×** native. The original ratio-only flag does not repeat; complete-merge work remains separately measured. |

The repeat additionally flags exact-span bounded decoding (+10.3% / +11.5%
managed time) and numeric affinity (ratio only). These are retained as
single-receipt follow-ups, not erased by the original sweep. No codec bounds
or corruption checks were removed to improve timings.

Record-only/RTREE controls are in `artifacts/m19-fts/isolation-1162.json`.
Generated-code comparison 1164 finds identical normalized instructions in
the complete numeric writer and the grouped encoder before its cold error
block. Its only encoder difference is corruption-exception construction;
SQL-value sources, encoded bytes and allocation are unchanged. This rules out
an added normal-path copy or allocation as the explanation for the owned
alternating-NULL regression. Code placement/cache effects are a hypothesis,
not a proven root cause. This narrow, still-sub-1.6× case remains an explicit
optimization target rather than receiving a speculative layout workaround.

Late C195→C197 controls in **1101** have no repeated >10% flag. Column-detail
lookup improves **26.0% / 10.7%** in managed time; crisis inserts improve
**20.7% / 22.1%**. The preceding FULL-insert alert does not reproduce:
**2.750 / 2.707×**, managed **+1.7% / −1.8%**. Rare-cold and common-LIMIT
read timings remain variable and are future optimization targets alongside
FTS default-write costs, complete merges and physical FTS4 write allocation.

## Default-runtime common controls

The separate 28-scenario watchlist (`docs/performance/performance-m19-fts-1103-scenarios.md`)
uses default .NET tiering. Point reads and all seven indexed-write scenarios
have no repeated >10% flag; indexed-write managed changes range from −1.5%
to +1.2%. Its FTS term sums initially flag a **3.9–4.5× change versus C162**,
despite matching untiered throughput. These initial measurements remain in
the report; they are not relabelled as steady-state results.

Diagnostic **1161** invokes the exact frozen benchmark method four times in
each process, retaining all passes and allowing one second between passes for
background compilation. It keeps the original SQL, fixtures, seven samples,
warmup count and result/state checks. Four independent processes run in
baseline/current then current/baseline order. The same baseline binary itself
measures about **52.8 ms or 11.6 ms** for its first FTS4 term pass. By the
predeclared final pass, the paired medians are:

| Term aggregation | Baseline managed ms | Current managed ms | Current native slowdown × |
| --- | ---: | ---: | ---: |
| FTS4 | 5.561 / 5.656 | 5.707 / 5.735 | 1.281 / 1.291 |
| FTS5 | 6.442 / 6.458 | 6.359 / 6.520 | 1.711 / 1.758 |

The large initial gap is consistent with tier/history transitions, not extra
steady-state FTS traversal. This diagnostic does not promise equal startup
latency, alter library runtime settings, or replace either benchmark population.
Short-lived default-runtime workloads remain a separate performance concern.

## Correctness and retained differences

All 245 selected source files are reconciled: 239 reviewed, five explicitly
excluded build profiles and one driver. There are 118 original-source owners,
90 manual ports retaining 26,405 assertions per WAL mode, and 31 fault owners.
The reconciled parity results contain **111,930 unique passes / 21 existing
skips / zero unresolved failures**. This combines named broad and targeted
receipts; it is not one all-green command. Twenty-four unchanged legacy fault
parameters and the direct 1,080 MB binding test retain earlier passing receipts.
The full engine unit suite passes **4,759 tests**, with 12 platform skips.
The final repair run passes **4,086 tests** and Python adapter controls pass
**40 tests**. The evidence log lists the complete receipt chain and exclusions.

The new originals exposed and fixed query/tokenizer/auxiliary semantics,
transaction/savepoint atomicity, virtual callback state, FTS4 resumable merge
and promotion rules, FTS5 format/secure-delete/streaming-reader boundaries,
native-file interoperability, and corruption diagnostics. Native source paths
and direct regressions are documented alongside their individual receipts.
Large-token and position-list schedules retain their actual original sizes.

Physical shadow-write counters, internal directory rowids, bounded early
corruption rejection and invalid-byte diagnostics have explicit source-owned
contracts where storage or API designs differ. Original SQL, bindings, complete
populations, typed results and all unlisted counters remain strict. Random
inputs now replay all bytes from the independent original capture where exact
physical counters require deterministic input. Such contracts are not claims
of identical physical write work or identical traversal of malformed files.
