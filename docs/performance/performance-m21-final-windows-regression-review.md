# M21 final windows regression evidence

All flags and lost passes remain in primary observations. Follow-ups, isolated histories and diagnostic ablations cannot replace them or establish a production gain. Cold native denominators and default tier transitions require interpretation; no flag is automatically waived here.

See the [final assessment](performance-m21-final.md) for source attribution and dispositions. The receipt (`benchmarks/results/m21-final-windows-regression-review.json`) retains every input hash, phase, absolute time, allocation and gained/lost threshold identity.

## Primary 448 screening flags

| Scenario | Managed-time change | Ratio change |
| --- | ---: | ---: |
| m5-prepare / table_point_query / autocommit / preencoded_utf8 | +8.46% / +2.08% | +8.72% / +13.95% |
| sql / batched_insert / NORMAL | -0.39% / +0.16% | +7.11% / +5.16% |
| fts-merge / step-1 / WAL/NORMAL | +4.76% / -12.55% | +12.49% / +6.10% |

## All throughput observations

| Series | Cases | Repeated >5% | >10% | >30% |
| --- | ---: | ---: | ---: | ---: |
| m21-final-windows-followup-families-v1-summary | 207 | 3 | 0 | 0 |
| m21-final-windows-followup-isolated-sql-default-full-v1-summary | 1 | 0 | 0 | 0 |
| m21-final-windows-followup-isolated-sql-default-normal-v1-summary | 1 | 0 | 0 | 0 |
| m21-final-windows-followup-isolated-sql-untiered-full-v1-summary | 1 | 0 | 0 | 0 |
| m21-final-windows-followup-isolated-sql-untiered-normal-v1-summary | 1 | 0 | 0 | 0 |
| m21-final-windows-followup-lifecycle-default-v1-summary | 126 | 7 | 3 | 1 |
| m21-final-windows-followup-lifecycle-untiered-v1-summary | 126 | 1 | 1 | 0 |
| m21-final-windows-followup-sql-default-v1-summary | 6 | 2 | 1 | 0 |
| m21-final-windows-identical-families-v1-summary | 207 | 2 | 0 | 0 |
| m21-final-windows-identical-isolated-sql-default-full-v1-summary | 1 | 0 | 0 | 0 |
| m21-final-windows-identical-isolated-sql-default-normal-v1-summary | 1 | 1 | 1 | 0 |
| m21-final-windows-identical-isolated-sql-untiered-full-v1-summary | 1 | 0 | 0 | 0 |
| m21-final-windows-identical-isolated-sql-untiered-normal-v1-summary | 1 | 1 | 0 | 0 |
| m21-final-windows-identical-lifecycle-default-v1-summary | 126 | 10 | 6 | 3 |
| m21-final-windows-identical-lifecycle-untiered-v1-summary | 126 | 0 | 0 | 0 |
| m21-final-windows-identical-sql-default-v1-summary | 6 | 2 | 0 | 0 |
| m21-final-windows-v1-common-default-summary | 28 | 2 | 2 | 0 |
| m21-final-windows-v1-common-untiered-summary | 28 | 0 | 0 | 0 |
| m21-final-windows-v1-lifecycle-default-summary | 126 | 9 | 4 | 2 |
| m21-final-windows-v1-lifecycle-untiered-summary | 126 | 1 | 1 | 1 |
| m21-final-windows-v2-full-summary | 447 | 3 | 0 | 0 |

## Follow-up and identical-binary flags

Each unfavorable later observation is retained below, including flags introduced by a follow-up. Diagnostic build comparisons are labelled as such in their provenance.

| Series / scenario | Managed-time change | Ratio change |
| --- | ---: | ---: |
| m21-final-windows-followup-families-v1-summary / batched_insert / FULL | -18.95% / -4.51% | +19.16% / +5.54% |
| m21-final-windows-followup-families-v1-summary / fts4 / update-changing / memory / one batch transaction | +2.36% / +3.04% | +6.63% / +5.57% |
| m21-final-windows-followup-families-v1-summary / default-inserts-normal / WAL/NORMAL | +10.12% / +8.84% | +9.15% / +11.93% |
| m21-final-windows-followup-lifecycle-default-v1-summary / distinct_collation / execute | +8.79% / +8.57% | +7.31% / +7.18% |
| m21-final-windows-followup-lifecycle-default-v1-summary / union_all / execute | +85.10% / +33.47% | +85.10% / +31.32% |
| m21-final-windows-followup-lifecycle-default-v1-summary / intersect / execute | +49.48% / +21.22% | +46.88% / +23.89% |
| m21-final-windows-followup-lifecycle-default-v1-summary / json_aggregate / execute | +22.52% / +33.10% | +22.35% / +32.29% |
| m21-final-windows-followup-lifecycle-default-v1-summary / median_distinct / execute | +6.51% / +6.69% | +6.35% / +7.49% |
| m21-final-windows-followup-lifecycle-default-v1-summary / median_index_range / prepare | +85.13% / +9.74% | +94.43% / +9.84% |
| m21-final-windows-followup-lifecycle-default-v1-summary / aggregate_covering_control / prepare | +86.87% / +8.79% | +90.51% / +9.36% |
| m21-final-windows-followup-lifecycle-untiered-v1-summary / pragma_tables / execute | +66.92% / +5.45% | +50.85% / +11.58% |
| m21-final-windows-followup-sql-default-v1-summary / batched_insert / NORMAL | +13.93% / +19.16% | +12.49% / +20.20% |
| m21-final-windows-followup-sql-default-v1-summary / batched_insert / FULL | +63.90% / +8.70% | +53.18% / +0.46% |
| m21-final-windows-identical-families-v1-summary / batched_insert / NORMAL | +13.80% / +5.68% | +15.37% / +3.61% |
| m21-final-windows-identical-families-v1-summary / resume-native / WAL/NORMAL | -2.18% / +4.47% | +6.72% / +15.44% |
| m21-final-windows-identical-isolated-sql-default-normal-v1-summary / batched_insert / NORMAL | +22.00% / +13.95% | +16.62% / +3.02% |
| m21-final-windows-identical-isolated-sql-untiered-normal-v1-summary / batched_insert / NORMAL | +6.26% / +10.02% | -12.11% / +14.55% |
| m21-final-windows-identical-lifecycle-default-v1-summary / core_numeric / execute | +7.41% / +79.90% | +6.76% / +79.72% |
| m21-final-windows-identical-lifecycle-default-v1-summary / json_aggregate / execute | +4.34% / +5.88% | +6.16% / +8.69% |
| m21-final-windows-identical-lifecycle-default-v1-summary / math_transcendental / execute | +58.72% / +15.71% | +59.04% / +16.44% |
| m21-final-windows-identical-lifecycle-default-v1-summary / median_expression / execute | +22.52% / +8.94% | +21.33% / +9.51% |
| m21-final-windows-identical-lifecycle-default-v1-summary / median_index_range / execute | +50.17% / +13.52% | +50.93% / +12.85% |
| m21-final-windows-identical-lifecycle-default-v1-summary / percentiles_grouped / prepare | +55.24% / +44.39% | +56.10% / +45.02% |
| m21-final-windows-identical-lifecycle-default-v1-summary / median_sliding_32 / prepare | +47.98% / +28.13% | +46.90% / +29.59% |
| m21-final-windows-identical-lifecycle-default-v1-summary / percentiles_sliding_128 / prepare | +84.40% / +96.42% | +85.16% / +96.84% |
| m21-final-windows-identical-lifecycle-default-v1-summary / json_filtered_key / prepare | +7.98% / +43.26% | +7.31% / +43.84% |
| m21-final-windows-identical-lifecycle-default-v1-summary / json_filtered_key / execute | +125.91% / +49.44% | +119.17% / +47.54% |
| m21-final-windows-identical-sql-default-v1-summary / batched_insert / NORMAL | +6.05% / +7.66% | +3.59% / -4.49% |
| m21-final-windows-identical-sql-default-v1-summary / batched_insert / FULL | +23.35% / +9.29% | +13.03% / +5.62% |
| m21-final-windows-v1-common-default-summary / batched_insert / NORMAL | +28.00% / +17.43% | +15.46% / +16.67% |
| m21-final-windows-v1-common-default-summary / batched_insert / FULL | +8.03% / +14.59% | +10.56% / +12.94% |
| m21-final-windows-v1-lifecycle-default-summary / left_join / execute | +31.98% / +37.29% | +28.95% / +33.72% |
| m21-final-windows-v1-lifecycle-default-summary / expression_index / execute | +5.02% / +277.28% | +5.20% / +278.60% |
| m21-final-windows-v1-lifecycle-default-summary / union_all / execute | +29.38% / +49.03% | +30.44% / +49.03% |
| m21-final-windows-v1-lifecycle-default-summary / intersect / execute | +10.58% / +22.07% | +11.30% / +23.24% |
| m21-final-windows-v1-lifecycle-default-summary / cte_materialized / prepare | +5.57% / +4.06% | +6.07% / +5.88% |
| m21-final-windows-v1-lifecycle-default-summary / jsonb_aggregate / execute | +7.67% / +7.53% | +7.99% / +7.36% |
| m21-final-windows-v1-lifecycle-default-summary / median_expression / prepare | +5.95% / +74.89% | +4.33% / +70.52% |
| m21-final-windows-v1-lifecycle-default-summary / median_index_range / prepare | +5.34% / +44.80% | +4.69% / +44.22% |
| m21-final-windows-v1-lifecycle-default-summary / aggregate_covering_control / prepare | +10.41% / +41.22% | +9.55% / +40.81% |
| m21-final-windows-v1-lifecycle-untiered-summary / pragma_tables / execute | +57.20% / +50.57% | +57.20% / +48.82% |
| m21-final-windows-v1-provider-controls-untiered-manifest / write-transaction-1-full | +0.53% / -2.24% | +7.85% / +6.28% |
| m21-final-windows-v1-provider-controls-untiered-manifest / write-transaction-1-normal | -1.28% / +1.77% | +5.92% / +6.19% |

## Isolated original SQL lifecycle

Original work, result checks, warmups and samples are retained; one SQL per process removes earlier family history. All cold ratios remain in the receipt, including native-denominator flags when managed time is stable.

| Runtime / SQL | First-prepare time change | First-complete time change | Warm-prepare time change | Warm-execute time change |
| --- | ---: | ---: | ---: | ---: |
| default / aggregate_covering_control | +0.66% / -0.23% | +1.13% / -1.00% | -3.36% / +1.40% | +1.45% / +0.21% |
| default / cte_materialized | -0.05% / +0.19% | -0.86% / +0.45% | -4.15% / -4.20% | -5.96% / -4.42% |
| default / date_format | +1.66% / -0.45% | +0.56% / -0.17% | +0.60% / +0.76% | +30.63% / -2.88% |
| default / distinct_collation | +0.35% / +0.03% | +0.27% / -1.24% | -2.84% / +0.81% | -0.82% / -2.46% |
| default / expression_index | +0.81% / -0.44% | +4.99% / +1.35% | -1.18% / +3.30% | +0.04% / -2.13% |
| default / intersect | +0.55% / -0.41% | -1.79% / -0.44% | -3.97% / -3.40% | -2.29% / -1.67% |
| default / json_aggregate | -0.74% / +0.93% | -2.38% / +0.98% | +0.93% / +1.93% | +3.31% / +56.43% |
| default / jsonb_aggregate | +0.41% / +0.49% | -0.04% / -0.40% | -2.02% / -0.13% | +27.92% / -50.98% |
| default / left_join | +0.50% / -1.82% | +0.13% / -1.20% | -5.82% / -3.45% | -7.30% / -4.51% |
| default / median_distinct | -1.25% / -0.33% | -0.86% / -0.16% | +1.11% / -1.32% | -0.72% / -1.48% |
| default / median_distinct | -0.18% / +0.28% | -0.57% / +0.31% | +0.47% / -1.76% | +5.18% / -1.12% |
| default / median_distinct | +0.81% / +0.00% | +0.72% / -0.78% | -1.83% / -1.54% | +2.59% / +15.15% |
| default / median_distinct | -0.40% / -0.34% | -0.53% / +0.88% | +1.20% / +1.03% | +7.44% / -5.84% |
| default / median_distinct | +0.72% / +0.05% | +0.37% / +2.92% | -1.98% / -1.65% | +5.38% / +16.52% |
| default / median_expression | +0.73% / +0.14% | +0.06% / -0.29% | +0.71% / -2.79% | -5.33% / -2.34% |
| default / median_index_range | +3.29% / +0.83% | +0.22% / +0.81% | +1.62% / -1.72% | -3.75% / -4.38% |
| default / percentiles_grouped | -0.02% / +1.59% | -1.17% / +1.60% | -1.45% / -2.45% | +3.68% / +2.22% |
| default / percentiles_sliding_128 | +1.01% / +0.69% | -1.36% / -1.50% | -0.35% / -0.88% | -53.60% / +29.19% |
| default / percentiles_sliding_128 | +0.78% / +2.02% | +0.75% / -0.90% | +2.42% / +0.21% | +1.43% / -22.76% |
| default / percentiles_sliding_128 | -0.13% / -0.25% | -2.36% / -0.33% | -0.12% / -0.98% | +138.14% / +10.33% |
| default / percentiles_unsorted | +1.12% / +2.10% | +0.08% / +1.56% | -5.07% / -1.43% | -2.76% / +3.70% |
| default / union_all | -0.35% / -2.56% | -2.81% / -0.56% | -3.77% / +2.38% | -3.56% / -0.21% |
| default / window_rank | +1.52% / -0.91% | +1.56% / -0.79% | -2.23% / +1.03% | -11.53% / -10.27% |
| untiered / percentiles_unsorted | -0.34% / +1.08% | -0.18% / +0.13% | -1.49% / -0.27% | +0.67% / +0.47% |
| untiered / pragma_tables | +0.36% / -0.05% | -2.53% / -0.24% | -6.03% / -6.04% | +0.76% / -1.93% |
