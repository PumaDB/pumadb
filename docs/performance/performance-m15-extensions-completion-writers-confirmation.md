# M15 final writer-layout confirmation

Two reversed before/after pairs; identical supplemental harnesses. Original qualification controls remain in the separate 448-case inventory.
Ratios are managed/native median elapsed time. These are additional workloads, not substitutes for original fixtures.
Managed retained memory uses untimed forced-GC samples at the row intervals recorded in each report: a lower bound on peak, not an exact allocator high-water mark.
I/O counters measure VFS bytes/calls; native and managed memory allocators and journal policies differ. See raw reports for contracts and samples.

## extensions

| Scenario | Before × | Current × | Managed change % | Before / current first result or Step, ms | Managed allocation before / current, B |
| --- | ---: | ---: | ---: | ---: | ---: |
| written_native_seek | 1.463 / 1.258 | 1.214 / 1.267 | -30.0 / -26.4 | 0.3259 / 0.4862 → 0.2272 / 0.3585 | 61632 / 61632 → 61608 / 61608 |
| written_native_reverse | 1.332 / 1.389 | 1.325 / 1.460 | -17.7 / 47.8 | 0.2829 / 0.2478 → 0.2328 / 0.3655 | 63160 / 63160 → 63136 / 63136 |
| written_managed_seek | 1.306 / 1.331 | 1.415 / 1.156 | -30.3 / -39.7 | 1.0401 / 0.7539 → 0.7238 / 0.4535 | 174296 / 174296 → 101408 / 101408 |
| written_managed_reverse | 1.266 / 1.179 | 1.309 / 1.081 | -1.4 / -17.6 | 0.7284 / 0.5419 → 0.7170 / 0.4500 | 189328 / 189328 → 116440 / 116440 |
| written_managed_no_index_seek | 1.312 / 1.306 | 1.517 / 1.249 | 4.7 / -5.6 | 0.7483 / 0.7177 → 0.7840 / 0.6770 | 174296 / 174296 → 174272 / 174272 |
| written_managed_no_index_reverse | 1.171 / 1.199 | 1.303 / 1.123 | 9.5 / -2.3 | 0.5315 / 0.5234 → 0.5824 / 0.5109 | 189328 / 189328 → 189304 / 189304 |

