# M19.14 macOS arm64: all 448 performance scenarios

Current production is v315; the frozen matched baseline is v44. Two independent observations per engine use identical frozen benchmark and native inputs. Slowdown is **PumaDB median / SQLite median**. Cumulative counts require both unrounded ratios to be strictly below the threshold. These original-448 runs use the untiered runtime. Follow-ups and default-runtime observations do not replace or modify the primary results.

| Engine | <1× | <1.2× | <1.6× | <2× | <5× |
|---|---:|---:|---:|---:|---:|
| v44 matched baseline | 72 | 164 | 258 | 329 | 440 |
| v315 current | 72 | 164 | 262 | 330 | 441 |

448 measured identities; 0 unavailable. The inventory denominator remains 448.

Measured engine: `879cd505fa9aabf7497b24723f2525a970940f8d0ceebcb67f255bb70e2863a7`.
Reference engine: `54e79a48b106f7bc41763cd3b1a17af1f4273c04abc044a75dcccafb026eca7d`.

Primary comparison (`artifacts/m19-final/candidate-v315/artifacts/m19-final/qualification/m19-final-v320-comparison.json`) retains all raw timings, ratios, allocations and input hashes. [Qualification record](../testing/m19-three-platform-qualification.md) separately tracks corpus completion. Historical v44 and v37 observations remain in their original artifact directories; current evidence uses the v320 measurement series.

## Regression review

14 identities lose at least one threshold. 18 have repeated >5% increases in managed time or slowdown ratio. All affected complete benchmark families were repeated in alternating before/after then after/before order; primary values remain unchanged.

Follow-ups cover 218 identities, including affected common controls. First-execution follow-ups cover 30 identities in their original runtime.

All 448 original identities were measured. The current cumulative counts are
**72 / 164 / 262 / 330 / 441** below 1× / 1.2× / 1.6× / 2× / 5×, compared with
72 / 164 / 258 / 329 / 440 for the matched baseline. Fourteen identities lose
at least one threshold and twenty gain one; every original observation remains
in the tables below. All eighteen primary repeated >5% time/ratio flags received
complete-family alternating follow-ups. None repeats a >5% increase on both
follow-up observations in either managed time or slowdown ratio.

Prepared primary-key reads measure **1.140× / 1.137× SQLite**, with managed-time
changes of +0.8% / −2.0%. Primary batched NORMAL writes change −1.1% / −5.8%,
FULL writes +5.7% / −1.7%, and single-commit NORMAL/FULL writes improve in both
observations. The 56 separate common controls retain both default and untiered
runtime measurements. Initial default FTS update flags resolve in the complete
family follow-ups. Untiered SQL follow-ups show no repeated >5% managed-time
loss. The primary untiered RTREE changing-update case improves about 6% in both
runs, and range/point reads also improve.

The first-execution controls confirm the dispatcher correction. Untiered
derived-table execution falls from **3.331 / 3.256 ms to 2.940 / 3.119 ms**
(−11.7% / −4.2%). Default-runtime derived-table changes are +6.0% / −1.1%.
Only default JSON construction repeats a >10% first-execution increase in the
primary controls; its complete-family follow-up changes +4.3% / +11.8%, so the
increase does not repeat in both observations. These 98 identities measure the
first complete execution after preparation and remain outside the 448 census.

The broader follow-up also flags generated stored transfer (+12.1% / +13.3%)
and two short FTS queries. The v338 controls (`artifacts/m19-final/candidate-v315/artifacts/m19-final/qualification/variance-controls-v338/report.json`)
add four alternating comparison pairs and four identical-current pairs across
all twelve maintenance cases, 49 FTS lookups and three common RTREE operations
(48 processes). Generated stored transfer changes −2.5% in median managed time
and −4.1% in median slowdown; identical-engine time changes +0.1%. Common LIMIT 1
and boolean-cold query medians change −0.3% and −14.1%. Those losses do not persist.

Other short FTS medians rise in v338 despite faster primary and earlier
follow-up observations. The v339 controls (`artifacts/m19-final/candidate-v315/artifacts/m19-final/qualification/variance-controls-v339/report.json`)
therefore add eight comparison and eight identical-engine pairs for four
unchanged fixtures, retaining the same SQL, three warmups, seven samples and
result checks (32 processes). Comparison median managed-time changes are
−13.2% rare-small, +2.8% rare-cold, −8.1% rank-cold and −6.2% multilevel rowid;
median slowdown changes are +0.8%, −2.8%, −0.7% and −6.2%. Identical-engine time
medians change +14.1%, +3.3%, +3.7% and +7.0%. Individual large losses remain
visible. The additional controls establish timing variability without replacing
the full original family or its primary results.

Default RTREE remains a measurement limitation: v338 point/update medians rise
12.5% / 19.8%, with individual paired changes of −1.3% to +101.3% for point and
−17.8% to +76.3% for updates. Identical-current point medians rise 22.3%; prior
complete-family follow-ups also change sign. The default-runtime results do not
isolate a stable engine-caused loss. Retain these distributions as a future
profiling target alongside short FTS variability and the +10.4% maintenance
backup time median (+2.5% slowdown) in v338. No uniform speed guarantee is inferred.

No repeatable new protected-path regression is established by the primary,
complete-family and additional controls. Existing larger costs remain open:
generic shared-owner churn **56.27× / 59.69×** with its retained ownership
contract, FTS5 insert/update/delete paths around **5.5–7.0×**, and JSON table
function preparation around **5.4–5.8×**. The broader M18 performance targets
remain unmet. The separate eight-case async check uses managed synchronous
time as its denominator; both runs observe forced suspension and finish with
zero outstanding requests, retained input bytes and rejected requests.

| Flagged family / scenario | Primary time change % | Follow-up time change % | Follow-up ratio change % |
|---|---:|---:|---:|
| m1-codecs-representative / mixed_1_9_byte_decode | 13.9 / 5.7 | 0.1 / 0.5 | -11.1 / 2.8 |
| m1-codecs-representative / packed_record_header_decode | 13.7 / 13.8 | 1.9 / -11.9 | 1.1 / -9.7 |
| m1-codecs-representative / exact_span_page_edge_encode_decode | 0.0 / 2.1 | 11.6 / -5.9 | 3.8 / -0.8 |
| m1-codecs-values / text_utf8_to_utf16le | 1.3 / 4.9 | 1.2 / -0.7 | 4.2 / 0.6 |
| m1-codecs-values / declared_affinity_late_int | -0.5 / 5.0 | -5.4 / 2.7 | 8.9 / 2.7 |
| m1-codecs-values / decimal_whitespace_utf8 | -1.5 / 3.2 | 2.0 / 11.8 | 0.0 / 11.0 |
| m2-vfs / warm_pread_4096 | 7.2 / 6.1 | 2.2 / 1.0 | 1.1 / 2.4 |
| m3-pager / hot_16_pages / native-default | 12.5 / 5.4 | -7.7 / -0.1 | -2.1 / -0.3 |
| m3-pager / growing_wal_300_commits / FULL / native-default | 0.9 / 0.5 | 5.0 / -1.1 | -2.4 / -1.3 |
| m4-btree / cursor_scan_copy_payload | 0.9 / 17.5 | 2.1 / 0.5 | -5.6 / -7.5 |
| m6-execution / sparse_parameter_name_and_index | -4.0 / -0.1 | -4.0 / -0.0 | 18.1 / -23.1 |
| fts-lookup / rare-cold | 29.8 / -9.0 | -31.3 / 2.2 | -11.1 / -3.1 |
| fts-lookup / phrase-cold | 11.8 / 11.3 | -3.3 / 6.5 | 14.0 / -0.2 |
| fts-lookup / common-limit-column | 6.9 / 18.4 | 1.0 / 1.9 | -6.2 / -6.6 |
| fts-lookup / common-desc-no-index | -27.3 / 18.2 | -13.7 / -14.2 | -10.4 / -10.9 |
| fts-merge / step-tombstones / WAL/NORMAL | -45.6 / 11.5 | -0.6 / -1.1 | 3.5 / -7.3 |
| parity-functions / math_transcendental / execute | 7.1 / 1.9 | 0.5 / -6.6 | -0.2 / -8.1 |
| parity-maintenance / generated_transfer_resident | 13.9 / -16.9 | -1.3 / -1.5 | 0.9 / -1.5 |

## Every original identity


### m1-codecs

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| varint_encode_decode | 0.505 / 0.491 | 0.506 / 0.503 | 10.1 / 2.8 | 5.464 / 5.135 | 2.766 / 2.584 | 0.0 / 0.0 → 0.0 / 0.0 | — |

### m1-codecs-representative

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| original_6_7_byte_encode | 0.498 / 0.443 | 0.505 / 0.510 | 1.5 / -0.7 | 8.035 / 8.039 | 4.055 / 4.096 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| original_6_7_byte_decode | 1.419 / 1.532 | 1.347 / 1.226 | -0.4 / -20.8 | 2.361 / 2.281 | 3.180 / 2.797 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| original_6_7_byte_encode_decode | 0.488 / 0.483 | 0.448 / 0.478 | -0.5 / 0.6 | 10.702 / 10.141 | 4.790 / 4.846 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| mixed_1_9_byte_encode | 0.671 / 0.748 | 0.658 / 0.677 | 3.8 / -8.0 | 5.614 / 5.238 | 3.694 / 3.547 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| mixed_1_9_byte_decode | 1.342 / 1.433 | 1.603 / 1.466 | 13.9 / 5.7 | 1.658 / 1.708 | 2.657 / 2.505 | 0.0 / 0.0 → 0.0 / 0.0 | <1.6× |
| mixed_1_9_byte_encode_decode | 0.540 / 0.525 | 0.491 / 0.546 | -5.3 / 0.9 | 7.145 / 6.638 | 3.511 / 3.627 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| packed_record_header_encode | 1.175 / 1.402 | 1.376 / 1.412 | -0.0 / 4.6 | 1.095 / 1.139 | 1.507 / 1.608 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| packed_record_header_decode | 2.351 / 2.300 | 2.669 / 2.481 | 13.7 / 13.8 | 0.646 / 0.703 | 1.724 / 1.744 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| packed_record_header_encode_decode | 1.454 / 1.483 | 1.392 / 1.501 | -0.1 / 7.1 | 1.035 / 1.049 | 1.441 / 1.575 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| exact_span_page_edge_encode | 0.622 / 0.596 | 0.540 / 0.654 | -10.6 / 0.4 | 5.959 / 5.536 | 3.220 / 3.618 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| exact_span_page_edge_decode | 1.691 / 1.728 | 1.885 / 1.697 | 15.7 / -0.3 | 1.521 / 1.500 | 2.868 / 2.546 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| exact_span_page_edge_encode_decode | 0.484 / 0.500 | 0.535 / 0.548 | 0.0 / 2.1 | 6.245 / 6.205 | 3.344 / 3.398 | 0.0 / 0.0 → 0.0 / 0.0 | — |

### m1-codecs-records

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| record_numeric_row_encode_owned | 0.518 / 0.486 | 0.481 / 0.500 | -3.2 / -0.4 | 3.982 / 3.767 | 1.914 / 1.885 | 64.0 / 64.0 → 64.0 / 64.0 | — |
| record_numeric_row_decode_owned | 0.708 / 0.707 | 0.698 / 0.636 | -2.8 / -5.4 | 3.062 / 3.261 | 2.138 / 2.075 | 216.0 / 216.0 → 216.0 / 216.0 | — |
| record_text_blob_row_encode_owned | 0.512 / 0.491 | 0.477 / 0.495 | 0.1 / -4.8 | 4.556 / 4.219 | 2.172 / 2.087 | 80.0 / 80.0 → 80.0 / 80.0 | — |
| record_text_blob_row_decode_owned | 0.437 / 0.456 | 0.435 / 0.435 | 0.9 / 0.3 | 7.709 / 7.729 | 3.355 / 3.361 | 280.0 / 280.0 → 280.0 / 280.0 | — |
| record_wide_header_encode_owned | 0.725 / 0.631 | 0.689 / 0.707 | -2.6 / -9.2 | 14.609 / 14.105 | 10.069 / 9.970 | 360.0 / 360.0 → 360.0 / 360.0 | — |
| record_wide_header_decode_owned | 0.924 / 0.973 | 0.954 / 0.918 | -1.0 / -9.3 | 38.542 / 39.569 | 36.776 / 36.319 | 4,824.0 / 4,824.0 → 4,824.0 / 4,824.0 | — |
| record_wide_numeric_encode_owned | 1.129 / 0.936 | 0.954 / 0.972 | -8.9 / -10.2 | 19.199 / 18.879 | 18.323 / 18.343 | 456.0 / 456.0 → 456.0 / 456.0 | — |
| record_wide_numeric_decode_owned | 0.955 / 0.944 | 0.950 / 0.954 | -0.1 / -3.4 | 33.346 / 33.049 | 31.688 / 31.541 | 4,600.0 / 4,600.0 → 4,600.0 / 4,600.0 | — |
| record_wide_alternating_nulls_encode_owned | 1.138 / 1.142 | 1.044 / 1.141 | -9.0 / -10.3 | 15.527 / 15.720 | 16.206 / 17.943 | 312.0 / 312.0 → 312.0 / 312.0 | — |
| record_wide_alternating_nulls_decode_owned | 0.797 / 0.840 | 0.815 / 0.834 | 1.0 / -5.7 | 33.536 / 32.740 | 27.342 / 27.298 | 4,600.0 / 4,600.0 → 4,600.0 / 4,600.0 | — |
| record_wide_mixed_numeric_encode_owned | 0.974 / 1.007 | 0.969 / 0.948 | -1.7 / -3.8 | 22.121 / 22.910 | 21.436 / 21.714 | 624.0 / 624.0 → 624.0 / 624.0 | — |
| record_wide_mixed_numeric_decode_owned | 0.983 / 0.982 | 0.994 / 1.001 | 0.6 / -0.2 | 33.887 / 33.515 | 33.690 / 33.533 | 4,600.0 / 4,600.0 → 4,600.0 / 4,600.0 | <1× |
| record_wide_all_nulls_encode_owned | 0.728 / 0.665 | 0.712 / 0.645 | -5.1 / -8.7 | 11.769 / 12.929 | 8.382 / 8.334 | 176.0 / 176.0 → 176.0 / 176.0 | — |
| record_wide_all_nulls_decode_owned | 0.698 / 0.664 | 0.673 / 0.706 | 0.4 / 0.0 | 35.580 / 33.855 | 23.947 / 23.892 | 4,600.0 / 4,600.0 → 4,600.0 / 4,600.0 | — |
| record_wide_constants_encode_owned | 0.952 / 0.780 | 0.785 / 0.903 | -14.8 / -0.4 | 18.484 / 18.837 | 14.508 / 17.004 | 176.0 / 176.0 → 176.0 / 176.0 | — |
| record_wide_constants_decode_owned | 0.850 / 0.825 | 0.828 / 0.837 | -3.7 / -1.9 | 32.936 / 32.599 | 27.285 / 27.282 | 4,600.0 / 4,600.0 → 4,600.0 / 4,600.0 | — |

### m1-codecs-values

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| decimal_affinity_utf8 | 0.968 / 1.126 | 0.884 / 1.046 | 0.4 / -3.6 | 2.414 / 2.287 | 2.135 / 2.394 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| decimal_affinity_utf16le | 1.070 / 1.155 | 1.018 / 1.119 | 5.5 / -8.4 | 2.943 / 2.614 | 2.995 / 2.926 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| integer_affinity_utf8 | 0.770 / 0.783 | 0.687 / 0.735 | -4.1 / -3.0 | 2.043 / 1.990 | 1.404 / 1.463 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| integer_affinity_utf16le | 1.067 / 1.000 | 1.051 / 1.030 | 6.3 / -0.9 | 2.512 / 2.325 | 2.641 / 2.396 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| text_utf8_to_utf16le | 1.025 / 1.008 | 1.081 / 1.060 | 1.3 / 4.9 | 4.790 / 4.814 | 5.180 / 5.103 | 152.0 / 152.0 → 152.0 / 152.0 | — |
| text_utf16le_to_utf8 | 1.003 / 0.929 | 0.966 / 1.006 | -0.5 / 7.2 | 4.804 / 4.663 | 4.639 / 4.691 | 192.0 / 192.0 → 192.0 / 192.0 | — |
| text_utf16le_ascii_to_utf8 | 0.659 / 0.580 | 0.667 / 0.634 | 1.9 / 10.4 | 5.091 / 5.123 | 3.398 / 3.248 | 216.0 / 216.0 → 216.0 / 216.0 | — |
| text_utf16le_short_to_utf8 | 1.111 / 0.940 | 1.008 / 0.995 | -0.3 / 4.6 | 1.236 / 1.233 | 1.245 / 1.227 | 40.0 / 40.0 → 40.0 / 40.0 | — |
| text_utf16le_dense_to_utf8 | 1.168 / 1.103 | 1.120 / 1.128 | 0.8 / 1.7 | 3.821 / 3.684 | 4.280 / 4.157 | 88.0 / 88.0 → 88.0 / 88.0 | — |
| text_utf16be_to_utf8 | 1.276 / 1.192 | 1.266 / 1.235 | 0.2 / 7.6 | 4.787 / 4.894 | 6.058 / 6.044 | 192.0 / 192.0 → 192.0 / 192.0 | — |
| text_utf16be_short_to_utf8 | 0.999 / 0.924 | 1.022 / 1.049 | -2.3 / 6.3 | 1.232 / 1.201 | 1.260 / 1.260 | 40.0 / 40.0 → 40.0 / 40.0 | <1× |
| text_utf16be_ascii_to_utf8 | 0.886 / 0.794 | 0.853 / 0.850 | -2.5 / 6.7 | 5.166 / 5.099 | 4.407 / 4.336 | 216.0 / 216.0 → 216.0 / 216.0 | — |
| text_utf16be_dense_to_utf8 | 1.425 / 1.245 | 1.243 / 1.393 | -2.1 / 4.5 | 4.127 / 3.729 | 5.131 / 5.193 | 88.0 / 88.0 → 88.0 / 88.0 | — |
| text_utf16be_long_to_utf8 | 1.048 / 0.980 | 1.036 / 1.046 | -3.8 / 6.1 | 109.984 / 109.505 | 113.925 / 114.522 | 3,624.0 / 3,624.0 → 3,624.0 / 3,624.0 | — |
| declared_affinity | 0.452 / 0.608 | 0.454 / 0.568 | -4.8 / -2.1 | 5.720 / 4.528 | 2.595 / 2.573 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| declared_affinity_integer | 0.774 / 0.874 | 0.700 / 0.777 | -2.2 / -0.0 | 0.443 / 0.399 | 0.310 / 0.310 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| declared_affinity_text | 0.917 / 1.098 | 0.917 / 1.000 | -2.2 / 0.0 | 0.532 / 0.488 | 0.488 / 0.488 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| declared_affinity_varchar | 0.683 / 1.032 | 0.840 / 0.681 | -1.5 / 0.0 | 1.716 / 2.085 | 1.441 / 1.419 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| declared_affinity_blob | 0.769 / 0.769 | 0.999 / 0.769 | -2.1 / 0.0 | 0.444 / 0.576 | 0.443 / 0.443 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| declared_affinity_real | 0.796 / 0.786 | 0.786 / 0.786 | -3.4 / -0.0 | 0.621 / 0.621 | 0.488 / 0.488 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| declared_affinity_numeric | 0.945 / 0.942 | 0.876 / 0.981 | -4.3 / 0.1 | 2.482 / 2.216 | 2.174 / 2.174 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| declared_affinity_late_int | 0.423 / 0.436 | 0.475 / 0.486 | -0.5 / 5.0 | 3.458 / 3.374 | 1.642 / 1.640 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| decimal_signed_utf8 | 1.105 / 1.133 | 1.108 / 1.137 | -15.6 / 0.7 | 2.202 / 2.200 | 2.440 / 2.501 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| decimal_whitespace_utf8 | 1.161 / 1.181 | 1.224 / 1.269 | -1.5 / 3.2 | 2.250 / 2.235 | 2.753 / 2.837 | 0.0 / 0.0 → 0.0 / 0.0 | <1.2× |
| decimal_exponent_utf8 | 1.185 / 1.113 | 1.117 / 1.134 | -8.6 / -4.6 | 1.984 / 1.995 | 2.216 / 2.262 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| integer_boundary_utf8 | 0.989 / 0.979 | 0.993 / 0.993 | -2.1 / 1.2 | 5.046 / 5.041 | 5.012 / 5.007 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| decimal_long_utf8 | 0.718 / 0.715 | 0.694 / 0.713 | -6.9 / -1.7 | 6.932 / 6.930 | 4.813 / 4.939 | 0.0 / 0.0 → 0.0 / 0.0 | — |

### m1-codecs-comparisons

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| mixed_storage_class_compare | 1.027 / 1.035 | 1.061 / 0.994 | -13.3 / -1.0 | 1.537 / 1.620 | 1.631 / 1.610 | 0.0 / 0.0 → 0.0 / 0.0 | — |

### m1-codecs-checksums

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| wal_checksum_8_little_endian | 1.338 / 1.343 | 1.347 / 1.341 | -1.4 / -0.2 | 1.997 / 1.995 | 2.690 / 2.675 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| wal_checksum_8_big_endian | 1.352 / 1.351 | 1.354 / 1.349 | 0.2 / -0.1 | 1.997 / 1.995 | 2.704 / 2.691 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| wal_checksum_24_little_endian | 1.108 / 1.109 | 1.112 / 1.106 | 0.4 / -0.3 | 3.342 / 3.334 | 3.716 / 3.688 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| wal_checksum_24_big_endian | 1.115 / 1.119 | 1.111 / 1.112 | -0.1 / -0.6 | 3.350 / 3.335 | 3.721 / 3.708 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| wal_checksum_40_little_endian | 1.024 / 1.014 | 1.016 / 1.011 | -0.8 / -0.8 | 4.666 / 4.662 | 4.740 / 4.712 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| wal_checksum_40_big_endian | 0.999 / 0.990 | 0.990 / 1.003 | -0.5 / 0.8 | 4.684 / 4.667 | 4.638 / 4.678 | 0.0 / 0.0 → 0.0 / 0.0 | <1× |
| wal_checksum_512_little_endian | 1.041 / 1.044 | 1.043 / 1.048 | -0.4 / 0.4 | 8.509 / 8.508 | 8.873 / 8.917 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| wal_checksum_512_big_endian | 0.767 / 0.765 | 0.767 / 0.767 | -0.6 / 0.2 | 11.587 / 11.604 | 8.884 / 8.906 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| wal_checksum_4096_little_endian | 1.011 / 1.016 | 1.013 / 1.014 | -0.5 / -0.2 | 8.218 / 8.221 | 8.328 / 8.335 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| wal_checksum_4096_big_endian | 0.743 / 0.743 | 0.741 / 0.746 | -0.0 / 0.1 | 11.339 / 11.278 | 8.397 / 8.409 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| wal_checksum_65536_little_endian | 1.005 / 1.009 | 1.014 / 1.008 | 0.3 / -0.0 | 8.177 / 8.200 | 8.291 / 8.263 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| wal_checksum_65536_big_endian | 0.737 / 0.736 | 0.740 / 0.737 | 0.2 / -0.0 | 11.224 / 11.224 | 8.309 / 8.267 | 0.0 / 0.0 → 0.0 / 0.0 | — |

### m2-vfs

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| warm_pread_4096 | 1.002 / 1.029 | 1.061 / 1.030 | 7.2 / 6.1 | 5.611 / 5.839 | 5.954 / 6.013 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| warm_pwrite_4096 | 1.022 / 1.023 | 1.027 / 1.054 | -1.3 / 4.6 | 9.771 / 10.040 | 10.039 / 10.581 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| file_length | 1.053 / 1.053 | 1.039 / 1.062 | -2.2 / 3.7 | 4.185 / 4.263 | 4.349 / 4.526 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| shared_lock_unlock | 1.106 / 1.101 | 1.099 / 1.104 | -2.1 / 10.8 | 17.090 / 18.991 | 18.791 / 20.957 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| already_held_shared_lock | 2.006 / 2.004 | 1.998 / 2.001 | -2.5 / 2.0 | 1.775 / 1.812 | 3.546 / 3.625 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| shared_owner_churn | 55.703 / 54.719 | 56.272 / 59.689 | -1.0 / 9.3 | 0.178 / 0.182 | 9.995 / 10.868 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| canonical_path_has_moved | 1.014 / 1.005 | 1.004 / 1.005 | -0.6 / 2.7 | 15.515 / 15.973 | 15.572 / 16.047 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| database_already_held_shared_lock | 1.763 / 1.999 | 1.994 / 2.007 | 13.3 / 2.5 | 1.778 / 1.813 | 3.546 / 3.638 | 0.0 / 0.0 → 0.0 / 0.0 | <2× |
| database_shared_owner_churn | 1.731 / 1.682 | 1.737 / 1.762 | 0.3 / 5.2 | 0.182 / 0.183 | 0.316 / 0.322 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| database_shared_lock_unlock | 1.094 / 1.080 | 1.085 / 1.110 | 0.2 / 5.5 | 17.186 / 17.693 | 18.639 / 19.634 | 0.0 / 0.0 → 0.0 / 0.0 | — |

### m3-pager-basic

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| page1_transaction_commits / NORMAL | 1.287 / 1.247 | 1.306 / 1.296 | 13.2 / 1.2 | 1.890 / 1.678 | 2.468 / 2.174 | 85.5 / 85.5 → 85.5 / 85.5 | — |
| page1_transaction_commits / NORMAL / checkpoint inclusive | 1.250 / 1.272 | 1.273 / 1.263 | 0.2 / -1.3 | 1.931 / 1.910 | 2.458 / 2.412 | 100.2 / 100.2 → 100.2 / 100.2 | — |
| page1_transaction_commits / FULL | 1.231 / 1.301 | 1.287 / 1.125 | 1.1 / 22.7 | 9.637 / 13.695 | 12.407 / 15.411 | 85.5 / 85.5 → 85.5 / 85.5 | — |
| page1_transaction_commits / FULL / checkpoint inclusive | 1.190 / 1.281 | 1.208 / 1.246 | -4.7 / 4.7 | 9.832 / 10.284 | 11.877 / 12.810 | 100.2 / 100.2 → 100.2 / 100.2 | — |
| resident_page_pin_read_unpin | 1.832 / 1.826 | 1.835 / 1.848 | -5.0 / 13.2 | 0.670 / 0.754 | 1.230 / 1.394 | 24.0 / 24.0 → 24.0 / 24.0 | — |

### m3-savepoints

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| unchanged_savepoint_rollback / NORMAL | 0.242 / 0.221 | 0.248 / 0.252 | -6.6 / 4.5 | 0.684 / 0.668 | 0.169 / 0.168 | 0.0 / 0.0 → 0.0 / 0.0 | — |

### m3-pager

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| hot_16_pages / native-default | 1.872 / 1.841 | 1.875 / 1.865 | 12.5 / 5.4 | 0.933 / 0.869 | 1.750 / 1.620 | 24.0 / 24.0 → 24.0 / 24.0 | — |
| cyclic_64_pages_cache_8 / native-default | 1.128 / 1.142 | 1.105 / 1.112 | -3.0 / 2.1 | 2.462 / 2.587 | 2.720 / 2.877 | 24.0 / 24.0 → 24.0 / 24.0 | — |
| hot_16_pages_copy_range / native-default | 1.080 / 1.055 | 1.027 / 1.094 | -2.5 / 0.7 | 0.855 / 0.827 | 0.878 / 0.905 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| cyclic_64_pages_cache_8_copy_range / native-default | 1.089 / 1.107 | 1.085 / 1.120 | -0.2 / -0.3 | 2.496 / 2.453 | 2.708 / 2.747 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| batch_16_pages / NORMAL / native-default | 0.965 / 0.992 | 0.957 / 0.981 | 2.9 / -5.4 | 3.979 / 3.691 | 3.808 / 3.622 | 478.5 / 478.5 → 478.6 / 478.6 | — |
| growing_wal_300_commits / NORMAL / native-default | 1.390 / 1.428 | 1.482 / 1.421 | 4.8 / -0.7 | 1.761 / 1.630 | 2.610 / 2.316 | 84.8 / 84.8 → 84.9 / 84.9 | — |
| growing_wal_3000_commits / NORMAL / native-default | 1.364 / 1.386 | 1.365 / 1.379 | 0.2 / -0.3 | 18.048 / 17.804 | 24.642 / 24.545 | 80.5 / 80.5 → 80.5 / 80.5 | — |
| batch_16_pages / FULL / native-default | 1.050 / 0.995 | 1.045 / 1.006 | -1.7 / -2.5 | 6.359 / 6.587 | 6.643 / 6.628 | 478.5 / 478.5 → 478.6 / 478.6 | — |
| growing_wal_300_commits / FULL / native-default | 1.222 / 1.268 | 1.399 / 1.430 | 0.9 / 0.5 | 8.745 / 8.161 | 12.233 / 11.667 | 84.8 / 84.8 → 84.9 / 84.9 | — |
| growing_wal_3000_commits / FULL / native-default | 1.296 / 1.307 | 1.341 / 1.321 | -0.8 / -5.9 | 103.455 / 100.727 | 138.707 / 133.042 | 80.5 / 80.5 → 80.5 / 80.5 | — |
| batch_16_pages / FULL / conservative-psow-0 | 0.989 / 1.014 | 1.001 / 0.989 | 3.2 / -5.6 | 6.904 / 6.820 | 6.910 / 6.742 | 478.5 / 478.5 → 478.6 / 478.6 | — |
| growing_wal_300_commits / FULL / conservative-psow-0 | 1.074 / 1.077 | 1.104 / 1.096 | -5.0 / -0.4 | 11.447 / 11.232 | 12.641 / 12.312 | 84.8 / 84.8 → 84.9 / 84.9 | — |
| growing_wal_3000_commits / FULL / conservative-psow-0 | 1.068 / 1.082 | 1.073 / 1.122 | -13.8 / 4.8 | 124.917 / 122.757 | 134.071 / 137.789 | 80.5 / 80.5 → 80.5 / 80.5 | — |

### m4-btree

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| insert_3000_single_transaction / NORMAL | 0.918 / 0.999 | 1.035 / 1.012 | 67.1 / 3.0 | 0.576 / 0.377 | 0.596 / 0.381 | 85.6 / 85.6 → 85.6 / 85.6 | <1× |
| insert_3000_single_transaction / FULL | 0.930 / 0.962 | 0.968 / 0.884 | 16.8 / -2.6 | 0.507 / 0.465 | 0.490 / 0.411 | 85.6 / 85.6 → 85.6 / 85.6 | — |
| rowid_random_seek_copy_payload | 1.339 / 1.364 | 1.386 / 1.348 | 3.8 / 2.3 | 2.151 / 2.265 | 2.981 / 3.053 | 96.0 / 96.0 → 96.0 / 96.0 | — |
| cursor_scan_copy_payload | 1.585 / 1.604 | 1.668 / 1.793 | 0.9 / 17.5 | 0.214 / 0.229 | 0.356 / 0.410 | 96.1 / 96.1 → 96.1 / 96.1 | — |
| rowid_random_seek_owned_native_control | 0.961 / 0.945 | 0.994 / 0.960 | 2.1 / 4.2 | 2.947 / 3.043 | 2.929 / 2.923 | 96.0 / 96.0 → 96.0 / 96.0 | — |
| cursor_scan_owned_native_control | 0.542 / 0.602 | 0.561 / 0.578 | 0.2 / -4.7 | 0.624 / 0.610 | 0.350 / 0.353 | 96.1 / 96.1 → 96.1 / 96.1 | — |

### m4-indexes

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| integer_index_random_prefix_seek_copy_record | 1.391 / 1.418 | 1.416 / 1.416 | 2.2 / 0.8 | 0.257 / 0.256 | 0.363 / 0.362 | 32.0 / 32.0 → 32.0 / 32.0 | — |

### m4-indexes-owned

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| integer_index_owned_native_control | 1.146 / 1.130 | 1.164 / 1.156 | 2.6 / 1.0 | 0.315 / 0.315 | 0.367 / 0.364 | 32.0 / 32.0 → 32.0 / 32.0 | — |

### m5-prepare

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| aliased_expression / held_read / string | 1.135 / 1.120 | 1.129 / 1.104 | 0.6 / -0.6 | 0.434 / 0.443 | 0.490 / 0.489 | 1,552.0 / 1,552.0 → 1,552.0 / 1,552.0 | — |
| aliased_expression / held_read / preencoded_utf8 | 1.170 / 1.149 | 1.138 / 1.121 | -1.6 / -3.5 | 0.439 / 0.444 | 0.500 / 0.497 | 1,640.0 / 1,640.0 → 1,640.0 / 1,640.0 | — |
| aliased_expression / autocommit / string | 1.118 / 1.090 | 1.101 / 1.073 | 0.1 / -2.7 | 0.442 / 0.449 | 0.487 / 0.482 | 1,552.0 / 1,552.0 → 1,552.0 / 1,552.0 | — |
| aliased_expression / autocommit / preencoded_utf8 | 1.151 / 1.144 | 1.150 / 1.100 | -0.8 / -3.7 | 0.434 / 0.449 | 0.499 / 0.494 | 1,640.0 / 1,640.0 → 1,640.0 / 1,640.0 | — |
| unaliased_expression / held_read / string | 1.082 / 1.093 | 1.083 / 1.051 | -0.3 / -1.4 | 0.409 / 0.424 | 0.443 / 0.445 | 1,512.0 / 1,512.0 → 1,512.0 / 1,512.0 | — |
| unaliased_expression / held_read / preencoded_utf8 | 1.142 / 1.106 | 1.108 / 1.097 | -0.4 / -2.5 | 0.409 / 0.413 | 0.453 / 0.453 | 1,568.0 / 1,568.0 → 1,568.0 / 1,568.0 | — |
| unaliased_expression / autocommit / string | 1.105 / 1.075 | 1.082 / 1.068 | -0.3 / -2.5 | 0.410 / 0.414 | 0.444 / 0.442 | 1,512.0 / 1,512.0 → 1,512.0 / 1,512.0 | — |
| unaliased_expression / autocommit / preencoded_utf8 | 1.107 / 1.102 | 1.100 / 1.100 | -2.8 / -1.7 | 0.412 / 0.413 | 0.453 / 0.454 | 1,568.0 / 1,568.0 → 1,568.0 / 1,568.0 | — |
| table_point_query / held_read / string | 1.672 / 1.605 | 1.655 / 1.564 | -3.1 / -0.1 | 0.453 / 0.471 | 0.750 / 0.736 | 2,592.0 / 2,592.0 → 2,592.0 / 2,592.0 | — |
| table_point_query / held_read / preencoded_utf8 | 1.697 / 1.623 | 1.761 / 1.627 | 2.4 / 1.1 | 0.452 / 0.462 | 0.796 / 0.752 | 2,696.0 / 2,696.0 → 2,696.0 / 2,696.0 | — |
| table_point_query / autocommit / string | 1.656 / 1.608 | 1.662 / 1.566 | -1.9 / 0.5 | 0.450 / 0.473 | 0.748 / 0.740 | 2,592.0 / 2,592.0 → 2,592.0 / 2,592.0 | — |
| table_point_query / autocommit / preencoded_utf8 | 1.702 / 1.736 | 1.736 / 1.632 | 0.5 / -7.3 | 0.453 / 0.453 | 0.786 / 0.740 | 2,696.0 / 2,696.0 → 2,696.0 / 2,696.0 | — |
| wide_projection_16 / held_read / string | 1.387 / 1.354 | 1.358 / 1.287 | -4.3 / -4.9 | 3.409 / 3.420 | 4.628 / 4.403 | 9,656.0 / 9,656.0 → 9,656.0 / 9,656.0 | — |
| wide_projection_16 / held_read / preencoded_utf8 | 1.452 / 1.363 | 1.358 / 1.342 | -6.5 / -1.1 | 3.443 / 3.403 | 4.674 / 4.569 | 10,352.0 / 10,352.0 → 10,352.0 / 10,352.0 | — |
| wide_projection_16 / autocommit / string | 1.354 / 1.331 | 1.250 / 1.257 | 3.8 / -2.9 | 3.890 / 3.421 | 4.864 / 4.299 | 9,656.0 / 9,656.0 → 9,656.0 / 9,656.0 | — |
| wide_projection_16 / autocommit / preencoded_utf8 | 1.310 / 1.364 | 1.408 / 1.317 | 16.7 / -3.2 | 3.840 / 3.353 | 5.407 / 4.415 | 10,352.0 / 10,352.0 → 10,352.0 / 10,352.0 | — |
| named_projection_16 / held_read / string | 1.281 / 1.247 | 1.289 / 1.217 | 4.3 / -2.8 | 3.903 / 3.702 | 5.029 / 4.504 | 10,312.0 / 10,312.0 → 10,312.0 / 10,312.0 | — |
| named_projection_16 / held_read / preencoded_utf8 | 1.324 / 1.260 | 1.288 / 1.226 | 2.2 / -4.3 | 3.879 / 3.705 | 4.997 / 4.543 | 11,040.0 / 11,040.0 → 11,040.0 / 11,040.0 | — |
| named_projection_16 / autocommit / string | 1.300 / 1.275 | 1.301 / 1.236 | 3.1 / -2.9 | 3.850 / 3.701 | 5.011 / 4.574 | 10,312.0 / 10,312.0 → 10,312.0 / 10,312.0 | — |
| named_projection_16 / autocommit / preencoded_utf8 | 1.303 / 1.272 | 1.299 / 1.246 | 4.6 / -1.6 | 3.923 / 3.737 | 5.097 / 4.656 | 11,040.0 / 11,040.0 → 11,040.0 / 11,040.0 | — |
| named_projection_64 / held_read / string | 0.610 / 0.591 | 0.637 / 0.571 | 8.9 / -1.6 | 8.073 / 7.918 | 5.140 / 4.523 | 46,104.0 / 46,104.0 → 46,104.0 / 46,104.0 | — |
| named_projection_64 / held_read / preencoded_utf8 | 0.606 / 0.595 | 0.593 / 0.572 | 7.2 / -2.6 | 8.435 / 7.838 | 5.004 / 4.484 | 48,848.0 / 48,848.0 → 48,848.0 / 48,848.0 | — |
| named_projection_64 / autocommit / string | 0.607 / 0.587 | 0.617 / 0.564 | 17.7 / -2.6 | 8.947 / 7.880 | 5.516 / 4.446 | 46,104.0 / 46,104.0 → 46,104.0 / 46,104.0 | — |
| named_projection_64 / autocommit / preencoded_utf8 | 0.622 / 0.594 | 0.627 / 0.571 | 1.7 / -2.1 | 7.929 / 7.913 | 4.970 / 4.515 | 48,848.0 / 48,848.0 → 48,848.0 / 48,848.0 | — |
| table_query_24_indexes / held_read / string | 1.271 / 1.313 | 1.354 / 1.256 | 2.6 / -3.2 | 0.893 / 0.919 | 1.210 / 1.154 | 12,784.0 / 12,784.0 → 12,784.0 / 12,784.0 | — |
| table_query_24_indexes / held_read / preencoded_utf8 | 1.394 / 1.359 | 1.381 / 1.234 | -0.8 / -1.5 | 0.983 / 0.936 | 1.357 / 1.156 | 12,960.0 / 12,960.0 → 12,960.0 / 12,960.0 | — |
| table_query_24_indexes / autocommit / string | 1.358 / 1.372 | 1.371 / 1.259 | -3.0 / -0.5 | 0.917 / 0.936 | 1.257 / 1.179 | 12,784.0 / 12,784.0 → 12,784.0 / 12,784.0 | — |
| table_query_24_indexes / autocommit / preencoded_utf8 | 1.234 / 1.310 | 1.332 / 1.249 | 4.7 / 0.0 | 0.926 / 0.938 | 1.233 / 1.171 | 12,960.0 / 12,960.0 → 12,960.0 / 12,960.0 | — |
| first_statement_long_tail / held_read / string | 1.403 / 1.396 | 1.364 / 1.395 | 5.1 / -2.2 | 0.155 / 0.142 | 0.211 / 0.198 | 1,552.0 / 1,552.0 → 1,552.0 / 1,552.0 | — |
| first_statement_long_tail / held_read / preencoded_utf8 | 1.172 / 1.153 | 1.141 / 1.157 | 4.8 / -1.9 | 0.154 / 0.142 | 0.176 / 0.164 | 1,672.6 / 1,672.6 → 1,672.6 / 1,672.6 | — |
| first_statement_long_tail / autocommit / string | 1.402 / 1.386 | 1.390 / 1.387 | 5.8 / 1.5 | 0.153 / 0.146 | 0.213 / 0.203 | 1,552.0 / 1,552.0 → 1,552.0 / 1,552.0 | — |
| first_statement_long_tail / autocommit / preencoded_utf8 | 1.172 / 1.165 | 1.180 / 1.165 | 6.6 / 3.0 | 0.153 / 0.148 | 0.180 / 0.172 | 1,672.6 / 1,672.6 → 1,672.6 / 1,672.6 | — |
| first_statement_late_unicode_tail / held_read / string | 1.439 / 1.414 | 1.461 / 1.426 | 7.3 / -1.0 | 0.151 / 0.142 | 0.220 / 0.202 | 1,552.0 / 1,552.0 → 1,552.0 / 1,552.0 | — |
| first_statement_late_unicode_tail / held_read / preencoded_utf8 | 1.168 / 1.164 | 1.185 / 1.162 | 7.1 / -1.6 | 0.151 / 0.141 | 0.178 / 0.164 | 1,672.6 / 1,672.6 → 1,672.6 / 1,672.6 | — |
| first_statement_late_unicode_tail / autocommit / string | 1.427 / 1.418 | 1.434 / 1.433 | 7.3 / -1.2 | 0.153 / 0.141 | 0.220 / 0.202 | 1,552.0 / 1,552.0 → 1,552.0 / 1,552.0 | — |
| first_statement_late_unicode_tail / autocommit / preencoded_utf8 | 1.173 / 1.170 | 1.175 / 1.152 | 5.9 / -2.9 | 0.151 / 0.142 | 0.177 / 0.164 | 1,672.6 / 1,672.6 → 1,672.6 / 1,672.6 | — |
| first_statement_long_tail_read_sql / held_read / string / full SQL materialized | 1.399 / 1.403 | 1.390 / 1.404 | 6.3 / -1.4 | 0.153 / 0.141 | 0.212 / 0.199 | 1,552.0 / 1,552.0 → 1,552.0 / 1,552.0 | — |
| first_statement_long_tail_read_sql / held_read / preencoded_utf8 / full SQL materialized | 1.167 / 1.167 | 1.172 / 1.162 | 6.5 / -2.5 | 0.151 / 0.141 | 0.177 / 0.164 | 1,672.6 / 1,672.6 → 1,672.6 / 1,672.6 | — |
| first_statement_long_tail_read_sql / autocommit / string / full SQL materialized | 1.393 / 1.398 | 1.428 / 1.408 | 5.3 / 0.8 | 0.148 / 0.145 | 0.211 / 0.204 | 1,552.0 / 1,552.0 → 1,552.0 / 1,552.0 | — |
| first_statement_long_tail_read_sql / autocommit / preencoded_utf8 / full SQL materialized | 1.167 / 1.170 | 1.147 / 1.132 | 8.0 / -2.9 | 0.157 / 0.145 | 0.180 / 0.164 | 1,672.6 / 1,672.6 → 1,672.6 / 1,672.6 | — |
| first_statement_quoted_semicolon_tail / held_read / string | 1.700 / 1.663 | 1.683 / 1.689 | 4.8 / -1.3 | 0.107 / 0.100 | 0.180 / 0.170 | 1,440.0 / 1,440.0 → 1,440.0 / 1,440.0 | — |
| first_statement_quoted_semicolon_tail / held_read / preencoded_utf8 | 1.399 / 1.362 | 1.387 / 1.377 | 4.7 / -1.8 | 0.106 / 0.100 | 0.148 / 0.137 | 1,560.4 / 1,560.4 → 1,560.4 / 1,560.4 | — |
| first_statement_quoted_semicolon_tail / autocommit / string | 1.710 / 1.608 | 1.723 / 1.687 | 6.1 / -1.5 | 0.106 / 0.100 | 0.182 / 0.170 | 1,440.0 / 1,440.0 → 1,440.0 / 1,440.0 | — |
| first_statement_quoted_semicolon_tail / autocommit / preencoded_utf8 | 1.361 / 1.374 | 1.395 / 1.348 | 10.5 / -1.4 | 0.108 / 0.103 | 0.151 / 0.139 | 1,560.4 / 1,560.4 → 1,560.4 / 1,560.4 | — |

### m6-execution

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| prepared_expression_held_read | 1.187 / 1.249 | 1.215 / 1.292 | 2.6 / -0.2 | 0.901 / 0.832 | 1.094 / 1.075 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| prepared_expression_autocommit | 1.215 / 1.185 | 1.173 / 1.287 | -4.4 / 4.5 | 0.890 / 0.855 | 1.044 / 1.100 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| prepared_primary_key_lookup | 1.144 / 1.153 | 1.177 / 1.170 | 0.1 / -0.9 | 1.532 / 1.529 | 1.804 / 1.790 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| prepared_narrow_scan_ordered | 1.079 / 1.171 | 1.108 / 1.060 | -2.4 / -7.5 | 0.266 / 0.278 | 0.295 / 0.294 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| prepared_narrow_scan_unordered | 1.057 / 1.163 | 1.128 / 1.052 | 3.0 / -7.8 | 0.270 / 0.278 | 0.305 / 0.292 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| prepared_wide_projection_scan_unordered | 0.639 / 0.608 | 0.604 / 0.617 | -2.2 / -2.1 | 1.025 / 1.003 | 0.619 / 0.619 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| sparse_parameter_name_and_index | 0.356 / 0.373 | 0.374 / 0.398 | -4.0 / -0.1 | 0.145 / 0.137 | 0.054 / 0.054 | 0.0 / 0.0 → 0.0 / 0.0 | — |

### m7-dml

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| strict_checked_generated_unique_insert / NORMAL | 1.248 / 1.222 | 1.214 / 1.198 | -2.1 / 0.1 | 0.257 / 0.259 | 0.312 / 0.310 | 51.0 / 51.0 → 51.0 / 51.0 | — |
| after_insert_trigger_audit / NORMAL | 1.211 / 1.245 | 1.242 / 1.255 | -0.6 / -0.5 | 0.545 / 0.539 | 0.677 / 0.676 | 49.9 / 49.9 → 49.9 / 49.9 | — |
| indexed_update_same_rowid / NORMAL | 1.140 / 1.134 | 1.103 / 1.107 | -3.0 / -2.7 | 0.278 / 0.279 | 0.307 / 0.309 | 3.5 / 3.5 → 3.5 / 3.5 | — |
| indexed_update_changed_rowid / NORMAL | 1.262 / 1.251 | 1.249 / 1.245 | -0.3 / -0.1 | 0.343 / 0.345 | 0.429 / 0.429 | 3.4 / 3.4 → 3.4 / 3.4 | — |
| foreign_key_parent_lookup_insert / NORMAL | 1.113 / 1.077 | 1.096 / 1.096 | -2.2 / 0.6 | 0.097 / 0.097 | 0.106 / 0.106 | 36.8 / 36.8 → 36.8 / 36.8 | — |
| indexed_update_interior_pages / NORMAL | 1.019 / 1.033 | 1.031 / 1.032 | -1.8 / 0.2 | 6.241 / 6.290 | 6.434 / 6.492 | 94.8 / 94.8 → 94.8 / 94.8 | — |
| indexed_update_moving_rowids / NORMAL | 1.236 / 1.218 | 1.198 / 1.201 | -1.1 / -1.2 | 8.200 / 8.182 | 9.823 / 9.824 | 182.2 / 182.2 → 182.2 / 182.2 | — |
| indexed_update_all_values_changed / NORMAL | 1.186 / 1.177 | 1.197 / 1.167 | 1.9 / -2.2 | 0.276 / 0.272 | 0.331 / 0.318 | 3.5 / 3.5 → 3.5 / 3.5 | — |
| indexed_update_interior_all_values_changed / NORMAL | 1.293 / 1.287 | 1.303 / 1.274 | 0.5 / -1.6 | 6.425 / 6.501 | 8.373 / 8.283 | 153.0 / 153.0 → 153.0 / 153.0 | — |
| update_with_unaffected_index / NORMAL | 1.393 / 1.400 | 1.339 / 1.344 | -1.8 / -6.3 | 0.165 / 0.162 | 0.221 / 0.217 | 2.8 / 2.8 → 2.8 / 2.8 | — |

### m7-dml-long

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| indexed_update_same_rowid / NORMAL | 1.191 / 1.184 | 1.133 / 1.118 | -2.5 / -5.3 | 35.192 / 34.339 | 39.870 / 38.402 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| indexed_update_changed_rowid / NORMAL | 1.277 / 1.257 | 1.257 / 1.234 | -2.4 / -3.2 | 40.898 / 41.210 | 51.410 / 50.856 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| indexed_update_interior_pages / NORMAL | 1.150 / 1.146 | 1.135 / 1.110 | 0.2 / -2.8 | 47.744 / 47.301 | 54.194 / 52.492 | 97.4 / 97.4 → 97.4 / 97.4 | — |
| indexed_update_moving_rowids / NORMAL | 1.112 / 1.110 | 1.080 / 1.075 | -2.9 / -2.7 | 63.567 / 63.544 | 68.642 / 68.340 | 225.3 / 225.3 → 225.3 / 225.3 | — |
| indexed_update_all_values_changed / NORMAL | 1.198 / 1.184 | 1.131 / 1.136 | -5.9 / -5.4 | 34.171 / 33.785 | 38.630 / 38.393 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| indexed_update_interior_all_values_changed / NORMAL | 1.199 / 1.185 | 1.177 / 1.160 | -1.4 / -4.4 | 47.514 / 46.259 | 55.904 / 53.640 | 104.8 / 104.8 → 104.8 / 104.8 | — |
| update_with_unaffected_index / NORMAL | 1.416 / 1.399 | 1.308 / 1.295 | -8.6 / -7.5 | 20.591 / 20.823 | 26.932 / 26.965 | 0.0 / 0.0 → 0.0 / 0.0 | — |

### m7-maintenance

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| blob_write_32_bytes_in_64k / NORMAL | 0.368 / 0.086 | 0.355 / 0.388 | -4.3 / 3.5 | 0.075 / 0.073 | 0.027 / 0.028 | 9.4 / 9.4 → 9.4 / 9.4 | — |
| add_nullable_column_128_rows / NORMAL | 1.014 / 1.098 | 1.039 / 1.122 | -7.3 / 1.7 | 0.108 / 0.109 | 0.113 / 0.122 | 26,300.0 / 26,300.0 → 26,516.0 / 26,516.0 | — |
| add_nullable_column_1000_rows / NORMAL | 1.034 / 0.868 | 0.909 / 0.994 | -13.9 / 10.7 | 0.108 / 0.110 | 0.099 / 0.109 | 26,300.0 / 26,300.0 → 26,516.0 / 26,516.0 | — |
| create_index_with_two_existing_indexes / NORMAL | 1.122 / 1.166 | 1.167 / 1.161 | -7.0 / -0.1 | 0.093 / 0.091 | 0.109 / 0.105 | 213,992.0 / 213,992.0 → 213,992.0 / 213,992.0 | — |
| create_index_shuffled_keys / NORMAL | 1.186 / 1.098 | 1.103 / 1.169 | 68.0 / -13.2 | 0.218 / 0.102 | 0.241 / 0.119 | 214,032.0 / 214,032.0 → 214,032.0 / 214,032.0 | — |

### sql

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| prepare_finalize / NORMAL | 1.144 / 1.129 | 1.196 / 1.171 | -0.6 / 5.4 | 0.994 / 1.051 | 1.188 / 1.231 | 1,512.0 / 1,512.0 → 1,512.0 / 1,512.0 | — |
| prepared_primary_key_lookup / NORMAL | 1.119 / 1.140 | 1.140 / 1.137 | 0.8 / -2.0 | 1.600 / 1.579 | 1.824 / 1.796 | 0.2 / 0.2 → 0.2 / 0.2 | — |
| batched_insert / NORMAL | 1.200 / 1.257 | 1.253 / 1.228 | -1.1 / -5.8 | 0.194 / 0.194 | 0.242 / 0.238 | 27.4 / 27.4 → 27.4 / 27.4 | — |
| batched_insert / FULL | 1.232 / 1.174 | 1.228 / 1.207 | 5.7 / -1.7 | 0.242 / 0.225 | 0.297 / 0.271 | 27.4 / 27.4 → 27.4 / 27.4 | — |
| single_insert_commits / NORMAL | 1.320 / 1.328 | 1.272 / 1.316 | -2.9 / -7.0 | 0.642 / 0.594 | 0.817 / 0.781 | 87.4 / 87.4 → 87.4 / 87.4 | — |
| single_insert_commits / FULL | 1.110 / 1.197 | 1.250 / 1.167 | -2.7 / -3.5 | 3.318 / 3.510 | 4.149 / 4.097 | 87.4 / 87.4 → 87.4 / 87.4 | <1.2× |

### queries

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| scan / prepare | 1.692 / 1.672 | 1.665 / 1.730 | 1.1 / 6.1 | 0.155 / 0.157 | 0.258 / 0.271 | 2,432.0 / 2,432.0 → 2,432.0 / 2,432.0 | — |
| scan / execute | 0.814 / 0.763 | 0.818 / 0.829 | -4.3 / 0.9 | 1.201 / 1.201 | 0.983 / 0.995 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| aggregate / prepare | 2.721 / 2.662 | 2.653 / 2.771 | -0.6 / 3.9 | 0.300 / 0.295 | 0.797 / 0.817 | 6,880.0 / 6,880.0 → 6,880.0 / 6,880.0 | — |
| aggregate / execute | 1.549 / 1.635 | 1.520 / 1.616 | -0.3 / 1.9 | 0.361 / 0.350 | 0.548 / 0.565 | 26,704.0 / 26,704.0 → 26,704.0 / 26,704.0 | — |
| sort_top100 / prepare | 1.849 / 1.866 | 1.829 / 1.874 | 2.6 / 2.0 | 0.237 / 0.229 | 0.434 / 0.430 | 4,352.0 / 4,352.0 → 4,352.0 / 4,352.0 | — |
| sort_top100 / execute | 2.021 / 1.929 | 1.963 / 1.975 | -1.5 / 1.0 | 0.631 / 0.625 | 1.239 / 1.234 | 23,384.0 / 23,384.0 → 23,384.0 / 23,384.0 | — |
| join / prepare | 5.008 / 4.797 | 4.483 / 4.672 | -5.1 / 1.2 | 0.360 / 0.356 | 1.616 / 1.663 | 12,880.0 / 12,880.0 → 12,880.0 / 12,880.0 | — |
| join / execute | 2.335 / 2.302 | 2.286 / 2.262 | -1.0 / -1.0 | 0.238 / 0.239 | 0.544 / 0.540 | 131,056.0 / 131,056.0 → 131,056.0 / 131,056.0 | — |
| left_join / prepare | 3.636 / 3.562 | 3.640 / 3.468 | -2.2 / 0.2 | 0.256 / 0.271 | 0.930 / 0.939 | 7,472.0 / 7,472.0 → 7,472.0 / 7,472.0 | — |
| left_join / execute | 2.394 / 2.349 | 2.331 / 2.316 | -3.1 / -4.5 | 0.025 / 0.025 | 0.057 / 0.057 | 17,776.0 / 17,776.0 → 17,776.0 / 17,776.0 | — |
| full_join / prepare | 2.890 / 2.738 | 2.885 / 2.838 | -8.7 / -2.1 | 0.340 / 0.321 | 0.980 / 0.912 | 7,448.0 / 7,448.0 → 7,448.0 / 7,448.0 | — |
| full_join / execute | 1.463 / 1.480 | 1.545 / 1.468 | -10.1 / -1.6 | 1.245 / 1.258 | 1.924 / 1.847 | 1,941,616.0 / 1,941,616.0 → 1,941,616.0 / 1,941,616.0 | — |
| distinct_collation / prepare | 2.125 / 1.879 | 1.936 / 1.920 | -10.8 / -1.9 | 0.186 / 0.189 | 0.360 / 0.363 | 3,960.0 / 3,960.0 → 3,960.0 / 3,960.0 | — |
| distinct_collation / execute | 0.961 / 0.952 | 0.992 / 0.988 | 2.7 / 3.1 | 1.776 / 1.769 | 1.761 / 1.748 | 187,352.0 / 187,352.0 → 187,352.0 / 187,352.0 | — |
| covering_range / prepare | 2.123 / 2.094 | 2.149 / 2.301 | -0.4 / 17.4 | 0.315 / 0.343 | 0.677 / 0.788 | 5,392.0 / 5,392.0 → 5,392.0 / 5,392.0 | — |
| covering_range / execute | 1.987 / 1.974 | 1.885 / 1.909 | -2.0 / 5.0 | 0.016 / 0.017 | 0.030 / 0.032 | 5,832.0 / 5,832.0 → 5,832.0 / 5,832.0 | — |
| expression_index / prepare | 2.211 / 2.179 | 2.138 / 2.013 | 0.3 / 4.7 | 0.183 / 0.197 | 0.391 / 0.396 | 3,856.0 / 3,856.0 → 3,856.0 / 3,856.0 | — |
| expression_index / execute | 1.947 / 1.871 | 1.828 / 1.730 | -1.2 / -11.9 | 0.046 / 0.048 | 0.084 / 0.083 | 9,704.0 / 9,704.0 → 9,704.0 / 9,704.0 | — |
| partial_index / prepare | 2.345 / 2.284 | 2.310 / 2.418 | 0.5 / 1.7 | 0.230 / 0.217 | 0.531 / 0.525 | 4,568.0 / 4,568.0 → 4,568.0 / 4,568.0 | — |
| partial_index / execute | 1.989 / 2.054 | 1.907 / 2.030 | -1.3 / 0.2 | 0.130 / 0.122 | 0.248 / 0.247 | 4,336.0 / 4,336.0 → 4,336.0 / 4,336.0 | — |
| or_in / prepare | 1.980 / 1.977 | 1.981 / 2.007 | -2.7 / 7.7 | 0.373 / 0.401 | 0.739 / 0.806 | 7,776.0 / 7,776.0 → 7,776.0 / 7,776.0 | <2× |
| or_in / execute | 2.045 / 2.074 | 2.050 / 2.069 | -1.9 / 14.9 | 0.103 / 0.118 | 0.212 / 0.243 | 29,104.0 / 29,104.0 → 29,104.0 / 29,104.0 | — |
| correlated_subquery / prepare | 2.973 / 2.944 | 3.033 / 3.063 | 2.3 / 6.1 | 0.344 / 0.361 | 1.043 / 1.105 | 9,512.0 / 9,512.0 → 9,512.0 / 9,512.0 | — |
| correlated_subquery / execute | 2.028 / 2.018 | 1.972 / 1.970 | -0.7 / 1.4 | 0.296 / 0.304 | 0.583 / 0.599 | 236,816.0 / 236,816.0 → 236,816.0 / 236,816.0 | — |
| derived_table / prepare | 2.912 / 2.883 | 2.893 / 3.056 | 1.2 / 23.2 | 0.458 / 0.518 | 1.325 / 1.583 | 11,640.0 / 11,640.0 → 11,640.0 / 11,640.0 | — |
| derived_table / execute | 2.256 / 2.182 | 2.193 / 2.124 | -4.0 / -4.4 | 0.243 / 0.250 | 0.533 / 0.531 | 34,992.0 / 34,992.0 → 34,992.0 / 34,992.0 | — |
| union_all / prepare | 2.961 / 2.883 | 2.986 / 2.998 | -0.1 / 16.8 | 0.236 / 0.275 | 0.705 / 0.825 | 8,248.0 / 8,248.0 → 8,248.0 / 8,248.0 | — |
| union_all / execute | 2.917 / 2.836 | 2.827 / 2.837 | -6.9 / -1.9 | 0.020 / 0.020 | 0.056 / 0.058 | 8,616.0 / 8,616.0 → 8,616.0 / 8,616.0 | — |
| intersect / prepare | 2.640 / 2.596 | 2.659 / 2.843 | -1.8 / 9.0 | 0.371 / 0.376 | 0.988 / 1.070 | 11,072.0 / 11,072.0 → 11,072.0 / 11,072.0 | — |
| intersect / execute | 0.481 / 0.482 | 0.472 / 0.477 | -1.1 / 0.7 | 0.204 / 0.207 | 0.096 / 0.099 | 23,040.0 / 23,040.0 → 23,040.0 / 23,040.0 | — |
| cte_materialized / prepare | 2.525 / 2.557 | 2.468 / 2.539 | -1.3 / 3.1 | 0.793 / 0.789 | 1.957 / 2.003 | 18,728.0 / 18,728.0 → 18,728.0 / 18,728.0 | — |
| cte_materialized / execute | 1.661 / 1.603 | 1.584 / 1.580 | -1.2 / 1.3 | 0.398 / 0.407 | 0.630 / 0.643 | 69,552.0 / 69,552.0 → 69,552.0 / 69,552.0 | — |
| recursive_cte / prepare | 3.230 / 2.878 | 2.862 / 3.102 | -19.1 / 5.0 | 0.377 / 0.372 | 1.078 / 1.154 | 14,040.0 / 14,040.0 → 14,040.0 / 14,040.0 | — |
| recursive_cte / execute | 1.364 / 1.334 | 1.312 / 1.317 | -13.5 / 0.4 | 0.143 / 0.146 | 0.187 / 0.193 | 69,616.0 / 69,616.0 → 69,616.0 / 69,616.0 | — |
| window_rank / prepare | 1.307 / 1.267 | 1.296 / 1.339 | -2.1 / 3.5 | 0.586 / 0.591 | 0.759 / 0.791 | 6,720.0 / 6,720.0 → 6,720.0 / 6,720.0 | — |
| window_rank / execute | 1.546 / 1.529 | 1.404 / 1.388 | -9.6 / -5.2 | 1.532 / 1.596 | 2.150 / 2.215 | 1,262,808.0 / 1,262,808.0 → 1,262,808.0 / 1,262,808.0 | — |
| window_frame / prepare | 1.456 / 1.441 | 1.464 / 1.468 | 0.2 / 3.2 | 0.527 / 0.543 | 0.771 / 0.798 | 7,312.0 / 7,312.0 → 7,312.0 / 7,312.0 | — |
| window_frame / execute | 1.111 / 1.115 | 1.065 / 1.069 | -3.0 / -0.3 | 0.092 / 0.095 | 0.098 / 0.101 | 54,808.0 / 54,808.0 → 54,808.0 / 54,808.0 | — |

### builtins

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| core_text / prepare | 2.260 / 2.191 | 2.122 / 2.210 | -6.3 / 1.5 | 0.313 / 0.314 | 0.664 / 0.694 | 6,280.0 / 6,280.0 → 6,280.0 / 6,280.0 | — |
| core_text / execute | 1.028 / 1.016 | 1.084 / 1.054 | -0.8 / 0.7 | 2.931 / 2.958 | 3.176 / 3.119 | 196,608.0 / 196,608.0 → 196,608.0 / 196,608.0 | — |
| core_numeric / prepare | 2.311 / 2.229 | 2.229 / 2.246 | -6.1 / 0.9 | 0.321 / 0.325 | 0.715 / 0.729 | 6,264.0 / 6,264.0 → 6,264.0 / 6,264.0 | — |
| core_numeric / execute | 1.003 / 0.980 | 0.985 / 1.033 | -3.8 / 0.1 | 2.759 / 2.745 | 2.718 / 2.835 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| concat / prepare | 1.945 / 1.908 | 1.911 / 1.931 | -5.8 / -1.7 | 0.185 / 0.182 | 0.354 / 0.351 | 3,704.0 / 3,704.0 → 3,704.0 / 3,704.0 | — |
| concat / execute | 1.075 / 1.043 | 1.081 / 1.074 | -4.6 / -0.7 | 1.774 / 1.784 | 1.917 / 1.916 | 212,992.0 / 212,992.0 → 212,992.0 / 212,992.0 | — |
| unicode / prepare | 2.333 / 2.364 | 2.390 / 2.385 | -3.4 / -0.3 | 0.281 / 0.287 | 0.672 / 0.684 | 6,552.0 / 6,552.0 → 6,552.0 / 6,552.0 | — |
| unicode / execute | 1.434 / 1.377 | 1.465 / 1.460 | -0.5 / 1.0 | 2.031 / 2.028 | 2.977 / 2.961 | 328,096.0 / 328,096.0 → 328,096.0 / 328,096.0 | — |
| format_integer / prepare | 2.001 / 2.051 | 2.024 / 2.067 | 0.7 / 2.8 | 0.168 / 0.170 | 0.341 / 0.350 | 3,592.0 / 3,592.0 → 3,592.0 / 3,592.0 | — |
| format_integer / execute | 1.614 / 1.562 | 1.617 / 1.657 | 0.2 / 3.1 | 1.845 / 1.842 | 2.984 / 3.054 | 163,840.0 / 163,840.0 → 163,840.0 / 163,840.0 | — |
| format_real / prepare | 1.844 / 1.840 | 1.753 / 1.844 | -1.6 / 3.5 | 0.218 / 0.213 | 0.383 / 0.394 | 3,880.0 / 3,880.0 → 3,880.0 / 3,880.0 | — |
| format_real / execute | 1.965 / 1.977 | 1.929 / 1.973 | -2.1 / -1.1 | 2.238 / 2.201 | 4.317 / 4.343 | 110,024.0 / 110,024.0 → 110,024.0 / 110,024.0 | — |
| date_parse / prepare | 1.830 / 1.798 | 1.744 / 1.815 | -1.7 / 0.8 | 0.292 / 0.288 | 0.509 / 0.523 | 5,776.0 / 5,776.0 → 5,776.0 / 5,776.0 | — |
| date_parse / execute | 1.537 / 1.537 | 1.570 / 1.615 | 1.1 / 1.7 | 3.178 / 3.100 | 4.990 / 5.006 | 393,216.0 / 393,216.0 → 393,216.0 / 393,216.0 | <1.6× |
| date_format / prepare | 1.709 / 1.690 | 1.627 / 1.729 | -2.6 / -2.1 | 0.228 / 0.219 | 0.371 / 0.379 | 4,536.0 / 4,536.0 → 4,536.0 / 4,536.0 | — |
| date_format / execute | 1.150 / 1.111 | 1.079 / 1.115 | -3.7 / 1.5 | 5.763 / 5.634 | 6.220 / 6.281 | 390,480.0 / 390,480.0 → 390,480.0 / 390,480.0 | — |
| date_diff / prepare | 1.851 / 1.825 | 1.835 / 1.896 | -2.6 / 1.6 | 0.238 / 0.238 | 0.437 / 0.452 | 5,200.0 / 5,200.0 → 5,200.0 / 5,200.0 | — |
| date_diff / execute | 1.235 / 1.219 | 1.235 / 1.233 | 1.3 / -1.8 | 1.183 / 1.153 | 1.461 / 1.422 | 632.0 / 632.0 → 632.0 / 632.0 | — |
| json_text_extract / prepare | 1.921 / 1.859 | 1.882 / 1.911 | -0.2 / 1.3 | 0.227 / 0.224 | 0.427 / 0.428 | 3,992.0 / 3,992.0 → 3,992.0 / 3,992.0 | — |
| json_text_extract / execute | 1.685 / 1.679 | 1.710 / 1.670 | 0.3 / -2.9 | 4.227 / 4.226 | 7.228 / 7.056 | 467,440.0 / 467,440.0 → 467,440.0 / 467,440.0 | — |
| jsonb_extract / prepare | 1.959 / 1.970 | 1.884 / 2.042 | -1.9 / 3.7 | 0.220 / 0.216 | 0.413 / 0.441 | 4,016.0 / 4,016.0 → 4,016.0 / 4,016.0 | <2× |
| jsonb_extract / execute | 1.448 / 1.452 | 1.478 / 1.441 | 0.6 / -0.3 | 2.400 / 2.458 | 3.547 / 3.542 | 278,528.0 / 278,528.0 → 278,528.0 / 278,528.0 | — |
| json_operators / prepare | 1.767 / 1.675 | 1.674 / 1.784 | -1.5 / 3.5 | 0.180 / 0.177 | 0.301 / 0.316 | 3,944.0 / 3,944.0 → 3,944.0 / 3,944.0 | — |
| json_operators / execute | 1.736 / 1.748 | 1.717 / 1.744 | -0.4 / -0.9 | 4.668 / 4.581 | 8.016 / 7.990 | 1,171,952.0 / 1,171,952.0 → 1,171,952.0 / 1,171,952.0 | — |
| json_construct / prepare | 1.932 / 1.914 | 1.874 / 1.934 | 1.8 / 2.5 | 0.256 / 0.250 | 0.479 / 0.484 | 5,024.0 / 5,024.0 → 5,024.0 / 5,024.0 | — |
| json_construct / execute | 1.772 / 1.755 | 1.717 / 1.697 | -4.8 / -5.0 | 2.209 / 2.210 | 3.794 / 3.751 | 819,200.0 / 819,200.0 → 819,200.0 / 819,200.0 | — |
| jsonb_construct / prepare | 1.843 / 1.889 | 1.884 / 1.957 | -1.4 / 2.6 | 0.248 / 0.247 | 0.468 / 0.484 | 4,384.0 / 4,384.0 → 4,384.0 / 4,384.0 | — |
| jsonb_construct / execute | 1.285 / 1.279 | 1.308 / 1.301 | -0.7 / 0.7 | 3.325 / 3.371 | 4.348 / 4.385 | 819,200.0 / 819,200.0 → 819,200.0 / 819,200.0 | — |
| json_validate / prepare | 2.170 / 2.143 | 2.086 / 2.191 | 0.9 / 2.1 | 0.246 / 0.239 | 0.512 / 0.524 | 4,376.0 / 4,376.0 → 4,376.0 / 4,376.0 | — |
| json_validate / execute | 1.624 / 1.568 | 1.544 / 1.590 | -2.8 / -1.2 | 5.068 / 4.963 | 7.825 / 7.894 | 664,048.0 / 664,048.0 → 664,048.0 / 664,048.0 | — |
| json5 / prepare | 1.868 / 1.850 | 1.832 / 1.878 | -2.5 / 7.2 | 0.227 / 0.235 | 0.415 / 0.441 | 4,880.0 / 4,880.0 → 4,880.0 / 4,880.0 | — |
| json5 / execute | 1.226 / 1.290 | 1.198 / 1.258 | 1.0 / -0.9 | 1.292 / 1.226 | 1.548 / 1.543 | 592.0 / 592.0 → 592.0 / 592.0 | — |
| json_mutate / prepare | 2.135 / 2.106 | 2.106 / 2.106 | -2.8 / 1.5 | 0.240 / 0.252 | 0.506 / 0.530 | 4,688.0 / 4,688.0 → 4,688.0 / 4,688.0 | — |
| json_mutate / execute | 1.927 / 1.876 | 1.887 / 1.869 | -0.3 / 1.5 | 7.544 / 7.589 | 14.234 / 14.182 | 2,007,536.0 / 2,007,536.0 → 2,007,536.0 / 2,007,536.0 | — |
| jsonb_mutate / prepare | 2.051 / 2.048 | 2.066 / 2.084 | -3.3 / 1.9 | 0.250 / 0.257 | 0.517 / 0.536 | 4,760.0 / 4,760.0 → 4,760.0 / 4,760.0 | — |
| jsonb_mutate / execute | 1.790 / 1.814 | 1.768 / 1.800 | -0.9 / -0.6 | 3.987 / 3.924 | 7.049 / 7.065 | 1,064,960.0 / 1,064,960.0 → 1,064,960.0 / 1,064,960.0 | — |
| json_patch / prepare | 2.032 / 1.965 | 1.977 / 2.051 | -2.3 / 2.1 | 0.146 / 0.143 | 0.288 / 0.293 | 3,496.0 / 3,496.0 → 3,496.0 / 3,496.0 | — |
| json_patch / execute | 1.886 / 1.904 | 1.928 / 1.914 | -2.0 / -0.5 | 4.662 / 4.664 | 8.990 / 8.929 | 1,270,520.0 / 1,270,520.0 → 1,270,520.0 / 1,270,520.0 | — |
| json_insert_array / prepare | 2.027 / 2.043 | 2.008 / 2.041 | -0.2 / 2.8 | 0.251 / 0.252 | 0.504 / 0.514 | 4,616.0 / 4,616.0 → 4,616.0 / 4,616.0 | — |
| json_insert_array / execute | 1.804 / 1.793 | 1.782 / 1.815 | -1.1 / 0.1 | 7.086 / 6.946 | 12.624 / 12.606 | 1,789,640.0 / 1,789,640.0 → 1,789,640.0 / 1,789,640.0 | — |
| json_pretty / prepare | 2.756 / 2.746 | 2.717 / 2.858 | -3.2 / 3.5 | 0.174 / 0.168 | 0.474 / 0.481 | 4,784.0 / 4,784.0 → 4,784.0 / 4,784.0 | — |
| json_pretty / execute | 1.885 / 1.923 | 1.984 / 1.997 | 0.2 / 1.5 | 0.571 / 0.565 | 1.133 / 1.128 | 121,416.0 / 121,416.0 → 121,416.0 / 121,416.0 | — |
| json_aggregate / prepare | 2.488 / 2.448 | 2.429 / 2.206 | -2.6 / 0.2 | 0.398 / 0.442 | 0.968 / 0.976 | 7,624.0 / 7,624.0 → 7,624.0 / 7,624.0 | — |
| json_aggregate / execute | 1.497 / 1.522 | 1.492 / 1.477 | -2.3 / -2.4 | 5.556 / 5.606 | 8.292 / 8.280 | 2,029,584.0 / 2,029,584.0 → 2,029,584.0 / 2,029,584.0 | — |
| jsonb_aggregate / prepare | 2.438 / 2.445 | 2.407 / 2.409 | 0.5 / 1.2 | 0.398 / 0.407 | 0.957 / 0.979 | 7,656.0 / 7,656.0 → 7,656.0 / 7,656.0 | — |
| jsonb_aggregate / execute | 1.600 / 1.611 | 1.585 / 1.600 | -2.5 / -1.2 | 5.795 / 5.774 | 9.185 / 9.237 | 2,078,720.0 / 2,078,720.0 → 2,078,720.0 / 2,078,720.0 | — |
| json_window / prepare | 1.542 / 1.508 | 1.489 / 1.525 | 1.0 / 1.7 | 0.491 / 0.487 | 0.731 / 0.744 | 6,496.0 / 6,496.0 → 6,496.0 / 6,496.0 | — |
| json_window / execute | 1.322 / 1.306 | 1.268 / 1.226 | -5.1 / -4.8 | 0.148 / 0.152 | 0.188 / 0.187 | 67,880.0 / 67,880.0 → 67,880.0 / 67,880.0 | — |
| json_each / prepare | 6.009 / 5.655 | 5.666 / 5.841 | -5.2 / -1.2 | 0.335 / 0.321 | 1.895 / 1.875 | 13,296.0 / 13,296.0 → 13,296.0 / 13,296.0 | — |
| json_each / execute | 2.466 / 2.389 | 2.440 / 2.539 | -1.2 / -1.8 | 0.182 / 0.174 | 0.445 / 0.442 | 55,672.0 / 55,672.0 → 55,672.0 / 55,672.0 | — |
| json_tree / prepare | 5.812 / 5.584 | 5.793 / 5.634 | -3.3 / -0.9 | 0.313 / 0.320 | 1.813 / 1.800 | 12,832.0 / 12,832.0 → 12,832.0 / 12,832.0 | — |
| json_tree / execute | 1.506 / 1.470 | 1.571 / 1.569 | -3.8 / -0.0 | 0.264 / 0.268 | 0.414 / 0.420 | 71,256.0 / 71,256.0 → 71,256.0 / 71,256.0 | — |
| jsonb_each / prepare | 3.943 / 3.944 | 3.926 / 3.973 | 0.5 / 0.9 | 0.174 / 0.171 | 0.683 / 0.681 | 6,520.0 / 6,520.0 → 6,520.0 / 6,520.0 | — |
| jsonb_each / execute | 2.389 / 2.361 | 2.389 / 2.400 | 0.0 / -1.2 | 0.004 / 0.004 | 0.009 / 0.008 | 3,752.0 / 3,752.0 → 3,752.0 / 3,752.0 | — |
| jsonb_tree / prepare | 3.930 / 3.945 | 4.005 / 4.018 | 1.3 / 3.8 | 0.171 / 0.171 | 0.684 / 0.689 | 6,520.0 / 6,520.0 → 6,520.0 / 6,520.0 | — |
| jsonb_tree / execute | 1.800 / 1.817 | 1.767 / 1.733 | -1.9 / -4.6 | 0.006 / 0.006 | 0.011 / 0.010 | 4,096.0 / 4,096.0 → 4,096.0 / 4,096.0 | — |
| pragma_tables / prepare | 2.392 / 2.341 | 2.485 / 2.396 | 2.8 / 8.6 | 0.258 / 0.271 | 0.640 / 0.649 | 6,032.0 / 6,032.0 → 6,032.0 / 6,032.0 | — |
| pragma_tables / execute | 1.416 / 1.435 | 1.400 / 1.456 | -1.1 / 2.2 | 0.013 / 0.013 | 0.018 / 0.018 | 6,576.0 / 6,576.0 → 6,576.0 / 6,576.0 | — |
| pragma_indexes / prepare | 3.260 / 3.231 | 3.215 / 3.212 | -1.0 / 4.9 | 0.287 / 0.296 | 0.923 / 0.950 | 7,576.0 / 7,576.0 → 7,576.0 / 7,576.0 | — |
| pragma_indexes / execute | 1.535 / 1.661 | 1.442 / 1.438 | -4.6 / -4.6 | 0.013 / 0.013 | 0.019 / 0.019 | 7,680.0 / 7,680.0 → 7,680.0 / 7,680.0 | — |

### api

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| scalar_callback | 1.721 / 1.637 | 1.652 / 1.748 | 8.3 / -0.7 | 0.676 / 0.589 | 1.117 / 1.029 | 0.2 / 0.2 → 0.2 / 0.2 | — |
| aggregate_callback | 2.094 / 2.022 | 2.036 / 1.984 | -2.0 / -1.8 | 1.096 / 1.124 | 2.232 / 2.230 | 3,819.0 / 3,819.0 → 3,819.0 / 3,819.0 | — |
| window_callback | 1.184 / 1.234 | 1.207 / 1.193 | -0.6 / -1.4 | 3.946 / 4.023 | 4.761 / 4.798 | 691,094.8 / 691,094.8 → 691,094.8 / 691,094.8 | — |
| custom_collation_sort | 2.138 / 2.025 | 2.088 / 2.070 | -0.9 / 2.9 | 4.631 / 4.642 | 9.669 / 9.611 | 39,421.9 / 39,421.9 → 39,421.9 / 39,421.9 | — |
| bind_and_columns | 1.023 / 1.020 | 0.986 / 1.032 | 1.8 / 4.4 | 1.220 / 1.171 | 1.203 / 1.208 | 64.1 / 64.1 → 64.1 / 64.1 | — |
| column_metadata | 0.278 / 0.299 | 0.283 / 0.289 | 4.1 / -1.0 | 0.754 / 0.700 | 0.213 / 0.202 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| trace_scan | 1.277 / 1.198 | 1.176 / 1.177 | -6.0 / 0.4 | 0.691 / 0.702 | 0.812 / 0.826 | 49.6 / 49.6 → 49.6 / 49.6 | — |
| progress_scan | 1.095 / 1.127 | 1.066 / 1.060 | -2.5 / -4.2 | 0.680 / 0.688 | 0.725 / 0.729 | 145.6 / 145.6 → 145.6 / 145.6 | — |
| client_data | 1.291 / 1.427 | 1.272 / 1.250 | -11.6 / -2.6 | 0.386 / 0.425 | 0.491 / 0.531 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| format_helper | 1.616 / 1.579 | 1.533 / 1.472 | 3.3 / -1.2 | 0.577 / 0.601 | 0.885 / 0.884 | 216.0 / 216.0 → 216.0 / 216.0 | — |
| custom_collation_distinct | 1.742 / 1.717 | 1.737 / 1.726 | -1.8 / -2.1 | 1.053 / 1.048 | 1.829 / 1.809 | 139,420.0 / 139,420.0 → 139,420.0 / 139,420.0 | — |
| scalar_callback_scan | 2.440 / 2.361 | 2.261 / 2.301 | -2.4 / -0.2 | 2.914 / 2.933 | 6.589 / 6.750 | 21.7 / 21.7 → 21.7 / 21.7 | — |
| multiple_window_callbacks | 1.168 / 1.175 | 1.070 / 1.084 | -9.6 / -9.2 | 8.252 / 8.337 | 8.832 / 9.034 | 1,249,918.8 / 1,249,918.8 → 1,249,918.8 / 1,249,918.8 | — |
| custom_collation_partitions | 1.381 / 1.407 | 1.409 / 1.370 | 1.3 / -1.5 | 2.687 / 2.781 | 3.785 / 3.809 | 1,223,733.6 / 1,223,733.6 → 1,223,733.6 / 1,223,733.6 | — |

### extensions

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| rtree / range / memory / one batch transaction | 1.869 / 1.765 | 1.780 / 1.729 | -5.5 / -2.4 | 2.360 / 2.368 | 4.201 / 4.094 | 3,730.7 / 3,730.7 → 3,730.7 / 3,730.7 | — |
| rtree / point / memory / one batch transaction | 2.008 / 1.915 | 1.911 / 1.942 | -5.6 / -3.0 | 4.450 / 4.408 | 8.505 / 8.562 | 2,864.2 / 2,864.2 → 2,864.2 / 2,864.2 | — |
| rtree / update / memory / one batch transaction | 0.724 / 0.703 | 0.700 / 0.705 | 2.4 / -3.7 | 0.529 / 0.503 | 0.370 / 0.355 | 3,046.2 / 3,046.2 → 3,046.2 / 3,046.2 | — |
| rtree / update-changing / memory / one batch transaction | 1.790 / 1.775 | 1.651 / 1.688 | -6.0 / -6.0 | 0.529 / 0.521 | 0.873 / 0.879 | 3,858.9 / 3,858.9 → 3,858.9 / 3,858.9 | — |
| rtree / insert / memory / one batch transaction | 1.835 / 1.811 | 1.724 / 1.757 | -3.9 / -3.3 | 0.311 / 0.305 | 0.536 / 0.536 | 1,630.7 / 1,630.7 → 1,630.7 / 1,630.7 | — |
| rtree / delete / memory / one batch transaction | 2.093 / 2.097 | 2.048 / 2.169 | -1.1 / 1.1 | 0.398 / 0.391 | 0.815 / 0.848 | 3,443.8 / 3,443.8 → 3,443.8 / 3,443.8 | — |
| rtree / wal-update-batch / WAL/NORMAL / one batch transaction | 1.775 / 1.749 | 1.638 / 1.637 | -5.6 / -7.1 | 0.544 / 0.542 | 0.891 / 0.887 | 3,858.9 / 3,858.9 → 3,858.9 / 3,858.9 | — |
| rtree / wal-update-commits / WAL/NORMAL / one commit per operation | 1.140 / 1.062 | 1.068 / 1.069 | -10.0 / -1.5 | 0.465 / 0.468 | 0.497 / 0.500 | 5,113.9 / 5,113.9 → 5,113.9 / 5,113.9 | — |
| rtree / wal-update-batch / WAL/FULL / one batch transaction | 1.758 / 1.642 | 1.609 / 1.625 | -11.1 / -3.2 | 0.603 / 0.576 | 0.970 / 0.936 | 3,858.9 / 3,858.9 → 3,858.9 / 3,858.9 | — |
| rtree / wal-update-commits / WAL/FULL / one commit per operation | 1.119 / 1.056 | 1.091 / 1.080 | -18.8 / 5.4 | 1.468 / 1.449 | 1.601 / 1.565 | 5,113.9 / 5,113.9 → 5,113.9 / 5,113.9 | — |
| fts4 / term / memory / one batch transaction | 2.036 / 2.011 | 2.033 / 1.992 | -1.8 / -0.5 | 4.447 / 4.473 | 9.041 / 8.911 | 5,998.4 / 5,998.4 → 5,998.4 / 5,998.4 | — |
| fts4 / phrase / memory / one batch transaction | 1.528 / 1.494 | 1.479 / 1.481 | -1.9 / -2.1 | 13.948 / 13.775 | 20.634 / 20.398 | 62,255.5 / 62,255.5 → 62,255.5 / 62,255.5 | — |
| fts4 / prefix / memory / one batch transaction | 3.316 / 3.299 | 3.274 / 3.276 | -1.8 / 0.6 | 5.106 / 5.173 | 16.715 / 16.949 | 80,273.2 / 80,273.2 → 80,273.2 / 80,273.2 | — |
| fts4 / update / memory / one batch transaction | 1.220 / 1.183 | 1.220 / 1.206 | 0.9 / -0.5 | 1.327 / 1.309 | 1.618 / 1.578 | 9,925.2 / 9,925.2 → 9,925.2 / 9,925.2 | — |
| fts4 / prefix-indexed / memory / one batch transaction | 2.019 / 1.997 | 1.965 / 1.982 | -1.3 / -2.2 | 4.574 / 4.526 | 8.988 / 8.970 | 6,112.9 / 6,112.9 → 6,112.9 / 6,112.9 | — |
| fts4 / update-changing / memory / one batch transaction | 1.055 / 1.057 | 1.013 / 1.034 | -1.3 / -3.7 | 1.568 / 1.533 | 1.589 / 1.585 | 9,883.1 / 9,883.1 → 9,883.1 / 9,883.1 | — |
| fts4 / insert / memory / one batch transaction | 4.035 / 4.095 | 3.922 / 4.052 | -1.9 / -1.1 | 0.220 / 0.215 | 0.863 / 0.871 | 4,472.3 / 4,472.3 → 4,472.3 / 4,472.3 | — |
| fts4 / delete / memory / one batch transaction | 4.035 / 4.011 | 3.961 / 3.959 | -2.8 / -1.3 | 0.314 / 0.318 | 1.244 / 1.259 | 6,811.2 / 6,811.2 → 6,811.2 / 6,811.2 | — |
| fts4 / rowid-point / memory / one batch transaction | 3.961 / 3.784 | 3.644 / 3.609 | -4.3 / -3.4 | 2.454 / 2.475 | 8.944 / 8.933 | 3,536.2 / 3,536.2 → 3,536.2 / 3,536.2 | — |
| fts4 / snippet / memory / one batch transaction | 2.587 / 2.486 | 2.280 / 2.313 | -10.6 / -10.3 | 4.519 / 4.466 | 10.305 / 10.331 | 1,001,844.2 / 1,001,844.2 → 1,001,844.2 / 1,001,844.2 | — |
| fts4 / wal-update-batch / WAL/NORMAL / one batch transaction | 1.036 / 1.038 | 1.004 / 1.043 | -1.3 / -4.3 | 1.604 / 1.601 | 1.611 / 1.669 | 9,883.1 / 9,883.1 → 9,883.1 / 9,883.1 | — |
| fts4 / wal-update-commits / WAL/NORMAL / one commit per operation | 1.952 / 1.957 | 1.908 / 1.972 | -0.6 / 4.0 | 0.910 / 0.934 | 1.737 / 1.842 | 58,915.7 / 58,915.7 → 58,915.7 / 58,915.7 | — |
| fts4 / wal-update-batch / WAL/FULL / one batch transaction | 1.030 / 1.003 | 1.010 / 1.154 | -0.8 / 22.4 | 1.656 / 1.783 | 1.672 / 2.058 | 9,883.1 / 9,883.1 → 9,883.1 / 9,883.1 | — |
| fts4 / wal-update-commits / WAL/FULL / one commit per operation | 1.521 / 1.625 | 1.458 / 1.566 | -1.9 / 1.3 | 2.080 / 2.133 | 3.032 / 3.340 | 58,915.7 / 58,915.7 → 58,915.7 / 58,915.7 | — |
| fts5 / term / memory / one batch transaction | 2.612 / 2.361 | 2.476 / 2.574 | -4.5 / 4.1 | 3.874 / 3.899 | 9.591 / 10.035 | 8,644.1 / 8,644.1 → 8,644.1 / 8,644.1 | — |
| fts5 / phrase / memory / one batch transaction | 2.341 / 2.271 | 2.273 / 2.367 | -2.4 / 5.0 | 8.679 / 8.784 | 19.726 / 20.790 | 60,196.1 / 60,196.1 → 60,196.1 / 60,196.1 | — |
| fts5 / prefix / memory / one batch transaction | 2.836 / 2.699 | 2.776 / 2.803 | -1.6 / 12.7 | 6.082 / 6.707 | 16.881 / 18.801 | 80,020.1 / 80,020.1 → 80,020.1 / 80,020.1 | — |
| fts5 / update / memory / one batch transaction | 1.208 / 1.200 | 1.239 / 1.263 | -0.1 / -0.4 | 1.255 / 1.266 | 1.555 / 1.599 | 9,575.4 / 9,575.4 → 9,575.4 / 9,575.4 | — |
| fts5 / prefix-indexed / memory / one batch transaction | 2.873 / 2.668 | 2.668 / 2.676 | -3.9 / 4.1 | 3.868 / 4.036 | 10.320 / 10.800 | 9,228.1 / 9,228.1 → 9,228.1 / 9,228.1 | — |
| fts5 / update-changing / memory / one batch transaction | 1.180 / 1.170 | 1.124 / 1.167 | -4.6 / -1.1 | 1.345 / 1.339 | 1.511 / 1.562 | 9,533.2 / 9,533.2 → 9,533.2 / 9,533.2 | — |
| fts5 / insert / memory / one batch transaction | 6.967 / 7.041 | 6.902 / 6.865 | 1.4 / 1.4 | 0.132 / 0.131 | 0.911 / 0.899 | 4,554.9 / 4,554.9 → 4,554.9 / 4,554.9 | — |
| fts5 / delete / memory / one batch transaction | 6.081 / 6.155 | 5.467 / 6.127 | 2.0 / 3.4 | 0.236 / 0.214 | 1.290 / 1.311 | 6,744.3 / 6,744.3 → 6,744.3 / 6,744.3 | — |
| fts5 / rowid-point / memory / one batch transaction | 2.997 / 3.032 | 3.081 / 2.977 | 2.5 / -0.8 | 3.018 / 3.013 | 9.297 / 8.969 | 3,472.2 / 3,472.2 → 3,472.2 / 3,472.2 | — |
| fts5 / rank-top10 / memory / one batch transaction | 1.573 / 1.552 | 1.507 / 1.521 | -3.7 / -1.1 | 7.113 / 7.174 | 10.722 / 10.911 | 282,693.4 / 282,693.4 → 282,693.4 / 282,693.4 | — |
| fts5 / snippet / memory / one batch transaction | 1.681 / 1.695 | 1.598 / 1.641 | -6.5 / -5.5 | 7.252 / 7.175 | 11.587 / 11.774 | 1,419,895.7 / 1,419,895.7 → 1,419,895.7 / 1,419,895.7 | — |
| fts5 / wal-update-batch / WAL/NORMAL / one batch transaction | 1.143 / 1.141 | 1.094 / 1.133 | -4.0 / -4.3 | 1.416 / 1.372 | 1.549 / 1.554 | 9,533.2 / 9,533.2 → 9,533.2 / 9,533.2 | — |
| fts5 / wal-update-commits / WAL/NORMAL / one commit per operation | 1.380 / 1.345 | 1.346 / 1.347 | -3.1 / -1.8 | 1.066 / 1.045 | 1.435 / 1.408 | 35,845.1 / 35,845.1 → 35,845.1 / 35,845.1 | — |
| fts5 / wal-update-batch / WAL/FULL / one batch transaction | 1.121 / 1.131 | 1.108 / 1.120 | -2.5 / -3.7 | 1.446 / 1.428 | 1.602 / 1.600 | 9,533.2 / 9,533.2 → 9,533.2 / 9,533.2 | — |
| fts5 / wal-update-commits / WAL/FULL / one commit per operation | 1.302 / 1.219 | 1.237 / 1.277 | -3.5 / 2.8 | 2.195 / 2.182 | 2.716 / 2.787 | 35,845.1 / 35,845.1 → 35,845.1 / 35,845.1 | — |

### fts-maintenance

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| delete-batch / memory | 2.296 / 2.243 | 2.259 / 2.266 | 0.0 / -0.8 | 0.599 / 0.588 | 1.353 / 1.333 | 4,860.0 / 4,860.0 → 4,860.0 / 4,860.0 | — |
| update-batch / memory | 7.185 / 6.973 | 6.964 / 6.921 | -1.5 / -2.3 | 0.941 / 0.939 | 6.553 / 6.498 | 13,126.9 / 13,126.9 → 13,126.9 / 13,126.9 | — |
| insert-commits / memory | 2.132 / 3.106 | 2.054 / 2.213 | -5.4 / -30.0 | 0.969 / 0.971 | 1.990 / 2.149 | 44,249.9 / 44,249.9 → 44,249.9 / 44,249.9 | — |
| update-commits / memory | 2.352 / 2.372 | 2.253 / 2.414 | -5.2 / 0.3 | 1.125 / 1.125 | 2.535 / 2.716 | 54,299.9 / 54,299.9 → 54,299.9 / 54,299.9 | — |
| delete-commits / memory | 2.011 / 1.997 | 1.915 / 2.009 | -3.7 / -0.2 | 0.529 / 0.518 | 1.013 / 1.040 | 12,635.8 / 12,635.8 → 12,635.8 / 12,635.8 | — |
| delete-threshold / memory | 3.122 / 2.980 | 2.932 / 2.963 | -5.9 / -1.6 | 1.117 / 1.111 | 3.275 / 3.292 | 9,575.9 / 9,575.9 → 9,575.9 / 9,575.9 | — |
| detail-none / memory | 3.196 / 2.240 | 2.218 / 2.291 | -31.0 / 2.7 | 1.121 / 1.139 | 2.486 / 2.610 | 53,403.2 / 53,403.2 → 53,403.2 / 53,403.2 | — |
| detail-column / memory | 2.287 / 2.265 | 2.213 / 3.148 | -4.6 / 36.4 | 1.133 / 1.140 | 2.508 / 3.588 | 54,299.9 / 54,299.9 → 54,299.9 / 54,299.9 | — |
| wal-update-batch / WAL/NORMAL | 4.326 / 4.237 | 4.516 / 4.786 | -2.5 / 0.5 | 0.562 / 0.559 | 2.538 / 2.675 | 13,226.8 / 13,226.8 → 13,226.8 / 13,226.8 | — |
| wal-update-commits / WAL/NORMAL | 1.597 / 1.557 | 1.585 / 1.574 | -4.2 / -0.4 | 0.925 / 0.940 | 1.466 / 1.479 | 44,971.2 / 44,971.2 → 44,971.2 / 44,971.2 | — |
| wal-update-batch / WAL/FULL | 4.339 / 4.426 | 4.183 / 4.268 | -2.0 / -3.1 | 0.616 / 0.614 | 2.576 / 2.620 | 13,226.8 / 13,226.8 → 13,226.8 / 13,226.8 | — |
| wal-update-commits / WAL/FULL | 1.547 / 1.523 | 1.454 / 1.450 | -4.8 / -2.3 | 2.021 / 2.060 | 2.938 / 2.986 | 44,971.2 / 44,971.2 → 44,971.2 / 44,971.2 | — |

### fts-lookup

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| rare-small | 2.257 / 3.236 | 2.121 / 2.344 | -6.0 / -17.2 | 0.014 / 0.016 | 0.030 / 0.037 | 37,160.0 / 37,160.0 → 37,160.0 / 37,160.0 | — |
| rare-cold | 2.422 / 2.385 | 2.695 / 2.553 | 29.8 / -9.0 | 0.021 / 0.017 | 0.057 / 0.043 | 52,176.0 / 52,176.0 → 52,176.0 / 52,176.0 | — |
| absent-cold | 2.119 / 2.318 | 1.867 / 2.357 | -0.9 / 25.6 | 0.018 / 0.021 | 0.034 / 0.050 | 44,696.0 / 44,696.0 → 44,696.0 / 44,696.0 | — |
| rare-warm | 0.278 / 0.286 | 0.287 / 0.291 | 0.3 / -1.5 | 5.782 / 5.731 | 1.657 / 1.669 | 5,558.7 / 5,558.7 → 5,558.7 / 5,558.7 | — |
| rotating-terms | 1.795 / 1.829 | 1.868 / 1.854 | -0.2 / -1.3 | 6.361 / 6.378 | 11.880 / 11.822 | 27,079.8 / 27,079.8 → 27,079.8 / 27,079.8 | — |
| common-cold | 3.506 / 3.376 | 3.473 / 3.356 | -5.4 / -0.3 | 0.341 / 0.353 | 1.184 / 1.185 | 1,223,872.0 / 1,223,872.0 → 1,223,872.0 / 1,223,872.0 | — |
| common-warm | 2.562 / 2.495 | 2.407 / 2.418 | -6.1 / -3.9 | 16.361 / 16.210 | 39.373 / 39.191 | 29,534.2 / 29,534.2 → 29,534.2 / 29,534.2 | — |
| phrase-cold | 1.725 / 1.804 | 2.077 / 1.869 | 11.8 / 11.3 | 0.026 / 0.029 | 0.054 / 0.054 | 76,824.0 / 76,824.0 → 76,824.0 / 76,824.0 | <2× |
| phrase-warm | 0.158 / 0.162 | 0.162 / 0.158 | -2.8 / -3.1 | 12.354 / 12.580 | 2.001 / 1.982 | 7,129.1 / 7,129.1 → 7,129.1 / 7,129.1 | — |
| common-large-cold | 3.520 / 3.360 | 3.387 / 3.462 | -0.7 / 1.0 | 1.049 / 1.046 | 3.553 / 3.621 | 2,739,704.0 / 2,739,704.0 → 2,739,704.0 / 2,739,704.0 | — |
| common-large-warm | 2.484 / 2.496 | 2.406 / 2.386 | -3.2 / -5.4 | 48.536 / 48.670 | 116.793 / 116.143 | 59,850.9 / 59,850.9 → 59,850.9 / 59,850.9 | — |
| common-limit | 2.067 / 2.017 | 2.130 / 2.183 | -12.2 / 3.7 | 0.023 / 0.023 | 0.049 / 0.050 | 52,648.0 / 52,648.0 → 52,648.0 / 52,648.0 | — |
| boolean-cold | 2.276 / 2.071 | 2.025 / 2.179 | -14.6 / 5.2 | 0.024 / 0.024 | 0.049 / 0.052 | 79,424.0 / 79,424.0 → 79,424.0 / 79,424.0 | — |
| prefix-cold | 3.019 / 2.941 | 2.973 / 2.787 | -16.7 / -0.9 | 0.022 / 0.023 | 0.065 / 0.064 | 140,848.0 / 140,848.0 → 140,848.0 / 140,848.0 | — |
| prefix-indexed | 3.449 / 3.422 | 3.301 / 3.201 | -2.4 / -2.2 | 0.356 / 0.367 | 1.175 / 1.175 | 1,226,312.0 / 1,226,312.0 → 1,226,312.0 / 1,226,312.0 | — |
| rank-cold | 1.681 / 1.668 | 1.672 / 1.779 | -0.6 / 13.9 | 0.043 / 0.047 | 0.072 / 0.084 | 99,520.0 / 99,520.0 → 99,520.0 / 99,520.0 | — |
| detail-none | 2.163 / 2.112 | 2.212 / 2.375 | 2.3 / 5.8 | 0.016 / 0.016 | 0.035 / 0.038 | 50,080.0 / 50,080.0 → 50,080.0 / 50,080.0 | — |
| detail-column | 2.047 / 2.094 | 2.129 / 2.207 | 4.0 / -12.2 | 0.017 / 0.015 | 0.036 / 0.033 | 45,944.0 / 45,944.0 → 45,944.0 / 45,944.0 | — |
| contentless-deleted | 2.195 / 2.526 | 2.394 / 2.547 | -11.7 / -9.8 | 0.017 / 0.017 | 0.041 / 0.043 | 61,000.0 / 61,000.0 → 61,000.0 / 61,000.0 | — |
| common-limit-warm | 0.154 / 0.159 | 0.154 / 0.158 | -1.7 / -1.4 | 8.849 / 8.923 | 1.361 / 1.407 | 6,286.4 / 6,286.4 → 6,286.4 / 6,286.4 | — |
| common-limit-none | 1.580 / 1.826 | 1.573 / 1.717 | -0.4 / -22.1 | 0.030 / 0.029 | 0.047 / 0.050 | 73,592.0 / 73,592.0 → 73,592.0 / 73,592.0 | — |
| common-limit-column | 1.896 / 2.045 | 2.118 / 2.221 | 6.9 / 18.4 | 0.022 / 0.024 | 0.047 / 0.053 | 52,488.0 / 52,488.0 → 52,488.0 / 52,488.0 | — |
| common-limit-deleted | 2.708 / 2.762 | 2.346 / 2.621 | -13.4 / -5.1 | 0.024 / 0.024 | 0.056 / 0.063 | 79,336.0 / 79,336.0 → 79,336.0 / 79,336.0 | — |
| common-limit-segments | 1.591 / 1.833 | 1.688 / 1.747 | 1.3 / -4.7 | 0.042 / 0.043 | 0.071 / 0.075 | 99,376.0 / 99,376.0 → 99,376.0 / 99,376.0 | — |
| common-limit-offset | 2.922 / 2.816 | 2.882 / 2.979 | 0.3 / 5.4 | 0.721 / 0.719 | 2.078 / 2.142 | 1,958,472.0 / 1,958,472.0 → 1,958,472.0 / 1,958,472.0 | — |
| common-limit-rowid | 2.035 / 2.093 | 2.031 / 2.200 | -6.7 / 5.1 | 0.029 / 0.030 | 0.059 / 0.066 | 66,560.0 / 66,560.0 → 66,560.0 / 66,560.0 | — |
| common-limit-desc | 2.120 / 2.137 | 2.229 / 2.000 | -6.9 / -3.5 | 0.031 / 0.033 | 0.069 / 0.066 | 89,904.0 / 89,904.0 → 89,904.0 / 89,904.0 | — |
| common-desc-warm | 0.333 / 0.331 | 0.340 / 0.327 | 0.9 / 1.1 | 15.864 / 16.418 | 5.396 / 5.371 | 32,537.4 / 32,537.4 → 32,537.4 / 32,537.4 | — |
| common-desc-none | 1.811 / 1.824 | 1.686 / 1.761 | -6.9 / -5.6 | 0.044 / 0.044 | 0.074 / 0.077 | 127,576.0 / 127,576.0 → 127,576.0 / 127,576.0 | — |
| common-desc-column | 2.016 / 2.153 | 2.103 / 2.006 | 1.1 / 2.5 | 0.031 / 0.033 | 0.065 / 0.066 | 91,184.0 / 91,184.0 → 91,184.0 / 91,184.0 | — |
| common-desc-deleted | 2.297 / 2.258 | 2.359 / 2.288 | -0.4 / 1.3 | 0.032 / 0.033 | 0.075 / 0.075 | 116,056.0 / 116,056.0 → 116,056.0 / 116,056.0 | — |
| common-desc-segments | 1.534 / 1.745 | 1.524 / 1.693 | -5.8 / -1.2 | 0.055 / 0.057 | 0.084 / 0.097 | 160,448.0 / 160,448.0 → 160,448.0 / 160,448.0 | — |
| common-desc-scan | 2.418 / 2.488 | 2.572 / 2.469 | 1.6 / 1.1 | 2.156 / 2.261 | 5.546 / 5.581 | 6,172,264.0 / 6,172,264.0 → 6,172,264.0 / 6,172,264.0 | — |
| common-desc-rowid | 1.400 / 1.290 | 1.306 / 1.301 | -8.0 / 5.2 | 0.070 / 0.073 | 0.091 / 0.095 | 114,760.0 / 114,760.0 → 114,760.0 / 114,760.0 | — |
| common-rowid-segments | 1.509 / 1.491 | 1.480 / 1.592 | 1.8 / 4.8 | 0.055 / 0.053 | 0.081 / 0.084 | 135,920.0 / 135,920.0 → 135,920.0 / 135,920.0 | — |
| common-rowid-multilevel | 1.577 / 1.807 | 1.680 / 1.698 | -7.0 / -8.3 | 0.041 / 0.041 | 0.069 / 0.070 | 45,640.0 / 45,640.0 → 45,640.0 / 45,640.0 | — |
| common-desc-multilevel | 2.263 / 2.369 | 2.372 / 2.441 | 1.3 / 20.8 | 0.029 / 0.034 | 0.069 / 0.083 | 46,040.0 / 46,040.0 → 46,040.0 / 46,040.0 | — |
| common-rowid-no-index | 0.706 / 0.703 | 0.696 / 0.707 | -6.3 / -0.7 | 0.382 / 0.375 | 0.266 / 0.265 | 251,848.0 / 251,848.0 → 251,848.0 / 251,848.0 | — |
| common-desc-no-index | 1.795 / 1.937 | 1.943 / 2.245 | -27.3 / 18.2 | 0.051 / 0.053 | 0.099 / 0.119 | 275,192.0 / 275,192.0 → 275,192.0 / 275,192.0 | <2× |
| cached-desc | 0.374 / 0.393 | 0.373 / 0.373 | -1.1 / -13.8 | 18.324 / 18.218 | 6.834 / 6.798 | 10,583.8 / 10,583.8 → 10,583.8 / 10,583.8 | — |
| cached-asc | 0.537 / 0.542 | 0.545 / 0.540 | -1.1 / -6.1 | 10.981 / 11.048 | 5.987 / 5.964 | 10,510.5 / 10,510.5 → 10,510.5 / 10,510.5 | — |
| cached-rowid | 0.439 / 0.444 | 0.453 / 0.448 | 0.9 / -3.5 | 14.848 / 14.851 | 6.723 / 6.653 | 10,614.5 / 10,614.5 → 10,614.5 / 10,614.5 | — |
| cached-desc-rowid | 0.162 / 0.163 | 0.162 / 0.161 | -0.8 / -0.9 | 46.390 / 46.529 | 7.517 / 7.471 | 10,687.8 / 10,687.8 → 10,687.8 / 10,687.8 | — |
| cached-column | 0.556 / 0.573 | 0.565 / 0.555 | 0.1 / 0.0 | 18.659 / 18.992 | 10.544 / 10.538 | 11,215.9 / 11,215.9 → 11,215.9 / 11,215.9 | — |
| cached-prefix | 0.303 / 0.310 | 0.310 / 0.297 | -0.5 / -0.2 | 23.510 / 24.470 | 7.277 / 7.258 | 11,600.6 / 11,600.6 → 11,600.6 / 11,600.6 | — |
| cached-none | 0.305 / 0.308 | 0.312 / 0.302 | -2.0 / -2.5 | 20.634 / 21.696 | 6.433 / 6.559 | 10,271.9 / 10,271.9 → 10,271.9 / 10,271.9 | — |
| cached-column-detail | 0.564 / 0.576 | 0.574 / 0.573 | -0.1 / -1.0 | 18.252 / 18.420 | 10.478 / 10.553 | 11,211.5 / 11,211.5 → 11,211.5 / 11,211.5 | — |
| cached-deleted | 0.553 / 0.561 | 0.572 / 0.549 | 1.8 / -0.1 | 18.842 / 19.417 | 10.768 / 10.652 | 10,262.4 / 10,262.4 → 10,262.4 / 10,262.4 | — |
| cached-desc-scan | 1.653 / 1.642 | 1.668 / 1.661 | -0.2 / -2.1 | 107.250 / 106.207 | 178.897 / 176.387 | 3,420,518.1 / 3,420,518.1 → 3,420,518.1 / 3,420,518.1 | — |

### fts-merge

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| step-1 / WAL/NORMAL | 1.357 / 1.387 | 1.524 / 1.417 | 14.0 / 3.7 | 0.730 / 0.768 | 1.112 / 1.089 | 283,888.0 / 283,888.0 → 283,896.0 / 283,896.0 | — |
| step-16 / WAL/NORMAL | 1.160 / 1.399 | 1.362 / 1.430 | -14.5 / 6.7 | 0.707 / 0.798 | 0.963 / 1.141 | 283,888.0 / 283,888.0 → 283,896.0 / 283,896.0 | — |
| complete-16 / WAL/NORMAL | 2.038 / 2.120 | 2.073 / 2.145 | -2.2 / 4.6 | 3.437 / 3.575 | 7.125 / 7.670 | 9,324,208.0 / 9,324,208.0 → 9,324,216.0 / 9,324,216.0 | — |
| optimize / WAL/NORMAL | 2.073 / 2.089 | 1.639 / 2.204 | 32.7 / 3.1 | 4.035 / 2.239 | 6.614 / 4.935 | 4,329,872.0 / 4,329,872.0 → 4,329,880.0 / 4,329,880.0 | — |
| step-none / WAL/NORMAL | 1.710 / 1.465 | 1.616 / 1.475 | -8.6 / 14.6 | 0.445 / 0.569 | 0.719 / 0.839 | 159,360.0 / 159,360.0 → 159,368.0 / 159,368.0 | — |
| step-column / WAL/NORMAL | 1.492 / 1.086 | 1.294 / 1.172 | -13.5 / 10.0 | 0.697 / 0.886 | 0.902 / 1.038 | 283,888.0 / 283,888.0 → 283,896.0 / 283,896.0 | — |
| step-tombstones / WAL/NORMAL | 1.232 / 1.642 | 1.573 / 1.815 | -45.6 / 11.5 | 0.680 / 0.669 | 1.070 / 1.214 | 508,496.0 / 508,496.0 → 508,504.0 / 508,504.0 | — |
| resume-native / WAL/NORMAL | 1.438 / 1.281 | 1.256 / 1.152 | -3.0 / 10.8 | 0.906 / 0.961 | 1.138 / 1.107 | 483,024.0 / 483,024.0 → 483,032.0 / 483,032.0 | — |
| default-inserts-normal / WAL/NORMAL | 3.682 / 3.724 | 3.687 / 3.690 | -1.7 / -1.3 | 5.307 / 5.287 | 19.569 / 19.507 | 121,523.7 / 121,523.7 → 121,523.8 / 121,523.8 | — |
| default-inserts-full / WAL/FULL | 2.505 / 2.578 | 2.547 / 2.552 | -2.4 / -0.9 | 9.640 / 9.692 | 24.553 / 24.733 | 121,523.7 / 121,523.7 → 121,523.8 / 121,523.8 | — |
| crisis-inserts / WAL/NORMAL | 3.680 / 3.565 | 3.576 / 3.429 | -2.2 / -1.0 | 2.797 / 2.951 | 10.002 / 10.120 | 306,751.2 / 306,751.2 → 306,751.5 / 306,751.5 | — |

### parity-functions

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| math_numeric / prepare | 2.869 / 2.213 | 2.211 / 2.202 | -21.9 / 2.2 | 0.413 / 0.407 | 0.912 / 0.895 | 7,424.0 / 7,424.0 → 7,424.0 / 7,424.0 | — |
| math_numeric / execute | 1.095 / 1.133 | 1.162 / 1.126 | 0.3 / -1.5 | 2.342 / 2.411 | 2.722 / 2.715 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| math_transcendental / prepare | 2.252 / 2.160 | 2.220 / 2.256 | 0.9 / 5.6 | 0.377 / 0.372 | 0.836 / 0.839 | 7,056.0 / 7,056.0 → 7,056.0 / 7,056.0 | — |
| math_transcendental / execute | 1.379 / 1.324 | 1.459 / 1.409 | 7.1 / 1.9 | 2.104 / 1.961 | 3.070 / 2.763 | 0.0 / 0.0 → 0.0 / 0.0 | — |
| median_unsorted / prepare | 3.434 / 3.277 | 3.390 / 3.340 | 3.3 / -1.1 | 0.144 / 0.139 | 0.488 / 0.464 | 4,200.0 / 4,200.0 → 4,200.0 / 4,200.0 | — |
| median_unsorted / execute | 1.167 / 1.142 | 1.132 / 1.177 | -0.9 / 1.3 | 0.851 / 0.824 | 0.963 / 0.970 | 54,848.0 / 54,848.0 → 54,848.0 / 54,848.0 | — |
| median_table_scan / prepare | 2.768 / 2.753 | 2.833 / 2.694 | 2.7 / 0.8 | 0.129 / 0.133 | 0.366 / 0.358 | 3,440.0 / 3,440.0 → 3,440.0 / 3,440.0 | — |
| median_table_scan / execute | 1.412 / 1.371 | 1.428 / 1.384 | 4.0 / 0.8 | 1.008 / 0.989 | 1.440 / 1.369 | 54,904.0 / 54,904.0 → 54,904.0 / 54,904.0 | — |
| median_covering_filtered / prepare | 3.068 / 3.003 | 3.116 / 2.992 | -0.7 / 0.7 | 0.197 / 0.201 | 0.614 / 0.603 | 4,616.0 / 4,616.0 → 4,616.0 / 4,616.0 | — |
| median_covering_filtered / execute | 2.327 / 2.290 | 2.293 / 2.353 | 0.2 / 2.0 | 0.900 / 0.880 | 2.062 / 2.070 | 12,000.0 / 12,000.0 → 12,000.0 / 12,000.0 | — |
| median_distinct / prepare | 3.004 / 3.028 | 3.058 / 3.028 | -2.8 / 2.9 | 0.160 / 0.163 | 0.489 / 0.493 | 4,320.0 / 4,320.0 → 4,320.0 / 4,320.0 | — |
| median_distinct / execute | 1.098 / 1.089 | 1.084 / 1.099 | -0.1 / 0.4 | 6.507 / 6.391 | 7.051 / 7.023 | 324,616.0 / 324,616.0 → 324,616.0 / 324,616.0 | — |
| median_expression / prepare | 3.310 / 3.316 | 3.419 / 3.333 | 1.5 / 2.5 | 0.246 / 0.257 | 0.842 / 0.856 | 6,528.0 / 6,528.0 → 6,528.0 / 6,528.0 | — |
| median_expression / execute | 1.989 / 1.901 | 1.953 / 1.856 | -2.8 / -1.5 | 1.683 / 1.742 | 3.287 / 3.232 | 108,360.0 / 108,360.0 → 108,360.0 / 108,360.0 | — |
| median_index_range / prepare | 2.982 / 2.910 | 3.040 / 2.944 | 4.1 / -0.6 | 0.178 / 0.176 | 0.541 / 0.519 | 4,384.0 / 4,384.0 → 4,384.0 / 4,384.0 | — |
| median_index_range / execute | 2.000 / 1.979 | 2.061 / 1.983 | 0.7 / -2.3 | 0.073 / 0.073 | 0.150 / 0.144 | 6,008.0 / 6,008.0 → 6,008.0 / 6,008.0 | — |
| aggregate_covering_control / prepare | 3.451 / 3.513 | 3.660 / 3.545 | 0.8 / 2.5 | 0.232 / 0.240 | 0.847 / 0.852 | 6,624.0 / 6,624.0 → 6,624.0 / 6,624.0 | — |
| aggregate_covering_control / execute | 1.168 / 1.184 | 1.179 / 1.147 | 0.3 / -0.3 | 1.338 / 1.375 | 1.578 / 1.576 | 4,216.0 / 4,216.0 → 4,216.0 / 4,216.0 | — |
| percentiles_unsorted / prepare | 3.767 / 3.721 | 3.806 / 3.776 | -0.8 / 0.3 | 0.269 / 0.279 | 1.022 / 1.052 | 7,128.0 / 7,128.0 → 7,128.0 / 7,128.0 | — |
| percentiles_unsorted / execute | 0.729 / 0.718 | 0.675 / 0.732 | -4.1 / -1.2 | 2.192 / 2.067 | 1.479 / 1.514 | 159,312.0 / 159,312.0 → 159,312.0 / 159,312.0 | — |
| percentiles_grouped / prepare | 2.752 / 2.787 | 2.785 / 2.823 | 0.0 / 1.1 | 0.297 / 0.296 | 0.828 / 0.835 | 6,608.0 / 6,608.0 → 6,608.0 / 6,608.0 | — |
| percentiles_grouped / execute | 0.828 / 0.872 | 0.824 / 0.851 | -2.3 / -2.9 | 0.954 / 0.923 | 0.786 / 0.786 | 31,904.0 / 31,904.0 → 31,904.0 / 31,904.0 | — |
| median_sliding_32 / prepare | 1.483 / 1.514 | 1.500 / 1.497 | -1.7 / -2.1 | 0.431 / 0.434 | 0.646 / 0.650 | 6,720.0 / 6,720.0 → 6,720.0 / 6,720.0 | — |
| median_sliding_32 / execute | 0.719 / 0.706 | 0.668 / 0.679 | -6.4 / -4.3 | 5.074 / 5.021 | 3.391 / 3.409 | 185,936.0 / 185,936.0 → 185,936.0 / 185,936.0 | — |
| percentiles_sliding_128 / prepare | 1.713 / 1.654 | 1.671 / 1.674 | 0.6 / 1.3 | 0.667 / 0.672 | 1.115 / 1.125 | 9,552.0 / 9,552.0 → 9,552.0 / 9,552.0 | — |
| percentiles_sliding_128 / execute | 0.800 / 0.796 | 0.733 / 0.737 | -8.1 / -7.0 | 7.476 / 7.488 | 5.483 / 5.521 | 261,200.0 / 261,200.0 → 261,200.0 / 261,200.0 | — |
| json_filtered_key / prepare | 5.312 / 5.487 | 5.646 / 5.389 | 4.5 / 1.6 | 0.269 / 0.268 | 1.520 / 1.445 | 11,656.0 / 11,656.0 → 11,656.0 / 11,656.0 | — |
| json_filtered_key / execute | 2.682 / 2.690 | 2.675 / 2.685 | -0.7 / -0.2 | 3.568 / 3.543 | 9.546 / 9.515 | 1,045,352.0 / 1,045,352.0 → 1,045,352.0 / 1,045,352.0 | — |

### parity-maintenance

| Scenario | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms | Before → after B/op | Lost thresholds |
|---|---:|---:|---:|---:|---:|---:|---|
| backup_same_4096 | 1.184 / 1.166 | 1.270 / 1.029 | -10.6 / -2.0 | 1.878 / 2.109 | 2.385 / 2.170 | 91,384.0 / 91,384.0 → 91,400.0 / 91,400.0 | <1.2× |
| backup_1024_to_4096 | 1.959 / 2.075 | 2.025 / 2.145 | 4.6 / -3.9 | 3.247 / 2.911 | 6.575 / 6.245 | 1,294,400.0 / 1,294,400.0 → 1,294,408.0 / 1,294,408.0 | — |
| backup_4096_to_512 | 1.829 / 1.827 | 1.782 / 1.828 | 3.0 / -1.5 | 3.986 / 3.711 | 7.103 / 6.783 | 1,537,392.0 / 1,537,392.0 → 1,537,400.0 / 1,537,400.0 | — |
| vacuum_into_4096 | 1.507 / 1.783 | 1.762 / 1.492 | -7.6 / 9.1 | 1.876 / 2.454 | 3.305 / 3.660 | 385,560.0 / 385,560.0 → 385,600.0 / 385,600.0 | — |
| vacuum_into_1024 | 1.956 / 2.016 | 1.888 / 1.999 | -1.4 / 8.8 | 4.206 / 4.510 | 7.939 / 9.016 | 1,255,120.0 / 1,255,120.0 → 1,255,160.0 / 1,255,160.0 | — |
| generated_stored_transfer | 0.973 / 1.231 | 1.003 / 1.111 | -6.0 / 16.6 | 9.943 / 10.880 | 9.977 / 12.091 | 7,390,464.0 / 7,390,464.0 → 7,390,464.0 / 7,390,464.0 | — |
| generated_transfer_resident | 1.392 / 1.324 | 1.526 / 1.471 | 13.9 / -16.9 | 0.411 / 0.423 | 0.627 / 0.622 | 811,704.0 / 811,704.0 → 811,704.0 / 811,704.0 | — |
| generated_transfer_narrow | 1.317 / 1.327 | 1.312 / 1.270 | 1.1 / 4.7 | 1.569 / 1.677 | 2.058 / 2.130 | 823,600.0 / 823,600.0 → 823,600.0 / 823,600.0 | — |
| generated_transfer_no_index | 0.917 / 1.247 | 1.036 / 1.261 | 15.8 / -5.1 | 8.417 / 6.669 | 8.718 / 8.406 | 7,272,416.0 / 7,272,416.0 → 7,272,416.0 / 7,272,416.0 | — |
| generated_transfer_overflow | 1.171 / 1.202 | 1.101 / 1.136 | -5.1 / -2.8 | 12.158 / 11.908 | 13.392 / 13.531 | 16,096,344.0 / 16,096,344.0 → 16,096,344.0 / 16,096,344.0 | — |
| generated_transfer_nonempty | 1.100 / 1.090 | 1.106 / 1.127 | -7.7 / 4.0 | 5.645 / 6.045 | 6.245 / 6.813 | 4,953,472.0 / 4,953,472.0 → 4,953,472.0 / 4,953,472.0 | — |
| generated_transfer_small_pages | 1.215 / 1.196 | 1.139 / 1.223 | -2.9 / -5.3 | 10.181 / 9.476 | 11.593 / 11.590 | 6,729,208.0 / 6,729,208.0 → 6,729,208.0 / 6,729,208.0 | — |

## Separate common-path controls

Each runtime has 28 identities and two observations. These do not change the original-448 counts.

### default

| Family / identity | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms |
|---|---:|---:|---:|---:|---:|
| sql / /prepare_finalize//NORMAL | 7.165 / 7.205 | 6.463 / 6.831 | -5.3 / -3.5 | 1.038 / 1.002 | 6.710 / 6.846 |
| sql / /prepared_primary_key_lookup//NORMAL | 4.938 / 5.162 | 4.843 / 4.881 | 8.9 / -2.5 | 1.793 / 1.577 | 8.682 / 7.699 |
| sql / /batched_insert//NORMAL | 5.108 / 4.958 | 4.885 / 4.734 | 10.0 / 4.4 | 0.220 / 0.218 | 1.076 / 1.031 |
| sql / /batched_insert//FULL | 4.572 / 4.348 | 3.977 / 4.074 | 4.2 / 2.2 | 0.270 / 0.251 | 1.075 / 1.022 |
| sql / /single_insert_commits//NORMAL | 2.011 / 1.984 | 1.960 / 1.935 | 5.0 / -2.8 | 0.674 / 0.634 | 1.321 / 1.228 |
| sql / /single_insert_commits//FULL | 1.486 / 1.474 | 1.389 / 1.488 | 2.1 / 0.8 | 3.561 / 3.370 | 4.947 / 5.013 |
| indexed-writes / /indexed_update_same_rowid//NORMAL | 0.988 / 0.969 | 0.942 / 0.955 | 0.8 / -2.6 | 35.678 / 33.811 | 33.621 / 32.276 |
| indexed-writes / /indexed_update_changed_rowid//NORMAL | 1.113 / 1.108 | 1.061 / 1.092 | -3.0 / -0.1 | 41.506 / 41.113 | 44.040 / 44.881 |
| indexed-writes / /indexed_update_interior_pages//NORMAL | 1.041 / 1.019 | 1.031 / 0.985 | 0.4 / -5.9 | 47.007 / 47.384 | 48.472 / 46.692 |
| indexed-writes / /indexed_update_moving_rowids//NORMAL | 1.055 / 1.049 | 1.030 / 1.049 | -1.1 / 0.1 | 64.047 / 63.313 | 65.937 / 66.395 |
| indexed-writes / /indexed_update_all_values_changed//NORMAL | 1.023 / 1.022 | 0.985 / 0.978 | -2.1 / -4.3 | 33.998 / 33.746 | 33.486 / 33.006 |
| indexed-writes / /indexed_update_interior_all_values_changed//NORMAL | 1.052 / 1.059 | 1.062 / 1.056 | 1.0 / -1.4 | 46.932 / 46.472 | 49.830 / 49.060 |
| indexed-writes / /update_with_unaffected_index//NORMAL | 1.056 / 1.051 | 1.074 / 1.074 | 2.2 / 2.1 | 20.718 / 20.532 | 22.245 / 22.043 |
| query-scan / /scan/prepare/ | 10.160 / 10.199 | 10.595 / 10.081 | -0.5 / 1.3 | 0.147 / 0.154 | 1.558 / 1.558 |
| query-scan / /scan/execute/ | 2.681 / 2.633 | 2.783 / 2.656 | 1.1 / 1.7 | 1.186 / 1.236 | 3.302 / 3.283 |
| query-aggregate / /aggregate/prepare/ | 13.638 / 13.751 | 13.468 / 13.620 | 1.0 / -1.0 | 0.298 / 0.300 | 4.008 / 4.093 |
| query-aggregate / /aggregate/execute/ | 9.190 / 9.163 | 9.028 / 9.143 | -1.9 / -0.7 | 0.342 / 0.340 | 3.087 / 3.111 |
| query-sort_top100 / /sort_top100/prepare/ | 11.173 / 10.684 | 11.202 / 10.840 | 0.9 / 1.4 | 0.228 / 0.233 | 2.549 / 2.528 |
| query-sort_top100 / /sort_top100/execute/ | 5.204 / 5.152 | 5.369 / 5.390 | 0.2 / 1.5 | 0.621 / 0.617 | 3.334 / 3.325 |
| query-join / /join/prepare/ | 21.539 / 21.734 | 21.385 / 21.203 | 0.0 / 0.2 | 0.341 / 0.342 | 7.284 / 7.256 |
| query-join / /join/execute/ | 12.235 / 12.837 | 12.426 / 12.350 | 1.3 / -0.8 | 0.237 / 0.235 | 2.944 / 2.907 |
| fts / fts4/term//memory | 11.403 / 11.532 | 4.951 / 11.519 | -57.7 / 0.6 | 4.417 / 4.519 | 21.870 / 52.055 |
| fts / fts4/update-changing//memory | 4.309 / 4.236 | 5.134 / 4.845 | 19.0 / 15.6 | 1.524 / 1.538 | 7.824 / 7.451 |
| fts / fts5/term//memory | 13.730 / 14.886 | 3.443 / 14.635 | -75.5 / 0.7 | 3.908 / 3.859 | 13.457 / 56.476 |
| fts / fts5/update-changing//memory | 1.856 / 1.848 | 4.366 / 1.976 | 129.8 / 7.3 | 1.326 / 1.324 | 5.789 / 2.616 |
| rtree / rtree/range//memory | 5.378 / 5.446 | 5.427 / 5.308 | -0.3 / -1.3 | 2.310 / 2.325 | 12.535 / 12.340 |
| rtree / rtree/point//memory | 6.771 / 4.939 | 7.241 / 5.666 | 5.8 / 16.6 | 4.420 / 4.510 | 32.005 / 25.555 |
| rtree / rtree/update-changing//memory | 5.943 / 6.932 | 7.780 / 6.724 | 26.7 / -3.2 | 0.510 / 0.516 | 3.968 / 3.470 |
### untiered

| Family / identity | Before × | v315 × | Managed change % | v315 native ms | v315 managed ms |
|---|---:|---:|---:|---:|---:|
| sql / /prepare_finalize//NORMAL | 1.153 / 1.211 | 1.204 / 1.164 | 4.3 / -2.9 | 1.019 / 1.012 | 1.226 / 1.177 |
| sql / /prepared_primary_key_lookup//NORMAL | 1.110 / 1.154 | 1.153 / 1.163 | -0.4 / -1.3 | 1.567 / 1.571 | 1.808 / 1.828 |
| sql / /batched_insert//NORMAL | 1.243 / 1.273 | 1.295 / 1.269 | 5.4 / -0.0 | 0.203 / 0.196 | 0.262 / 0.248 |
| sql / /batched_insert//FULL | 1.163 / 1.169 | 1.309 / 1.240 | 3.9 / -4.6 | 0.221 / 0.223 | 0.289 / 0.276 |
| sql / /single_insert_commits//NORMAL | 1.241 / 1.283 | 1.215 / 1.264 | 9.4 / -0.0 | 0.704 / 0.642 | 0.855 / 0.811 |
| sql / /single_insert_commits//FULL | 1.227 / 1.216 | 1.278 / 1.297 | 3.6 / 0.5 | 3.295 / 3.182 | 4.209 / 4.127 |
| indexed-writes / /indexed_update_same_rowid//NORMAL | 1.172 / 1.157 | 1.145 / 1.122 | -2.4 / -1.8 | 33.410 / 34.241 | 38.246 / 38.413 |
| indexed-writes / /indexed_update_changed_rowid//NORMAL | 1.242 / 1.225 | 1.226 / 1.220 | -1.7 / -0.1 | 41.116 / 41.561 | 50.419 / 50.715 |
| indexed-writes / /indexed_update_interior_pages//NORMAL | 1.130 / 1.128 | 1.129 / 1.089 | -2.0 / -2.6 | 45.633 / 47.368 | 51.516 / 51.588 |
| indexed-writes / /indexed_update_moving_rowids//NORMAL | 1.090 / 1.080 | 1.072 / 1.062 | -2.2 / -2.0 | 62.994 / 63.582 | 67.520 / 67.527 |
| indexed-writes / /indexed_update_all_values_changed//NORMAL | 1.177 / 1.163 | 1.150 / 1.152 | -2.1 / -0.9 | 33.359 / 33.820 | 38.349 / 38.963 |
| indexed-writes / /indexed_update_interior_all_values_changed//NORMAL | 1.177 / 1.174 | 1.146 / 1.138 | -2.0 / -1.4 | 46.932 / 47.037 | 53.773 / 53.544 |
| indexed-writes / /update_with_unaffected_index//NORMAL | 1.333 / 1.361 | 1.326 / 1.341 | -3.9 / -0.2 | 20.291 / 20.828 | 26.915 / 27.924 |
| query-scan / /scan/prepare/ | 1.683 / 1.671 | 1.683 / 1.625 | 0.3 / 1.1 | 0.153 / 0.158 | 0.258 / 0.256 |
| query-scan / /scan/execute/ | 0.717 / 0.765 | 0.817 / 0.774 | 12.2 / 0.5 | 1.221 / 1.246 | 0.998 / 0.964 |
| query-aggregate / /aggregate/prepare/ | 2.678 / 2.709 | 2.686 / 2.695 | -0.4 / 0.1 | 0.296 / 0.300 | 0.796 / 0.807 |
| query-aggregate / /aggregate/execute/ | 1.556 / 1.558 | 1.577 / 1.475 | -2.0 / -1.5 | 0.343 / 0.368 | 0.540 / 0.542 |
| query-sort_top100 / /sort_top100/prepare/ | 2.067 / 2.073 | 2.152 / 2.195 | 1.1 / 4.1 | 0.229 / 0.228 | 0.492 / 0.500 |
| query-sort_top100 / /sort_top100/execute/ | 1.942 / 1.898 | 1.989 / 1.873 | 3.7 / -1.3 | 0.637 / 0.632 | 1.267 / 1.185 |
| query-join / /join/prepare/ | 4.531 / 4.623 | 4.454 / 4.506 | 2.3 / 1.3 | 0.358 / 0.352 | 1.595 / 1.585 |
| query-join / /join/execute/ | 2.346 / 2.347 | 2.266 / 2.265 | -6.4 / -3.2 | 0.232 / 0.234 | 0.526 / 0.530 |
| fts / fts4/term//memory | 2.038 / 2.052 | 1.969 / 1.976 | -2.7 / -2.3 | 4.505 / 4.516 | 8.870 / 8.925 |
| fts / fts4/update-changing//memory | 1.039 / 1.031 | 1.011 / 1.034 | -3.1 / -3.4 | 1.553 / 1.530 | 1.570 / 1.582 |
| fts / fts5/term//memory | 2.673 / 2.638 | 2.489 / 2.448 | -5.1 / -5.2 | 3.882 / 3.867 | 9.662 / 9.466 |
| fts / fts5/update-changing//memory | 1.165 / 1.169 | 1.153 / 1.135 | -2.2 / -3.4 | 1.331 / 1.344 | 1.534 / 1.526 |
| rtree / rtree/range//memory | 1.833 / 1.747 | 1.730 / 1.757 | -5.3 / -0.8 | 2.363 / 2.290 | 4.088 / 4.024 |
| rtree / rtree/point//memory | 1.997 / 1.954 | 1.886 / 1.928 | -1.4 / -3.4 | 4.612 / 4.438 | 8.696 / 8.556 |
| rtree / rtree/update-changing//memory | 1.833 / 1.756 | 1.625 / 1.686 | -8.4 / -5.7 | 0.534 / 0.522 | 0.868 / 0.880 |

### Common-path follow-ups

| Runtime / family / scenario | Before × | v315 × | Managed change % | Ratio change % |
|---|---:|---:|---:|---:|
| default / common-fts / fts4 / term / memory / one batch transaction | 11.651 / 11.497 | 11.721 / 10.934 | 2.1 / -3.7 | 0.6 / -4.9 |
| default / common-fts / fts4 / update-changing / memory / one batch transaction | 4.916 / 5.019 | 3.585 / 4.799 | -27.1 / -2.9 | -27.1 / -4.4 |
| default / common-fts / fts5 / term / memory / one batch transaction | 14.080 / 13.709 | 12.736 / 14.545 | -8.7 / 3.1 | -9.6 / 6.1 |
| default / common-fts / fts5 / update-changing / memory / one batch transaction | 1.961 / 2.052 | 1.706 / 1.902 | -12.2 / -7.3 | -13.0 / -7.3 |
| default / common-rtree / rtree / range / memory / one batch transaction | 5.453 / 5.450 | 5.321 / 5.347 | -2.6 / -0.8 | -2.4 / -1.9 |
| default / common-rtree / rtree / point / memory / one batch transaction | 7.532 / 5.587 | 3.011 / 7.501 | -63.9 / 36.0 | -60.0 / 34.3 |
| default / common-rtree / rtree / update-changing / memory / one batch transaction | 8.171 / 5.758 | 5.567 / 6.155 | -31.1 / 5.9 | -31.9 / 6.9 |
| untiered / common-sql / prepare_finalize / NORMAL | 1.151 / 1.112 | 1.144 / 1.151 | 0.6 / -0.8 | -0.6 / 3.5 |
| untiered / common-sql / prepared_primary_key_lookup / NORMAL | 1.197 / 1.128 | 1.180 / 1.128 | -0.3 / -1.9 | -1.5 / -0.0 |
| untiered / common-sql / batched_insert / NORMAL | 1.290 / 1.211 | 1.201 / 1.210 | 0.4 / 2.4 | -6.9 / -0.1 |
| untiered / common-sql / batched_insert / FULL | 1.219 / 1.301 | 1.177 / 1.194 | 9.4 / -6.5 | -3.4 / -8.2 |
| untiered / common-sql / single_insert_commits / NORMAL | 1.293 / 1.263 | 1.263 / 1.324 | 1.3 / 2.6 | -2.4 / 4.8 |
| untiered / common-sql / single_insert_commits / FULL | 1.232 / 1.318 | 1.283 / 1.360 | 4.3 / 0.1 | 4.2 / 3.2 |

## First execution after preparation

These 49 identities per runtime measure first complete step/consume/reset after preparation and plan extraction. They include first-use JIT work; they are not cold-process startup or first-prepare measurements. They remain separate from warmed throughput.

| Runtime / family / workload | Before × | v315 × | Managed change % |
|---|---:|---:|---:|
| default / queries / scan | 12.919 / 3.849 | 21.721 / 16.967 | -5.1 / -0.4 |
| default / queries / aggregate | 100.815 / 101.729 | 114.215 / 107.389 | -1.9 / -5.8 |
| default / queries / sort_top100 | 26.026 / 25.748 | 26.851 / 27.088 | 0.3 / 2.0 |
| default / queries / join | 51.715 / 51.637 | 51.583 / 49.825 | 1.7 / -4.0 |
| default / queries / left_join | 6.799 / 6.679 | 5.638 / 6.720 | 1.6 / 4.3 |
| default / queries / full_join | 6.514 / 6.839 | 6.613 / 7.268 | 0.4 / -3.4 |
| default / queries / distinct_collation | 5.329 / 5.454 | 5.430 / 5.135 | 4.2 / -4.3 |
| default / queries / covering_range | 5.255 / 5.203 | 5.058 / 5.177 | 9.8 / -2.2 |
| default / queries / expression_index | 3.102 / 4.094 | 3.541 / 3.255 | 23.5 / -13.3 |
| default / queries / partial_index | 5.210 / 5.703 | 6.556 / 4.728 | 20.9 / -14.6 |
| default / queries / or_in | 23.931 / 20.279 | 21.951 / 21.047 | 3.3 / -5.9 |
| default / queries / correlated_subquery | 8.691 / 8.391 | 8.836 / 6.364 | 2.5 / -9.1 |
| default / queries / derived_table | 12.908 / 9.745 | 12.583 / 13.517 | 6.0 / -1.1 |
| default / queries / union_all | 72.855 / 72.743 | 70.770 / 70.359 | 4.2 / 7.8 |
| default / queries / intersect | 8.371 / 8.885 | 8.625 / 8.647 | 3.4 / -7.2 |
| default / queries / cte_materialized | 15.402 / 16.675 | 17.224 / 17.963 | 2.2 / -2.6 |
| default / queries / recursive_cte | 206.326 / 202.138 | 179.544 / 196.213 | 4.9 / -1.7 |
| default / queries / window_rank | 16.470 / 16.442 | 14.801 / 13.428 | -2.8 / -2.9 |
| default / queries / window_frame | 106.687 / 112.152 | 113.199 / 91.569 | 5.4 / -4.1 |
| default / builtins / core_text | 6.800 / 6.989 | 8.131 / 6.912 | -1.3 / -0.5 |
| default / builtins / core_numeric | 20.277 / 20.045 | 20.227 / 20.163 | -1.7 / -1.3 |
| default / builtins / concat | 2.198 / 2.066 | 1.475 / 2.198 | -36.2 / -2.5 |
| default / builtins / unicode | 4.585 / 4.809 | 4.312 / 4.270 | -18.4 / 2.9 |
| default / builtins / format_integer | 8.983 / 9.334 | 9.782 / 9.013 | -5.7 / 3.8 |
| default / builtins / format_real | 11.228 / 11.510 | 11.122 / 13.319 | -3.0 / 2.5 |
| default / builtins / date_parse | 7.593 / 8.000 | 8.468 / 8.562 | 6.5 / 7.4 |
| default / builtins / date_format | 4.931 / 5.000 | 8.101 / 5.224 | 61.5 / 4.4 |
| default / builtins / date_diff | 4.247 / 3.991 | 2.929 / 2.969 | -20.3 / -17.1 |
| default / builtins / json_text_extract | 11.709 / 14.299 | 11.792 / 12.985 | -0.4 / 5.0 |
| default / builtins / jsonb_extract | 1.701 / 3.181 | 1.341 / 1.238 | -37.7 / -47.6 |
| default / builtins / json_operators | 2.494 / 4.545 | 1.977 / 1.933 | -12.6 / -58.9 |
| default / builtins / json_construct | 2.388 / 1.853 | 2.360 / 2.567 | 10.7 / 17.8 |
| default / builtins / jsonb_construct | 3.701 / 3.376 | 3.857 / 5.069 | 0.0 / 13.4 |
| default / builtins / json_validate | 2.336 / 2.198 | 2.464 / 2.343 | 12.1 / -3.4 |
| default / builtins / json5 | 1.855 / 2.887 | 1.122 / 1.924 | 37.1 / -35.4 |
| default / builtins / json_mutate | 3.022 / 3.071 | 2.325 / 3.122 | 39.5 / -1.4 |
| default / builtins / jsonb_mutate | 1.498 / 1.514 | 1.760 / 1.405 | 0.6 / 10.5 |
| default / builtins / json_patch | 2.821 / 2.766 | 2.811 / 2.652 | -5.2 / 2.2 |
| default / builtins / json_insert_array | 1.788 / 1.561 | 1.640 / 1.714 | 12.5 / -5.0 |
| default / builtins / json_pretty | 39.443 / 36.094 | 33.850 / 36.307 | 0.5 / -7.8 |
| default / builtins / json_aggregate | 16.945 / 16.993 | 17.067 / 17.072 | 2.2 / -4.5 |
| default / builtins / jsonb_aggregate | 1.196 / 1.196 | 1.223 / 1.315 | 27.0 / 8.1 |
| default / builtins / json_window | 121.816 / 39.983 | 44.231 / 133.274 | 0.6 / -1.9 |
| default / builtins / json_each | 41.316 / 39.135 | 21.671 / 42.233 | 7.9 / 1.0 |
| default / builtins / json_tree | 13.876 / 14.810 | 16.495 / 14.132 | 9.9 / 0.5 |
| default / builtins / jsonb_each | 14.450 / 14.312 | 16.944 / 14.130 | 5.5 / -5.4 |
| default / builtins / jsonb_tree | 2.318 / 2.234 | 2.525 / 2.174 | -1.0 / -4.8 |
| default / builtins / pragma_tables | 538.062 / 539.735 | 529.000 / 533.020 | 0.3 / -0.2 |
| default / builtins / pragma_indexes | 99.321 / 90.775 | 105.000 / 116.982 | 9.5 / 6.5 |
| untiered / queries / scan | 26.269 / 25.050 | 27.951 / 27.660 | -3.3 / -5.1 |
| untiered / queries / aggregate | 80.351 / 96.817 | 86.137 / 83.921 | -9.8 / -17.0 |
| untiered / queries / sort_top100 | 46.927 / 58.102 | 53.683 / 48.841 | -3.2 / -12.6 |
| untiered / queries / join | 126.964 / 122.005 | 126.647 / 123.617 | -3.3 / -9.3 |
| untiered / queries / left_join | 3.541 / 14.958 | 14.923 / 16.638 | -5.7 / -14.7 |
| untiered / queries / full_join | 12.141 / 11.573 | 11.888 / 10.794 | -3.9 / -8.7 |
| untiered / queries / distinct_collation | 9.545 / 9.380 | 9.065 / 9.054 | -7.2 / -18.1 |
| untiered / queries / covering_range | 1.504 / 1.265 | 1.527 / 1.557 | -1.9 / -2.2 |
| untiered / queries / expression_index | 1.526 / 1.220 | 1.504 / 1.241 | -11.6 / -18.9 |
| untiered / queries / partial_index | 5.967 / 5.789 | 6.039 / 6.077 | -2.5 / -15.8 |
| untiered / queries / or_in | 81.636 / 74.554 | 78.843 / 76.342 | -4.1 / -9.3 |
| untiered / queries / correlated_subquery | 9.579 / 8.825 | 9.401 / 9.613 | -12.0 / -3.4 |
| untiered / queries / derived_table | 29.247 / 23.780 | 29.968 / 30.575 | -11.7 / -4.2 |
| untiered / queries / union_all | 165.027 / 123.108 | 161.605 / 177.319 | 2.0 / -2.6 |
| untiered / queries / intersect | 26.070 / 25.227 | 24.080 / 24.030 | -5.8 / -3.1 |
| untiered / queries / cte_materialized | 39.355 / 37.035 | 42.222 / 40.245 | 1.6 / -6.4 |
| untiered / queries / recursive_cte | 537.937 / 493.593 | 603.927 / 601.841 | -3.5 / -7.5 |
| untiered / queries / window_rank | 32.656 / 31.080 | 32.813 / 33.091 | -6.0 / 2.2 |
| untiered / queries / window_frame | 441.311 / 327.248 | 423.307 / 399.065 | -4.1 / -8.1 |
| untiered / builtins / core_text | 12.832 / 12.913 | 13.451 / 13.922 | 0.1 / 7.7 |
| untiered / builtins / core_numeric | 39.241 / 34.265 | 38.517 / 39.386 | -1.2 / 0.7 |
| untiered / builtins / concat | 1.708 / 2.490 | 2.614 / 2.295 | 8.1 / -4.0 |
| untiered / builtins / unicode | 6.998 / 7.571 | 6.864 / 7.526 | 2.2 / -9.9 |
| untiered / builtins / format_integer | 9.170 / 11.146 | 9.505 / 10.631 | 10.2 / 9.3 |
| untiered / builtins / format_real | 11.226 / 9.900 | 10.072 / 12.188 | -4.1 / 12.6 |
| untiered / builtins / date_parse | 14.779 / 17.279 | 14.792 / 14.361 | 4.3 / -9.6 |
| untiered / builtins / date_format | 4.450 / 4.403 | 4.859 / 3.090 | 6.2 / 1.6 |
| untiered / builtins / date_diff | 6.012 / 5.947 | 5.664 / 6.735 | 7.5 / 14.9 |
| untiered / builtins / json_text_extract | 21.210 / 18.316 | 18.794 / 20.860 | 0.5 / 2.4 |
| untiered / builtins / jsonb_extract | 1.552 / 1.696 | 1.787 / 1.520 | 2.7 / 10.3 |
| untiered / builtins / json_operators | 3.966 / 4.528 | 4.117 / 4.169 | 6.7 / -15.3 |
| untiered / builtins / json_construct | 4.861 / 3.217 | 3.956 / 3.651 | 9.9 / -4.5 |
| untiered / builtins / jsonb_construct | 4.829 / 5.140 | 4.793 / 4.831 | -0.4 / -3.0 |
| untiered / builtins / json_validate | 3.265 / 3.427 | 2.930 / 3.526 | 6.1 / 1.1 |
| untiered / builtins / json5 | 2.362 / 2.095 | 1.981 / 2.139 | 2.7 / 7.6 |
| untiered / builtins / json_mutate | 6.582 / 6.966 | 7.560 / 6.896 | 3.6 / -6.2 |
| untiered / builtins / jsonb_mutate | 1.022 / 1.661 | 0.769 / 1.404 | 6.4 / -8.3 |
| untiered / builtins / json_patch | 7.495 / 5.897 | 7.034 / 7.464 | 3.6 / 5.1 |
| untiered / builtins / json_insert_array | 1.591 / 1.425 | 1.599 / 1.507 | 0.8 / -5.1 |
| untiered / builtins / json_pretty | 113.529 / 110.636 | 98.481 / 97.878 | -11.4 / -12.6 |
| untiered / builtins / json_aggregate | 27.888 / 26.662 | 24.779 / 25.034 | -2.7 / -4.6 |
| untiered / builtins / jsonb_aggregate | 1.233 / 1.396 | 1.285 / 1.228 | 3.2 / -0.8 |
| untiered / builtins / json_window | 379.790 / 368.422 | 402.566 / 288.537 | -3.6 / -2.6 |
| untiered / builtins / json_each | 106.369 / 112.656 | 99.523 / 98.544 | -1.9 / -2.3 |
| untiered / builtins / json_tree | 24.047 / 24.056 | 24.237 / 22.150 | -0.4 / -11.6 |
| untiered / builtins / jsonb_each | 11.744 / 10.920 | 12.318 / 12.195 | 7.3 / -8.4 |
| untiered / builtins / jsonb_tree | 1.641 / 1.578 | 1.500 / 1.773 | -10.9 / 9.9 |
| untiered / builtins / pragma_tables | 2,044.561 / 2,468.482 | 1,884.670 / 1,767.939 | -0.3 / -27.1 |
| untiered / builtins / pragma_indexes | 233.655 / 217.935 | 239.757 / 231.436 | 4.4 / -19.8 |

### First-execution follow-ups

| Originally flagged workload | Primary time change % | Follow-up time change % | Follow-up × |
|---|---:|---:|---:|
| default / json_construct | 10.7 / 17.8 | 4.3 / 11.8 | 2.547 / 1.992 |

## Async verification

These ratios divide async time by **managed synchronous** time, not SQLite time. They are outside the 448 inventory.

| Scenario | Async / managed sync × |
|---|---:|
| prepared-read-1 | 5.717 / 5.850 |
| prepared-read-128 | 1.193 / 1.173 |
| query-scan-1024 | 1.230 / 1.292 |
| stream-scan-1024 | 2.124 / 2.121 |
| cpu-aggregate-65536 | 1.061 / 0.868 |
| blob-read-1MiB | 1.447 / 1.423 |
| commit-checkpoint-normal | 1.268 / 1.389 |
| commit-checkpoint-full | 1.240 / 1.299 |

Forced suspension was observed in both runs. Invocation latency was 3.8 / 3.7 µs. Outstanding requests, retained input bytes and rejected requests all ended at zero.
