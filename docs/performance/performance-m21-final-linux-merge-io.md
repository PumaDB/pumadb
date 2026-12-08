# M21 Ubuntu FTS merge I/O attribution

Diagnostic VFS wrappers and clocks affect timing. Counts are requested VFS calls/bytes, not physical disk traffic or kernel syscall counts. I/O clocks cover read/write/sync/truncate/directory sync, excluding locks, metadata and maps. Paired elapsed-minus-I/O samples are residual wall time, not CPU time; they include engine, wrapper and unmeasured VFS work. Instrumented timings cannot replace original uninstrumented results or establish a production speedup. All seven samples and timed GC remain.

| Group / case | Engine | Total ms, obs 1 / 2 | Timed I/O ms | Paired residual ms | Sync / directory calls |
| --- | --- | ---: | ---: | ---: | ---: |
| merge-io-diagnostic / step-1 | baseline | 6.3663 / 6.3579 | 3.6251 / 3.0012 | 2.8117 / 2.7469 | 1 / 1; 1 / 1 |
| merge-io-diagnostic / step-1 | current | 6.3713 / 7.1013 | 3.6766 / 3.8892 | 2.6947 / 2.4130 | 1 / 1; 1 / 1 |
| merge-io-diagnostic / step-column | baseline | 6.2200 / 6.0523 | 3.5912 / 3.1547 | 2.4561 / 2.5840 | 1 / 1; 1 / 1 |
| merge-io-diagnostic / step-column | current | 6.6016 / 6.3974 | 3.7982 / 3.4925 | 2.7842 / 2.8557 | 1 / 1; 1 / 1 |
| merge-release-io / step-16 | baseline | 6.6298 / 7.3192 | 4.2150 / 3.9450 | 2.4718 / 2.6060 | 1 / 1; 1 / 1 |
| merge-release-io / step-16 | current | 6.4770 / 24.5139 | 3.6527 / 20.3943 | 2.7198 / 2.6010 | 1 / 1; 1 / 1 |
| merge-release-io / step-column | baseline | 6.1630 / 6.5074 | 3.1154 / 3.4482 | 2.9075 / 2.9206 | 1 / 1; 1 / 1 |
| merge-release-io / step-column | current | 6.6623 / 24.4066 | 4.0252 / 21.9289 | 2.5066 / 2.5423 | 1 / 1; 1 / 1 |

Every sample, counter and verified input hash (`benchmarks/results/m21-final-linux-merge-io-attribution.json`). See the [final assessment](performance-m21-final.md); these observations are outside the 448.
