# M21 final linux regression evidence

All flags and lost passes remain in primary observations. Follow-ups, isolated histories and diagnostic ablations cannot replace them or establish a production gain. Cold native denominators and default tier transitions require interpretation; no flag is automatically waived here.

See the [final assessment](performance-m21-final.md) for source attribution and dispositions. The receipt (`benchmarks/results/m21-final-linux-regression-review.json`) retains every input hash, phase, absolute time, allocation and gained/lost threshold identity.

## Primary 448 screening flags

| Scenario | Managed-time change | Ratio change |
| --- | ---: | ---: |
| m3-pager-basic / page1_transaction_commits / NORMAL | +8.19% / +13.71% | -6.50% / +17.45% |
| m3-pager-basic / page1_transaction_commits / NORMAL / checkpoint inclusive | +9.27% / +12.11% | -0.73% / +5.58% |
| m7-dml / after_insert_trigger_audit / NORMAL | +12.58% / -9.60% | +7.42% / +8.31% |
| m7-dml-long / update_with_unaffected_index / NORMAL | +16.18% / +14.56% | +15.33% / +8.59% |
| m7-maintenance / add_nullable_column_128_rows / NORMAL | +23.06% / +7.45% | +3.53% / +6.55% |
| extensions / fts4 / update / memory / one batch transaction | -0.68% / -1.96% | +9.07% / +6.96% |
| extensions / fts4 / update-changing / memory / one batch transaction | +1.04% / -1.45% | +10.44% / +6.27% |
| extensions / fts4 / insert / memory / one batch transaction | -1.13% / +1.12% | +8.78% / +7.83% |
| extensions / fts4 / delete / memory / one batch transaction | -0.64% / -1.32% | +7.18% / +7.88% |
| extensions / fts4 / snippet / memory / one batch transaction | +1.50% / +2.13% | +6.14% / +11.72% |
| extensions / fts4 / wal-update-batch / WAL/NORMAL / one batch transaction | +0.00% / +0.36% | +17.10% / +13.57% |
| extensions / fts5 / wal-update-batch / WAL/FULL / one batch transaction | -1.13% / +4.36% | +5.97% / +16.36% |
| fts-maintenance / wal-update-batch / WAL/FULL | +2.38% / +7.42% | +6.25% / +16.66% |
| fts-lookup / rare-cold | +11.29% / -2.31% | +9.58% / +11.95% |
| fts-lookup / prefix-cold | -3.13% / -1.79% | +6.07% / +12.31% |
| fts-lookup / contentless-deleted | +13.38% / +8.11% | +22.25% / +19.28% |
| fts-lookup / common-limit-column | +3.02% / +6.11% | +5.29% / +8.90% |
| fts-lookup / common-limit-segments | +5.85% / +5.58% | +1.15% / -6.76% |
| fts-lookup / common-limit-desc | +8.82% / +19.45% | +15.23% / +11.25% |
| fts-lookup / common-desc-warm | +5.44% / +6.67% | +5.30% / +1.92% |
| fts-lookup / common-desc-segments | +12.81% / +12.04% | +1.27% / -5.25% |
| fts-lookup / common-desc-no-index | +11.15% / +10.89% | +15.65% / -3.69% |
| fts-merge / step-1 / WAL/NORMAL | -10.97% / +0.81% | +21.88% / +9.27% |
| fts-merge / step-16 / WAL/NORMAL | -6.19% / +1.20% | +27.88% / +6.53% |
| fts-merge / step-column / WAL/NORMAL | +2.47% / -17.27% | +44.78% / +33.55% |

## All throughput observations

| Series | Cases | Repeated >5% | >10% | >30% |
| --- | ---: | ---: | ---: | ---: |
| m21-final-linux-followup-aggregate-default-v1-summary | 2 | 0 | 0 | 0 |
| m21-final-linux-followup-families-v1-summary | 27 | 4 | 2 | 0 |
| m21-final-linux-identical-aggregate-default-v1-summary | 2 | 0 | 0 | 0 |
| m21-final-linux-identical-families-v1-summary | 27 | 2 | 0 | 0 |
| m21-final-linux-v1-common-default-summary | 28 | 1 | 1 | 0 |
| m21-final-linux-v1-common-untiered-summary | 28 | 0 | 0 | 0 |
| m21-final-linux-v1-full-summary | 448 | 25 | 7 | 1 |
| m21-final-linux-v1-lifecycle-default-summary | 126 | 7 | 6 | 0 |
| m21-final-linux-v1-lifecycle-untiered-summary | 126 | 10 | 1 | 0 |
| m21-final-linux-write-followup-m7-dml-long-update_with_unaffected_index-v1-summary | 1 | 1 | 0 | 0 |
| m21-final-linux-write-followup-m7-dml-long-update_with_unaffected_index-v2-summary | 1 | 0 | 0 | 0 |
| m21-final-linux-write-followup-m7-dml-update_with_unaffected_index-v1-summary | 1 | 0 | 0 | 0 |
| m21-final-linux-write-followup-m7-maintenance-add_nullable_column_128_rows-v1-summary | 1 | 0 | 0 | 0 |
| m21-final-linux-write-followup-m7-maintenance-blob_write_32_bytes_in_64k-v1-summary | 1 | 0 | 0 | 0 |
| m21-final-linux-write-identical-m7-dml-long-update_with_unaffected_index-v1-summary | 1 | 0 | 0 | 0 |
| m21-final-linux-write-identical-m7-dml-long-update_with_unaffected_index-v2-summary | 1 | 0 | 0 | 0 |
| m21-final-linux-write-identical-m7-dml-update_with_unaffected_index-v1-summary | 1 | 1 | 1 | 1 |
| m21-final-linux-write-identical-m7-maintenance-add_nullable_column_128_rows-v1-summary | 1 | 0 | 0 | 0 |
| m21-final-linux-write-identical-m7-maintenance-blob_write_32_bytes_in_64k-v1-summary | 1 | 1 | 1 | 0 |

## Follow-up and identical-binary flags

Each unfavorable later observation is retained below, including flags introduced by a follow-up. Diagnostic build comparisons are labelled as such in their provenance.

| Series / scenario | Managed-time change | Ratio change |
| --- | ---: | ---: |
| m21-final-linux-followup-families-v1-summary / update_with_unaffected_index / NORMAL | +7.52% / +17.43% | +20.61% / +27.03% |
| m21-final-linux-followup-families-v1-summary / update_with_unaffected_index / NORMAL | +13.96% / +5.56% | +5.41% / +10.27% |
| m21-final-linux-followup-families-v1-summary / blob_write_32_bytes_in_64k / NORMAL | +15.74% / +26.56% | -1.06% / +16.22% |
| m21-final-linux-followup-families-v1-summary / add_nullable_column_128_rows / NORMAL | +7.35% / +25.85% | +1.90% / +14.39% |
| m21-final-linux-identical-families-v1-summary / strict_checked_generated_unique_insert / NORMAL | +0.06% / +17.85% | +8.31% / +8.31% |
| m21-final-linux-identical-families-v1-summary / create_index_with_two_existing_indexes / NORMAL | +6.48% / +8.42% | +9.20% / +10.02% |
| m21-final-linux-v1-common-default-summary / aggregate / prepare | +12.24% / +14.69% | +12.21% / +16.75% |
| m21-final-linux-v1-lifecycle-default-summary / core_numeric / prepare | +9.24% / +33.33% | +13.99% / +26.23% |
| m21-final-linux-v1-lifecycle-default-summary / concat / prepare | +7.61% / +105.49% | +12.45% / +96.85% |
| m21-final-linux-v1-lifecycle-default-summary / format_integer / execute | +24.44% / +10.41% | +29.68% / +3.87% |
| m21-final-linux-v1-lifecycle-default-summary / format_real / execute | +4.88% / +116.25% | +13.69% / +90.23% |
| m21-final-linux-v1-lifecycle-default-summary / jsonb_each / execute | +8.38% / +10.53% | +11.82% / +0.99% |
| m21-final-linux-v1-lifecycle-default-summary / pragma_tables / execute | +7.88% / -2.73% | +19.10% / +10.72% |
| m21-final-linux-v1-lifecycle-default-summary / median_distinct / execute | +15.42% / +97.37% | +17.49% / +97.17% |
| m21-final-linux-v1-lifecycle-untiered-summary / distinct_collation / prepare | +4.98% / +9.29% | +6.71% / +9.09% |
| m21-final-linux-v1-lifecycle-untiered-summary / covering_range / prepare | +3.06% / +8.10% | +5.48% / +5.29% |
| m21-final-linux-v1-lifecycle-untiered-summary / window_frame / execute | +8.56% / +9.74% | +7.30% / +10.41% |
| m21-final-linux-v1-lifecycle-untiered-summary / core_numeric / prepare | +9.88% / +2.03% | +7.16% / +5.07% |
| m21-final-linux-v1-lifecycle-untiered-summary / concat / prepare | +5.57% / +5.17% | +1.25% / +7.30% |
| m21-final-linux-v1-lifecycle-untiered-summary / format_real / prepare | +6.67% / +5.41% | +2.42% / +12.54% |
| m21-final-linux-v1-lifecycle-untiered-summary / format_real / execute | +0.26% / +11.55% | +5.34% / +7.35% |
| m21-final-linux-v1-lifecycle-untiered-summary / date_parse / execute | +19.53% / +15.50% | +19.14% / +16.11% |
| m21-final-linux-v1-lifecycle-untiered-summary / date_format / execute | +14.98% / +9.36% | +7.52% / +18.06% |
| m21-final-linux-v1-lifecycle-untiered-summary / date_diff / prepare | +6.66% / +6.14% | +2.18% / +10.21% |
| m21-final-linux-write-followup-m7-dml-long-update_with_unaffected_index-v1-summary / update_with_unaffected_index / NORMAL | +8.24% / +7.76% | +13.35% / +1.87% |
| m21-final-linux-write-identical-m7-dml-update_with_unaffected_index-v1-summary / update_with_unaffected_index / NORMAL | +23.50% / +11.43% | +42.94% / +30.20% |
| m21-final-linux-write-identical-m7-maintenance-blob_write_32_bytes_in_64k-v1-summary / blob_write_32_bytes_in_64k / NORMAL | +42.34% / +15.86% | +37.52% / +17.82% |
| m21-final-linux-followup-provider-default-v1-manifest / indexed-update-reused | +8.52% / +2.99% | +8.95% / +8.76% |
| m21-final-linux-identical-provider-default-v1-manifest / open-file-pooled | -1.12% / +8.38% | +65.57% / +9.78% |
| m21-final-linux-identical-provider-default-v1-manifest / prepare-and-first-point | +11.91% / +17.85% | +7.62% / +16.65% |
| m21-final-linux-identical-provider-default-v1-manifest / write-transaction-50-full | +25.48% / +25.26% | +31.15% / +72.82% |
| m21-final-linux-v1-provider-controls-default-manifest / open-memory | +4.49% / +15.67% | +5.04% / +14.32% |
| m21-final-linux-v1-provider-controls-default-manifest / write-transaction-1-normal | +24.14% / +3.44% | +26.80% / +19.71% |
| m21-final-linux-followup-isolated-fts-merge-v1-review / step-1 / WAL/NORMAL | +60.89% / +37.48% | -23.18% / +32.51% |
| m21-final-linux-followup-isolated-fts-merge-v1-review / step-16 / WAL/NORMAL | +13.13% / +17.60% | +8.58% / +10.30% |

## Isolated original SQL lifecycle

Original work, result checks, warmups and samples are retained; one SQL per process removes earlier family history. All cold ratios remain in the receipt, including native-denominator flags when managed time is stable.

| Runtime / SQL | First-prepare time change | First-complete time change | Warm-prepare time change | Warm-execute time change |
| --- | ---: | ---: | ---: | ---: |
| default / concat | -0.12% / +9.33% | -0.01% / -0.26% | -7.54% / +1.88% | -14.79% / -4.78% |
| default / concat | +2.77% / +3.11% | +2.10% / +3.78% | -1.43% / -0.88% | -0.58% / -21.43% |
| default / core_numeric | -2.05% / -2.01% | -4.27% / -2.85% | -3.28% / -0.09% | +29.78% / +17.37% |
| default / core_numeric | -0.02% / -1.71% | +0.41% / -1.91% | +0.02% / -6.82% | +8.83% / -0.70% |
| default / format_integer | +0.46% / -0.62% | +1.58% / -18.37% | -5.10% / -0.49% | -5.41% / +16.57% |
| default / format_integer | +1.93% / -2.33% | +1.31% / -1.48% | -6.23% / -2.92% | -10.02% / +55.75% |
| default / format_real | -0.04% / -3.58% | +0.85% / -5.56% | -4.39% / -4.92% | +0.09% / +24.96% |
| default / format_real | +0.45% / -1.54% | +0.89% / -0.66% | +1.54% / +2.43% | +57.04% / -11.99% |
| default / median_distinct | +1.80% / -0.62% | +2.45% / -0.91% | -2.78% / -0.84% | +7.93% / +5.17% |
| default / median_distinct | -0.83% / +0.77% | -0.26% / +1.40% | -0.30% / +2.01% | -1.49% / +2.95% |
| untiered / core_numeric | -0.90% / +0.89% | -1.02% / +1.07% | +4.37% / -3.60% | +3.51% / -5.10% |
| untiered / core_numeric | +0.44% / -1.84% | +0.95% / -2.55% | -4.11% / +1.87% | +0.16% / +38.91% |
| untiered / date_parse | -2.45% / +5.37% | -2.73% / +3.05% | +12.56% / +2.34% | -15.91% / +0.20% |
| untiered / date_parse | -2.86% / +2.10% | -4.22% / +2.33% | -1.12% / +2.23% | +1.39% / +3.92% |
| untiered / unicode | -0.59% / -0.43% | -1.36% / -1.10% | -6.44% / +5.15% | -0.01% / -0.24% |
| untiered / unicode | +2.28% / +6.40% | -0.37% / -0.25% | +2.82% / +2.11% | -0.39% / -1.11% |
