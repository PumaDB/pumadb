# M19.14 Windows x64: all 448 performance scenarios

Current production is v315; the frozen matched baseline is v44. Two independent observations per engine use identical frozen benchmark and native inputs. Slowdown is **PumaDB median / SQLite median**. Cumulative counts require both unrounded ratios to be strictly below the threshold. These original-448 runs use the untiered runtime. Follow-ups and default-runtime observations do not replace or modify the primary results.

| Engine | <1× | <1.2× | <1.6× | <2× | <5× |
|---|---:|---:|---:|---:|---:|
| v44 matched baseline | 73 | 111 | 219 | 309 | 442 |
| v315 current | 73 | 114 | 216 | 306 | 443 |

447 measured identities; 1 unavailable. The inventory denominator remains 448.

Measured engine: `949b8ed7e53fac42ac958bfa8f45b8f51940524209edfde9e92e604fb20988d4`.
Reference engine: `f657258ec28a49a8d1c0c4d9ad537ced4329cf26ee4a38a5db32a114bb555677`.

Primary comparison (`artifacts/m19-final/windows-v320-evidence/candidate-v315/artifacts/m19-final/qualification/m19-final-v320-comparison.json`) retains all raw timings, ratios, allocations and input hashes. [Qualification record](../testing/m19-three-platform-qualification.md) separately tracks corpus completion. Historical v44 and v37 observations remain in their original artifact directories; current evidence uses the v320 measurement series.

Unavailable identity: m2-vfs/canonical_path_has_moved: SQLite win32 lacks SQLITE_FCNTL_HAS_MOVED.

## Regression review

17 identities lose at least one threshold. 16 have repeated >5% increases in managed time or slowdown ratio. All affected complete benchmark families were repeated in alternating before/after then after/before order; primary values remain unchanged.

Follow-ups cover 256 identities, including affected common controls. First-execution follow-ups cover 30 identities in their original runtime.

The current v315 engine is qualified against the frozen v44 baseline. All
primary measurements, individual losses and additional controls remain in the
record. The original inventory contains **447 measured identities and one
unavailable native Windows `SQLITE_FCNTL_HAS_MOVED` capability**; its denominator
remains 448. Counts below 1× / 1.2× / 1.6× / 2× / 5× in both unrounded observations
change from **73 / 111 / 219 / 309 / 442** to **73 / 114 / 216 / 306 / 443**.
Seventeen identities lose a threshold and seventeen gain one. These counts do
not meet the M18 numerical goals.

Sixteen primary identities have repeated >5% increases in managed time or
slowdown ratio. Complete-family follow-ups cover 256 identities in 36 processes.
Four further default-builtin processes check the sole repeated first-use flag.
The follow-ups leave two primary flags: quoted-semicolon held-read string-tail
preparation and sparse parameter metadata lookup. Their causes and residuals
are distinguished below; a passing follow-up never replaces a primary value.

Prepared primary-key SQL reads measure **1.343× / 1.338× SQLite**, with managed-time
changes of −2.7% / −3.6%. The separately retained prepared-execution point lookup
measures **1.482× / 1.488×**, changing −5.4% / −0.5%. Batched NORMAL writes change
−13.0% / −2.9% and FULL writes −3.8% / −2.1%. Single NORMAL commits change
+1.2% / +1.5%; single FULL commits change +9.4% / −1.6%. Indexed short/long DML
controls show no repeated >5% managed-time increase. The 56 separate common
controls cover both default and untiered runtimes; their complete-family
follow-ups show no repeated >5% time or ratio flag. Default FTS5 term-read primary
changes of +270.5% / +6.0% become −2.3% / −3.4% in the follow-up. One default FTS5
update follow-up still rises 36.2%, alongside a 0.7% paired observation; both stay
visible. This evidence supports no sustained common-path regression, rather
than a claim that every process or transaction latency improved.

The earlier v253 held-read string point-prepare loss does not recur at its former
size. Current primary changes are +14.6% / +4.0%, while autocommit string point
preparation changes −3.8% / −8.6%. Allocation stays at 2,592 bytes per operation.
Held-read current ratios are **2.087× / 1.950×**, retaining the lost <2× threshold
pass and the larger first-observation loss. Quoted-semicolon string-tail
follow-up ratios increase +12.9% / +24.6%, but managed times change only
+1.3% / +2.2%; the faster native reference explains that ratio flag.

Sparse parameter metadata lookup remains a narrow accepted exception and a
future optimization target. Primary batch time rises from 0.0672 / 0.0675 ms to
0.0757 / 0.0757 ms (+12.6% / +12.1%), still **0.500× SQLite**, with zero allocation.
Four alternating comparison pairs in v369 show a +11.0% median increase; eight
additional interleaved pairs in v371 show +11.1%. Identical-current medians change
+0.5% and −0.9%, respectively, so this residual is repeatable. Each batch contains
20,000 API calls: the additional cost is about **0.4 ns per call**. Statement,
parameter-map, async-ownership and benchmark sources are unchanged. The v370
JIT capture and independent v372 comparison retain identical normalized
instruction shapes and sizes for both lookup methods and both captured timed
callers. They do not prove address-independent binary equivalence or identify
the CPU-level cause. Runtime/image/data placement is a possibility, not an
established explanation. This uncommon metadata-only case is already faster
than SQLite; no speculative production workaround was introduced.

Memory-backed FTS5 commit insertion initially rises from 2.640 / 2.721 ms to
3.643 / 3.496 ms (+38.0% / +28.5%), or **2.383× / 2.238× SQLite**. Allocation remains
44,249.9 bytes per operation. Baseline observations have two Gen0 collections
among seven measured samples each; current observations have five and four.
Median recorded GC pause changes from zero to 0.731 / 0.791 ms. The initial
whole-family follow-up changes +24.6% / −2.2%. Four further comparison pairs in
v369 reverse the median change to **−24.9%**, with individual changes from −25.9%
to −1.1%; identical-current pairs have a −0.03% median change but range from
−21.3% to +5.9%. GC phase explains a substantial part of the original median
shift; retained non-GC spikes prevent attributing every difference solely to GC.
All measurements use the original fixture without forced collections.

Those v369 whole-family controls also expose prepared-expression median losses
of +16.9% held-read and +16.2% autocommit. Their seven samples allocate zero bytes
and record no GC, so the FTS explanation does not apply. The v371 investigation
runs eight comparison pairs and eight identical-current pairs, interleaving
both kinds and reversing pair order on alternate rounds. Comparison medians
change **−2.2% / −3.1%** in managed time and −1.0% / −2.2% in ratio; identical-current
medians change +0.5% / +0.1% in time. Two of eight comparison pairs still show
+12–18% losses. The full unchanged seven-case execution family also records
point lookup −0.4%, ordered scan +0.9%, unordered scan −0.3% and wide projection
+0.7% median time changes. Thus the large expression loss is not sustained across
interleaved controls; its process-dependent variability remains a future
profiling target, not a proven cause or a discarded result. Additional v369
FTS-maintenance medians remain below 10% managed-time loss; identical-current
FULL/NORMAL mutation controls themselves show substantial variability.

First execution remains separate from the 448 steady-state identities. Across
98 runtime/identity combinations, default date-difference is the only repeated
>10% primary flag (+40.4% / +25.3%); the original full-builtin follow-up changes
−2.1% / −0.3%, with no additional repeated >10% first-use flag. Untiered derived
query startup changes from **5.082 / 5.087 ms to 4.948 / 4.943 ms** (−2.6% / −2.8%).
Default derived-query startup changes −9.0% / +4.0%. The selected dispatcher
therefore avoids the earlier forced-inline startup penalty while retaining the
small-stack correctness fix.

The two basic async runs pass forced-suspension checks with zero outstanding
requests, retained input bytes or rejected requests. Their ratios compare async
to **managed synchronous PumaDB**, not SQLite: prepared one-row 5.706 / 6.005×,
prepared 128-row 1.135 / 1.057×, buffered scan 0.974 / 0.940×, streamed scan
1.400 / 1.658×, CPU query 0.994 / 1.020×, BLOB 1.534 / 1.547×, NORMAL transaction
0.990 / 1.116× and FULL transaction 1.032 / 1.121×. No async result enters the
448 denominator.

Remaining broad optimization targets include FTS5 insert (6.97–7.33×), delete
(6.18–6.19×), update batch (5.74–5.88×), FTS4 rowid point reads (5.42–5.61×),
already-held shared-lock calls (4.60–4.70×), and the short big-endian checksum
(about 4.69×). Keep the sparse metadata exception, held-read prepare threshold
loss, expression process variability and GC-sensitive FTS tails visible in
future work. There is no unexplained sustained regression in the protected
ordinary point-read/write controls. This qualification accepts the documented
rare metadata exception; it does not close the broader performance goals.

| Flagged family / scenario | Primary time change % | Follow-up time change % | Follow-up ratio change % |
|---|---:|---:|---:|
| m1-codecs-checksums / wal_checksum_24_big_endian | 0.4 / 0.0 | -0.6 / -0.3 | -15.8 / -15.6 |
| m5-prepare / first_statement_quoted_semicolon_tail / held_read / string | 4.5 / 0.6 | 1.3 / 2.2 | 12.9 / 24.6 |
| m6-execution / sparse_parameter_name_and_index | 12.6 / 12.1 | 12.2 / 11.7 | 12.2 / 11.7 |
| m7-maintenance / add_nullable_column_128_rows / NORMAL | 3.9 / 6.7 | 0.7 / -1.6 | -0.2 / -1.1 |
| builtins / core_text / execute | 7.9 / 1.4 | -1.2 / -3.0 | -5.8 / -2.9 |
| fts-maintenance / insert-commits / memory | 38.0 / 28.5 | 24.6 / -2.2 | 23.8 / -0.1 |
| fts-lookup / rank-cold | 7.9 / 12.2 | 1.2 / 1.0 | -3.2 / -1.9 |
| fts-lookup / detail-none | -2.1 / -2.6 | -3.3 / 0.1 | -1.7 / 3.3 |
| fts-lookup / detail-column | -2.9 / -1.4 | 0.0 / -1.6 | -4.8 / -5.7 |
| fts-lookup / contentless-deleted | -0.8 / 5.7 | 0.0 / -4.0 | 0.2 / -7.9 |
| fts-lookup / common-limit-desc | 4.4 / 4.6 | -1.0 / -0.3 | 0.9 / -5.8 |
| fts-lookup / common-desc-warm | 1.5 / 2.3 | -0.2 / -0.4 | -1.8 / -8.1 |
| fts-lookup / common-desc-segments | 4.2 / 2.1 | 1.1 / -1.3 | -2.0 / -5.0 |
| fts-lookup / cached-column-detail | 2.6 / 4.4 | 2.6 / 3.8 | 10.6 / -14.0 |
| fts-lookup / cached-deleted | 2.7 / 3.2 | 2.4 / 2.3 | 0.6 / -4.8 |
| fts-lookup / cached-desc-scan | 1.4 / 2.1 | 2.3 / 3.2 | 2.6 / 3.4 |

## Every original identity


### m1-codecs

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| varint_encode_decode | 0.875 / 0.881 | 0.864 / 0.877 | 0.8 / -0.5 | 6.210 / 6.082 | 5.365 / 5.333 | 0.0 / 0.0 → 0.0 / 0.0 | — |

### m1-codecs-representative

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| original_6_7_byte_encode | 0.557 / 0.557 | 0.558 / 0.557 | 0.1 / 0.1 | 10.942 / 10.964 | 6.104 / 6.103 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| original_6_7_byte_decode | 1.340 / 1.338 | 1.337 / 1.338 | -0.3 / -0.1 | 3.590 / 3.590 | 4.798 / 4.802 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| original_6_7_byte_encode_decode | 0.805 / 0.805 | 0.807 / 0.805 | 0.2 / 0.0 | 12.719 / 12.720 | 10.262 / 10.233 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| mixed_1_9_byte_encode | 0.683 / 0.682 | 0.682 / 0.684 | -0.1 / 0.3 | 6.654 / 6.651 | 4.537 / 4.549 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| mixed_1_9_byte_decode | 1.438 / 1.427 | 1.438 / 1.437 | 0.0 / 0.0 | 2.587 / 2.591 | 3.721 / 3.721 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| mixed_1_9_byte_encode_decode | 0.758 / 0.759 | 0.759 / 0.760 | 0.0 / 0.1 | 8.694 / 8.691 | 6.595 / 6.601 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| packed_record_header_encode | 1.075 / 1.073 | 1.075 / 1.075 | -0.1 / 0.1 | 1.688 / 1.693 | 1.814 / 1.819 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| packed_record_header_decode | 2.301 / 2.302 | 2.294 / 2.306 | -0.0 / 0.2 | 0.848 / 0.846 | 1.946 / 1.950 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| packed_record_header_encode_decode | 1.658 / 1.654 | 1.658 / 1.650 | -0.1 / -0.1 | 1.357 / 1.363 | 2.249 / 2.250 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| exact_span_page_edge_encode | 0.658 / 0.639 | 0.640 / 0.641 | -2.8 / 0.1 | 6.962 / 6.967 | 4.453 / 4.463 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| exact_span_page_edge_decode | 1.485 / 1.491 | 1.484 / 1.485 | -0.0 / -0.3 | 2.323 / 2.323 | 3.447 / 3.449 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| exact_span_page_edge_encode_decode | 0.791 / 0.794 | 0.791 / 0.794 | 0.0 / -0.1 | 8.224 / 8.176 | 6.505 / 6.492 | 0.0 / 0.0 → 0.0 / 0.0 | — |

### m1-codecs-records

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| record_numeric_row_encode_owned | 0.531 / 0.524 | 0.528 / 0.538 | 1.0 / 3.4 | 4.878 / 4.804 | 2.576 / 2.584 | 64.0 / 64.0 → 64.0 / 64.0 | — |
| record_numeric_row_decode_owned | 0.663 / 0.672 | 0.664 / 0.660 | 0.5 / -1.1 | 4.059 / 4.069 | 2.696 / 2.686 | 216.0 / 216.0 → 216.0 / 216.0 | — |
| record_text_blob_row_encode_owned | 0.575 / 0.581 | 0.604 / 0.578 | 5.5 / -0.0 | 4.899 / 4.867 | 2.961 / 2.815 | 80.0 / 80.0 → 80.0 / 80.0 | — |
| record_text_blob_row_decode_owned | 0.426 / 0.427 | 0.427 / 0.428 | 0.4 / -0.0 | 10.324 / 10.290 | 4.412 / 4.401 | 280.0 / 280.0 → 280.0 / 280.0 | — |
| record_wide_header_encode_owned | 0.850 / 0.820 | 0.782 / 0.861 | -3.4 / 3.9 | 15.672 / 15.027 | 12.248 / 12.933 | 360.0 / 360.0 → 360.0 / 360.0 | — |
| record_wide_header_decode_owned | 0.774 / 0.766 | 0.762 / 0.767 | -0.6 / 0.4 | 48.550 / 48.228 | 37.003 / 37.010 | 4,824.0 / 4,824.0 → 4,824.0 / 4,824.0 | — |
| record_wide_numeric_encode_owned | 1.218 / 1.254 | 1.245 / 1.247 | 1.6 / -0.4 | 22.223 / 22.000 | 27.676 / 27.436 | 456.0 / 456.0 → 456.0 / 456.0 | — |
| record_wide_numeric_decode_owned | 1.253 / 1.261 | 1.238 / 1.254 | -0.5 / -0.7 | 36.182 / 36.003 | 44.802 / 45.147 | 4,600.0 / 4,600.0 → 4,600.0 / 4,600.0 | — |
| record_wide_alternating_nulls_encode_owned | 1.121 / 1.083 | 1.143 / 1.132 | 0.2 / 3.4 | 17.498 / 17.593 | 20.009 / 19.912 | 312.0 / 312.0 → 312.0 / 312.0 | — |
| record_wide_alternating_nulls_decode_owned | 0.344 / 0.337 | 0.339 / 0.346 | -1.4 / 2.0 | 103.904 / 103.598 | 35.196 / 35.803 | 4,600.0 / 4,600.0 → 4,600.0 / 4,600.0 | — |
| record_wide_mixed_numeric_encode_owned | 0.947 / 0.976 | 0.976 / 0.941 | 4.2 / -2.6 | 26.100 / 26.073 | 25.484 / 24.540 | 624.0 / 624.0 → 624.0 / 624.0 | — |
| record_wide_mixed_numeric_decode_owned | 0.680 / 0.676 | 0.662 / 0.694 | -1.7 / 2.9 | 71.291 / 70.619 | 47.172 / 49.025 | 4,600.0 / 4,600.0 → 4,600.0 / 4,600.0 | — |
| record_wide_all_nulls_encode_owned | 0.755 / 0.756 | 0.755 / 0.738 | -1.3 / -0.4 | 14.268 / 14.404 | 10.773 / 10.636 | 176.0 / 176.0 → 176.0 / 176.0 | — |
| record_wide_all_nulls_decode_owned | 0.690 / 0.692 | 0.690 / 0.692 | 0.1 / 0.2 | 37.297 / 37.308 | 25.741 / 25.827 | 4,600.0 / 4,600.0 → 4,600.0 / 4,600.0 | — |
| record_wide_constants_encode_owned | 0.796 / 0.721 | 0.712 / 0.705 | 0.7 / -0.8 | 24.532 / 24.855 | 17.473 / 17.519 | 176.0 / 176.0 → 176.0 / 176.0 | — |
| record_wide_constants_decode_owned | 1.263 / 1.263 | 1.254 / 1.267 | -0.6 / 0.2 | 34.579 / 34.422 | 43.367 / 43.622 | 4,600.0 / 4,600.0 → 4,600.0 / 4,600.0 | — |

### m1-codecs-values

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| decimal_affinity_utf8 | 0.954 / 0.945 | 0.966 / 0.949 | 0.1 / 0.0 | 3.276 / 3.333 | 3.165 / 3.163 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| decimal_affinity_utf16le | 0.907 / 0.886 | 0.903 / 0.889 | 0.3 / 0.8 | 4.399 / 4.466 | 3.974 / 3.971 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| integer_affinity_utf8 | 0.927 / 0.933 | 0.925 / 0.909 | 0.0 / -1.9 | 2.365 / 2.364 | 2.189 / 2.148 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| integer_affinity_utf16le | 0.994 / 0.960 | 0.967 / 0.967 | -1.2 / -0.2 | 3.490 / 3.404 | 3.375 / 3.293 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| text_utf8_to_utf16le | 1.149 / 1.133 | 1.130 / 1.151 | -1.6 / 1.7 | 6.614 / 6.615 | 7.475 / 7.612 | 152.0 / 152.0 → 152.0 / 152.0 | — |
| text_utf16le_to_utf8 | 0.656 / 0.660 | 0.604 / 0.668 | -8.0 / 1.2 | 10.047 / 9.172 | 6.067 / 6.124 | 192.0 / 192.0 → 192.0 / 192.0 | — |
| text_utf16le_ascii_to_utf8 | 0.533 / 0.496 | 0.492 / 0.494 | -7.9 / -0.7 | 9.088 / 9.089 | 4.472 / 4.490 | 216.0 / 216.0 → 216.0 / 216.0 | — |
| text_utf16le_short_to_utf8 | 0.983 / 0.953 | 0.959 / 0.933 | -4.1 / 0.1 | 1.801 / 1.866 | 1.727 / 1.742 | 40.0 / 40.0 → 40.0 / 40.0 | — |
| text_utf16le_dense_to_utf8 | 1.018 / 1.086 | 1.035 / 1.045 | -5.1 / -3.1 | 6.079 / 6.086 | 6.293 / 6.358 | 88.0 / 88.0 → 88.0 / 88.0 | — |
| text_utf16be_to_utf8 | 1.042 / 1.001 | 0.991 / 0.889 | -5.1 / -0.6 | 8.278 / 9.203 | 8.207 / 8.186 | 192.0 / 192.0 → 192.0 / 192.0 | — |
| text_utf16be_short_to_utf8 | 0.990 / 0.953 | 0.975 / 0.922 | -3.1 / 0.8 | 1.795 / 1.900 | 1.751 / 1.752 | 40.0 / 40.0 → 40.0 / 40.0 | — |
| text_utf16be_ascii_to_utf8 | 0.694 / 0.698 | 0.703 / 0.699 | 1.2 / -0.1 | 9.121 / 9.130 | 6.412 / 6.386 | 216.0 / 216.0 → 216.0 / 216.0 | — |
| text_utf16be_dense_to_utf8 | 1.343 / 1.332 | 1.331 / 1.350 | -0.1 / 0.5 | 6.048 / 5.999 | 8.053 / 8.098 | 88.0 / 88.0 → 88.0 / 88.0 | — |
| text_utf16be_long_to_utf8 | 0.739 / 0.736 | 0.740 / 0.741 | -0.7 / 0.2 | 191.880 / 193.938 | 142.025 / 143.791 | 3,624.0 / 3,624.0 → 3,624.0 / 3,624.0 | — |
| declared_affinity | 0.466 / 0.464 | 0.465 / 0.464 | -0.3 / 0.0 | 7.853 / 7.844 | 3.654 / 3.640 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| declared_affinity_integer | 0.464 / 0.481 | 0.477 / 0.480 | 0.0 / -0.0 | 1.104 / 1.096 | 0.526 / 0.526 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| declared_affinity_text | 0.623 / 0.622 | 0.622 / 0.622 | -0.2 / -0.0 | 1.236 / 1.237 | 0.769 / 0.769 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| declared_affinity_varchar | 0.590 / 0.603 | 0.589 / 0.603 | 0.0 / 0.1 | 3.370 / 3.365 | 1.986 / 2.029 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| declared_affinity_blob | 0.571 / 0.570 | 0.562 / 0.571 | 0.0 / -0.0 | 1.297 / 1.277 | 0.729 / 0.729 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| declared_affinity_real | 0.499 / 0.499 | 0.499 / 0.499 | 0.0 / -0.0 | 1.298 / 1.298 | 0.648 / 0.648 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| declared_affinity_numeric | 0.833 / 0.822 | 0.817 / 0.825 | -1.9 / -0.1 | 3.729 / 3.729 | 3.047 / 3.075 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| declared_affinity_late_int | 0.437 / 0.423 | 0.436 / 0.435 | -0.0 / 0.0 | 5.017 / 5.028 | 2.188 / 2.189 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| decimal_signed_utf8 | 1.001 / 0.974 | 1.000 / 0.962 | -0.0 / 0.0 | 3.363 / 3.482 | 3.364 / 3.351 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| decimal_whitespace_utf8 | 1.026 / 0.992 | 1.023 / 0.994 | -0.2 / -0.1 | 3.526 / 3.629 | 3.608 / 3.608 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| decimal_exponent_utf8 | 0.963 / 0.954 | 0.965 / 0.949 | 0.1 / -0.0 | 3.407 / 3.462 | 3.287 / 3.284 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| integer_boundary_utf8 | 1.069 / 1.073 | 1.018 / 1.076 | 0.0 / 0.2 | 6.689 / 6.329 | 6.810 / 6.810 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| decimal_long_utf8 | 1.132 / 1.416 | 1.408 / 1.413 | -0.1 / 0.0 | 5.153 / 5.139 | 7.258 / 7.263 | 0.0 / 0.0 → 0.0 / 0.0 | — |

### m1-codecs-comparisons

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| mixed_storage_class_compare | 1.449 / 1.445 | 1.449 / 1.447 | 0.0 / 0.1 | 1.800 / 1.803 | 2.609 / 2.608 | 0.0 / 0.0 → 0.0 / 0.0 | — |

### m1-codecs-checksums

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| wal_checksum_8_little_endian | 4.665 / 4.654 | 4.652 / 4.659 | -0.2 / -0.0 | 1.419 / 1.418 | 6.601 / 6.608 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| wal_checksum_8_big_endian | 4.686 / 4.675 | 4.682 / 4.693 | -0.0 / -0.1 | 1.423 / 1.419 | 6.661 / 6.661 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| wal_checksum_24_little_endian | 3.801 / 3.812 | 3.791 / 3.790 | -0.2 / -0.6 | 2.026 / 2.026 | 7.681 / 7.679 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| wal_checksum_24_big_endian | 3.438 / 3.182 | 3.765 / 3.764 | 0.4 / 0.0 | 2.229 / 2.229 | 8.394 / 8.389 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| wal_checksum_40_little_endian | 2.776 / 2.744 | 2.783 / 2.783 | 0.3 / 1.4 | 3.040 / 3.041 | 8.461 / 8.465 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| wal_checksum_40_big_endian | 2.717 / 3.142 | 3.145 / 3.145 | -0.0 / 0.3 | 3.041 / 3.046 | 9.565 / 9.580 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| wal_checksum_512_little_endian | 1.310 / 1.302 | 1.304 / 1.304 | -0.5 / 0.1 | 7.225 / 7.225 | 9.418 / 9.423 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| wal_checksum_512_big_endian | 1.263 / 1.239 | 1.237 / 1.238 | -0.0 / 0.0 | 10.420 / 10.420 | 12.888 / 12.904 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| wal_checksum_4096_little_endian | 0.979 / 0.979 | 0.979 / 0.981 | 0.0 / 0.2 | 7.266 / 7.265 | 7.114 / 7.129 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| wal_checksum_4096_big_endian | 1.075 / 1.078 | 1.075 / 1.072 | 0.0 / -0.5 | 10.285 / 10.287 | 11.058 / 11.029 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| wal_checksum_65536_little_endian | 0.975 / 0.977 | 0.949 / 0.959 | -2.7 / -1.8 | 7.229 / 7.230 | 6.859 / 6.933 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| wal_checksum_65536_big_endian | 1.081 / 1.081 | 1.082 / 1.081 | 0.1 / 0.1 | 10.213 / 10.214 | 11.045 / 11.043 | 0.0 / 0.0 → 0.0 / 0.0 | — |

### m2-vfs

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| warm_pread_4096 | 1.028 / 1.019 | 1.024 / 1.031 | -0.9 / 0.8 | 20.617 / 20.788 | 21.105 / 21.441 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| warm_pwrite_4096 | 1.030 / 1.023 | 1.013 / 1.005 | -3.4 / -1.2 | 27.497 / 27.489 | 27.864 / 27.621 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| file_length | 1.032 / 1.045 | 1.037 / 1.029 | 0.8 / -0.0 | 14.852 / 14.959 | 15.395 / 15.399 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| shared_lock_unlock | 1.102 / 1.113 | 1.108 / 1.100 | -0.0 / -0.6 | 49.340 / 49.362 | 54.654 / 54.283 | 160.0 / 160.0 → 160.0 / 160.0 | — |
| already_held_shared_lock | 4.803 / 4.724 | 4.696 / 4.599 | -2.1 / -2.6 | 4.059 / 4.055 | 19.060 / 18.649 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| shared_owner_churn | 1.130 / 1.091 | 1.135 / 1.144 | -0.5 / 5.5 | 50.946 / 51.084 | 57.800 / 58.439 | 160.0 / 160.0 → 160.0 / 160.0 | — |
| database_already_held_shared_lock | 3.403 / 3.322 | 3.322 / 3.408 | -2.4 / 2.5 | 4.053 / 4.054 | 13.465 / 13.817 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| database_shared_owner_churn | 1.155 / 1.136 | 1.097 / 1.147 | -7.7 / 4.0 | 49.990 / 50.671 | 54.858 / 58.139 | 160.0 / 160.0 → 160.0 / 160.0 | — |
| database_shared_lock_unlock | 1.148 / 1.152 | 1.127 / 1.095 | -4.3 / -4.3 | 49.978 / 50.863 | 56.303 / 55.682 | 160.0 / 160.0 → 160.0 / 160.0 | — |

### m3-pager-basic

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| page1_transaction_commits / NORMAL | 3.414 / 3.278 | 3.353 / 3.319 | 1.0 / -0.4 | 3.480 / 3.465 | 11.669 / 11.500 | 325.7 / 325.7 → 325.7 / 325.7 | — |
| page1_transaction_commits / NORMAL / checkpoint inclusive | 2.667 / 2.930 | 2.826 / 2.775 | -1.1 / 3.6 | 4.484 / 4.708 | 12.670 / 13.063 | 342.6 / 342.6 → 342.6 / 342.6 | — |
| page1_transaction_commits / FULL | 1.287 / 1.290 | 1.294 / 1.308 | 0.6 / -1.1 | 76.720 / 76.183 | 99.239 / 99.673 | 325.7 / 325.7 → 325.7 / 325.7 | — |
| page1_transaction_commits / FULL / checkpoint inclusive | 1.315 / 1.305 | 1.285 / 1.259 | -1.6 / 0.5 | 77.092 / 79.427 | 99.069 / 100.005 | 342.6 / 342.6 → 342.6 / 342.6 | — |
| resident_page_pin_read_unpin | 2.480 / 2.017 | 1.880 / 1.883 | -22.5 / -5.7 | 0.892 / 0.885 | 1.677 / 1.667 | 24.0 / 24.0 → 24.0 / 24.0 | — |

### m3-savepoints

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| unchanged_savepoint_rollback / NORMAL | 0.304 / 0.304 | 0.309 / 0.306 | 1.0 / -0.6 | 0.859 / 0.856 | 0.266 / 0.262 | 0.0 / 0.0 → 0.0 / 0.0 | — |

### m3-pager

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| hot_16_pages / native-default | 1.852 / 1.837 | 1.896 / 1.828 | 1.5 / -0.7 | 1.419 / 1.437 | 2.691 / 2.626 | 24.0 / 24.0 → 24.0 / 24.0 | — |
| cyclic_64_pages_cache_8 / native-default | 1.037 / 1.052 | 1.040 / 1.039 | -0.9 / -0.9 | 9.024 / 9.041 | 9.383 / 9.394 | 24.0 / 24.0 → 24.0 / 24.0 | — |
| hot_16_pages_copy_range / native-default | 1.281 / 1.261 | 1.271 / 1.286 | 0.1 / 1.7 | 1.428 / 1.425 | 1.816 / 1.833 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| cyclic_64_pages_cache_8_copy_range / native-default | 1.031 / 1.044 | 1.027 / 1.035 | -0.4 / -1.5 | 9.056 / 8.997 | 9.304 / 9.312 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| batch_16_pages / NORMAL / native-default | 1.193 / 1.215 | 1.196 / 1.128 | 1.6 / -1.8 | 6.064 / 6.508 | 7.250 / 7.343 | 719.8 / 719.8 → 719.8 / 719.8 | — |
| growing_wal_300_commits / NORMAL / native-default | 3.020 / 2.977 | 2.994 / 2.869 | 0.3 / 0.5 | 3.447 / 3.645 | 10.321 / 10.456 | 325.1 / 325.1 → 325.1 / 325.1 | — |
| growing_wal_3000_commits / NORMAL / native-default | 3.199 / 3.165 | 3.201 / 3.191 | 0.6 / -0.4 | 30.184 / 30.048 | 96.609 / 95.868 | 320.5 / 320.5 → 320.5 / 320.5 | — |
| batch_16_pages / FULL / native-default | 1.118 / 1.124 | 1.096 / 1.104 | 3.4 / -3.7 | 25.257 / 25.049 | 27.693 / 27.651 | 719.8 / 719.8 → 719.8 / 719.8 | — |
| growing_wal_300_commits / FULL / native-default | 1.293 / 1.278 | 1.274 / 1.303 | -0.6 / 0.2 | 75.851 / 74.590 | 96.597 / 97.194 | 325.1 / 325.1 → 325.1 / 325.1 | — |
| growing_wal_3000_commits / FULL / native-default | 1.289 / 1.277 | 0.421 / 1.278 | 1.0 / -0.2 | 2,310.230 / 751.171 | 972.085 / 960.350 | 320.5 / 320.5 → 320.5 / 320.5 | — |
| batch_16_pages / FULL / conservative-psow-0 | 1.112 / 1.130 | 1.154 / 1.120 | 1.7 / 1.1 | 23.832 / 24.859 | 27.508 / 27.851 | 719.8 / 719.8 → 719.8 / 719.8 | — |
| growing_wal_300_commits / FULL / conservative-psow-0 | 1.273 / 1.277 | 1.262 / 1.266 | -0.9 / 0.4 | 75.859 / 76.606 | 95.731 / 97.013 | 325.1 / 325.1 → 325.1 / 325.1 | — |
| growing_wal_3000_commits / FULL / conservative-psow-0 | 1.255 / 1.254 | 1.243 / 1.239 | 0.7 / 0.6 | 776.268 / 778.670 | 964.879 / 964.575 | 320.5 / 320.5 → 320.5 / 320.5 | — |

### m4-btree

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| insert_3000_single_transaction / NORMAL | 1.179 / 1.157 | 1.112 / 1.063 | 8.5 / -3.0 | 0.828 / 0.868 | 0.921 / 0.923 | 85.6 / 85.6 → 85.6 / 85.6 | — |
| insert_3000_single_transaction / FULL | 1.072 / 0.981 | 1.175 / 0.923 | 24.5 / -2.5 | 1.184 / 1.289 | 1.390 / 1.190 | 85.6 / 85.6 → 85.6 / 85.6 | — |
| rowid_random_seek_copy_payload | 1.543 / 1.529 | 1.536 / 1.494 | -1.1 / -1.0 | 2.373 / 2.397 | 3.646 / 3.581 | 96.0 / 96.0 → 96.0 / 96.0 | — |
| cursor_scan_copy_payload | 2.206 / 2.164 | 2.550 / 2.174 | 17.5 / 0.9 | 0.316 / 0.312 | 0.805 / 0.679 | 96.1 / 96.1 → 96.1 / 96.1 | — |
| rowid_random_seek_owned_native_control | 1.080 / 1.088 | 1.089 / 1.129 | -2.0 / 3.5 | 3.279 / 3.274 | 3.570 / 3.697 | 96.0 / 96.0 → 96.0 / 96.0 | — |
| cursor_scan_owned_native_control | 0.720 / 0.710 | 0.691 / 0.708 | -2.5 / 1.2 | 0.970 / 0.962 | 0.671 / 0.681 | 96.1 / 96.1 → 96.1 / 96.1 | — |

### m4-indexes

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| integer_index_random_prefix_seek_copy_record | 1.233 / 1.258 | 1.208 / 1.214 | -3.0 / -3.4 | 0.325 / 0.329 | 0.392 / 0.399 | 32.0 / 32.0 → 32.0 / 32.0 | — |

### m4-indexes-owned

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| integer_index_owned_native_control | 0.985 / 0.996 | 0.953 / 1.875 | -2.6 / 91.7 | 0.409 / 0.412 | 0.390 / 0.773 | 32.0 / 32.0 → 32.0 / 32.0 | <1×, <1.2×, <1.6× |

### m5-prepare

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| aliased_expression / held_read / string | 1.163 / 1.201 | 1.363 / 1.172 | 16.9 / -3.3 | 0.706 / 0.704 | 0.963 / 0.825 | 1,552.0 / 1,552.0 → 1,552.0 / 1,552.0 | — |
| aliased_expression / held_read / preencoded_utf8 | 1.277 / 1.275 | 1.324 / 1.243 | 3.5 / -3.2 | 0.707 / 0.707 | 0.937 / 0.879 | 1,640.0 / 1,640.0 → 1,640.0 / 1,640.0 | — |
| aliased_expression / autocommit / string | 1.165 / 1.166 | 1.241 / 1.207 | 5.8 / 3.8 | 0.711 / 0.706 | 0.882 / 0.852 | 1,552.0 / 1,552.0 → 1,552.0 / 1,552.0 | <1.2× |
| aliased_expression / autocommit / preencoded_utf8 | 1.207 / 1.201 | 1.303 / 1.224 | 7.7 / 1.4 | 0.707 / 0.705 | 0.921 / 0.862 | 1,640.0 / 1,640.0 → 1,640.0 / 1,640.0 | — |
| unaliased_expression / held_read / string | 1.107 / 1.114 | 1.176 / 1.141 | 6.6 / 3.1 | 0.671 / 0.672 | 0.790 / 0.766 | 1,512.0 / 1,512.0 → 1,512.0 / 1,512.0 | — |
| unaliased_expression / held_read / preencoded_utf8 | 1.199 / 1.159 | 1.257 / 1.162 | 6.4 / 0.3 | 0.671 / 0.672 | 0.844 / 0.781 | 1,568.0 / 1,568.0 → 1,568.0 / 1,568.0 | <1.2× |
| unaliased_expression / autocommit / string | 1.108 / 1.116 | 1.181 / 1.106 | 7.0 / -0.4 | 0.668 / 0.671 | 0.789 / 0.742 | 1,512.0 / 1,512.0 → 1,512.0 / 1,512.0 | — |
| unaliased_expression / autocommit / preencoded_utf8 | 1.134 / 1.201 | 1.214 / 1.170 | 6.1 / -2.0 | 0.677 / 0.671 | 0.822 / 0.785 | 1,568.0 / 1,568.0 → 1,568.0 / 1,568.0 | — |
| table_point_query / held_read / string | 1.846 / 1.903 | 2.087 / 1.950 | 14.6 / 4.0 | 0.807 / 0.807 | 1.685 / 1.574 | 2,592.0 / 2,592.0 → 2,592.0 / 2,592.0 | <2× |
| table_point_query / held_read / preencoded_utf8 | 2.032 / 2.037 | 2.105 / 1.958 | 4.3 / 1.1 | 0.806 / 0.829 | 1.696 / 1.622 | 2,696.0 / 2,696.0 → 2,696.0 / 2,696.0 | — |
| table_point_query / autocommit / string | 1.988 / 2.182 | 1.892 / 1.977 | -3.8 / -8.6 | 0.799 / 0.802 | 1.512 / 1.586 | 2,592.0 / 2,592.0 → 2,592.0 / 2,592.0 | — |
| table_point_query / autocommit / preencoded_utf8 | 2.037 / 2.039 | 2.075 / 1.925 | 3.4 / -5.3 | 0.804 / 0.802 | 1.669 / 1.543 | 2,696.0 / 2,696.0 → 2,696.0 / 2,696.0 | — |
| wide_projection_16 / held_read / string | 1.377 / 1.391 | 1.398 / 1.395 | 0.9 / 1.0 | 4.855 / 4.864 | 6.787 / 6.786 | 9,656.0 / 9,656.0 → 9,656.0 / 9,656.0 | — |
| wide_projection_16 / held_read / preencoded_utf8 | 1.408 / 1.406 | 1.444 / 1.408 | 1.6 / 1.3 | 4.839 / 4.878 | 6.988 / 6.866 | 10,352.0 / 10,352.0 → 10,352.0 / 10,352.0 | — |
| wide_projection_16 / autocommit / string | 1.372 / 1.384 | 1.406 / 1.396 | 3.0 / 1.6 | 4.877 / 4.874 | 6.858 / 6.806 | 9,656.0 / 9,656.0 → 9,656.0 / 9,656.0 | — |
| wide_projection_16 / autocommit / preencoded_utf8 | 1.399 / 1.407 | 1.413 / 1.244 | 3.0 / 0.7 | 4.936 / 5.518 | 6.974 / 6.862 | 10,352.0 / 10,352.0 → 10,352.0 / 10,352.0 | — |
| named_projection_16 / held_read / string | 1.342 / 1.374 | 1.375 / 1.361 | 2.1 / 0.0 | 5.126 / 5.146 | 7.049 / 7.003 | 10,312.0 / 10,312.0 → 10,312.0 / 10,312.0 | — |
| named_projection_16 / held_read / preencoded_utf8 | 1.365 / 1.491 | 1.384 / 1.384 | 1.5 / -6.4 | 5.136 / 5.161 | 7.107 / 7.142 | 11,040.0 / 11,040.0 → 11,040.0 / 11,040.0 | — |
| named_projection_16 / autocommit / string | 1.341 / 1.341 | 1.369 / 1.378 | 1.9 / 2.7 | 5.116 / 5.135 | 7.005 / 7.078 | 10,312.0 / 10,312.0 → 10,312.0 / 10,312.0 | — |
| named_projection_16 / autocommit / preencoded_utf8 | 1.376 / 1.362 | 1.377 / 1.399 | 0.8 / 3.7 | 5.144 / 5.157 | 7.082 / 7.217 | 11,040.0 / 11,040.0 → 11,040.0 / 11,040.0 | — |
| named_projection_64 / held_read / string | 0.626 / 0.622 | 0.627 / 0.626 | 0.7 / 1.9 | 10.352 / 10.442 | 6.490 / 6.532 | 46,104.0 / 46,104.0 → 46,104.0 / 46,104.0 | — |
| named_projection_64 / held_read / preencoded_utf8 | 0.638 / 0.641 | 0.655 / 0.634 | 3.1 / -0.2 | 10.293 / 10.341 | 6.741 / 6.557 | 48,848.0 / 48,848.0 → 48,848.0 / 48,848.0 | — |
| named_projection_64 / autocommit / string | 0.630 / 0.629 | 0.634 / 0.628 | -0.6 / 0.8 | 10.245 / 10.345 | 6.499 / 6.500 | 46,104.0 / 46,104.0 → 46,104.0 / 46,104.0 | — |
| named_projection_64 / autocommit / preencoded_utf8 | 0.638 / 0.630 | 0.636 / 0.635 | -0.7 / 1.4 | 10.254 / 10.389 | 6.521 / 6.598 | 48,848.0 / 48,848.0 → 48,848.0 / 48,848.0 | — |
| table_query_24_indexes / held_read / string | 1.369 / 1.344 | 1.377 / 1.400 | -1.6 / 2.4 | 1.285 / 1.280 | 1.769 / 1.792 | 12,784.0 / 12,784.0 → 12,784.0 / 12,784.0 | — |
| table_query_24_indexes / held_read / preencoded_utf8 | 1.524 / 1.371 | 1.503 / 1.155 | -0.6 / 11.6 | 1.310 / 1.706 | 1.968 / 1.970 | 12,960.0 / 12,960.0 → 12,960.0 / 12,960.0 | — |
| table_query_24_indexes / autocommit / string | 1.384 / 1.518 | 1.394 / 1.539 | 0.6 / 3.5 | 1.300 / 1.305 | 1.812 / 2.009 | 12,784.0 / 12,784.0 → 12,784.0 / 12,784.0 | — |
| table_query_24_indexes / autocommit / preencoded_utf8 | 1.503 / 1.547 | 1.537 / 1.573 | 1.2 / 2.2 | 1.296 / 1.288 | 1.991 / 2.027 | 12,960.0 / 12,960.0 → 12,960.0 / 12,960.0 | — |
| first_statement_long_tail / held_read / string | 1.334 / 1.304 | 1.372 / 1.334 | 3.2 / 2.1 | 0.270 / 0.271 | 0.371 / 0.362 | 1,552.0 / 1,552.0 → 1,552.0 / 1,552.0 | — |
| first_statement_long_tail / held_read / preencoded_utf8 | 1.334 / 1.330 | 1.397 / 1.329 | 4.3 / -0.5 | 0.246 / 0.246 | 0.344 / 0.327 | 1,672.6 / 1,672.6 → 1,672.6 / 1,672.6 | — |
| first_statement_long_tail / autocommit / string | 1.453 / 1.422 | 1.527 / 1.446 | 5.6 / 1.0 | 0.245 / 0.246 | 0.374 / 0.356 | 1,552.0 / 1,552.0 → 1,552.0 / 1,552.0 | — |
| first_statement_long_tail / autocommit / preencoded_utf8 | 1.351 / 1.326 | 1.399 / 1.338 | 3.1 / 0.4 | 0.246 / 0.244 | 0.344 / 0.326 | 1,672.6 / 1,672.6 → 1,672.6 / 1,672.6 | — |
| first_statement_late_unicode_tail / held_read / string | 1.456 / 1.436 | 1.521 / 1.450 | 5.1 / 1.9 | 0.246 / 0.247 | 0.375 / 0.359 | 1,552.0 / 1,552.0 → 1,552.0 / 1,552.0 | — |
| first_statement_late_unicode_tail / held_read / preencoded_utf8 | 1.336 / 1.337 | 1.384 / 1.338 | 4.2 / 0.8 | 0.247 / 0.246 | 0.342 / 0.330 | 1,672.6 / 1,672.6 → 1,672.6 / 1,672.6 | — |
| first_statement_late_unicode_tail / autocommit / string | 1.453 / 1.408 | 1.536 / 1.451 | 5.6 / 1.3 | 0.245 / 0.246 | 0.376 / 0.358 | 1,552.0 / 1,552.0 → 1,552.0 / 1,552.0 | — |
| first_statement_late_unicode_tail / autocommit / preencoded_utf8 | 1.336 / 1.327 | 1.397 / 1.328 | 5.5 / 0.9 | 0.246 / 0.247 | 0.344 / 0.329 | 1,672.6 / 1,672.6 → 1,672.6 / 1,672.6 | — |
| first_statement_long_tail_read_sql / held_read / string / full SQL materialized | 1.451 / 1.447 | 1.498 / 1.443 | 5.3 / 0.3 | 0.249 / 0.248 | 0.374 / 0.358 | 1,552.0 / 1,552.0 → 1,552.0 / 1,552.0 | — |
| first_statement_long_tail_read_sql / held_read / preencoded_utf8 / full SQL materialized | 1.339 / 1.334 | 1.390 / 1.346 | 5.1 / 0.7 | 0.247 / 0.246 | 0.343 / 0.331 | 1,672.6 / 1,672.6 → 1,672.6 / 1,672.6 | — |
| first_statement_long_tail_read_sql / autocommit / string / full SQL materialized | 1.441 / 1.422 | 1.501 / 1.456 | 5.4 / 1.9 | 0.250 / 0.245 | 0.375 / 0.357 | 1,552.0 / 1,552.0 → 1,552.0 / 1,552.0 | — |
| first_statement_long_tail_read_sql / autocommit / preencoded_utf8 / full SQL materialized | 1.327 / 1.315 | 1.374 / 1.331 | 6.2 / 1.0 | 0.251 / 0.247 | 0.344 / 0.329 | 1,672.6 / 1,672.6 → 1,672.6 / 1,672.6 | — |
| first_statement_quoted_semicolon_tail / held_read / string | 1.722 / 1.630 | 1.849 / 1.744 | 4.5 / 0.6 | 0.180 / 0.183 | 0.333 / 0.320 | 1,440.0 / 1,440.0 → 1,440.0 / 1,440.0 | — |
| first_statement_quoted_semicolon_tail / held_read / preencoded_utf8 | 1.621 / 1.658 | 1.684 / 1.635 | 3.0 / 2.2 | 0.176 / 0.181 | 0.297 / 0.295 | 1,560.4 / 1,560.4 → 1,560.4 / 1,560.4 | — |
| first_statement_quoted_semicolon_tail / autocommit / string | 1.757 / 1.843 | 1.894 / 1.772 | 7.4 / 1.1 | 0.177 / 0.182 | 0.335 / 0.322 | 1,440.0 / 1,440.0 → 1,440.0 / 1,440.0 | — |
| first_statement_quoted_semicolon_tail / autocommit / preencoded_utf8 | 1.623 / 1.624 | 1.679 / 1.647 | 2.5 / 4.0 | 0.176 / 0.181 | 0.296 / 0.298 | 1,560.4 / 1,560.4 → 1,560.4 / 1,560.4 | — |

### m6-execution

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| prepared_expression_held_read | 1.722 / 1.796 | 1.722 / 1.656 | -8.5 / -1.6 | 0.929 / 0.970 | 1.601 / 1.607 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| prepared_expression_autocommit | 1.672 / 1.645 | 1.741 / 1.683 | -7.2 / -0.1 | 0.931 / 0.961 | 1.621 / 1.618 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| prepared_primary_key_lookup | 1.496 / 1.412 | 1.482 / 1.488 | -5.4 / -0.5 | 1.762 / 1.755 | 2.612 / 2.611 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| prepared_narrow_scan_ordered | 1.222 / 1.263 | 1.226 / 1.212 | -1.1 / -3.5 | 0.357 / 0.364 | 0.438 / 0.442 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| prepared_narrow_scan_unordered | 1.200 / 1.240 | 1.241 / 1.199 | 0.4 / -0.6 | 0.353 / 0.369 | 0.439 / 0.442 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| prepared_wide_projection_scan_unordered | 0.969 / 0.973 | 0.973 / 0.842 | -0.5 / -1.8 | 1.197 / 1.364 | 1.165 / 1.148 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| sparse_parameter_name_and_index | 0.448 / 0.450 | 0.500 / 0.500 | 12.6 / 12.1 | 0.151 / 0.151 | 0.076 / 0.076 | 0.0 / 0.0 → 0.0 / 0.0 | — |

### m7-dml

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| strict_checked_generated_unique_insert / NORMAL | 2.019 / 1.981 | 1.999 / 1.993 | -0.7 / 0.2 | 0.334 / 0.333 | 0.667 / 0.664 | 51.0 / 51.0 → 51.0 / 51.0 | — |
| after_insert_trigger_audit / NORMAL | 1.897 / 1.913 | 1.916 / 1.914 | 2.1 / 1.0 | 0.691 / 0.692 | 1.324 / 1.324 | 49.9 / 49.9 → 49.9 / 49.9 | — |
| indexed_update_same_rowid / NORMAL | 1.821 / 1.815 | 1.802 / 1.893 | -0.4 / 2.8 | 0.379 / 0.372 | 0.684 / 0.704 | 3.5 / 3.5 → 3.5 / 3.5 | — |
| indexed_update_changed_rowid / NORMAL | 1.816 / 1.827 | 1.754 / 1.864 | -2.7 / -1.0 | 0.482 / 0.466 | 0.846 / 0.868 | 3.4 / 3.4 → 3.4 / 3.4 | — |
| foreign_key_parent_lookup_insert / NORMAL | 1.792 / 1.769 | 1.701 / 1.772 | -0.5 / -1.3 | 0.121 / 0.115 | 0.205 / 0.203 | 36.8 / 36.8 → 36.8 / 36.8 | — |
| indexed_update_interior_pages / NORMAL | 1.415 / 1.422 | 1.409 / 1.429 | -0.6 / 0.4 | 8.833 / 8.825 | 12.449 / 12.609 | 94.8 / 94.8 → 94.8 / 94.8 | — |
| indexed_update_moving_rowids / NORMAL | 1.627 / 1.636 | 1.606 / 1.649 | -1.5 / -0.2 | 11.775 / 11.657 | 18.917 / 19.221 | 182.2 / 182.2 → 182.2 / 182.2 | — |
| indexed_update_all_values_changed / NORMAL | 1.939 / 1.921 | 1.972 / 2.016 | 1.3 / 4.2 | 0.368 / 0.370 | 0.726 / 0.745 | 3.5 / 3.5 → 3.5 / 3.5 | <2× |
| indexed_update_interior_all_values_changed / NORMAL | 1.843 / 1.838 | 1.838 / 1.880 | -0.3 / 2.0 | 9.007 / 9.019 | 16.559 / 16.952 | 153.0 / 153.0 → 153.0 / 153.0 | — |
| update_with_unaffected_index / NORMAL | 2.376 / 2.405 | 2.356 / 2.432 | 2.8 / 1.4 | 0.189 / 0.183 | 0.445 / 0.445 | 2.8 / 2.8 → 2.8 / 2.8 | — |

### m7-dml-long

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| indexed_update_same_rowid / NORMAL | 1.845 / 1.871 | 1.870 / 1.857 | -1.7 / -1.6 | 46.111 / 46.585 | 86.243 / 86.486 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| indexed_update_changed_rowid / NORMAL | 1.817 / 1.831 | 1.848 / 1.842 | -0.2 / -0.9 | 57.323 / 57.548 | 105.915 / 105.977 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| indexed_update_interior_pages / NORMAL | 1.663 / 1.657 | 1.743 / 1.686 | 4.2 / 1.5 | 67.729 / 68.023 | 118.044 / 114.685 | 97.4 / 97.4 → 97.4 / 97.4 | — |
| indexed_update_moving_rowids / NORMAL | 1.490 / 1.494 | 1.539 / 1.501 | 2.6 / -0.9 | 94.317 / 94.065 | 145.175 / 141.194 | 225.3 / 225.3 → 225.3 / 225.3 | — |
| indexed_update_all_values_changed / NORMAL | 1.891 / 1.895 | 1.897 / 1.862 | -1.0 / -1.9 | 45.840 / 46.351 | 86.951 / 86.327 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| indexed_update_interior_all_values_changed / NORMAL | 1.708 / 1.716 | 1.750 / 1.740 | 2.3 / 1.5 | 68.055 / 68.024 | 119.101 / 118.361 | 104.8 / 104.8 → 104.8 / 104.8 | — |
| update_with_unaffected_index / NORMAL | 2.659 / 2.761 | 2.693 / 2.601 | -1.2 / -3.0 | 20.268 / 21.003 | 54.572 / 54.624 | 0.0 / 0.0 → 0.0 / 0.0 | — |

### m7-maintenance

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| blob_write_32_bytes_in_64k / NORMAL | 0.916 / 0.970 | 0.975 / 1.015 | -1.6 / 2.2 | 0.032 / 0.032 | 0.031 / 0.033 | 9.4 / 9.4 → 9.4 / 9.4 | <1× |
| add_nullable_column_128_rows / NORMAL | 1.251 / 1.210 | 1.341 / 1.312 | 3.9 / 6.7 | 0.182 / 0.184 | 0.245 / 0.241 | 26,300.0 / 26,300.0 → 26,516.0 / 26,516.0 | — |
| add_nullable_column_1000_rows / NORMAL | 0.988 / 1.032 | 0.968 / 1.003 | -0.4 / 0.4 | 0.192 / 0.188 | 0.185 / 0.189 | 26,300.0 / 26,300.0 → 26,516.0 / 26,516.0 | — |
| create_index_with_two_existing_indexes / NORMAL | 1.547 / 1.616 | 1.500 / 1.560 | -2.3 / -4.8 | 0.117 / 0.115 | 0.175 / 0.179 | 213,992.0 / 213,992.0 → 213,992.0 / 213,992.0 | — |
| create_index_shuffled_keys / NORMAL | 1.408 / 1.443 | 1.475 / 1.463 | 3.5 / -1.7 | 0.143 / 0.141 | 0.211 / 0.207 | 214,032.0 / 214,032.0 → 214,032.0 / 214,032.0 | — |

### sql

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| prepare_finalize / NORMAL | 1.214 / 1.275 | 1.174 / 1.179 | -0.6 / -6.7 | 1.701 / 1.674 | 1.997 / 1.974 | 1,512.0 / 1,512.0 → 1,512.0 / 1,512.0 | — |
| prepared_primary_key_lookup / NORMAL | 1.404 / 1.433 | 1.343 / 1.338 | -2.7 / -3.6 | 1.868 / 1.859 | 2.509 / 2.487 | 0.2 / 0.2 → 0.2 / 0.2 | — |
| batched_insert / NORMAL | 1.361 / 1.200 | 1.126 / 1.182 | -13.0 / -2.9 | 0.884 / 0.910 | 0.995 / 1.076 | 27.7 / 27.7 → 27.7 / 27.7 | — |
| batched_insert / FULL | 1.173 / 1.244 | 1.214 / 1.152 | -3.8 / -2.1 | 1.145 / 1.149 | 1.389 / 1.324 | 27.7 / 27.7 → 27.7 / 27.7 | — |
| single_insert_commits / NORMAL | 1.780 / 1.805 | 1.898 / 1.894 | 1.2 / 1.5 | 1.700 / 1.688 | 3.226 / 3.197 | 328.2 / 328.2 → 328.2 / 328.2 | — |
| single_insert_commits / FULL | 1.184 / 1.211 | 1.236 / 1.164 | 9.4 / -1.6 | 28.472 / 28.064 | 35.197 / 32.666 | 328.2 / 328.2 → 328.2 / 328.2 | — |

### queries

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| scan / prepare | 2.149 / 2.139 | 2.134 / 2.100 | 0.9 / -0.8 | 0.262 / 0.263 | 0.560 / 0.552 | 2,432.0 / 2,432.0 → 2,432.0 / 2,432.0 | — |
| scan / execute | 1.175 / 1.349 | 1.161 / 1.154 | -1.1 / -13.5 | 1.423 / 1.429 | 1.651 / 1.649 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| aggregate / prepare | 2.552 / 2.603 | 2.504 / 2.624 | -2.7 / 0.5 | 0.493 / 0.495 | 1.235 / 1.299 | 6,880.0 / 6,880.0 → 6,880.0 / 6,880.0 | — |
| aggregate / execute | 1.880 / 1.895 | 1.831 / 1.880 | 1.8 / 0.1 | 0.579 / 0.567 | 1.060 / 1.065 | 26,704.0 / 26,704.0 → 26,704.0 / 26,704.0 | — |
| sort_top100 / prepare | 1.996 / 2.050 | 1.955 / 2.010 | -1.0 / -1.6 | 0.393 / 0.392 | 0.769 / 0.788 | 4,352.0 / 4,352.0 → 4,352.0 / 4,352.0 | — |
| sort_top100 / execute | 2.258 / 2.268 | 2.268 / 2.219 | -0.2 / -1.5 | 0.862 / 0.875 | 1.955 / 1.940 | 23,384.0 / 23,384.0 → 23,384.0 / 23,384.0 | — |
| join / prepare | 3.701 / 3.703 | 3.664 / 3.655 | -0.1 / -1.1 | 0.578 / 0.583 | 2.117 / 2.129 | 12,880.0 / 12,880.0 → 12,880.0 / 12,880.0 | — |
| join / execute | 3.807 / 3.734 | 3.758 / 3.764 | -1.3 / -2.3 | 0.244 / 0.247 | 0.917 / 0.932 | 131,056.0 / 131,056.0 → 131,056.0 / 131,056.0 | — |
| left_join / prepare | 2.722 / 2.676 | 2.689 / 2.729 | -1.6 / 0.5 | 0.453 / 0.454 | 1.218 / 1.239 | 7,472.0 / 7,472.0 → 7,472.0 / 7,472.0 | — |
| left_join / execute | 3.389 / 3.190 | 3.096 / 3.119 | -6.5 / -3.2 | 0.030 / 0.030 | 0.094 / 0.094 | 17,776.0 / 17,776.0 → 17,776.0 / 17,776.0 | — |
| full_join / prepare | 2.165 / 2.227 | 2.148 / 2.188 | -0.4 / -2.6 | 0.549 / 0.547 | 1.180 / 1.197 | 7,448.0 / 7,448.0 → 7,448.0 / 7,448.0 | — |
| full_join / execute | 1.203 / 1.237 | 1.145 / 1.166 | -4.5 / -7.0 | 1.680 / 1.650 | 1.924 / 1.923 | 1,941,616.0 / 1,941,616.0 → 1,941,616.0 / 1,941,616.0 | — |
| distinct_collation / prepare | 2.038 / 2.053 | 2.041 / 2.073 | 0.3 / -0.5 | 0.329 / 0.330 | 0.672 / 0.683 | 3,960.0 / 3,960.0 → 3,960.0 / 3,960.0 | — |
| distinct_collation / execute | 1.015 / 0.916 | 0.932 / 0.924 | -9.8 / -0.2 | 2.421 / 2.412 | 2.257 / 2.228 | 187,352.0 / 187,352.0 → 187,352.0 / 187,352.0 | — |
| covering_range / prepare | 2.212 / 2.260 | 2.210 / 2.233 | -0.3 / -0.1 | 0.515 / 0.522 | 1.139 / 1.165 | 5,392.0 / 5,392.0 → 5,392.0 / 5,392.0 | — |
| covering_range / execute | 2.574 / 2.749 | 2.418 / 2.472 | -6.5 / -10.1 | 0.020 / 0.019 | 0.047 / 0.048 | 5,832.0 / 5,832.0 → 5,832.0 / 5,832.0 | — |
| expression_index / prepare | 2.231 / 2.296 | 2.220 / 2.231 | -1.6 / -0.8 | 0.315 / 0.319 | 0.700 / 0.712 | 3,856.0 / 3,856.0 → 3,856.0 / 3,856.0 | — |
| expression_index / execute | 2.394 / 2.497 | 2.259 / 2.249 | -5.8 / -9.1 | 0.058 / 0.058 | 0.130 / 0.130 | 9,704.0 / 9,704.0 → 9,704.0 / 9,704.0 | — |
| partial_index / prepare | 2.360 / 2.430 | 2.372 / 2.402 | 1.5 / -1.5 | 0.380 / 0.378 | 0.901 / 0.908 | 4,568.0 / 4,568.0 → 4,568.0 / 4,568.0 | — |
| partial_index / execute | 2.462 / 2.253 | 2.404 / 2.560 | -1.7 / 5.3 | 0.200 / 0.199 | 0.480 / 0.509 | 4,336.0 / 4,336.0 → 4,336.0 / 4,336.0 | — |
| or_in / prepare | 2.065 / 2.020 | 1.995 / 2.059 | -3.0 / 2.6 | 0.608 / 0.608 | 1.213 / 1.252 | 7,776.0 / 7,776.0 → 7,776.0 / 7,776.0 | — |
| or_in / execute | 2.690 / 2.721 | 2.610 / 2.573 | -3.6 / -7.1 | 0.125 / 0.125 | 0.325 / 0.322 | 29,104.0 / 29,104.0 → 29,104.0 / 29,104.0 | — |
| correlated_subquery / prepare | 2.710 / 2.763 | 2.760 / 2.765 | 1.4 / 0.2 | 0.552 / 0.556 | 1.523 / 1.539 | 9,512.0 / 9,512.0 → 9,512.0 / 9,512.0 | — |
| correlated_subquery / execute | 2.392 / 2.334 | 2.241 / 2.332 | -3.8 / -1.3 | 0.470 / 0.458 | 1.053 / 1.068 | 236,816.0 / 236,816.0 → 236,816.0 / 236,816.0 | — |
| derived_table / prepare | 2.590 / 2.607 | 2.587 / 2.560 | 1.2 / -1.9 | 0.733 / 0.724 | 1.897 / 1.854 | 11,640.0 / 11,640.0 → 11,640.0 / 11,640.0 | — |
| derived_table / execute | 2.713 / 2.663 | 3.083 / 2.555 | 14.6 / -1.6 | 0.401 / 0.409 | 1.235 / 1.046 | 34,992.0 / 34,992.0 → 34,992.0 / 34,992.0 | — |
| union_all / prepare | 2.883 / 2.849 | 2.827 / 2.817 | -3.9 / -3.2 | 0.406 / 0.409 | 1.148 / 1.152 | 8,248.0 / 8,248.0 → 8,248.0 / 8,248.0 | — |
| union_all / execute | 3.633 / 3.788 | 3.508 / 3.492 | -3.8 / -7.8 | 0.024 / 0.025 | 0.086 / 0.087 | 8,616.0 / 8,616.0 → 8,616.0 / 8,616.0 | — |
| intersect / prepare | 2.321 / 2.333 | 2.340 / 2.402 | 1.3 / 3.0 | 0.635 / 0.632 | 1.485 / 1.519 | 11,072.0 / 11,072.0 → 11,072.0 / 11,072.0 | — |
| intersect / execute | 0.487 / 0.499 | 0.483 / 0.478 | -0.2 / -4.0 | 0.294 / 0.294 | 0.142 / 0.140 | 23,040.0 / 23,040.0 → 23,040.0 / 23,040.0 | — |
| cte_materialized / prepare | 2.006 / 2.047 | 2.043 / 2.151 | 1.7 / 5.0 | 1.209 / 1.214 | 2.470 / 2.611 | 18,728.0 / 18,728.0 → 18,728.0 / 18,728.0 | — |
| cte_materialized / execute | 1.907 / 1.928 | 1.895 / 2.233 | 0.4 / 13.4 | 0.593 / 0.594 | 1.124 / 1.325 | 69,552.0 / 69,552.0 → 69,552.0 / 69,552.0 | <2× |
| recursive_cte / prepare | 2.638 / 2.666 | 2.606 / 2.674 | -0.4 / 0.2 | 0.620 / 0.612 | 1.617 / 1.635 | 14,040.0 / 14,040.0 → 14,040.0 / 14,040.0 | — |
| recursive_cte / execute | 1.341 / 0.844 | 1.307 / 1.331 | -1.7 / -2.5 | 0.225 / 0.220 | 0.293 / 0.293 | 69,696.0 / 69,696.0 → 69,696.0 / 69,696.0 | — |
| window_rank / prepare | 1.299 / 1.329 | 1.290 / 1.324 | 3.5 / 0.1 | 0.951 / 0.912 | 1.226 / 1.208 | 6,720.0 / 6,720.0 → 6,720.0 / 6,720.0 | — |
| window_rank / execute | 1.389 / 1.477 | 1.345 / 1.357 | -4.0 / -10.0 | 2.220 / 2.231 | 2.985 / 3.028 | 1,262,808.0 / 1,262,808.0 → 1,262,808.0 / 1,262,808.0 | — |
| window_frame / prepare | 1.414 / 1.422 | 1.413 / 1.409 | -1.1 / -1.0 | 0.811 / 0.817 | 1.146 / 1.151 | 7,312.0 / 7,312.0 → 7,312.0 / 7,312.0 | — |
| window_frame / execute | 1.101 / 1.181 | 1.067 / 1.027 | -3.1 / -16.4 | 0.127 / 0.128 | 0.136 / 0.131 | 54,808.0 / 54,808.0 → 54,808.0 / 54,808.0 | — |

### builtins

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| core_text / prepare | 1.983 / 2.036 | 2.098 / 1.960 | 4.6 / -1.9 | 0.474 / 0.483 | 0.994 / 0.948 | 6,280.0 / 6,280.0 → 6,280.0 / 6,280.0 | — |
| core_text / execute | 1.513 / 1.469 | 1.607 / 1.544 | 7.9 / 1.4 | 3.234 / 3.180 | 5.198 / 4.909 | 196,608.0 / 196,608.0 → 196,608.0 / 196,608.0 | <1.6× |
| core_numeric / prepare | 2.048 / 1.994 | 2.056 / 1.984 | 0.4 / 0.8 | 0.497 / 0.504 | 1.022 / 1.001 | 6,264.0 / 6,264.0 → 6,264.0 / 6,264.0 | — |
| core_numeric / execute | 1.276 / 1.273 | 1.249 / 1.233 | -1.4 / -3.2 | 3.428 / 3.409 | 4.280 / 4.203 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| concat / prepare | 1.868 / 1.815 | 1.846 / 1.797 | 0.9 / 1.6 | 0.318 / 0.325 | 0.588 / 0.585 | 3,704.0 / 3,704.0 → 3,704.0 / 3,704.0 | — |
| concat / execute | 1.615 / 1.490 | 1.567 / 1.617 | -0.7 / 2.4 | 2.043 / 2.004 | 3.202 / 3.241 | 212,992.0 / 212,992.0 → 212,992.0 / 212,992.0 | — |
| unicode / prepare | 2.047 / 2.067 | 2.055 / 1.995 | -1.0 / -1.1 | 0.452 / 0.462 | 0.929 / 0.922 | 6,552.0 / 6,552.0 → 6,552.0 / 6,552.0 | — |
| unicode / execute | 1.813 / 1.822 | 1.781 / 1.823 | -0.5 / 0.4 | 2.632 / 2.586 | 4.688 / 4.713 | 328,096.0 / 328,096.0 → 328,096.0 / 328,096.0 | — |
| format_integer / prepare | 1.887 / 1.867 | 1.888 / 1.855 | 0.9 / 2.4 | 0.298 / 0.306 | 0.564 / 0.567 | 3,592.0 / 3,592.0 → 3,592.0 / 3,592.0 | — |
| format_integer / execute | 2.042 / 2.012 | 2.029 / 2.017 | -0.9 / 0.2 | 2.235 / 2.267 | 4.536 / 4.571 | 163,840.0 / 163,840.0 → 163,840.0 / 163,840.0 | — |
| format_real / prepare | 1.783 / 1.753 | 1.781 / 1.745 | 0.1 / 1.2 | 0.353 / 0.359 | 0.628 / 0.626 | 3,880.0 / 3,880.0 → 3,880.0 / 3,880.0 | — |
| format_real / execute | 2.173 / 2.206 | 2.171 / 2.170 | -0.2 / -2.0 | 2.535 / 2.581 | 5.504 / 5.602 | 110,024.0 / 110,024.0 → 110,024.0 / 110,024.0 | — |
| date_parse / prepare | 1.716 / 1.709 | 1.739 / 1.673 | 2.3 / -0.3 | 0.462 / 0.467 | 0.803 / 0.780 | 5,776.0 / 5,776.0 → 5,776.0 / 5,776.0 | — |
| date_parse / execute | 1.856 / 1.950 | 1.865 / 1.880 | -0.3 / -3.4 | 4.382 / 4.402 | 8.171 / 8.274 | 393,216.0 / 393,216.0 → 393,216.0 / 393,216.0 | — |
| date_format / prepare | 1.679 / 1.670 | 1.708 / 1.664 | 1.4 / 1.1 | 0.365 / 0.373 | 0.624 / 0.620 | 4,536.0 / 4,536.0 → 4,536.0 / 4,536.0 | — |
| date_format / execute | 1.240 / 1.206 | 1.218 / 1.222 | -3.1 / -0.8 | 7.986 / 8.075 | 9.731 / 9.869 | 390,480.0 / 390,480.0 → 390,480.0 / 390,480.0 | — |
| date_diff / prepare | 1.739 / 1.711 | 1.746 / 1.702 | 0.2 / 1.4 | 0.390 / 0.398 | 0.681 / 0.676 | 5,200.0 / 5,200.0 → 5,200.0 / 5,200.0 | — |
| date_diff / execute | 1.880 / 2.015 | 1.895 / 1.909 | -0.9 / -6.5 | 1.314 / 1.308 | 2.489 / 2.496 | 632.0 / 632.0 → 632.0 / 632.0 | — |
| json_text_extract / prepare | 1.797 / 1.785 | 1.827 / 1.780 | 0.9 / 2.1 | 0.363 / 0.371 | 0.664 / 0.660 | 3,992.0 / 3,992.0 → 3,992.0 / 3,992.0 | — |
| json_text_extract / execute | 2.273 / 2.250 | 2.241 / 2.279 | -1.8 / -1.4 | 4.847 / 4.842 | 10.862 / 11.032 | 467,440.0 / 467,440.0 → 467,440.0 / 467,440.0 | — |
| jsonb_extract / prepare | 1.841 / 1.808 | 1.856 / 1.829 | 1.5 / 1.6 | 0.356 / 0.359 | 0.660 / 0.657 | 4,016.0 / 4,016.0 → 4,016.0 / 4,016.0 | — |
| jsonb_extract / execute | 2.315 / 2.422 | 2.126 / 2.180 | -8.3 / -11.8 | 2.683 / 2.683 | 5.705 / 5.848 | 278,528.0 / 278,528.0 → 278,528.0 / 278,528.0 | — |
| json_operators / prepare | 1.623 / 1.580 | 1.642 / 1.605 | 1.6 / 2.5 | 0.321 / 0.328 | 0.527 / 0.526 | 3,944.0 / 3,944.0 → 3,944.0 / 3,944.0 | — |
| json_operators / execute | 2.183 / 2.183 | 2.215 / 2.223 | 1.3 / -1.0 | 5.690 / 5.705 | 12.604 / 12.682 | 1,171,952.0 / 1,171,952.0 → 1,171,952.0 / 1,171,952.0 | — |
| json_construct / prepare | 1.856 / 1.840 | 1.860 / 1.837 | 0.1 / 1.6 | 0.392 / 0.402 | 0.730 / 0.739 | 5,024.0 / 5,024.0 → 5,024.0 / 5,024.0 | — |
| json_construct / execute | 2.041 / 2.051 | 2.168 / 2.046 | 6.5 / -3.7 | 2.456 / 2.448 | 5.325 / 5.010 | 819,200.0 / 819,200.0 → 819,200.0 / 819,200.0 | — |
| jsonb_construct / prepare | 1.820 / 1.773 | 1.814 / 1.732 | 0.0 / 1.0 | 0.397 / 0.414 | 0.720 / 0.718 | 4,384.0 / 4,384.0 → 4,384.0 / 4,384.0 | — |
| jsonb_construct / execute | 1.498 / 1.559 | 1.520 / 1.555 | 4.5 / -1.3 | 4.247 / 4.143 | 6.456 / 6.442 | 819,200.0 / 819,200.0 → 819,200.0 / 819,200.0 | — |
| json_validate / prepare | 1.954 / 1.896 | 1.945 / 1.856 | 1.2 / 0.2 | 0.392 / 0.403 | 0.762 / 0.748 | 4,376.0 / 4,376.0 → 4,376.0 / 4,376.0 | — |
| json_validate / execute | 1.894 / 1.912 | 1.955 / 1.954 | 2.8 / 1.3 | 5.709 / 5.615 | 11.160 / 10.970 | 664,048.0 / 664,048.0 → 664,048.0 / 664,048.0 | — |
| json5 / prepare | 1.751 / 1.750 | 1.767 / 1.710 | 0.7 / -0.2 | 0.370 / 0.380 | 0.653 / 0.650 | 4,880.0 / 4,880.0 → 4,880.0 / 4,880.0 | — |
| json5 / execute | 1.723 / 1.815 | 1.710 / 1.745 | -0.0 / -5.8 | 1.463 / 1.440 | 2.502 / 2.514 | 592.0 / 592.0 → 592.0 / 592.0 | — |
| json_mutate / prepare | 1.964 / 1.911 | 1.952 / 1.893 | -0.0 / 1.0 | 0.400 / 0.412 | 0.780 / 0.780 | 4,688.0 / 4,688.0 → 4,688.0 / 4,688.0 | — |
| json_mutate / execute | 2.302 / 2.305 | 2.340 / 2.312 | 2.0 / -0.9 | 9.380 / 9.367 | 21.951 / 21.655 | 2,007,536.0 / 2,007,536.0 → 2,007,536.0 / 2,007,536.0 | — |
| jsonb_mutate / prepare | 1.930 / 1.892 | 1.928 / 1.857 | -0.6 / -0.9 | 0.407 / 0.416 | 0.784 / 0.772 | 4,760.0 / 4,760.0 → 4,760.0 / 4,760.0 | — |
| jsonb_mutate / execute | 2.177 / 2.323 | 2.239 / 2.208 | 1.1 / -6.0 | 4.702 / 4.705 | 10.527 / 10.389 | 1,064,960.0 / 1,064,960.0 → 1,064,960.0 / 1,064,960.0 | — |
| json_patch / prepare | 1.871 / 1.828 | 1.936 / 1.857 | 3.4 / 2.2 | 0.266 / 0.273 | 0.515 / 0.507 | 3,496.0 / 3,496.0 → 3,496.0 / 3,496.0 | — |
| json_patch / execute | 2.435 / 2.444 | 2.500 / 2.417 | 2.8 / -0.8 | 5.711 / 5.721 | 14.279 / 13.825 | 1,270,520.0 / 1,270,520.0 → 1,270,520.0 / 1,270,520.0 | — |
| json_insert_array / prepare | 1.854 / 1.818 | 1.824 / 1.787 | -1.0 / 0.3 | 0.405 / 0.412 | 0.739 / 0.736 | 4,616.0 / 4,616.0 → 4,616.0 / 4,616.0 | — |
| json_insert_array / execute | 2.168 / 2.211 | 2.181 / 2.218 | 0.4 / -0.8 | 8.578 / 8.620 | 18.705 / 19.115 | 1,789,640.0 / 1,789,640.0 → 1,789,640.0 / 1,789,640.0 | — |
| json_pretty / prepare | 2.603 / 2.615 | 2.610 / 2.467 | -0.2 / -2.4 | 0.312 / 0.326 | 0.816 / 0.804 | 4,784.0 / 4,784.0 → 4,784.0 / 4,784.0 | — |
| json_pretty / execute | 2.484 / 2.490 | 2.511 / 2.491 | -0.4 / -0.5 | 0.646 / 0.650 | 1.621 / 1.619 | 121,416.0 / 121,416.0 → 121,416.0 / 121,416.0 | — |
| json_aggregate / prepare | 2.185 / 2.216 | 2.296 / 2.187 | 2.4 / -0.7 | 0.655 / 0.672 | 1.505 / 1.469 | 7,624.0 / 7,624.0 → 7,624.0 / 7,624.0 | — |
| json_aggregate / execute | 1.773 / 1.715 | 1.761 / 1.903 | -1.5 / 10.3 | 6.701 / 6.809 | 11.799 / 12.956 | 2,029,584.0 / 2,029,584.0 → 2,029,584.0 / 2,029,584.0 | — |
| jsonb_aggregate / prepare | 2.359 / 2.320 | 2.361 / 2.297 | -0.4 / 0.8 | 0.627 / 0.642 | 1.480 / 1.475 | 7,656.0 / 7,656.0 → 7,656.0 / 7,656.0 | — |
| jsonb_aggregate / execute | 1.900 / 1.818 | 1.879 / 1.896 | -1.5 / 1.3 | 6.951 / 6.963 | 13.064 / 13.199 | 2,078,720.0 / 2,078,720.0 → 2,078,720.0 / 2,078,720.0 | — |
| json_window / prepare | 1.372 / 1.396 | 1.419 / 1.371 | 2.0 / 0.1 | 0.794 / 0.806 | 1.127 / 1.106 | 6,496.0 / 6,496.0 → 6,496.0 / 6,496.0 | — |
| json_window / execute | 1.397 / 1.404 | 1.344 / 1.376 | -4.4 / 0.1 | 0.203 / 0.207 | 0.273 / 0.285 | 67,880.0 / 67,880.0 → 67,880.0 / 67,880.0 | — |
| json_each / prepare | 4.244 / 4.249 | 4.264 / 4.184 | 0.0 / 0.2 | 0.559 / 0.571 | 2.386 / 2.390 | 13,296.0 / 13,296.0 → 13,296.0 / 13,296.0 | — |
| json_each / execute | 3.433 / 3.398 | 3.498 / 3.453 | 0.7 / 0.6 | 0.211 / 0.211 | 0.739 / 0.729 | 55,672.0 / 55,672.0 → 55,672.0 / 55,672.0 | — |
| json_tree / prepare | 4.200 / 4.122 | 4.151 / 4.091 | -0.8 / 0.3 | 0.544 / 0.558 | 2.257 / 2.283 | 12,832.0 / 12,832.0 → 12,832.0 / 12,832.0 | — |
| json_tree / execute | 1.948 / 1.878 | 1.914 / 1.960 | -1.2 / 6.8 | 0.285 / 0.292 | 0.546 / 0.572 | 71,256.0 / 71,256.0 → 71,256.0 / 71,256.0 | — |
| jsonb_each / prepare | 3.451 / 3.416 | 3.443 / 3.421 | -0.3 / 1.3 | 0.292 / 0.299 | 1.004 / 1.022 | 6,520.0 / 6,520.0 → 6,520.0 / 6,520.0 | — |
| jsonb_each / execute | 3.718 / 3.718 | 3.763 / 3.675 | -1.4 / 1.4 | 0.004 / 0.004 | 0.014 / 0.015 | 3,752.0 / 3,752.0 → 3,752.0 / 3,752.0 | — |
| jsonb_tree / prepare | 3.482 / 3.417 | 3.424 / 3.416 | -1.1 / 2.0 | 0.291 / 0.298 | 0.996 / 1.019 | 6,520.0 / 6,520.0 → 6,520.0 / 6,520.0 | — |
| jsonb_tree / execute | 2.825 / 2.576 | 2.723 / 2.708 | -0.6 / 3.5 | 0.006 / 0.006 | 0.018 / 0.018 | 4,096.0 / 4,096.0 → 4,096.0 / 4,096.0 | — |
| pragma_tables / prepare | 2.364 / 2.309 | 2.325 / 2.314 | -1.0 / 0.6 | 0.433 / 0.438 | 1.007 / 1.014 | 6,032.0 / 6,032.0 → 6,032.0 / 6,032.0 | — |
| pragma_tables / execute | 1.517 / 1.500 | 1.491 / 1.573 | -1.1 / 1.9 | 0.017 / 0.017 | 0.026 / 0.027 | 6,576.0 / 6,576.0 → 6,576.0 / 6,576.0 | — |
| pragma_indexes / prepare | 2.996 / 2.971 | 2.965 / 2.884 | -1.9 / -0.9 | 0.447 / 0.457 | 1.325 / 1.319 | 7,576.0 / 7,576.0 → 7,576.0 / 7,576.0 | — |
| pragma_indexes / execute | 1.692 / 1.558 | 1.691 / 1.671 | -4.1 / 7.8 | 0.017 / 0.017 | 0.028 / 0.029 | 7,680.0 / 7,680.0 → 7,680.0 / 7,680.0 | — |

### api

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| scalar_callback | 2.417 / 2.396 | 2.493 / 2.433 | 2.0 / 0.5 | 0.599 / 0.605 | 1.493 / 1.472 | 0.2 / 0.2 → 0.2 / 0.2 | — |
| aggregate_callback | 2.460 / 2.460 | 2.440 / 2.428 | -1.2 / -1.0 | 1.728 / 1.745 | 4.216 / 4.235 | 3,819.0 / 3,819.0 → 3,819.0 / 3,819.0 | — |
| window_callback | 1.263 / 1.254 | 1.214 / 1.206 | -2.5 / -2.3 | 5.515 / 5.503 | 6.695 / 6.639 | 691,094.8 / 691,094.8 → 691,094.8 / 691,094.8 | — |
| custom_collation_sort | 2.193 / 2.176 | 2.162 / 2.145 | -0.6 / 0.2 | 6.205 / 6.236 | 13.413 / 13.378 | 39,421.9 / 39,421.9 → 39,421.9 / 39,421.9 | — |
| bind_and_columns | 1.676 / 1.669 | 1.672 / 1.659 | -0.7 / -2.5 | 1.090 / 1.105 | 1.824 / 1.834 | 64.1 / 64.1 → 64.1 / 64.1 | — |
| column_metadata | 0.486 / 0.496 | 0.481 / 0.478 | -0.0 / -3.5 | 0.667 / 0.662 | 0.321 / 0.316 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| trace_scan | 1.422 / 1.415 | 1.481 / 1.442 | 3.0 / 0.3 | 0.873 / 0.878 | 1.293 / 1.266 | 49.6 / 49.6 → 49.6 / 49.6 | — |
| progress_scan | 1.262 / 1.244 | 1.254 / 1.261 | -0.9 / -1.1 | 0.855 / 0.855 | 1.073 / 1.078 | 145.6 / 145.6 → 145.6 / 145.6 | — |
| client_data | 1.977 / 1.971 | 2.024 / 2.015 | 2.4 / 1.0 | 0.332 / 0.332 | 0.672 / 0.669 | 0.0 / 0.0 → 0.0 / 0.0 | <2× |
| format_helper | 2.021 / 2.078 | 2.066 / 2.144 | 0.6 / 4.9 | 0.652 / 0.664 | 1.347 / 1.424 | 216.0 / 216.0 → 216.0 / 216.0 | — |
| custom_collation_distinct | 1.888 / 1.862 | 1.874 / 1.843 | 0.6 / -0.1 | 1.356 / 1.366 | 2.540 / 2.518 | 139,420.0 / 139,420.0 → 139,420.0 / 139,420.0 | — |
| scalar_callback_scan | 2.578 / 2.511 | 2.902 / 2.529 | 12.0 / 0.4 | 3.770 / 3.842 | 10.941 / 9.715 | 21.7 / 21.7 → 21.7 / 21.7 | — |
| multiple_window_callbacks | 1.160 / 1.139 | 1.077 / 1.083 | -6.7 / -3.2 | 11.653 / 11.865 | 12.555 / 12.855 | 1,249,918.8 / 1,249,918.8 → 1,249,918.8 / 1,249,918.8 | — |
| custom_collation_partitions | 1.530 / 1.529 | 1.537 / 1.495 | -1.8 / -0.5 | 3.706 / 3.812 | 5.696 / 5.699 | 1,223,733.6 / 1,223,733.6 → 1,223,733.6 / 1,223,733.6 | — |

### extensions

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| rtree / range / memory / one batch transaction | 1.784 / 1.824 | 1.780 / 1.755 | -1.6 / -1.4 | 3.001 / 3.041 | 5.343 / 5.338 | 3,730.7 / 3,730.7 → 3,730.7 / 3,730.7 | — |
| rtree / point / memory / one batch transaction | 2.096 / 2.164 | 2.078 / 2.078 | -2.4 / -3.4 | 6.603 / 6.698 | 13.725 / 13.916 | 2,864.2 / 2,864.2 → 2,864.2 / 2,864.2 | — |
| rtree / update / memory / one batch transaction | 0.776 / 0.787 | 0.807 / 0.738 | 4.7 / -5.4 | 0.743 / 0.749 | 0.599 / 0.552 | 3,046.2 / 3,046.2 → 3,046.2 / 3,046.2 | — |
| rtree / update-changing / memory / one batch transaction | 1.903 / 1.889 | 1.825 / 1.788 | -3.9 / -5.0 | 0.750 / 0.758 | 1.370 / 1.354 | 3,858.9 / 3,858.9 → 3,858.9 / 3,858.9 | — |
| rtree / insert / memory / one batch transaction | 1.979 / 1.889 | 1.999 / 1.915 | 1.7 / -4.0 | 0.441 / 0.437 | 0.882 / 0.837 | 1,630.7 / 1,630.7 → 1,630.7 / 1,630.7 | — |
| rtree / delete / memory / one batch transaction | 2.178 / 2.184 | 2.176 / 2.124 | -0.7 / -1.6 | 0.572 / 0.575 | 1.244 / 1.221 | 3,443.8 / 3,443.8 → 3,443.8 / 3,443.8 | — |
| rtree / wal-update-batch / WAL/NORMAL / one batch transaction | 1.943 / 2.020 | 1.903 / 1.829 | -2.2 / -8.3 | 0.776 / 0.785 | 1.476 / 1.436 | 3,859.9 / 3,859.9 → 3,859.9 / 3,859.9 | — |
| rtree / wal-update-commits / WAL/NORMAL / one commit per operation | 2.568 / 2.577 | 2.565 / 2.408 | -0.2 / -1.6 | 0.736 / 0.774 | 1.888 / 1.863 | 5,353.9 / 5,353.9 → 5,353.9 / 5,353.9 | — |
| rtree / wal-update-batch / WAL/FULL / one batch transaction | 1.700 / 1.752 | 1.729 / 1.650 | -2.6 / -5.7 | 1.051 / 1.044 | 1.817 / 1.723 | 3,859.9 / 3,859.9 → 3,859.9 / 3,859.9 | — |
| rtree / wal-update-commits / WAL/FULL / one commit per operation | 1.282 / 1.249 | 1.235 / 1.234 | 2.0 / 0.4 | 10.144 / 9.778 | 12.529 / 12.068 | 5,353.9 / 5,353.9 → 5,353.9 / 5,353.9 | — |
| fts4 / term / memory / one batch transaction | 1.842 / 1.836 | 1.783 / 1.789 | -3.1 / -2.5 | 6.986 / 6.968 | 12.454 / 12.464 | 5,998.4 / 5,998.4 → 5,998.4 / 5,998.4 | — |
| fts4 / phrase / memory / one batch transaction | 1.304 / 1.291 | 1.293 / 1.287 | -0.8 / -0.5 | 19.327 / 19.195 | 24.995 / 24.695 | 62,255.5 / 62,255.5 → 62,255.5 / 62,255.5 | — |
| fts4 / prefix / memory / one batch transaction | 3.000 / 2.954 | 2.913 / 2.923 | -2.3 / -1.2 | 7.264 / 7.231 | 21.163 / 21.140 | 80,273.2 / 80,273.2 → 80,273.2 / 80,273.2 | — |
| fts4 / update / memory / one batch transaction | 1.394 / 1.426 | 1.400 / 1.355 | -1.7 / -3.3 | 1.824 / 1.860 | 2.554 / 2.520 | 9,925.2 / 9,925.2 → 9,925.2 / 9,925.2 | — |
| fts4 / prefix-indexed / memory / one batch transaction | 1.821 / 1.832 | 1.802 / 1.796 | -2.8 / -2.1 | 6.996 / 7.036 | 12.606 / 12.638 | 6,112.9 / 6,112.9 → 6,112.9 / 6,112.9 | — |
| fts4 / update-changing / memory / one batch transaction | 1.215 / 1.206 | 1.175 / 1.182 | -2.3 / -3.5 | 2.184 / 2.148 | 2.565 / 2.538 | 9,883.1 / 9,883.1 → 9,883.1 / 9,883.1 | — |
| fts4 / insert / memory / one batch transaction | 4.472 / 4.567 | 4.486 / 4.353 | 0.9 / -2.1 | 0.302 / 0.305 | 1.355 / 1.328 | 4,472.3 / 4,472.3 → 4,472.3 / 4,472.3 | — |
| fts4 / delete / memory / one batch transaction | 4.283 / 4.028 | 4.071 / 4.027 | -0.2 / -2.2 | 0.467 / 0.462 | 1.902 / 1.859 | 6,811.2 / 6,811.2 → 6,811.2 / 6,811.2 | — |
| fts4 / rowid-point / memory / one batch transaction | 5.831 / 5.706 | 5.423 / 5.612 | -3.2 / -2.2 | 2.954 / 2.859 | 16.020 / 16.046 | 3,536.2 / 3,536.2 → 3,536.2 / 3,536.2 | — |
| fts4 / snippet / memory / one batch transaction | 3.035 / 2.986 | 2.857 / 2.831 | -4.9 / -4.9 | 5.905 / 5.870 | 16.869 / 16.621 | 1,001,844.2 / 1,001,844.2 → 1,001,844.2 / 1,001,844.2 | — |
| fts4 / wal-update-batch / WAL/NORMAL / one batch transaction | 1.215 / 1.202 | 1.149 / 1.208 | -2.9 / -2.9 | 2.299 / 2.195 | 2.643 / 2.652 | 9,884.1 / 9,884.1 → 9,884.1 / 9,884.1 | — |
| fts4 / wal-update-commits / WAL/NORMAL / one commit per operation | 3.359 / 3.488 | 3.330 / 3.406 | 0.2 / 3.4 | 1.496 / 1.486 | 4.980 / 5.063 | 59,155.7 / 59,155.7 → 59,155.7 / 59,155.7 | — |
| fts4 / wal-update-batch / WAL/FULL / one batch transaction | 1.192 / 1.168 | 1.143 / 1.145 | -0.7 / -2.3 | 2.645 / 2.589 | 3.024 / 2.964 | 9,884.1 / 9,884.1 → 9,884.1 / 9,884.1 | — |
| fts4 / wal-update-commits / WAL/FULL / one commit per operation | 1.395 / 1.409 | 1.398 / 1.377 | 0.3 / 0.5 | 10.712 / 10.918 | 14.975 / 15.038 | 59,155.7 / 59,155.7 → 59,155.7 / 59,155.7 | — |
| fts5 / term / memory / one batch transaction | 2.093 / 2.108 | 2.068 / 2.079 | -2.1 / -1.6 | 6.708 / 6.706 | 13.870 / 13.940 | 8,644.1 / 8,644.1 → 8,644.1 / 8,644.1 | — |
| fts5 / phrase / memory / one batch transaction | 1.850 / 1.839 | 1.807 / 1.801 | -3.0 / -1.6 | 13.557 / 13.567 | 24.504 / 24.432 | 60,196.1 / 60,196.1 → 60,196.1 / 60,196.1 | — |
| fts5 / prefix / memory / one batch transaction | 2.084 / 2.148 | 2.071 / 2.102 | -1.1 / -2.2 | 10.345 / 10.352 | 21.425 / 21.763 | 80,020.1 / 80,020.1 → 80,020.1 / 80,020.1 | — |
| fts5 / update / memory / one batch transaction | 1.333 / 1.326 | 1.303 / 1.317 | -0.2 / -1.1 | 1.918 / 1.887 | 2.500 / 2.484 | 9,575.4 / 9,575.4 → 9,575.4 / 9,575.4 | — |
| fts5 / prefix-indexed / memory / one batch transaction | 2.269 / 2.297 | 2.271 / 2.261 | -2.2 / -1.7 | 6.674 / 6.702 | 15.156 / 15.154 | 9,228.1 / 9,228.1 → 9,228.1 / 9,228.1 | — |
| fts5 / update-changing / memory / one batch transaction | 1.306 / 1.290 | 1.270 / 1.253 | -1.5 / -2.7 | 1.981 / 1.980 | 2.515 / 2.481 | 9,533.2 / 9,533.2 → 9,533.2 / 9,533.2 | — |
| fts5 / insert / memory / one batch transaction | 7.249 / 7.404 | 6.965 / 7.332 | -0.0 / -0.4 | 0.196 / 0.185 | 1.367 / 1.355 | 4,554.9 / 4,554.9 → 4,554.9 / 4,554.9 | — |
| fts5 / delete / memory / one batch transaction | 6.321 / 6.174 | 6.190 / 6.182 | -1.3 / -2.5 | 0.296 / 0.295 | 1.832 / 1.826 | 6,744.3 / 6,744.3 → 6,744.3 / 6,744.3 | — |
| fts5 / rowid-point / memory / one batch transaction | 4.598 / 4.447 | 4.274 / 4.324 | -6.8 / -2.2 | 3.721 / 3.714 | 15.902 / 16.060 | 3,472.2 / 3,472.2 → 3,472.2 / 3,472.2 | — |
| fts5 / rank-top10 / memory / one batch transaction | 1.893 / 1.837 | 1.819 / 1.820 | -2.9 / -1.4 | 9.291 / 9.196 | 16.898 / 16.740 | 282,693.4 / 282,693.4 → 282,693.4 / 282,693.4 | — |
| fts5 / snippet / memory / one batch transaction | 1.817 / 1.819 | 1.778 / 1.754 | -2.4 / -4.4 | 10.841 / 10.793 | 19.269 / 18.927 | 1,419,895.7 / 1,419,895.7 → 1,419,895.7 / 1,419,895.7 | — |
| fts5 / wal-update-batch / WAL/NORMAL / one batch transaction | 1.270 / 1.284 | 1.228 / 1.247 | -2.7 / -3.0 | 2.112 / 2.094 | 2.593 / 2.612 | 9,534.2 / 9,534.2 → 9,534.2 / 9,534.2 | — |
| fts5 / wal-update-commits / WAL/NORMAL / one commit per operation | 2.583 / 2.686 | 2.525 / 2.653 | -2.4 / 0.8 | 1.615 / 1.584 | 4.078 / 4.201 | 36,085.1 / 36,085.1 → 36,085.1 / 36,085.1 | — |
| fts5 / wal-update-batch / WAL/FULL / one batch transaction | 1.212 / 1.556 | 1.213 / 1.233 | -2.9 / -22.4 | 2.381 / 2.377 | 2.888 / 2.931 | 9,534.2 / 9,534.2 → 9,534.2 / 9,534.2 | — |
| fts5 / wal-update-commits / WAL/FULL / one commit per operation | 1.274 / 1.419 | 1.267 / 1.300 | -1.4 / -10.5 | 11.103 / 11.049 | 14.063 / 14.363 | 36,085.1 / 36,085.1 → 36,085.1 / 36,085.1 | — |

### fts-maintenance

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| delete-batch / memory | 2.285 / 2.238 | 2.298 / 2.074 | 1.0 / -1.8 | 0.909 / 1.001 | 2.089 / 2.076 | 4,860.0 / 4,860.0 → 4,860.0 / 4,860.0 | — |
| update-batch / memory | 5.973 / 5.668 | 5.740 / 5.883 | 1.3 / 7.3 | 1.479 / 1.459 | 8.490 / 8.580 | 13,126.9 / 13,126.9 → 13,126.9 / 13,126.9 | — |
| insert-commits / memory | 1.693 / 1.714 | 2.383 / 2.238 | 38.0 / 28.5 | 1.529 / 1.562 | 3.643 / 3.496 | 44,249.9 / 44,249.9 → 44,249.9 / 44,249.9 | <2× |
| update-commits / memory | 2.604 / 2.787 | 2.312 / 2.753 | -12.6 / -1.5 | 1.780 / 1.789 | 4.115 / 4.925 | 54,299.9 / 54,299.9 → 54,299.9 / 54,299.9 | — |
| delete-commits / memory | 2.068 / 2.576 | 2.140 / 2.118 | 2.4 / -19.6 | 0.683 / 0.685 | 1.461 / 1.451 | 12,635.8 / 12,635.8 → 12,635.8 / 12,635.8 | — |
| delete-threshold / memory | 2.997 / 2.955 | 2.949 / 2.447 | 1.8 / -14.0 | 1.723 / 1.746 | 5.082 / 4.274 | 9,575.9 / 9,575.9 → 9,575.9 / 9,575.9 | — |
| detail-none / memory | 2.569 / 2.280 | 2.628 / 2.376 | 1.3 / 3.5 | 1.756 / 1.754 | 4.614 / 4.169 | 53,403.2 / 53,403.2 → 53,403.2 / 53,403.2 | — |
| detail-column / memory | 2.630 / 2.327 | 2.679 / 2.788 | 0.7 / 19.0 | 1.788 / 1.788 | 4.790 / 4.986 | 54,299.9 / 54,299.9 → 54,299.9 / 54,299.9 | — |
| wal-update-batch / WAL/NORMAL | 3.745 / 3.973 | 4.553 / 3.471 | 25.6 / -6.9 | 1.141 / 1.172 | 5.192 / 4.067 | 13,227.8 / 13,227.8 → 13,227.8 / 13,227.8 | — |
| wal-update-commits / WAL/NORMAL | 2.858 / 2.703 | 2.864 / 2.789 | -0.8 / 4.2 | 1.679 / 1.707 | 4.810 / 4.760 | 45,211.2 / 45,211.2 → 45,211.2 / 45,211.2 | — |
| wal-update-batch / WAL/FULL | 4.015 / 3.240 | 3.238 / 3.282 | -18.2 / 1.2 | 1.489 / 1.457 | 4.820 / 4.780 | 13,227.8 / 13,227.8 → 13,227.8 / 13,227.8 | — |
| wal-update-commits / WAL/FULL | 1.284 / 1.322 | 1.334 / 1.285 | 3.5 / 0.7 | 10.833 / 11.418 | 14.453 / 14.675 | 45,211.2 / 45,211.2 → 45,211.2 / 45,211.2 | — |

### fts-lookup

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| rare-small | 2.586 / 2.490 | 2.735 / 2.528 | 3.9 / 3.6 | 0.035 / 0.035 | 0.095 / 0.089 | 37,160.0 / 37,160.0 → 37,160.0 / 37,160.0 | — |
| rare-cold | 2.233 / 2.374 | 2.389 / 2.465 | 3.4 / 1.1 | 0.043 / 0.041 | 0.103 / 0.101 | 52,176.0 / 52,176.0 → 52,176.0 / 52,176.0 | — |
| absent-cold | 2.316 / 2.325 | 2.439 / 2.381 | 0.2 / 0.2 | 0.039 / 0.041 | 0.096 / 0.097 | 44,696.0 / 44,696.0 → 44,696.0 / 44,696.0 | — |
| rare-warm | 0.305 / 0.317 | 0.319 / 0.318 | 1.4 / 1.9 | 9.156 / 9.245 | 2.922 / 2.943 | 5,558.7 / 5,558.7 → 5,558.7 / 5,558.7 | — |
| rotating-terms | 1.572 / 1.617 | 1.607 / 1.599 | -0.7 / -0.8 | 9.870 / 9.928 | 15.862 / 15.876 | 27,079.8 / 27,079.8 → 27,079.8 / 27,079.8 | — |
| common-cold | 2.654 / 2.739 | 2.628 / 2.586 | -2.8 / -5.1 | 0.694 / 0.691 | 1.823 / 1.788 | 1,223,872.0 / 1,223,872.0 → 1,223,872.0 / 1,223,872.0 | — |
| common-warm | 1.812 / 1.874 | 1.826 / 1.832 | -3.0 / -2.3 | 30.173 / 30.413 | 55.099 / 55.713 | 29,534.2 / 29,534.2 → 29,534.2 / 29,534.2 | — |
| phrase-cold | 1.869 / 1.870 | 1.876 / 1.858 | 0.5 / 1.1 | 0.076 / 0.077 | 0.143 / 0.144 | 76,824.0 / 76,824.0 → 76,824.0 / 76,824.0 | — |
| phrase-warm | 0.188 / 0.186 | 0.187 / 0.187 | -0.6 / 1.1 | 18.957 / 19.067 | 3.541 / 3.573 | 7,129.1 / 7,129.1 → 7,129.1 / 7,129.1 | — |
| common-large-cold | 2.665 / 2.704 | 2.619 / 2.599 | -3.5 / -4.4 | 1.976 / 1.986 | 5.177 / 5.162 | 2,739,704.0 / 2,739,704.0 → 2,739,704.0 / 2,739,704.0 | — |
| common-large-warm | 1.852 / 1.906 | 1.852 / 1.912 | -3.1 / 0.1 | 89.182 / 89.554 | 165.148 / 171.231 | 59,850.9 / 59,850.9 → 59,850.9 / 59,850.9 | — |
| common-limit | 2.111 / 1.940 | 2.087 / 2.054 | 2.9 / -0.3 | 0.062 / 0.061 | 0.129 / 0.126 | 52,648.0 / 52,648.0 → 52,648.0 / 52,648.0 | — |
| boolean-cold | 1.990 / 2.033 | 2.153 / 2.099 | 3.6 / -6.4 | 0.058 / 0.057 | 0.125 / 0.121 | 79,424.0 / 79,424.0 → 79,424.0 / 79,424.0 | — |
| prefix-cold | 2.538 / 2.531 | 2.599 / 2.659 | 1.5 / 0.4 | 0.056 / 0.054 | 0.147 / 0.144 | 140,848.0 / 140,848.0 → 140,848.0 / 140,848.0 | — |
| prefix-indexed | 2.609 / 2.707 | 2.600 / 2.579 | -1.8 / -4.6 | 0.704 / 0.698 | 1.830 / 1.800 | 1,226,312.0 / 1,226,312.0 → 1,226,312.0 / 1,226,312.0 | — |
| rank-cold | 1.785 / 1.777 | 1.959 / 2.052 | 7.9 / 12.2 | 0.092 / 0.090 | 0.180 / 0.185 | 99,520.0 / 99,520.0 → 99,520.0 / 99,520.0 | <2× |
| detail-none | 2.319 / 2.208 | 2.489 / 2.383 | -2.1 / -2.6 | 0.040 / 0.040 | 0.100 / 0.095 | 50,080.0 / 50,080.0 → 50,080.0 / 50,080.0 | — |
| detail-column | 2.256 / 2.260 | 2.555 / 2.374 | -2.9 / -1.4 | 0.040 / 0.041 | 0.103 / 0.098 | 45,944.0 / 45,944.0 → 45,944.0 / 45,944.0 | — |
| contentless-deleted | 2.322 / 2.279 | 2.449 / 2.482 | -0.8 / 5.7 | 0.044 / 0.044 | 0.108 / 0.109 | 61,000.0 / 61,000.0 → 61,000.0 / 61,000.0 | — |
| common-limit-warm | 0.177 / 0.180 | 0.183 / 0.186 | -0.9 / 0.3 | 13.714 / 13.678 | 2.511 / 2.537 | 6,286.4 / 6,286.4 → 6,286.4 / 6,286.4 | — |
| common-limit-none | 1.585 / 1.576 | 1.644 / 1.531 | 4.7 / -0.2 | 0.088 / 0.090 | 0.145 / 0.138 | 73,592.0 / 73,592.0 → 73,592.0 / 73,592.0 | <1.6× |
| common-limit-column | 1.762 / 1.797 | 1.916 / 1.879 | 7.5 / -0.1 | 0.078 / 0.076 | 0.150 / 0.142 | 52,488.0 / 52,488.0 → 52,488.0 / 52,488.0 | — |
| common-limit-deleted | 1.918 / 1.953 | 1.986 / 1.985 | 3.0 / 2.3 | 0.079 / 0.079 | 0.156 / 0.156 | 79,336.0 / 79,336.0 → 79,336.0 / 79,336.0 | — |
| common-limit-segments | 1.450 / 1.471 | 1.330 / 1.510 | 4.8 / 1.9 | 0.140 / 0.118 | 0.186 / 0.179 | 99,376.0 / 99,376.0 → 99,376.0 / 99,376.0 | — |
| common-limit-offset | 1.701 / 1.880 | 1.885 / 1.864 | 1.0 / -0.8 | 1.646 / 1.657 | 3.103 / 3.089 | 1,958,472.0 / 1,958,472.0 → 1,958,472.0 / 1,958,472.0 | — |
| common-limit-rowid | 1.966 / 1.958 | 1.943 / 2.036 | 4.3 / 0.2 | 0.074 / 0.070 | 0.144 / 0.142 | 66,560.0 / 66,560.0 → 66,560.0 / 66,560.0 | <2× |
| common-limit-desc | 1.648 / 1.592 | 1.777 / 1.803 | 4.4 / 4.6 | 0.088 / 0.087 | 0.156 / 0.157 | 89,904.0 / 89,904.0 → 89,904.0 / 89,904.0 | — |
| common-desc-warm | 0.287 / 0.282 | 0.303 / 0.304 | 1.5 / 2.3 | 28.342 / 28.101 | 8.579 / 8.537 | 32,537.4 / 32,537.4 → 32,537.4 / 32,537.4 | — |
| common-desc-none | 1.268 / 1.255 | 1.300 / 1.273 | 6.6 / -0.9 | 0.141 / 0.134 | 0.183 / 0.171 | 127,576.0 / 127,576.0 → 127,576.0 / 127,576.0 | — |
| common-desc-column | 1.433 / 1.525 | 1.554 / 1.563 | 6.1 / -1.5 | 0.111 / 0.109 | 0.173 / 0.170 | 91,184.0 / 91,184.0 → 91,184.0 / 91,184.0 | — |
| common-desc-deleted | 1.627 / 1.621 | 1.685 / 1.697 | 5.0 / 0.3 | 0.114 / 0.113 | 0.193 / 0.191 | 116,056.0 / 116,056.0 → 116,056.0 / 116,056.0 | — |
| common-desc-segments | 1.127 / 1.307 | 1.428 / 1.409 | 4.2 / 2.1 | 0.160 / 0.157 | 0.228 / 0.221 | 160,448.0 / 160,448.0 → 160,448.0 / 160,448.0 | — |
| common-desc-scan | 2.696 / 2.794 | 2.911 / 2.647 | 2.5 / -4.9 | 3.195 / 3.274 | 9.303 / 8.666 | 6,172,264.0 / 6,172,264.0 → 6,172,264.0 / 6,172,264.0 | — |
| common-desc-rowid | 1.191 / 1.266 | 1.260 / 1.238 | 6.7 / -2.4 | 0.163 / 0.162 | 0.205 / 0.201 | 114,760.0 / 114,760.0 → 114,760.0 / 114,760.0 | — |
| common-rowid-segments | 1.356 / 1.412 | 1.512 / 1.463 | 4.9 / 1.1 | 0.144 / 0.146 | 0.218 / 0.213 | 135,920.0 / 135,920.0 → 135,920.0 / 135,920.0 | — |
| common-rowid-multilevel | 1.618 / 1.595 | 1.703 / 1.670 | 3.3 / 1.7 | 0.130 / 0.131 | 0.222 / 0.219 | 45,640.0 / 45,640.0 → 45,640.0 / 45,640.0 | — |
| common-desc-multilevel | 1.884 / 1.858 | 1.930 / 1.891 | -0.1 / -1.5 | 0.112 / 0.113 | 0.217 / 0.213 | 46,040.0 / 46,040.0 → 46,040.0 / 46,040.0 | — |
| common-rowid-no-index | 0.721 / 0.719 | 0.747 / 0.730 | 3.1 / 1.4 | 0.702 / 0.706 | 0.525 / 0.515 | 251,848.0 / 251,848.0 → 251,848.0 / 251,848.0 | — |
| common-desc-no-index | 1.530 / 1.518 | 1.621 / 1.544 | 2.9 / -1.1 | 0.159 / 0.160 | 0.257 / 0.247 | 275,192.0 / 275,192.0 → 275,192.0 / 275,192.0 | <1.6× |
| cached-desc | 0.356 / 0.353 | 0.364 / 0.375 | 2.2 / 3.7 | 31.996 / 31.538 | 11.643 / 11.811 | 10,583.8 / 10,583.8 → 10,583.8 / 10,583.8 | — |
| cached-asc | 0.606 / 0.608 | 0.616 / 0.635 | 1.6 / 4.8 | 16.776 / 16.714 | 10.341 / 10.618 | 10,510.5 / 10,510.5 → 10,510.5 / 10,510.5 | — |
| cached-rowid | 0.535 / 0.541 | 0.556 / 0.582 | 2.0 / 7.4 | 20.540 / 20.546 | 11.411 / 11.951 | 10,614.5 / 10,614.5 → 10,614.5 / 10,614.5 | — |
| cached-desc-rowid | 0.162 / 0.161 | 0.161 / 0.170 | 1.4 / 5.7 | 78.768 / 77.424 | 12.715 / 13.198 | 10,687.8 / 10,687.8 → 10,687.8 / 10,687.8 | — |
| cached-column | 0.382 / 0.378 | 0.393 / 0.403 | 1.4 / 2.2 | 32.728 / 32.180 | 12.853 / 12.970 | 11,215.9 / 11,215.9 → 11,215.9 / 11,215.9 | — |
| cached-prefix | 0.250 / 0.246 | 0.261 / 0.267 | 2.6 / 4.3 | 47.321 / 46.898 | 12.365 / 12.501 | 11,600.6 / 11,600.6 → 11,600.6 / 11,600.6 | — |
| cached-none | 0.243 / 0.239 | 0.253 / 0.254 | 2.4 / 4.9 | 43.533 / 44.300 | 11.014 / 11.244 | 10,271.9 / 10,271.9 → 10,271.9 / 10,271.9 | — |
| cached-column-detail | 0.366 / 0.340 | 0.391 / 0.393 | 2.6 / 4.4 | 33.783 / 34.068 | 13.208 / 13.372 | 11,211.5 / 11,211.5 → 11,211.5 / 11,211.5 | — |
| cached-deleted | 0.367 / 0.366 | 0.390 / 0.397 | 2.7 / 3.2 | 31.617 / 31.279 | 12.346 / 12.432 | 10,262.4 / 10,262.4 → 10,262.4 / 10,262.4 | — |
| cached-desc-scan | 1.607 / 1.665 | 1.763 / 1.769 | 1.4 / 2.1 | 150.210 / 151.021 | 264.748 / 267.137 | 3,420,518.1 / 3,420,518.1 → 3,420,518.1 / 3,420,518.1 | — |

### fts-merge

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| step-1 / WAL/NORMAL | 1.500 / 1.699 | 1.427 / 1.573 | 5.2 / -5.9 | 1.230 / 1.214 | 1.756 / 1.908 | 285,264.0 / 285,264.0 → 285,264.0 / 285,264.0 | — |
| step-16 / WAL/NORMAL | 1.517 / 1.426 | 1.349 / 1.523 | 2.2 / -4.0 | 1.265 / 1.144 | 1.707 / 1.742 | 285,264.0 / 285,264.0 → 285,264.0 / 285,264.0 | — |
| complete-16 / WAL/NORMAL | 2.326 / 2.460 | 2.426 / 2.237 | 2.2 / -4.8 | 5.038 / 5.268 | 12.223 / 11.784 | 9,342,544.0 / 9,342,544.0 → 9,342,544.0 / 9,342,544.0 | — |
| optimize / WAL/NORMAL | 1.884 / 2.227 | 1.983 / 2.173 | 6.6 / 1.7 | 3.784 / 3.458 | 7.503 / 7.513 | 4,331,248.0 / 4,331,248.0 → 4,331,248.0 / 4,331,248.0 | — |
| step-none / WAL/NORMAL | 1.593 / 1.407 | 1.534 / 1.813 | -3.4 / 14.5 | 1.057 / 0.982 | 1.621 / 1.780 | 160,656.0 / 160,656.0 → 160,656.0 / 160,656.0 | <1.6× |
| step-column / WAL/NORMAL | 1.423 / 1.320 | 1.275 / 1.303 | -4.6 / 0.7 | 1.257 / 1.302 | 1.603 / 1.696 | 285,264.0 / 285,264.0 → 285,264.0 / 285,264.0 | — |
| step-tombstones / WAL/NORMAL | 1.538 / 1.541 | 1.348 / 1.599 | -6.2 / -5.0 | 1.273 / 1.130 | 1.716 / 1.808 | 510,672.0 / 510,672.0 → 510,672.0 / 510,672.0 | — |
| resume-native / WAL/NORMAL | 1.716 / 1.358 | 1.575 / 1.344 | -3.5 / 0.5 | 1.249 / 1.370 | 1.967 / 1.841 | 484,400.0 / 484,400.0 → 484,400.0 / 484,400.0 | — |
| default-inserts-normal / WAL/NORMAL | 5.061 / 4.344 | 4.392 / 4.541 | -13.6 / 1.6 | 7.756 / 7.723 | 34.065 / 35.068 | 121,927.8 / 121,927.1 → 121,925.5 / 121,925.5 | — |
| default-inserts-full / WAL/FULL | 1.825 / 1.938 | 1.848 / 1.847 | 7.8 / -4.7 | 45.786 / 43.790 | 84.629 / 80.870 | 121,925.3 / 121,925.4 → 121,925.4 / 121,925.3 | — |
| crisis-inserts / WAL/NORMAL | 4.834 / 4.543 | 4.616 / 4.805 | -0.0 / -0.4 | 4.703 / 4.449 | 21.710 / 21.378 | 307,156.8 / 307,156.8 → 307,156.8 / 307,156.8 | — |

### parity-functions

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| math_numeric / prepare | 1.967 / 1.943 | 1.944 / 1.977 | 0.2 / 1.1 | 0.617 / 0.611 | 1.199 / 1.208 | 7,424.0 / 7,424.0 → 7,424.0 / 7,424.0 | — |
| math_numeric / execute | 1.432 / 1.472 | 1.524 / 1.312 | 4.9 / -0.3 | 2.751 / 3.061 | 4.192 / 4.017 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| math_transcendental / prepare | 1.979 / 1.977 | 1.957 / 2.024 | -0.3 / 2.0 | 0.565 / 0.557 | 1.105 / 1.127 | 7,056.0 / 7,056.0 → 7,056.0 / 7,056.0 | <2× |
| math_transcendental / execute | 1.760 / 1.742 | 1.877 / 1.556 | 7.3 / -0.3 | 2.434 / 2.722 | 4.567 / 4.234 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| median_unsorted / prepare | 2.944 / 2.927 | 2.867 / 2.913 | -2.2 / 0.7 | 0.268 / 0.270 | 0.767 / 0.785 | 4,200.0 / 4,200.0 → 4,200.0 / 4,200.0 | — |
| median_unsorted / execute | 1.442 / 1.474 | 1.439 / 1.517 | -2.3 / 2.1 | 1.401 / 1.394 | 2.016 / 2.115 | 54,848.0 / 54,848.0 → 54,848.0 / 54,848.0 | — |
| median_table_scan / prepare | 2.576 / 2.567 | 2.529 / 2.624 | -0.3 / 1.7 | 0.241 / 0.237 | 0.610 / 0.623 | 3,440.0 / 3,440.0 → 3,440.0 / 3,440.0 | — |
| median_table_scan / execute | 1.245 / 1.265 | 1.265 / 1.296 | -0.1 / 2.1 | 1.560 / 1.547 | 1.974 / 2.005 | 54,904.0 / 54,904.0 → 54,904.0 / 54,904.0 | — |
| median_covering_filtered / prepare | 2.731 / 2.710 | 2.662 / 2.684 | -0.4 / 1.2 | 0.363 / 0.363 | 0.967 / 0.975 | 4,616.0 / 4,616.0 → 4,616.0 / 4,616.0 | — |
| median_covering_filtered / execute | 2.574 / 2.683 | 2.582 / 2.638 | -0.6 / -2.0 | 1.484 / 1.456 | 3.831 / 3.840 | 12,000.0 / 12,000.0 → 12,000.0 / 12,000.0 | — |
| median_distinct / prepare | 2.700 / 2.668 | 2.629 / 2.699 | -1.0 / 2.1 | 0.309 / 0.308 | 0.813 / 0.833 | 4,320.0 / 4,320.0 → 4,320.0 / 4,320.0 | — |
| median_distinct / execute | 0.895 / 0.883 | 0.856 / 0.845 | -2.7 / -2.3 | 8.994 / 9.160 | 7.696 / 7.740 | 324,616.0 / 324,616.0 → 324,616.0 / 324,616.0 | — |
| median_expression / prepare | 3.182 / 3.110 | 3.088 / 3.158 | -2.8 / 1.5 | 0.409 / 0.407 | 1.264 / 1.287 | 6,528.0 / 6,528.0 → 6,528.0 / 6,528.0 | — |
| median_expression / execute | 2.361 / 2.389 | 2.358 / 2.356 | -1.6 / -1.6 | 2.755 / 2.753 | 6.494 / 6.486 | 108,360.0 / 108,360.0 → 108,360.0 / 108,360.0 | — |
| median_index_range / prepare | 2.619 / 2.621 | 2.590 / 2.631 | 0.2 / 1.7 | 0.331 / 0.330 | 0.858 / 0.868 | 4,384.0 / 4,384.0 → 4,384.0 / 4,384.0 | — |
| median_index_range / execute | 2.463 / 2.425 | 2.391 / 2.379 | -2.9 / -1.1 | 0.119 / 0.120 | 0.284 / 0.286 | 6,008.0 / 6,008.0 → 6,008.0 / 6,008.0 | — |
| aggregate_covering_control / prepare | 3.231 / 3.228 | 3.187 / 3.225 | -1.2 / 1.4 | 0.386 / 0.389 | 1.229 / 1.254 | 6,624.0 / 6,624.0 → 6,624.0 / 6,624.0 | — |
| aggregate_covering_control / execute | 1.454 / 1.407 | 1.469 / 1.474 | 0.0 / 0.6 | 2.099 / 2.097 | 3.084 / 3.091 | 4,216.0 / 4,216.0 → 4,216.0 / 4,216.0 | — |
| percentiles_unsorted / prepare | 3.252 / 3.259 | 3.259 / 3.316 | 0.8 / 1.6 | 0.455 / 0.451 | 1.483 / 1.495 | 7,128.0 / 7,128.0 → 7,128.0 / 7,128.0 | — |
| percentiles_unsorted / execute | 0.822 / 0.795 | 0.801 / 0.827 | -3.9 / 1.7 | 3.152 / 3.144 | 2.525 / 2.601 | 159,312.0 / 159,312.0 → 159,312.0 / 159,312.0 | — |
| percentiles_grouped / prepare | 2.504 / 2.569 | 2.554 / 2.583 | 2.6 / 0.4 | 0.491 / 0.485 | 1.254 / 1.252 | 6,608.0 / 6,608.0 → 6,608.0 / 6,608.0 | — |
| percentiles_grouped / execute | 1.081 / 1.061 | 1.104 / 1.027 | 1.7 / -2.1 | 1.443 / 1.531 | 1.594 / 1.573 | 31,904.0 / 31,904.0 → 31,904.0 / 31,904.0 | — |
| median_sliding_32 / prepare | 1.450 / 1.433 | 1.410 / 1.448 | -0.7 / 2.6 | 0.734 / 0.741 | 1.034 / 1.073 | 6,720.0 / 6,720.0 → 6,720.0 / 6,720.0 | — |
| median_sliding_32 / execute | 0.727 / 0.745 | 0.757 / 0.752 | 1.8 / 5.4 | 6.170 / 6.424 | 4.671 / 4.834 | 185,936.0 / 185,936.0 → 185,936.0 / 185,936.0 | — |
| percentiles_sliding_128 / prepare | 1.630 / 1.637 | 1.600 / 1.603 | 0.9 / -0.6 | 1.028 / 1.024 | 1.644 / 1.642 | 9,552.0 / 9,552.0 → 9,552.0 / 9,552.0 | — |
| percentiles_sliding_128 / execute | 0.749 / 0.739 | 0.735 / 0.740 | -1.4 / 1.5 | 9.864 / 10.065 | 7.246 / 7.450 | 261,200.0 / 261,200.0 → 261,200.0 / 261,200.0 | — |
| json_filtered_key / prepare | 3.748 / 3.880 | 3.968 / 3.957 | 2.2 / 1.4 | 0.497 / 0.497 | 1.971 / 1.965 | 11,656.0 / 11,656.0 → 11,656.0 / 11,656.0 | — |
| json_filtered_key / execute | 3.825 / 3.925 | 4.057 / 3.839 | 4.1 / 1.5 | 4.175 / 4.367 | 16.936 / 16.764 | 1,045,352.0 / 1,045,352.0 → 1,045,352.0 / 1,045,352.0 | — |

### parity-maintenance

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| backup_same_4096 | 1.149 / 1.164 | 1.122 / 1.168 | 0.1 / 2.6 | 2.898 / 2.927 | 3.253 / 3.420 | 92,376.0 / 92,376.0 → 92,376.0 / 92,376.0 | — |
| backup_1024_to_4096 | 1.754 / 1.731 | 1.701 / 1.700 | -1.5 / 1.8 | 8.144 / 8.191 | 13.852 / 13.925 | 1,298,904.0 / 1,298,904.0 → 1,298,904.0 / 1,298,904.0 | — |
| backup_4096_to_512 | 1.905 / 1.743 | 1.775 / 1.791 | -0.2 / 1.0 | 7.594 / 7.552 | 13.475 / 13.529 | 1,541,408.0 / 1,541,408.0 → 1,541,408.0 / 1,541,408.0 | — |
| vacuum_into_4096 | 1.440 / 1.618 | 1.549 / 1.637 | 3.5 / -2.3 | 5.298 / 4.970 | 8.205 / 8.134 | 388,736.0 / 388,736.0 → 388,736.0 / 388,736.0 | — |
| vacuum_into_1024 | 1.774 / 1.776 | 1.838 / 1.830 | 2.0 / 3.6 | 9.416 / 9.482 | 17.303 / 17.352 | 1,258,296.0 / 1,258,296.0 → 1,258,296.0 / 1,258,296.0 | — |
| generated_stored_transfer | 1.033 / 0.974 | 1.004 / 1.021 | 0.9 / 0.3 | 12.537 / 12.400 | 12.583 / 12.659 | 7,391,280.0 / 7,391,280.0 → 7,391,280.0 / 7,391,280.0 | — |
| generated_transfer_resident | 1.654 / 1.687 | 1.586 / 1.752 | 0.9 / 0.7 | 0.573 / 0.531 | 0.909 / 0.931 | 812,024.0 / 812,024.0 → 812,024.0 / 812,024.0 | — |
| generated_transfer_narrow | 1.372 / 1.406 | 1.090 / 1.683 | 0.6 / 0.6 | 2.660 / 2.123 | 2.900 / 3.572 | 823,920.0 / 823,920.0 → 823,920.0 / 823,920.0 | <1.6× |
| generated_transfer_no_index | 0.987 / 0.908 | 0.959 / 0.922 | -0.8 / 2.3 | 11.622 / 11.992 | 11.140 / 11.057 | 7,273,264.0 / 7,273,264.0 → 7,273,264.0 / 7,273,264.0 | — |
| generated_transfer_overflow | 1.118 / 1.123 | 1.146 / 1.098 | -0.1 / -0.7 | 15.736 / 15.967 | 18.038 / 17.530 | 16,097,192.0 / 16,097,192.0 → 16,097,192.0 / 16,097,192.0 | — |
| generated_transfer_nonempty | 0.925 / 0.944 | 0.994 / 0.873 | 6.6 / 0.7 | 8.605 / 9.248 | 8.552 / 8.073 | 4,954,320.0 / 4,954,320.0 → 4,954,320.0 / 4,954,320.0 | — |
| generated_transfer_small_pages | 1.165 / 1.187 | 1.165 / 1.147 | 2.0 / -2.2 | 16.929 / 16.438 | 19.717 / 18.852 | 6,730,080.0 / 6,730,080.0 → 6,730,080.0 / 6,730,080.0 | — |

## Separate common-path controls

Each runtime has 28 identities and two observations. These do not change the original-448 counts.

### default

| Family / identity | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms |
|---|---:|---:|---:|---:|---:|
| sql / /prepare_finalize//NORMAL | 7.903 / 7.591 | 7.452 / 7.639 | -3.9 / 1.2 | 1.687 / 1.673 | 12.569 / 12.780 |
| sql / /prepared_primary_key_lookup//NORMAL | 6.243 / 6.329 | 6.208 / 6.177 | -0.1 / 0.2 | 1.853 / 1.851 | 11.502 / 11.430 |
| sql / /batched_insert//NORMAL | 2.512 / 2.710 | 2.440 / 3.377 | -1.2 / 15.7 | 0.847 / 0.809 | 2.067 / 2.734 |
| sql / /batched_insert//FULL | 2.281 / 2.672 | 2.156 / 2.824 | -15.0 / -3.3 | 1.082 / 1.091 | 2.333 / 3.081 |
| sql / /single_insert_commits//NORMAL | 2.540 / 2.558 | 2.503 / 2.826 | -0.6 / 17.1 | 1.656 / 1.766 | 4.144 / 4.990 |
| sql / /single_insert_commits//FULL | 1.271 / 1.162 | 1.102 / 1.212 | 0.5 / 4.3 | 32.566 / 27.834 | 35.904 / 33.729 |
| indexed-writes / /indexed_update_same_rowid//NORMAL | 1.289 / 1.258 | 1.362 / 1.305 | 5.6 / 3.8 | 46.121 / 46.025 | 62.804 / 60.083 |
| indexed-writes / /indexed_update_changed_rowid//NORMAL | 1.410 / 1.409 | 1.492 / 1.422 | 6.5 / 0.5 | 57.591 / 57.385 | 85.945 / 81.584 |
| indexed-writes / /indexed_update_interior_pages//NORMAL | 1.288 / 1.289 | 1.332 / 1.294 | 3.5 / 0.5 | 68.066 / 67.836 | 90.693 / 87.764 |
| indexed-writes / /indexed_update_moving_rowids//NORMAL | 1.292 / 1.294 | 1.275 / 1.252 | -0.9 / -3.5 | 94.623 / 94.285 | 120.660 / 118.066 |
| indexed-writes / /indexed_update_all_values_changed//NORMAL | 1.277 / 1.307 | 1.271 / 1.292 | -0.3 / -0.5 | 46.082 / 46.151 | 58.578 / 59.608 |
| indexed-writes / /indexed_update_interior_all_values_changed//NORMAL | 1.331 / 1.330 | 1.338 / 1.301 | 1.3 / -1.0 | 68.392 / 68.824 | 91.477 / 89.525 |
| indexed-writes / /update_with_unaffected_index//NORMAL | 1.644 / 1.690 | 1.686 / 1.672 | 2.0 / 0.0 | 20.398 / 20.537 | 34.391 / 34.333 |
| query-scan / /scan/prepare/ | 10.507 / 10.768 | 10.631 / 10.712 | 2.4 / 0.3 | 0.265 / 0.262 | 2.814 / 2.802 |
| query-scan / /scan/execute/ | 3.358 / 2.341 | 2.915 / 3.380 | 1.6 / -3.1 | 1.681 / 1.428 | 4.899 / 4.826 |
| query-aggregate / /aggregate/prepare/ | 14.074 / 13.937 | 14.347 / 13.958 | 1.4 / 0.7 | 0.496 / 0.498 | 7.113 / 6.951 |
| query-aggregate / /aggregate/execute/ | 7.302 / 7.315 | 7.239 / 7.115 | -1.0 / -2.7 | 0.554 / 0.556 | 4.013 / 3.955 |
| query-sort_top100 / /sort_top100/prepare/ | 11.442 / 11.376 | 11.465 / 11.635 | 2.2 / 1.2 | 0.400 / 0.394 | 4.591 / 4.588 |
| query-sort_top100 / /sort_top100/execute/ | 5.482 / 5.359 | 5.238 / 5.404 | -2.5 / -1.1 | 0.893 / 0.871 | 4.677 / 4.704 |
| query-join / /join/prepare/ | 20.171 / 20.328 | 19.844 / 20.234 | -0.5 / 1.2 | 0.586 / 0.582 | 11.619 / 11.770 |
| query-join / /join/execute/ | 18.325 / 18.019 | 18.728 / 18.755 | 1.4 / 1.2 | 0.244 / 0.244 | 4.566 / 4.569 |
| fts / fts4/term//memory | 4.420 / 3.694 | 9.768 / 3.626 | 124.1 / -1.8 | 7.010 / 6.938 | 68.474 / 25.158 |
| fts / fts4/update-changing//memory | 6.187 / 6.038 | 4.168 / 5.896 | -32.3 / -2.3 | 2.170 / 2.148 | 9.045 / 12.664 |
| fts / fts5/term//memory | 2.587 / 2.378 | 9.538 / 2.498 | 270.5 / 6.0 | 6.710 / 6.745 | 63.996 / 16.848 |
| fts / fts5/update-changing//memory | 3.977 / 2.397 | 1.829 / 3.786 | -52.9 / 55.3 | 2.002 / 1.946 | 3.663 / 7.367 |
| rtree / rtree/range//memory | 6.485 / 7.034 | 6.735 / 7.226 | 2.7 / 1.0 | 3.046 / 2.960 | 20.518 / 21.388 |
| rtree / rtree/point//memory | 7.724 / 6.589 | 6.653 / 6.545 | -14.6 / -0.8 | 6.696 / 6.659 | 44.555 / 43.582 |
| rtree / rtree/update-changing//memory | 8.787 / 8.910 | 7.988 / 8.916 | -11.5 / -1.0 | 0.757 / 0.749 | 6.046 / 6.678 |
### untiered

| Family / identity | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms |
|---|---:|---:|---:|---:|---:|
| sql / /prepare_finalize//NORMAL | 1.208 / 1.186 | 1.180 / 1.343 | -2.5 / 11.3 | 1.661 / 1.659 | 1.961 / 2.228 |
| sql / /prepared_primary_key_lookup//NORMAL | 1.421 / 1.388 | 1.353 / 1.455 | -4.0 / 5.1 | 1.830 / 1.837 | 2.476 / 2.673 |
| sql / /batched_insert//NORMAL | 1.294 / 1.342 | 1.205 / 1.207 | -4.2 / -8.6 | 0.803 / 0.843 | 0.968 / 1.017 |
| sql / /batched_insert//FULL | 1.177 / 1.153 | 1.292 / 1.187 | 9.9 / -4.2 | 1.126 / 1.146 | 1.455 / 1.361 |
| sql / /single_insert_commits//NORMAL | 1.766 / 1.752 | 1.882 / 1.904 | 1.3 / -0.9 | 1.716 / 1.704 | 3.228 / 3.244 |
| sql / /single_insert_commits//FULL | 1.240 / 1.197 | 1.222 / 1.221 | -0.8 / -1.2 | 27.743 / 27.269 | 33.888 / 33.299 |
| indexed-writes / /indexed_update_same_rowid//NORMAL | 1.943 / 1.902 | 1.876 / 1.879 | -3.5 / -1.2 | 46.073 / 46.082 | 86.421 / 86.609 |
| indexed-writes / /indexed_update_changed_rowid//NORMAL | 1.877 / 1.855 | 1.860 / 1.846 | -1.3 / -0.4 | 57.344 / 57.493 | 106.684 / 106.118 |
| indexed-writes / /indexed_update_interior_pages//NORMAL | 1.686 / 1.663 | 1.726 / 1.691 | 2.3 / 1.2 | 67.948 / 67.740 | 117.264 / 114.539 |
| indexed-writes / /indexed_update_moving_rowids//NORMAL | 1.514 / 1.511 | 1.522 / 1.499 | -0.0 / -0.5 | 94.023 / 94.167 | 143.103 / 141.139 |
| indexed-writes / /indexed_update_all_values_changed//NORMAL | 1.954 / 1.877 | 1.881 / 1.894 | -3.6 / -1.5 | 45.944 / 45.737 | 86.434 / 86.623 |
| indexed-writes / /indexed_update_interior_all_values_changed//NORMAL | 1.732 / 1.718 | 1.774 / 1.740 | 2.2 / 1.3 | 68.138 / 68.043 | 120.848 / 118.405 |
| indexed-writes / /update_with_unaffected_index//NORMAL | 2.770 / 2.698 | 2.688 / 2.699 | -2.7 / 0.1 | 20.357 / 20.435 | 54.721 / 55.147 |
| query-scan / /scan/prepare/ | 2.104 / 2.108 | 2.116 / 2.130 | -0.6 / 0.9 | 0.259 / 0.260 | 0.548 / 0.553 |
| query-scan / /scan/execute/ | 1.150 / 1.165 | 1.158 / 1.259 | -0.4 / 9.3 | 1.426 / 1.449 | 1.651 / 1.824 |
| query-aggregate / /aggregate/prepare/ | 2.577 / 2.593 | 2.628 / 2.578 | 1.9 / -0.3 | 0.495 / 0.496 | 1.302 / 1.280 |
| query-aggregate / /aggregate/execute/ | 1.929 / 1.856 | 1.823 / 1.856 | -3.9 / -0.8 | 0.565 / 0.552 | 1.029 / 1.025 |
| query-sort_top100 / /sort_top100/prepare/ | 2.756 / 2.732 | 2.667 / 2.703 | -3.5 / -0.9 | 0.392 / 0.394 | 1.045 / 1.063 |
| query-sort_top100 / /sort_top100/execute/ | 2.262 / 2.163 | 2.238 / 2.267 | 0.7 / 0.3 | 0.872 / 0.856 | 1.953 / 1.940 |
| query-join / /join/prepare/ | 3.717 / 3.706 | 3.870 / 3.794 | -0.3 / 1.7 | 0.554 / 0.577 | 2.144 / 2.189 |
| query-join / /join/execute/ | 3.673 / 3.681 | 3.720 / 3.695 | 1.9 / 0.5 | 0.246 / 0.244 | 0.915 / 0.901 |
| fts / fts4/term//memory | 1.838 / 1.858 | 1.781 / 1.806 | -3.9 / -3.2 | 6.969 / 6.973 | 12.410 / 12.596 |
| fts / fts4/update-changing//memory | 1.231 / 1.245 | 1.221 / 1.190 | -0.1 / -2.9 | 2.123 / 2.142 | 2.592 / 2.550 |
| fts / fts5/term//memory | 2.042 / 2.078 | 2.027 / 2.037 | -3.5 / -1.7 | 6.668 / 6.730 | 13.517 / 13.711 |
| fts / fts5/update-changing//memory | 1.268 / 1.307 | 1.263 / 1.248 | 0.0 / -2.8 | 1.986 / 1.988 | 2.508 / 2.480 |
| rtree / rtree/range//memory | 1.864 / 1.841 | 1.793 / 1.785 | -6.7 / -1.6 | 2.957 / 3.002 | 5.303 / 5.358 |
| rtree / rtree/point//memory | 2.138 / 2.111 | 2.071 / 2.074 | -3.3 / -1.3 | 6.595 / 6.666 | 13.658 / 13.823 |
| rtree / rtree/update-changing//memory | 1.878 / 1.887 | 1.800 / 1.850 | -5.0 / -2.3 | 0.748 / 0.750 | 1.346 / 1.388 |

### Common-path follow-ups

| Runtime / family / scenario | Before × | v315 × | Managed change % | Ratio change % |
|---|---:|---:|---:|---:|
| default / common-fts / fts4 / term / memory / one batch transaction | 4.815 / 4.694 | 4.424 / 4.144 | -8.5 / -8.1 | -8.1 / -11.7 |
| default / common-fts / fts4 / update-changing / memory / one batch transaction | 5.853 / 5.095 | 6.074 / 5.020 | 3.5 / -1.4 | 3.8 / -1.5 |
| default / common-fts / fts5 / term / memory / one batch transaction | 2.336 / 2.671 | 2.291 / 2.581 | -2.3 / -3.4 | -1.9 / -3.4 |
| default / common-fts / fts5 / update-changing / memory / one batch transaction | 3.596 / 2.615 | 3.677 / 3.561 | 0.7 / 36.2 | 2.3 / 36.2 |
| untiered / common-sql / prepare_finalize / NORMAL | 1.286 / 1.305 | 1.266 / 1.215 | -1.6 / -7.4 | -1.5 / -6.9 |
| untiered / common-sql / prepared_primary_key_lookup / NORMAL | 1.384 / 1.334 | 1.335 / 1.369 | -3.3 / -1.7 | -3.6 / 2.6 |
| untiered / common-sql / batched_insert / NORMAL | 1.248 / 1.241 | 1.183 / 1.165 | -0.6 / -4.6 | -5.2 / -6.1 |
| untiered / common-sql / batched_insert / FULL | 1.255 / 1.091 | 1.219 / 1.175 | -9.4 / -2.6 | -2.9 / 7.7 |
| untiered / common-sql / single_insert_commits / NORMAL | 1.824 / 1.850 | 1.806 / 1.867 | -2.0 / 0.1 | -1.0 / 0.9 |
| untiered / common-sql / single_insert_commits / FULL | 1.181 / 1.213 | 1.164 / 1.221 | 0.6 / 0.6 | -1.5 / 0.6 |

## First execution after preparation

These 49 identities per runtime measure first complete step/consume/reset after preparation and plan extraction. They include first-use JIT work; they are not cold-process startup or first-prepare measurements. They remain separate from warmed throughput.

| Runtime / family / workload | Before × | v315 × | Managed change % |
|---|---:|---:|---:|
| default / queries / scan | 44.736 / 44.189 | 43.968 / 44.223 | -0.8 / 0.2 |
| default / queries / aggregate | 210.949 / 214.273 | 208.740 / 209.867 | -2.1 / -1.8 |
| default / queries / sort_top100 | 47.597 / 49.837 | 46.083 / 51.641 | -0.2 / 1.4 |
| default / queries / join | 122.701 / 124.231 | 117.696 / 125.489 | 0.6 / -0.2 |
| default / queries / left_join | 28.046 / 27.407 | 24.804 / 25.318 | 1.5 / -2.7 |
| default / queries / full_join | 11.250 / 11.282 | 10.473 / 10.637 | -3.8 / -7.7 |
| default / queries / distinct_collation | 7.445 / 7.775 | 7.862 / 7.205 | -21.7 / -4.7 |
| default / queries / covering_range | 23.360 / 18.588 | 9.455 / 9.003 | -61.8 / -3.1 |
| default / queries / expression_index | 7.093 / 7.230 | 4.594 / 4.959 | -41.9 / -31.1 |
| default / queries / partial_index | 14.897 / 10.669 | 9.519 / 9.380 | -36.6 / -7.2 |
| default / queries / or_in | 58.881 / 47.626 | 52.528 / 51.483 | 2.7 / -1.3 |
| default / queries / correlated_subquery | 15.486 / 12.525 | 11.330 / 11.030 | -27.6 / -10.0 |
| default / queries / derived_table | 29.091 / 23.580 | 25.996 / 27.154 | -9.0 / 4.0 |
| default / queries / union_all | 43.629 / 46.843 | 40.526 / 37.303 | -0.6 / 1.5 |
| default / queries / intersect | 31.430 / 30.871 | 28.943 / 29.973 | -3.8 / -4.3 |
| default / queries / cte_materialized | 27.052 / 28.580 | 28.321 / 24.384 | 1.7 / -4.0 |
| default / queries / recursive_cte | 204.881 / 145.582 | 204.029 / 197.538 | -0.7 / -7.0 |
| default / queries / window_rank | 21.426 / 20.911 | 21.112 / 21.339 | -1.2 / -1.1 |
| default / queries / window_frame | 99.712 / 78.076 | 117.817 / 93.229 | 7.4 / -0.0 |
| default / builtins / core_text | 18.889 / 19.375 | 19.186 / 19.700 | 0.1 / 1.1 |
| default / builtins / core_numeric | 15.160 / 28.916 | 28.900 / 28.982 | -0.0 / -0.0 |
| default / builtins / concat | 3.107 / 3.461 | 3.139 / 2.910 | 0.6 / -3.6 |
| default / builtins / unicode | 8.771 / 9.751 | 9.598 / 9.752 | -0.0 / 10.3 |
| default / builtins / format_integer | 23.091 / 21.449 | 22.945 / 22.044 | -3.4 / 1.0 |
| default / builtins / format_real | 17.383 / 17.742 | 18.346 / 18.150 | 2.2 / 0.6 |
| default / builtins / date_parse | 11.345 / 13.111 | 11.708 / 10.944 | -0.5 / -16.3 |
| default / builtins / date_format | 5.866 / 6.146 | 5.641 / 5.646 | 8.3 / -1.9 |
| default / builtins / date_diff | 4.864 / 6.002 | 6.818 / 7.355 | 40.4 / 25.3 |
| default / builtins / json_text_extract | 21.704 / 23.124 | 22.615 / 22.258 | -0.1 / -1.6 |
| default / builtins / jsonb_extract | 2.196 / 2.441 | 2.136 / 2.222 | -7.8 / -15.1 |
| default / builtins / json_operators | 2.673 / 2.738 | 2.757 / 2.885 | 2.0 / 6.2 |
| default / builtins / json_construct | 5.974 / 6.046 | 5.834 / 5.895 | 0.2 / -0.0 |
| default / builtins / jsonb_construct | 7.666 / 7.663 | 7.777 / 8.156 | 0.7 / 6.5 |
| default / builtins / json_validate | 3.304 / 3.412 | 3.324 / 3.624 | 0.9 / 7.0 |
| default / builtins / json5 | 3.265 / 2.565 | 2.303 / 2.420 | -26.6 / -4.4 |
| default / builtins / json_mutate | 4.456 / 4.549 | 4.561 / 4.596 | 0.4 / 1.3 |
| default / builtins / jsonb_mutate | 2.072 / 3.056 | 2.167 / 3.145 | 4.7 / 5.2 |
| default / builtins / json_patch | 4.586 / 4.590 | 4.663 / 4.532 | 2.8 / -0.1 |
| default / builtins / json_insert_array | 1.769 / 1.830 | 1.894 / 1.896 | 6.6 / 5.1 |
| default / builtins / json_pretty | 92.953 / 92.700 | 89.256 / 89.515 | -3.0 / -4.0 |
| default / builtins / json_aggregate | 28.081 / 27.928 | 28.476 / 24.279 | -0.2 / -3.6 |
| default / builtins / jsonb_aggregate | 1.261 / 1.606 | 1.629 / 1.766 | -8.3 / 0.4 |
| default / builtins / json_window | 223.048 / 268.130 | 198.616 / 237.189 | -3.2 / -0.5 |
| default / builtins / json_each | 93.561 / 102.402 | 114.002 / 109.004 | -3.7 / -0.0 |
| default / builtins / json_tree | 22.059 / 22.816 | 22.652 / 20.788 | -0.9 / -1.0 |
| default / builtins / jsonb_each | 14.250 / 13.960 | 13.361 / 13.406 | 1.3 / 2.8 |
| default / builtins / jsonb_tree | 2.186 / 2.183 | 2.257 / 2.087 | 2.2 / -5.3 |
| default / builtins / pragma_tables | 317.848 / 330.924 | 317.843 / 330.343 | -0.4 / -1.4 |
| default / builtins / pragma_indexes | 110.627 / 105.218 | 110.708 / 104.926 | 1.1 / 0.2 |
| untiered / queries / scan | 112.446 / 107.979 | 105.174 / 110.815 | -0.8 / 0.1 |
| untiered / queries / aggregate | 437.668 / 440.916 | 383.447 / 402.509 | -8.9 / -7.9 |
| untiered / queries / sort_top100 | 85.920 / 81.491 | 83.795 / 81.675 | 0.2 / -1.0 |
| untiered / queries / join | 315.150 / 311.069 | 311.002 / 295.634 | -2.0 / -2.4 |
| untiered / queries / left_join | 66.786 / 61.615 | 62.751 / 62.284 | -1.3 / -3.2 |
| untiered / queries / full_join | 18.439 / 18.262 | 18.360 / 18.761 | -0.2 / -0.4 |
| untiered / queries / distinct_collation | 14.007 / 14.043 | 14.149 / 14.207 | 0.4 / 2.0 |
| untiered / queries / covering_range | 2.354 / 3.360 | 1.912 / 2.133 | 16.0 / -33.6 |
| untiered / queries / expression_index | 2.575 / 2.432 | 2.253 / 2.472 | 10.7 / 0.6 |
| untiered / queries / partial_index | 14.727 / 13.518 | 15.344 / 16.160 | -0.9 / 4.4 |
| untiered / queries / or_in | 174.054 / 197.697 | 202.280 / 203.807 | -3.2 / -3.3 |
| untiered / queries / correlated_subquery | 18.372 / 18.163 | 18.081 / 18.339 | -2.2 / -1.0 |
| untiered / queries / derived_table | 65.234 / 63.751 | 63.357 / 61.096 | -2.6 / -2.8 |
| untiered / queries / union_all | 109.152 / 101.829 | 86.229 / 99.239 | 3.0 / -1.6 |
| untiered / queries / intersect | 79.630 / 80.029 | 80.451 / 77.683 | -0.0 / -0.6 |
| untiered / queries / cte_materialized | 64.942 / 65.030 | 65.159 / 72.811 | 0.8 / -1.1 |
| untiered / queries / recursive_cte | 532.308 / 543.675 | 518.347 / 587.833 | 1.0 / -3.1 |
| untiered / queries / window_rank | 43.294 / 41.472 | 41.812 / 41.702 | -3.2 / -3.3 |
| untiered / queries / window_frame | 346.191 / 343.758 | 329.482 / 337.717 | -4.2 / -3.0 |
| untiered / builtins / core_text | 44.883 / 44.102 | 45.350 / 44.497 | 0.7 / -0.7 |
| untiered / builtins / core_numeric | 56.489 / 55.585 | 56.187 / 56.518 | 0.1 / 0.3 |
| untiered / builtins / concat | 4.831 / 4.717 | 6.124 / 4.690 | 33.6 / 0.0 |
| untiered / builtins / unicode | 17.258 / 15.632 | 17.315 / 17.190 | -1.3 / 0.5 |
| untiered / builtins / format_integer | 23.370 / 23.352 | 24.367 / 22.004 | 1.4 / 1.2 |
| untiered / builtins / format_real | 17.073 / 16.773 | 17.080 / 15.773 | 0.5 / 0.2 |
| untiered / builtins / date_parse | 18.352 / 18.681 | 18.566 / 18.331 | -0.4 / -0.8 |
| untiered / builtins / date_format | 5.581 / 5.596 | 5.466 / 5.439 | -0.1 / 0.3 |
| untiered / builtins / date_diff | 10.171 / 9.563 | 9.579 / 9.701 | -1.3 / 1.9 |
| untiered / builtins / json_text_extract | 36.431 / 36.289 | 35.234 / 35.447 | -0.6 / 0.1 |
| untiered / builtins / jsonb_extract | 2.816 / 2.833 | 2.678 / 2.745 | -1.5 / -1.3 |
| untiered / builtins / json_operators | 6.957 / 6.867 | 6.961 / 7.004 | -0.6 / 1.3 |
| untiered / builtins / json_construct | 11.075 / 10.942 | 11.066 / 11.055 | -0.7 / 0.2 |
| untiered / builtins / jsonb_construct | 9.134 / 9.030 | 9.285 / 9.112 | 0.9 / -0.6 |
| untiered / builtins / json_validate | 4.912 / 4.961 | 4.884 / 4.976 | 0.7 / 0.6 |
| untiered / builtins / json5 | 3.096 / 3.096 | 3.012 / 3.068 | 3.1 / 0.9 |
| untiered / builtins / json_mutate | 10.437 / 10.595 | 10.750 / 10.459 | 4.8 / -1.2 |
| untiered / builtins / jsonb_mutate | 2.111 / 2.084 | 2.200 / 2.150 | 3.5 / 3.2 |
| untiered / builtins / json_patch | 11.066 / 11.005 | 11.592 / 11.221 | 5.5 / 1.2 |
| untiered / builtins / json_insert_array | 2.061 / 2.047 | 2.131 / 2.102 | 4.8 / 2.1 |
| untiered / builtins / json_pretty | 287.352 / 276.364 | 250.629 / 245.745 | -13.2 / -9.9 |
| untiered / builtins / json_aggregate | 47.712 / 46.964 | 44.779 / 44.686 | -2.0 / -2.3 |
| untiered / builtins / jsonb_aggregate | 1.799 / 1.792 | 1.829 / 1.872 | 1.0 / 4.9 |
| untiered / builtins / json_window | 717.977 / 728.748 | 645.054 / 708.340 | -2.4 / -3.4 |
| untiered / builtins / json_each | 298.541 / 310.422 | 282.770 / 305.932 | -2.2 / -2.4 |
| untiered / builtins / json_tree | 34.139 / 34.008 | 33.314 / 33.594 | 0.0 / 0.8 |
| untiered / builtins / jsonb_each | 12.559 / 11.633 | 11.888 / 11.651 | -0.7 / 0.2 |
| untiered / builtins / jsonb_tree | 1.848 / 1.784 | 1.950 / 1.879 | 6.6 / 2.2 |
| untiered / builtins / pragma_tables | 1,141.186 / 1,107.724 | 1,139.450 / 1,131.462 | -1.7 / -0.2 |
| untiered / builtins / pragma_indexes | 220.770 / 224.828 | 220.652 / 225.360 | -1.5 / -0.3 |

### First-execution follow-ups

| Originally flagged workload | Primary time change % | Follow-up time change % | Follow-up × |
|---|---:|---:|---:|
| default / date_diff | 40.4 / 25.3 | -2.1 / -0.3 | 5.943 / 5.922 |

## Async verification

These ratios divide async time by **managed synchronous** time, not SQLite time. They are outside the 448 inventory.

| Scenario | Async / managed sync × |
|---|---:|
| prepared-read-1 | 5.706 / 6.005 |
| prepared-read-128 | 1.135 / 1.057 |
| query-scan-1024 | 0.974 / 0.940 |
| stream-scan-1024 | 1.400 / 1.658 |
| cpu-aggregate-65536 | 0.994 / 1.020 |
| blob-read-1MiB | 1.534 / 1.547 |
| commit-checkpoint-normal | 0.990 / 1.116 |
| commit-checkpoint-full | 1.032 / 1.121 |

Forced suspension was observed in both runs. Invocation latency was 5.0 / 4.9 µs. Outstanding requests, retained input bytes and rejected requests all ended at zero.
