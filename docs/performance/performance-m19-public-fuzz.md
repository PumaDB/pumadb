# M19.12 performance controls

The six public-corpus defect fixes preserve the established common-path gate:
**no repeated >10% slowdown** in the matched 28-scenario macOS controls. The
memory fix also lets the original employee sample complete at about 94 MB RSS,
where the pre-fix run exceeded 2.4 GB and was terminated.

These are **28 controls, not a fresh 448-scenario sweep**. The original 448
identities remain unchanged; three-platform full qualification belongs to
M19.14. Measurements use the same frozen harness, pinned SQLite reference,
untiered runtime, alternating native/managed samples and two fresh processes
per family, with reversed family order in the second sweep. Correctness tests
and corpus jobs finished before timing.

Before manifest (`benchmarks/results/m19-public-before-manifest.json`) and
after manifest (`benchmarks/results/m19-public-after-manifest.json`) retain
all raw times, process identities, binary/source hashes, allocations and sample
dispersion through their individual reports. The table uses the median of the
two process-level slowdown ratios, where slowdown = PumaDB time / SQLite time.
All recorded managed allocation counters are unchanged between the matched
before/after runs.

| Cumulative threshold | Before, of 28 | After, of 28 |
| --- | ---: | ---: |
| <1× | 2 | 2 |
| <1.2× | 10 | 12 |
| <1.6× | 17 | 17 |
| <2× | 23 | 23 |
| <5× | 28 | 28 |

Counts describe this measurement, not guaranteed per-run thresholds. In
particular, aggregate execution straddled 1.6× and FTS4 term lookup straddled 2×.
Batched FULL writes also vary near 1.2× in the focused follow-up.

| Scenario | Before | After | Ratio change |
| --- | ---: | ---: | ---: |
| Prepare/finalize / NORMAL | 1.200× | 1.084× | -9.7% |
| Prepared primary-key lookup / NORMAL | 1.136× | 1.168× | +2.8% |
| Batched INSERT / NORMAL | 1.252× | 1.268× | +1.3% |
| Batched INSERT / FULL | 1.220× | 1.181× | -3.2% |
| Individual INSERT commits / NORMAL | 1.280× | 1.293× | +1.0% |
| Individual INSERT commits / FULL | 0.659× | 0.898× | +36.3% |
| indexed update same rowid / NORMAL | 1.166× | 1.165× | -0.1% |
| indexed update changed rowid / NORMAL | 1.248× | 1.259× | +0.8% |
| indexed update interior pages / NORMAL | 1.134× | 1.143× | +0.8% |
| indexed update moving rowids / NORMAL | 1.076× | 1.083× | +0.7% |
| indexed update all values changed / NORMAL | 1.168× | 1.169× | +0.1% |
| indexed update interior all values changed / NORMAL | 1.154× | 1.169× | +1.4% |
| update with unaffected index / NORMAL | 1.345× | 1.354× | +0.7% |
| scan / prepare | 1.690× | 1.736× | +2.7% |
| scan / execute | 0.761× | 0.788× | +3.4% |
| aggregate / prepare | 2.818× | 2.760× | -2.1% |
| aggregate / execute | 1.556× | 1.568× | +0.8% |
| sort top100 / prepare | 2.102× | 2.158× | +2.7% |
| sort top100 / execute | 1.951× | 1.947× | -0.2% |
| join / prepare | 4.556× | 4.679× | +2.7% |
| join / execute | 2.246× | 2.272× | +1.2% |
| fts4 / term / memory | 1.965× | 1.998× | +1.7% |
| fts4 / update-changing / memory | 1.027× | 1.063× | +3.5% |
| fts5 / term / memory | 2.566× | 2.601× | +1.3% |
| fts5 / update-changing / memory | 1.182× | 1.171× | -0.9% |
| rtree / range / memory | 1.802× | 1.760× | -2.3% |
| rtree / point / memory | 1.908× | 1.960× | +2.7% |
| rtree / update-changing / memory | 1.740× | 1.818× | +4.5% |

## FULL-commit timing investigation

The broad sweep's +36.3% median ratio change for individual FULL commits is
caused by the native reference: its process medians moved from 8.006/4.274 ms
to 4.215/3.763 ms. PumaDB moved from 3.619/3.701 ms to 3.567/3.575 ms. Thus the
higher ratio does not indicate slower managed commits.

A separate interleaved recheck (`benchmarks/results/m19-public-sql-recheck-manifest.json`)
ran the frozen old engine, new engine, new engine, then old engine in fresh
processes. FULL commits measured **1.006× before / 1.001× after**, with median
managed times **3.710 / 3.632 ms**. All six SQL controls were retained in that
follow-up. Point lookup measured **1.125× / 1.160×**, and NORMAL individual
commits **1.293× / 1.307×**. No major common-path regression repeated.

## Correctness and memory controls

The complete Debug and Release engine suites each pass 5,148 tests, with 12
platform-specific skips. The 70 public corpus owners and 17 protocol/oracle
contracts also pass in each build, including full NORMAL/FULL execution.

The small BLOB regression retains **one** row payload during integrity checking
in both current builds; the same test retains **16** and fails on the frozen
pre-fix engine. Full employee-fixture Release process RSS is
**94,257,152 / 94,224,384 bytes** for NORMAL/FULL. The original pre-fix worker
was stopped at **2,408,398,848 bytes**. These are memory measurements; no runtime
speedup is calculated against a terminated run.

Remaining >2× controls are aggregate preparation, top-100 sort preparation,
join preparation/execution and FTS5 term lookup. They are existing optimization
targets, not regressions introduced by M19.12. The deep-expression fix preserves
the existing zero-allocation shallow scalar control; explicit stack storage is
reserved for uncommon deep standalone chains.
