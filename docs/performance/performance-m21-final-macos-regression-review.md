# M21 final macos regression evidence

All flags and lost passes remain in primary observations. Follow-ups, isolated histories and diagnostic ablations cannot replace them or establish a production gain. Cold native denominators and default tier transitions require interpretation; no flag is automatically waived here.

See the [final assessment](performance-m21-final.md) for source attribution and dispositions. The receipt (`benchmarks/results/m21-final-macos-regression-review.json`) retains every input hash, phase, absolute time, allocation and gained/lost threshold identity.

## Primary 448 screening flags

| Scenario | Managed-time change | Ratio change |
| --- | ---: | ---: |
| m1-codecs-records / record_wide_alternating_nulls_encode_owned | +16.23% / -0.87% | +16.28% / +6.53% |
| m1-codecs-records / record_wide_constants_encode_owned | +23.79% / +21.99% | +17.77% / +8.66% |
| m1-codecs-values / decimal_affinity_utf8 | +8.06% / +17.79% | +5.91% / +17.34% |
| m4-btree / cursor_scan_owned_native_control | +12.60% / +2.50% | +17.86% / +7.04% |
| fts-lookup / rare-small | +1.27% / +0.00% | +8.51% / +7.15% |
| fts-merge / resume-native / WAL/NORMAL | +25.73% / +17.77% | -22.79% / +20.44% |
| parity-maintenance / generated_transfer_resident | +44.80% / +7.78% | -13.25% / +5.92% |

## All throughput observations

| Series | Cases | Repeated >5% | >10% | >30% |
| --- | ---: | ---: | ---: | ---: |
| m21-final-macos-followup-families-v1-summary | 147 | 14 | 4 | 0 |
| m21-final-macos-followup-fts-default-v1-summary | 4 | 0 | 0 | 0 |
| m21-final-macos-followup-lifecycle-default-v1-summary | 126 | 17 | 13 | 10 |
| m21-final-macos-followup-lifecycle-untiered-v1-summary | 126 | 1 | 0 | 0 |
| m21-final-macos-identical-families-v1-summary | 147 | 15 | 8 | 1 |
| m21-final-macos-identical-fts-default-v1-summary | 4 | 0 | 0 | 0 |
| m21-final-macos-identical-lifecycle-default-v1-summary | 126 | 11 | 5 | 2 |
| m21-final-macos-identical-lifecycle-untiered-v1-summary | 126 | 0 | 0 | 0 |
| m21-final-macos-v1-common-default-summary | 28 | 1 | 1 | 0 |
| m21-final-macos-v1-common-untiered-summary | 28 | 0 | 0 | 0 |
| m21-final-macos-v1-full-summary | 448 | 7 | 2 | 0 |
| m21-final-macos-v1-lifecycle-default-summary | 126 | 9 | 4 | 2 |
| m21-final-macos-v1-lifecycle-untiered-summary | 126 | 2 | 1 | 0 |

## Follow-up and identical-binary flags

Each unfavorable later observation is retained below, including flags introduced by a follow-up. Diagnostic build comparisons are labelled as such in their provenance.

| Series / scenario | Managed-time change | Ratio change |
| --- | ---: | ---: |
| m21-final-macos-followup-families-v1-summary / packed_record_header_decode | +8.82% / +8.12% | -4.29% / +4.37% |
| m21-final-macos-followup-families-v1-summary / exact_span_page_edge_decode | +27.65% / +10.08% | +25.86% / +9.46% |
| m21-final-macos-followup-families-v1-summary / record_numeric_row_encode_owned | +6.15% / +5.25% | +12.21% / +7.21% |
| m21-final-macos-followup-families-v1-summary / decimal_exponent_utf8 | +6.28% / +10.01% | +10.54% / -6.83% |
| m21-final-macos-followup-families-v1-summary / cursor_scan_copy_payload | +12.00% / +9.18% | +1.24% / +5.99% |
| m21-final-macos-followup-families-v1-summary / cursor_scan_owned_native_control | -1.01% / +6.87% | +12.74% / +6.16% |
| m21-final-macos-followup-families-v1-summary / rare-cold | +11.01% / +29.89% | -1.32% / +15.46% |
| m21-final-macos-followup-families-v1-summary / phrase-cold | -1.99% / +15.03% | +8.90% / +23.55% |
| m21-final-macos-followup-families-v1-summary / common-limit-none | +5.80% / +5.87% | +5.80% / +2.46% |
| m21-final-macos-followup-families-v1-summary / common-desc-column | +15.37% / +6.85% | +11.77% / +3.62% |
| m21-final-macos-followup-families-v1-summary / common-rowid-multilevel | +1.75% / +21.05% | +13.58% / +18.17% |
| m21-final-macos-followup-families-v1-summary / common-desc-multilevel | +9.93% / +17.48% | +9.93% / +13.81% |
| m21-final-macos-followup-families-v1-summary / generated_stored_transfer | +15.72% / +5.08% | +4.65% / +31.17% |
| m21-final-macos-followup-families-v1-summary / generated_transfer_no_index | +24.94% / +16.93% | +25.83% / +62.79% |
| m21-final-macos-followup-lifecycle-default-v1-summary / core_numeric / execute | +52.65% / +45.08% | +57.02% / +48.30% |
| m21-final-macos-followup-lifecycle-default-v1-summary / concat / execute | +72.51% / +78.23% | +71.89% / +77.24% |
| m21-final-macos-followup-lifecycle-default-v1-summary / unicode / execute | +41.23% / +39.27% | +35.09% / +44.40% |
| m21-final-macos-followup-lifecycle-default-v1-summary / format_integer / execute | +96.57% / +44.16% | +91.78% / +45.95% |
| m21-final-macos-followup-lifecycle-default-v1-summary / format_real / execute | +129.04% / +28.81% | +124.49% / +27.21% |
| m21-final-macos-followup-lifecycle-default-v1-summary / date_diff / prepare | +226.78% / +232.07% | +232.43% / +238.16% |
| m21-final-macos-followup-lifecycle-default-v1-summary / date_diff / execute | +11.90% / +5.20% | +12.09% / +2.29% |
| m21-final-macos-followup-lifecycle-default-v1-summary / json_text_extract / prepare | +238.48% / +218.38% | +232.83% / +230.99% |
| m21-final-macos-followup-lifecycle-default-v1-summary / jsonb_extract / prepare | +540.50% / +29.68% | +515.25% / +31.90% |
| m21-final-macos-followup-lifecycle-default-v1-summary / jsonb_extract / execute | +191.29% / +187.55% | +191.94% / +183.14% |
| m21-final-macos-followup-lifecycle-default-v1-summary / json_operators / prepare | +319.75% / +42.05% | +321.16% / +50.23% |
| m21-final-macos-followup-lifecycle-default-v1-summary / json_operators / execute | +230.28% / +97.34% | +213.45% / +97.91% |
| m21-final-macos-followup-lifecycle-default-v1-summary / json_construct / execute | +6.94% / +9.16% | +6.65% / +10.55% |
| m21-final-macos-followup-lifecycle-default-v1-summary / jsonb_construct / execute | +17.51% / +5.69% | +18.63% / +4.88% |
| m21-final-macos-followup-lifecycle-default-v1-summary / json_mutate / execute | +25.16% / +39.94% | +23.30% / +40.62% |
| m21-final-macos-followup-lifecycle-default-v1-summary / median_table_scan / execute | +5.69% / +14.11% | +5.48% / +13.54% |
| m21-final-macos-followup-lifecycle-default-v1-summary / json_filtered_key / execute | +19.76% / +53.96% | +21.32% / +67.20% |
| m21-final-macos-followup-lifecycle-untiered-v1-summary / json5 / execute | +0.51% / -1.49% | +9.58% / +6.30% |
| m21-final-macos-identical-families-v1-summary / record_wide_all_nulls_encode_owned | +8.94% / +6.40% | -3.06% / +17.90% |
| m21-final-macos-identical-families-v1-summary / decimal_affinity_utf8 | +13.66% / +8.33% | +17.57% / +17.77% |
| m21-final-macos-identical-families-v1-summary / decimal_exponent_utf8 | +9.89% / +3.69% | +9.96% / +15.61% |
| m21-final-macos-identical-families-v1-summary / rowid_random_seek_copy_payload | -0.20% / +2.76% | +6.52% / +15.14% |
| m21-final-macos-identical-families-v1-summary / cursor_scan_owned_native_control | +14.99% / +6.32% | +16.39% / +16.78% |
| m21-final-macos-identical-families-v1-summary / common-limit-rowid | +18.40% / +12.40% | +14.58% / +2.48% |
| m21-final-macos-identical-families-v1-summary / common-limit-desc | +5.48% / +9.65% | +5.48% / +12.97% |
| m21-final-macos-identical-families-v1-summary / common-desc-column | +28.26% / +8.03% | +40.28% / +1.49% |
| m21-final-macos-identical-families-v1-summary / common-desc-segments | +4.51% / +13.40% | +10.11% / +13.40% |
| m21-final-macos-identical-families-v1-summary / common-desc-multilevel | +20.30% / +17.51% | +12.54% / +13.60% |
| m21-final-macos-identical-families-v1-summary / step-16 / WAL/NORMAL | +3.75% / +4.70% | +6.34% / +25.67% |
| m21-final-macos-identical-families-v1-summary / step-none / WAL/NORMAL | -20.12% / +8.79% | +18.50% / +19.65% |
| m21-final-macos-identical-families-v1-summary / step-tombstones / WAL/NORMAL | +50.53% / +34.10% | -15.27% / -16.72% |
| m21-final-macos-identical-families-v1-summary / default-inserts-full / WAL/FULL | +52.88% / +16.64% | +55.96% / +18.15% |
| m21-final-macos-identical-families-v1-summary / vacuum_into_1024 | +3.13% / -5.53% | +5.70% / +7.39% |
| m21-final-macos-identical-lifecycle-default-v1-summary / format_integer / execute | +102.92% / +30.84% | +92.63% / +28.86% |
| m21-final-macos-identical-lifecycle-default-v1-summary / format_real / execute | +36.59% / +73.19% | +34.69% / +70.93% |
| m21-final-macos-identical-lifecycle-default-v1-summary / date_parse / execute | +17.11% / +13.91% | +18.03% / +14.19% |
| m21-final-macos-identical-lifecycle-default-v1-summary / json_text_extract / execute | +6.27% / +5.11% | +6.72% / +7.32% |
| m21-final-macos-identical-lifecycle-default-v1-summary / jsonb_extract / prepare | +509.47% / +6.54% | +527.45% / +5.04% |
| m21-final-macos-identical-lifecycle-default-v1-summary / jsonb_extract / execute | +200.44% / +6.96% | +201.58% / +4.25% |
| m21-final-macos-identical-lifecycle-default-v1-summary / json_operators / prepare | +445.10% / +10.85% | +457.65% / +9.64% |
| m21-final-macos-identical-lifecycle-default-v1-summary / json_validate / prepare | +9.79% / +17.88% | +6.29% / +18.90% |
| m21-final-macos-identical-lifecycle-default-v1-summary / json5 / prepare | +15.92% / +5.15% | +15.72% / +3.17% |
| m21-final-macos-identical-lifecycle-default-v1-summary / median_distinct / prepare | +12.14% / +9.86% | +3.28% / +12.99% |
| m21-final-macos-identical-lifecycle-default-v1-summary / median_distinct / execute | +21.89% / +28.28% | +22.10% / +30.08% |
| m21-final-macos-v1-common-default-summary / fts4 / update-changing / memory / one batch transaction | +10.14% / +84.02% | +14.31% / +83.06% |
| m21-final-macos-v1-lifecycle-default-summary / union_all / execute | +7.06% / +14.01% | +6.54% / +14.01% |
| m21-final-macos-v1-lifecycle-default-summary / window_frame / execute | +34.90% / +37.03% | +31.52% / +36.58% |
| m21-final-macos-v1-lifecycle-default-summary / format_real / execute | +65.44% / +50.61% | +65.19% / +50.07% |
| m21-final-macos-v1-lifecycle-default-summary / date_format / prepare | +27.25% / +14.39% | +22.84% / +12.50% |
| m21-final-macos-v1-lifecycle-default-summary / json_mutate / execute | +7.08% / +40.98% | +5.84% / +38.17% |
| m21-final-macos-v1-lifecycle-default-summary / median_expression / prepare | +46.66% / +3.47% | +49.47% / +5.84% |
| m21-final-macos-v1-lifecycle-default-summary / median_index_range / prepare | +30.37% / +3.84% | +28.68% / +5.64% |
| m21-final-macos-v1-lifecycle-default-summary / median_sliding_32 / prepare | +28.43% / +5.90% | +25.53% / +5.22% |
| m21-final-macos-v1-lifecycle-default-summary / median_sliding_32 / execute | +80.07% / +19.96% | +80.56% / +18.92% |
| m21-final-macos-v1-lifecycle-untiered-summary / json_text_extract / prepare | +0.02% / +1.52% | +5.77% / +5.30% |
| m21-final-macos-v1-lifecycle-untiered-summary / json_mutate / prepare | +11.31% / -1.04% | +10.20% / +10.53% |
| m21-final-macos-identical-provider-default-v1-manifest / indexed-update-reused | +12.26% / +9.74% | +11.82% / +7.15% |
| m21-final-macos-identical-provider-default-v1-manifest / write-transaction-1-normal | -2.65% / +4.97% | +6.19% / +16.66% |
| m21-final-macos-identical-provider-default-v1-manifest / write-transaction-50-full | +7.14% / +5.06% | +15.06% / -0.23% |
| m21-final-macos-v1-provider-controls-default-manifest / indexed-read-reused | +2.33% / -0.22% | +5.56% / +15.01% |
| m21-final-macos-followup-isolated-fts-lookup-v1-review / rare-cold | -15.20% / +5.90% | +17.78% / +5.89% |
| m21-final-macos-followup-isolated-fts-lookup-v1-review / phrase-cold | +5.35% / +9.63% | +5.35% / +5.57% |
| m21-final-macos-followup-isolated-fts-lookup-v1-review / common-desc-column | +14.33% / +10.46% | +10.87% / +13.91% |
| m21-final-macos-lookup-ablation-rebuilt-v1-review / rare-cold | -4.48% / +6.36% | +6.76% / +6.36% |
| m21-final-macos-lookup-ablation-rebuilt-v1-review / phrase-cold | +8.40% / +8.40% | +8.40% / +12.57% |
| m21-final-macos-lookup-ablation-row-layout-v1-review / common-desc-column | +19.02% / +15.07% | +0.23% / +5.21% |

## Isolated original SQL lifecycle

Original work, result checks, warmups and samples are retained; one SQL per process removes earlier family history. All cold ratios remain in the receipt, including native-denominator flags when managed time is stable.

| Runtime / SQL | First-prepare time change | First-complete time change | Warm-prepare time change | Warm-execute time change |
| --- | ---: | ---: | ---: | ---: |
| default / concat | +0.52% / -0.14% | +4.49% / +4.19% | -2.55% / -1.48% | -0.71% / +0.00% |
| default / core_numeric | +2.03% / +57.43% | +2.25% / +11.02% | -1.57% / -0.50% | -3.55% / +1.26% |
| default / date_diff | +0.39% / -1.89% | -1.53% / -0.30% | -0.39% / -2.59% | +2.18% / -1.07% |
| default / date_format | -0.16% / -0.42% | +1.60% / +0.90% | +1.58% / +1.79% | -1.27% / -0.71% |
| default / format_integer | -0.69% / +0.63% | -2.43% / +1.27% | -0.03% / +0.86% | +1.09% / +0.76% |
| default / format_real | -4.90% / +0.02% | +1.01% / -0.33% | -1.14% / -1.29% | +1.43% / +1.78% |
| default / json_mutate | -1.20% / +0.38% | -2.90% / -3.50% | -1.30% / -0.65% | -6.93% / -7.64% |
| default / json_operators | +7.77% / -0.04% | -0.87% / +0.12% | +0.64% / +0.80% | +4.39% / +11.43% |
| default / json_text_extract | +0.46% / -0.03% | -1.31% / -1.81% | +0.12% / -0.17% | -7.59% / +33.82% |
| default / json_validate | -0.51% / +1.75% | +0.98% / +0.96% | +1.74% / -1.49% | +1.71% / -1.05% |
| default / jsonb_aggregate | -1.24% / +1.28% | +1.61% / -0.14% | +0.26% / -0.87% | -1.22% / +2.51% |
| default / jsonb_construct | +2.40% / -0.85% | +4.29% / +0.39% | -0.02% / -0.09% | -8.84% / -1.23% |
| default / jsonb_extract | -5.95% / -1.16% | -1.30% / -2.47% | -0.94% / -1.62% | -11.54% / -13.86% |
| default / jsonb_mutate | +1.82% / -0.65% | -1.23% / -5.97% | -1.96% / +1.36% | +26.42% / -0.80% |
| default / median_index_range | +0.33% / -0.16% | +0.09% / +0.97% | -1.39% / +0.54% | -3.20% / -3.22% |
| default / median_sliding_32 | -0.02% / +0.98% | -3.22% / +3.52% | -0.75% / -2.85% | -2.18% / -3.22% |
| default / percentiles_unsorted | -1.14% / +0.08% | -0.94% / -1.17% | -1.49% / -1.78% | -1.06% / -1.48% |
| default / unicode | -1.10% / -0.40% | +1.02% / -0.46% | -0.29% / -2.09% | +0.43% / -0.23% |
| default / window_frame | +13.02% / -0.46% | +0.64% / -1.05% | -2.97% / -0.73% | -10.43% / -8.96% |
| untiered / aggregate_covering_control | -0.26% / -0.05% | +0.03% / -0.50% | -3.82% / -2.91% | -0.43% / -0.06% |
| untiered / json5 | -1.30% / -1.21% | -0.51% / -0.62% | -1.05% / -0.41% | -1.26% / -0.51% |
| untiered / json_construct | -0.64% / -0.87% | +0.43% / +0.34% | -0.15% / -0.11% | -1.77% / -7.54% |
| untiered / json_mutate | +0.29% / -0.83% | -1.76% / -2.46% | +3.67% / +5.06% | -0.95% / -2.67% |
| untiered / json_operators | -0.24% / -0.37% | +0.66% / +0.38% | -1.74% / +0.92% | -0.11% / -6.33% |
| untiered / json_patch | -0.13% / +0.14% | -0.44% / -0.61% | -2.92% / -1.55% | -0.42% / -1.29% |
| untiered / jsonb_construct | -0.27% / -0.23% | +1.58% / -0.35% | +0.49% / +3.42% | -3.05% / -5.07% |
