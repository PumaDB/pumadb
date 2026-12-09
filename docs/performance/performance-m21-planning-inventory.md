# M21 planning inventory

Derived from the completed M20 sweeps on 2026-11-02. **No new performance run** is represented here. These historical engine hashes are not asserted to match an arbitrary later checkout. [M21.0](../archive/todo-m21-2026-12-08.md#m210--freeze-the-starting-point-and-reproduce-the-macos-baseline) requires a fresh matched baseline before implementation claims.

[Research and candidate mechanisms](performance-m21-plan.md). All input hashes, times, allocations, identities and target distances (`benchmarks/results/m21-planning-inventory.json`).

Slowdown is managed median / native median. Both unrounded independent ratios must be strictly below each threshold. Counts are cumulative, unweighted and use the original 448 denominator; they are not an application-wide speedup. Supplemental provider, async, runtime and memory-profile rows stay separate.

| Retained platform sweep | Measured / 448 | <1× | <1.2× | <1.6× | <2× | <5× |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| macos (`benchmarks/results/m20-completion-macos-v2-engine-summary.json`) | 448 / 448 | 72 | 163 | 261 | 331 | 440 |
| windows (`benchmarks/results/m20-completion-windows-v2-engine-summary.json`) | 447 / 448 | 74 | 117 | 217 | 308 | 443 |
| linux (`benchmarks/results/m20-completion-linux-v2-engine-summary.json`) | 448 / 448 | 53 | 109 | 191 | 233 | 429 |

Windows keeps `m2-vfs/canonical_path_has_moved` unavailable because native win32 lacks `SQLITE_FCNTL_HAS_MOVED`; it is neither a pass nor removed from the denominator.

The macOS goals remain **≥241 below 1.2× and ≥361 below 1.6×**, needing **78 and 100 net new passes**. The disjoint bands are 72 below 1×, 91 at 1–<1.2×, 98 at 1.2–<1.6×, 70 at 1.6–<2×, 109 at 2–<5× and 8 at ≥5×. Even moving all 70 near misses below 1.6× leaves 30 necessary gains among cases now at ≥2×, assuming no lost passes.

## Disjoint opportunity groups

Preparation rows from query/built-in/parity families belong only to Shared SQL preparation. Sensitivity columns count extra <1.6× passes if every current miss in that group became 10%, 20% or 30% faster with native time fixed. **These are arithmetic capacities, not forecasts or additive promises across experiments.**

| Group | Cases | <1× | <1.2× | <1.6× | <2× | <5× | +passes at −10% | at −20% | at −30% |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Shared SQL preparation | 107 | 4 | 18 | 42 | 64 | 103 | 9 | 22 | 33 |
| Query and aggregate execution | 30 | 7 | 11 | 15 | 21 | 30 | 2 | 6 | 11 |
| JSON and scalar execution | 33 | 0 | 5 | 18 | 29 | 33 | 4 | 11 | 12 |
| FTS reads | 62 | 14 | 14 | 17 | 29 | 62 | 6 | 12 | 21 |
| RTREE | 10 | 1 | 3 | 3 | 9 | 10 | 5 | 6 | 7 |
| Managed callbacks and API | 14 | 1 | 6 | 9 | 11 | 14 | 2 | 2 | 4 |
| Transfer and maintenance | 12 | 0 | 2 | 8 | 10 | 12 | 1 | 2 | 4 |
| FTS writes and merge | 39 | 0 | 6 | 17 | 20 | 36 | 2 | 3 | 8 |
| Storage controls | 37 | 6 | 21 | 31 | 35 | 36 | 0 | 4 | 5 |
| Primitive controls | 69 | 35 | 57 | 66 | 68 | 69 | 2 | 2 | 2 |
| Ordinary SQL and DML controls | 35 | 4 | 20 | 35 | 35 | 35 | 0 | 0 | 0 |

## Scale of the remaining goal

A hypothetical uniform 20% managed-time reduction would produce 248 below 1.2× and 331 below 1.6×; 25% would produce 261 and 358. This is not a realistic optimization model. It shows why isolated micro-optimizations or threshold noise cannot establish the larger goal.

## All 448 macOS identities

Cuts are `max(0, 1 - threshold / max(two ratios))`. They only reach the boundary; strict acceptance needs a larger cut and measurement headroom. Contract caveats and absolute timings remain in the JSON and original reports.

| Group / scenario | Ratio run 1 / 2 | Cut to 1.6× boundary | Cut to 1.2× boundary |
| --- | ---: | ---: | ---: |
| **Shared SQL preparation** | | | |
| builtins / json_tree / prepare | 5.7022× / 5.5598× | 71.9% | 79.0% |
| parity-functions / json_filtered_key / prepare | 5.5549× / 5.4578× | 71.2% | 78.4% |
| builtins / json_each / prepare | 5.4711× / 5.5226× | 71.0% | 78.3% |
| queries / join / prepare | 4.5830× / 5.1015× | 68.6% | 76.5% |
| builtins / jsonb_each / prepare | 3.6452× / 3.9622× | 59.6% | 69.7% |
| builtins / jsonb_tree / prepare | 3.9331× / 3.9304× | 59.3% | 69.5% |
| parity-functions / percentiles_unsorted / prepare | 3.6940× / 3.7826× | 57.7% | 68.3% |
| parity-functions / aggregate_covering_control / prepare | 3.6771× / 3.6045× | 56.5% | 67.4% |
| queries / left_join / prepare | 3.5565× / 3.6480× | 56.1% | 67.1% |
| parity-functions / median_expression / prepare | 3.4150× / 3.3970× | 53.1% | 64.9% |
| queries / correlated_subquery / prepare | 2.9081× / 3.3994× | 52.9% | 64.7% |
| parity-functions / median_unsorted / prepare | 3.3810× / 3.2587× | 52.7% | 64.5% |
| builtins / pragma_indexes / prepare | 3.2061× / 3.1912× | 50.1% | 62.6% |
| queries / recursive_cte / prepare | 2.9349× / 3.1372× | 49.0% | 61.7% |
| parity-functions / median_distinct / prepare | 3.0719× / 3.0251× | 47.9% | 60.9% |
| queries / full_join / prepare | 2.7407× / 3.0673× | 47.8% | 60.9% |
| parity-functions / median_covering_filtered / prepare | 3.0559× / 3.0271× | 47.6% | 60.7% |
| queries / union_all / prepare | 2.9189× / 2.9856× | 46.4% | 59.8% |
| parity-functions / median_index_range / prepare | 2.9768× / 2.9852× | 46.4% | 59.8% |
| queries / derived_table / prepare | 2.8340× / 2.8771× | 44.4% | 58.3% |
| builtins / json_pretty / prepare | 2.8245× / 2.8760× | 44.4% | 58.3% |
| parity-functions / median_table_scan / prepare | 2.8153× / 2.8683× | 44.2% | 58.2% |
| parity-functions / percentiles_grouped / prepare | 2.8148× / 2.7902× | 43.2% | 57.4% |
| queries / aggregate / prepare | 2.5867× / 2.7503× | 41.8% | 56.4% |
| queries / cte_materialized / prepare | 2.5147× / 2.6290× | 39.1% | 54.4% |
| queries / intersect / prepare | 2.5727× / 2.6109× | 38.7% | 54.0% |
| builtins / jsonb_aggregate / prepare | 2.4017× / 2.5331× | 36.8% | 52.6% |
| builtins / json_aggregate / prepare | 2.4447× / 2.5108× | 36.3% | 52.2% |
| queries / partial_index / prepare | 2.4873× / 2.4178× | 35.7% | 51.8% |
| builtins / pragma_tables / prepare | 2.3350× / 2.3479× | 31.9% | 48.9% |
| builtins / unicode / prepare | 2.3154× / 2.2803× | 30.9% | 48.2% |
| builtins / core_text / prepare | 2.1571× / 2.2970× | 30.3% | 47.8% |
| parity-functions / math_transcendental / prepare | 2.2476× / 2.2695× | 29.5% | 47.1% |
| parity-functions / math_numeric / prepare | 2.2266× / 2.1534× | 28.1% | 46.1% |
| queries / expression_index / prepare | 2.2058× / 2.2176× | 27.8% | 45.9% |
| builtins / core_numeric / prepare | 2.2112× / 2.1910× | 27.6% | 45.7% |
| builtins / json_validate / prepare | 2.1437× / 2.1424× | 25.4% | 44.0% |
| builtins / json_mutate / prepare | 2.0378× / 2.1016× | 23.9% | 42.9% |
| queries / covering_range / prepare | 2.0979× / 2.0928× | 23.7% | 42.8% |
| builtins / jsonb_mutate / prepare | 2.0096× / 2.0506× | 22.0% | 41.5% |
| queries / or_in / prepare | 1.9508× / 2.0427× | 21.7% | 41.3% |
| builtins / format_integer / prepare | 2.0207× / 1.9817× | 20.8% | 40.6% |
| builtins / json_insert_array / prepare | 2.0153× / 1.9793× | 20.6% | 40.5% |
| queries / distinct_collation / prepare | 1.9509× / 1.9995× | 20.0% | 40.0% |
| builtins / json_patch / prepare | 1.9558× / 1.9649× | 18.6% | 38.9% |
| builtins / jsonb_extract / prepare | 1.9511× / 1.9370× | 18.0% | 38.5% |
| builtins / concat / prepare | 1.9001× / 1.8845× | 15.8% | 36.8% |
| builtins / jsonb_construct / prepare | 1.8754× / 1.8810× | 14.9% | 36.2% |
| builtins / json_construct / prepare | 1.8720× / 1.8797× | 14.9% | 36.2% |
| builtins / date_format / prepare | 1.6904× / 1.8701× | 14.4% | 35.8% |
| builtins / json_text_extract / prepare | 1.8244× / 1.8695× | 14.4% | 35.8% |
| queries / sort_top100 / prepare | 1.8394× / 1.8497× | 13.5% | 35.1% |
| builtins / json5 / prepare | 1.8392× / 1.7867× | 13.0% | 34.8% |
| builtins / format_real / prepare | 1.7649× / 1.8296× | 12.5% | 34.4% |
| builtins / date_diff / prepare | 1.8263× / 1.8212× | 12.4% | 34.3% |
| builtins / date_parse / prepare | 1.7975× / 1.7973× | 11.0% | 33.2% |
| m5-prepare / table_point_query / held_read / preencoded_utf8 | 1.7737× / 1.6674× | 9.8% | 32.3% |
| parity-functions / percentiles_sliding_128 / prepare | 1.7199× / 1.7479× | 8.5% | 31.3% |
| m5-prepare / first_statement_quoted_semicolon_tail / autocommit / string | 1.7106× / 1.7423× | 8.2% | 31.1% |
| m5-prepare / table_point_query / autocommit / string | 1.7206× / 1.6348× | 7.0% | 30.3% |
| queries / scan / prepare | 1.7110× / 1.7075× | 6.5% | 29.9% |
| m5-prepare / first_statement_quoted_semicolon_tail / held_read / string | 1.6914× / 1.6959× | 5.7% | 29.2% |
| m5-prepare / table_point_query / autocommit / preencoded_utf8 | 1.6631× / 1.6748× | 4.5% | 28.4% |
| builtins / json_operators / prepare | 1.6532× / 1.6557× | 3.4% | 27.5% |
| m5-prepare / table_point_query / held_read / string | 1.6397× / 1.6096× | 2.4% | 26.8% |
| builtins / json_window / prepare | 1.5192× / 1.5084× | 0.0% | 21.0% |
| parity-functions / median_sliding_32 / prepare | 1.5157× / 1.5000× | 0.0% | 20.8% |
| queries / window_frame / prepare | 1.4836× / 1.4609× | 0.0% | 19.1% |
| m5-prepare / first_statement_late_unicode_tail / held_read / string | 1.4403× / 1.3943× | 0.0% | 16.7% |
| m5-prepare / first_statement_long_tail_read_sql / held_read / string / full SQL materialized | 1.3948× / 1.4290× | 0.0% | 16.0% |
| m5-prepare / first_statement_long_tail / autocommit / string | 1.4197× / 1.4032× | 0.0% | 15.5% |
| m5-prepare / first_statement_late_unicode_tail / autocommit / string | 1.3989× / 1.4130× | 0.0% | 15.1% |
| m5-prepare / first_statement_quoted_semicolon_tail / autocommit / preencoded_utf8 | 1.4031× / 1.3797× | 0.0% | 14.5% |
| m5-prepare / first_statement_long_tail_read_sql / autocommit / string / full SQL materialized | 1.3853× / 1.3993× | 0.0% | 14.2% |
| m5-prepare / first_statement_long_tail / held_read / string | 1.3963× / 1.3794× | 0.0% | 14.1% |
| m5-prepare / wide_projection_16 / held_read / preencoded_utf8 | 1.3823× / 1.3125× | 0.0% | 13.2% |
| queries / window_rank / prepare | 1.3711× / 1.3086× | 0.0% | 12.5% |
| m5-prepare / first_statement_quoted_semicolon_tail / held_read / preencoded_utf8 | 1.3446× / 1.3683× | 0.0% | 12.3% |
| m5-prepare / wide_projection_16 / autocommit / preencoded_utf8 | 1.3621× / 1.3025× | 0.0% | 11.9% |
| m5-prepare / wide_projection_16 / autocommit / string | 1.3606× / 1.2890× | 0.0% | 11.8% |
| m5-prepare / wide_projection_16 / held_read / string | 1.3589× / 1.3292× | 0.0% | 11.7% |
| m5-prepare / table_query_24_indexes / autocommit / string | 1.3110× / 1.3504× | 0.0% | 11.1% |
| m5-prepare / named_projection_16 / held_read / preencoded_utf8 | 1.3306× / 1.2777× | 0.0% | 9.8% |
| m5-prepare / table_query_24_indexes / held_read / string | 1.2980× / 1.3250× | 0.0% | 9.4% |
| m5-prepare / named_projection_16 / held_read / string | 1.3239× / 1.2814× | 0.0% | 9.4% |
| m5-prepare / table_query_24_indexes / held_read / preencoded_utf8 | 1.3059× / 1.3038× | 0.0% | 8.1% |
| m5-prepare / named_projection_16 / autocommit / string | 1.3053× / 1.2620× | 0.0% | 8.1% |
| m5-prepare / table_query_24_indexes / autocommit / preencoded_utf8 | 1.2617× / 1.3011× | 0.0% | 7.8% |
| m5-prepare / named_projection_16 / autocommit / preencoded_utf8 | 1.2845× / 1.2702× | 0.0% | 6.6% |
| m5-prepare / first_statement_long_tail_read_sql / held_read / preencoded_utf8 / full SQL materialized | 1.1895× / 1.1969× | 0.0% | 0.0% |
| m5-prepare / first_statement_long_tail_read_sql / autocommit / preencoded_utf8 / full SQL materialized | 1.1840× / 1.1904× | 0.0% | 0.0% |
| m5-prepare / first_statement_late_unicode_tail / autocommit / preencoded_utf8 | 1.1515× / 1.1822× | 0.0% | 0.0% |
| m5-prepare / first_statement_long_tail / autocommit / preencoded_utf8 | 1.1746× / 1.1582× | 0.0% | 0.0% |
| m5-prepare / first_statement_late_unicode_tail / held_read / preencoded_utf8 | 1.1587× / 1.1717× | 0.0% | 0.0% |
| m5-prepare / first_statement_long_tail / held_read / preencoded_utf8 | 1.1510× / 1.1556× | 0.0% | 0.0% |
| m5-prepare / aliased_expression / held_read / preencoded_utf8 | 1.1479× / 1.1459× | 0.0% | 0.0% |
| m5-prepare / aliased_expression / autocommit / preencoded_utf8 | 1.1435× / 1.1393× | 0.0% | 0.0% |
| m5-prepare / unaliased_expression / held_read / preencoded_utf8 | 1.1269× / 1.1168× | 0.0% | 0.0% |
| m5-prepare / aliased_expression / held_read / string | 1.1165× / 1.1087× | 0.0% | 0.0% |
| m5-prepare / aliased_expression / autocommit / string | 1.1098× / 1.0972× | 0.0% | 0.0% |
| m5-prepare / unaliased_expression / autocommit / preencoded_utf8 | 1.0800× / 1.1075× | 0.0% | 0.0% |
| m5-prepare / unaliased_expression / autocommit / string | 1.0374× / 1.0677× | 0.0% | 0.0% |
| m5-prepare / unaliased_expression / held_read / string | 1.0175× / 1.0658× | 0.0% | 0.0% |
| m5-prepare / named_projection_64 / autocommit / string | 0.6020× / 0.6058× | 0.0% | 0.0% |
| m5-prepare / named_projection_64 / autocommit / preencoded_utf8 | 0.6005× / 0.6050× | 0.0% | 0.0% |
| m5-prepare / named_projection_64 / held_read / preencoded_utf8 | 0.5972× / 0.6044× | 0.0% | 0.0% |
| m5-prepare / named_projection_64 / held_read / string | 0.5970× / 0.6005× | 0.0% | 0.0% |
| **Query and aggregate execution** | | | |
| queries / union_all / execute | 2.7225× / 2.7488× | 41.8% | 56.3% |
| queries / join / execute | 2.2717× / 2.4475× | 34.6% | 51.0% |
| queries / left_join / execute | 2.3266× / 2.3252× | 31.2% | 48.4% |
| parity-functions / median_covering_filtered / execute | 2.3164× / 2.2968× | 30.9% | 48.2% |
| queries / derived_table / execute | 2.2286× / 2.2095× | 28.2% | 46.2% |
| queries / sort_top100 / execute | 1.9856× / 2.1281× | 24.8% | 43.6% |
| queries / partial_index / execute | 2.0821× / 2.0918× | 23.5% | 42.6% |
| queries / or_in / execute | 2.0349× / 2.0248× | 21.4% | 41.0% |
| parity-functions / median_index_range / execute | 1.9932× / 2.0319× | 21.3% | 40.9% |
| queries / correlated_subquery / execute | 1.9952× / 1.9636× | 19.8% | 39.9% |
| queries / covering_range / execute | 1.9806× / 1.8742× | 19.2% | 39.4% |
| queries / expression_index / execute | 1.9276× / 1.9007× | 17.0% | 37.7% |
| parity-functions / median_expression / execute | 1.9218× / 1.8628× | 16.7% | 37.6% |
| queries / cte_materialized / execute | 1.6830× / 1.7251× | 7.2% | 30.4% |
| queries / aggregate / execute | 1.5280× / 1.6146× | 0.9% | 25.7% |
| queries / full_join / execute | 1.4849× / 1.4706× | 0.0% | 19.2% |
| parity-functions / median_table_scan / execute | 1.4054× / 1.3566× | 0.0% | 14.6% |
| queries / window_rank / execute | 1.3555× / 1.3657× | 0.0% | 12.1% |
| queries / recursive_cte / execute | 1.3621× / 1.3591× | 0.0% | 11.9% |
| parity-functions / aggregate_covering_control / execute | 1.1478× / 1.1845× | 0.0% | 0.0% |
| parity-functions / median_unsorted / execute | 1.1296× / 1.0983× | 0.0% | 0.0% |
| queries / window_frame / execute | 1.1230× / 1.0549× | 0.0% | 0.0% |
| parity-functions / median_distinct / execute | 1.0515× / 1.0523× | 0.0% | 0.0% |
| queries / distinct_collation / execute | 0.9573× / 0.9810× | 0.0% | 0.0% |
| parity-functions / percentiles_grouped / execute | 0.8281× / 0.8227× | 0.0% | 0.0% |
| queries / scan / execute | 0.7958× / 0.7282× | 0.0% | 0.0% |
| parity-functions / percentiles_sliding_128 / execute | 0.7302× / 0.7319× | 0.0% | 0.0% |
| parity-functions / percentiles_unsorted / execute | 0.6933× / 0.6846× | 0.0% | 0.0% |
| parity-functions / median_sliding_32 / execute | 0.6562× / 0.6547× | 0.0% | 0.0% |
| queries / intersect / execute | 0.4866× / 0.4747× | 0.0% | 0.0% |
| **JSON and scalar execution** | | | |
| parity-functions / json_filtered_key / execute | 2.7412× / 2.7145× | 41.6% | 56.2% |
| builtins / json_each / execute | 2.4217× / 2.3722× | 33.9% | 50.4% |
| builtins / jsonb_each / execute | 2.4000× / 2.2973× | 33.3% | 50.0% |
| builtins / format_real / execute | 1.9572× / 2.0263× | 21.0% | 40.8% |
| builtins / json_pretty / execute | 1.9834× / 1.9979× | 19.9% | 39.9% |
| builtins / json_patch / execute | 1.8950× / 1.9570× | 18.2% | 38.7% |
| builtins / json_mutate / execute | 1.8921× / 1.9347× | 17.3% | 38.0% |
| builtins / json_insert_array / execute | 1.8328× / 1.8170× | 12.7% | 34.5% |
| builtins / json_operators / execute | 1.7727× / 1.8218× | 12.2% | 34.1% |
| builtins / json_construct / execute | 1.7974× / 1.7322× | 11.0% | 33.2% |
| builtins / jsonb_mutate / execute | 1.7953× / 1.7869× | 10.9% | 33.2% |
| builtins / jsonb_tree / execute | 1.5211× / 1.7500× | 8.6% | 31.4% |
| builtins / json_text_extract / execute | 1.6713× / 1.7449× | 8.3% | 31.2% |
| builtins / date_parse / execute | 1.5647× / 1.6776× | 4.6% | 28.5% |
| builtins / format_integer / execute | 1.5526× / 1.6085× | 0.5% | 25.4% |
| builtins / pragma_indexes / execute | 1.4880× / 1.5932× | 0.0% | 24.7% |
| builtins / json_validate / execute | 1.5552× / 1.5859× | 0.0% | 24.3% |
| builtins / jsonb_aggregate / execute | 1.5764× / 1.5799× | 0.0% | 24.0% |
| builtins / jsonb_extract / execute | 1.4751× / 1.5097× | 0.0% | 20.5% |
| builtins / json_tree / execute | 1.5055× / 1.5037× | 0.0% | 20.3% |
| builtins / json_aggregate / execute | 1.4755× / 1.4952× | 0.0% | 19.7% |
| builtins / unicode / execute | 1.3969× / 1.3976× | 0.0% | 14.1% |
| builtins / pragma_tables / execute | 1.3760× / 1.3937× | 0.0% | 13.9% |
| parity-functions / math_transcendental / execute | 1.3271× / 1.3457× | 0.0% | 10.8% |
| builtins / json_window / execute | 1.2676× / 1.2682× | 0.0% | 5.4% |
| builtins / json5 / execute | 1.2022× / 1.2479× | 0.0% | 3.8% |
| builtins / jsonb_construct / execute | 1.2081× / 1.2193× | 0.0% | 1.6% |
| builtins / date_diff / execute | 1.2127× / 1.2051× | 0.0% | 1.0% |
| parity-functions / math_numeric / execute | 1.0741× / 1.1379× | 0.0% | 0.0% |
| builtins / date_format / execute | 1.0818× / 1.1048× | 0.0% | 0.0% |
| builtins / concat / execute | 1.0300× / 1.0393× | 0.0% | 0.0% |
| builtins / core_text / execute | 1.0325× / 1.0371× | 0.0% | 0.0% |
| builtins / core_numeric / execute | 1.0111× / 0.9923× | 0.0% | 0.0% |
| **FTS reads** | | | |
| extensions / fts4 / rowid-point / memory / one batch transaction | 3.6406× / 3.7404× | 57.2% | 67.9% |
| fts-lookup / common-large-cold | 3.7134× / 3.5424× | 56.9% | 67.7% |
| fts-lookup / common-cold | 3.4786× / 3.4251× | 54.0% | 65.5% |
| fts-lookup / prefix-indexed | 3.4777× / 3.2108× | 54.0% | 65.5% |
| extensions / fts4 / prefix / memory / one batch transaction | 3.2162× / 3.2870× | 51.3% | 63.5% |
| fts-lookup / prefix-cold | 3.1546× / 2.7783× | 49.3% | 62.0% |
| extensions / fts5 / rowid-point / memory / one batch transaction | 2.9014× / 3.0161× | 47.0% | 60.2% |
| fts-lookup / common-limit-offset | 2.6958× / 2.8820× | 44.5% | 58.4% |
| extensions / fts5 / prefix-indexed / memory / one batch transaction | 2.6921× / 2.7632× | 42.1% | 56.6% |
| extensions / fts5 / prefix / memory / one batch transaction | 2.7560× / 2.6705× | 41.9% | 56.5% |
| fts-lookup / rare-cold | 2.6166× / 2.6945× | 40.6% | 55.5% |
| fts-lookup / common-limit-deleted | 2.3520× / 2.6435× | 39.5% | 54.6% |
| extensions / fts5 / term / memory / one batch transaction | 2.6052× / 2.4205× | 38.6% | 53.9% |
| fts-lookup / rare-small | 2.1125× / 2.5643× | 37.6% | 53.2% |
| fts-lookup / common-desc-scan | 2.5258× / 2.4545× | 36.7% | 52.5% |
| fts-lookup / contentless-deleted | 2.4764× / 2.2942× | 35.4% | 51.5% |
| fts-lookup / common-large-warm | 2.4724× / 2.4567× | 35.3% | 51.5% |
| fts-lookup / common-warm | 2.4415× / 2.4464× | 34.6% | 50.9% |
| fts-lookup / absent-cold | 2.3706× / 2.2235× | 32.5% | 49.4% |
| extensions / fts5 / phrase / memory / one batch transaction | 2.2300× / 2.3577× | 32.1% | 49.1% |
| fts-lookup / detail-none | 2.3500× / 2.2625× | 31.9% | 48.9% |
| fts-lookup / common-desc-deleted | 2.3375× / 2.3032× | 31.6% | 48.7% |
| extensions / fts4 / snippet / memory / one batch transaction | 2.2626× / 2.3353× | 31.5% | 48.6% |
| fts-lookup / common-desc-multilevel | 2.3114× / 2.2567× | 30.8% | 48.1% |
| fts-lookup / boolean-cold | 2.1923× / 2.2304× | 28.3% | 46.2% |
| fts-lookup / common-limit-desc | 2.2226× / 2.0545× | 28.0% | 46.0% |
| fts-lookup / common-limit-rowid | 2.1100× / 2.0312× | 24.2% | 43.1% |
| fts-lookup / common-limit | 2.0652× / 1.9625× | 22.5% | 41.9% |
| fts-lookup / common-desc-column | 1.8575× / 2.0532× | 22.1% | 41.6% |
| fts-lookup / common-limit-column | 1.9318× / 2.0296× | 21.2% | 40.9% |
| fts-lookup / detail-column | 2.0294× / 2.0059× | 21.2% | 40.9% |
| fts-lookup / common-desc-no-index | 1.8808× / 2.0151× | 20.6% | 40.4% |
| extensions / fts4 / term / memory / one batch transaction | 1.9419× / 2.0031× | 20.1% | 40.1% |
| extensions / fts4 / prefix-indexed / memory / one batch transaction | 1.9664× / 1.9654× | 18.6% | 39.0% |
| fts-lookup / common-rowid-multilevel | 1.9256× / 1.9318× | 17.2% | 37.9% |
| fts-lookup / phrase-cold | 1.8258× / 1.9138× | 16.4% | 37.3% |
| fts-lookup / rank-cold | 1.6857× / 1.8936× | 15.5% | 36.6% |
| fts-lookup / common-limit-segments | 1.6524× / 1.8727× | 14.6% | 35.9% |
| fts-lookup / rotating-terms | 1.8527× / 1.8389× | 13.6% | 35.2% |
| fts-lookup / common-desc-none | 1.7614× / 1.5956× | 9.2% | 31.9% |
| fts-lookup / common-limit-none | 1.7515× / 1.6606× | 8.7% | 31.5% |
| fts-lookup / common-desc-segments | 1.6947× / 1.6305× | 5.6% | 29.2% |
| fts-lookup / cached-desc-scan | 1.6607× / 1.6504× | 3.7% | 27.7% |
| extensions / fts5 / snippet / memory / one batch transaction | 1.5773× / 1.6226× | 1.4% | 26.0% |
| fts-lookup / common-rowid-segments | 1.5393× / 1.6075× | 0.5% | 25.4% |
| extensions / fts5 / rank-top10 / memory / one batch transaction | 1.5164× / 1.5083× | 0.0% | 20.9% |
| fts-lookup / common-desc-rowid | 1.4913× / 1.2781× | 0.0% | 19.5% |
| extensions / fts4 / phrase / memory / one batch transaction | 1.3904× / 1.4676× | 0.0% | 18.2% |
| fts-lookup / common-rowid-no-index | 0.7075× / 0.7101× | 0.0% | 0.0% |
| fts-lookup / cached-column-detail | 0.5817× / 0.5652× | 0.0% | 0.0% |
| fts-lookup / cached-deleted | 0.5768× / 0.5589× | 0.0% | 0.0% |
| fts-lookup / cached-column | 0.5634× / 0.5642× | 0.0% | 0.0% |
| fts-lookup / cached-asc | 0.5407× / 0.5336× | 0.0% | 0.0% |
| fts-lookup / cached-rowid | 0.4408× / 0.4404× | 0.0% | 0.0% |
| fts-lookup / cached-desc | 0.3707× / 0.3630× | 0.0% | 0.0% |
| fts-lookup / common-desc-warm | 0.3194× / 0.3162× | 0.0% | 0.0% |
| fts-lookup / cached-none | 0.3138× / 0.2977× | 0.0% | 0.0% |
| fts-lookup / cached-prefix | 0.3041× / 0.3016× | 0.0% | 0.0% |
| fts-lookup / rare-warm | 0.2666× / 0.2728× | 0.0% | 0.0% |
| fts-lookup / cached-desc-rowid | 0.1594× / 0.1589× | 0.0% | 0.0% |
| fts-lookup / phrase-warm | 0.1568× / 0.1566× | 0.0% | 0.0% |
| fts-lookup / common-limit-warm | 0.1538× / 0.1567× | 0.0% | 0.0% |
| **RTREE** | | | |
| extensions / rtree / delete / memory / one batch transaction | 2.0221× / 2.0857× | 23.3% | 42.5% |
| extensions / rtree / point / memory / one batch transaction | 1.8933× / 1.8773× | 15.5% | 36.6% |
| extensions / rtree / range / memory / one batch transaction | 1.6716× / 1.7729× | 9.8% | 32.3% |
| extensions / rtree / insert / memory / one batch transaction | 1.6965× / 1.7726× | 9.7% | 32.3% |
| extensions / rtree / wal-update-batch / WAL/NORMAL / one batch transaction | 1.5951× / 1.7610× | 9.1% | 31.9% |
| extensions / rtree / wal-update-batch / WAL/FULL / one batch transaction | 1.6357× / 1.7417× | 8.1% | 31.1% |
| extensions / rtree / update-changing / memory / one batch transaction | 1.6083× / 1.6671× | 4.0% | 28.0% |
| extensions / rtree / wal-update-commits / WAL/FULL / one commit per operation | 1.0806× / 1.0899× | 0.0% | 0.0% |
| extensions / rtree / wal-update-commits / WAL/NORMAL / one commit per operation | 1.0604× / 1.0349× | 0.0% | 0.0% |
| extensions / rtree / update / memory / one batch transaction | 0.6661× / 0.6939× | 0.0% | 0.0% |
| **Managed callbacks and API** | | | |
| api / scalar_callback_scan | 2.2836× / 2.3326× | 31.4% | 48.6% |
| api / aggregate_callback | 2.0052× / 2.0495× | 21.9% | 41.4% |
| api / custom_collation_sort | 2.0428× / 2.0401× | 21.7% | 41.3% |
| api / custom_collation_distinct | 1.7591× / 1.7509× | 9.0% | 31.8% |
| api / scalar_callback | 1.6993× / 1.7056× | 6.2% | 29.6% |
| api / format_helper | 1.4951× / 1.5339× | 0.0% | 21.8% |
| api / custom_collation_partitions | 1.3895× / 1.4185× | 0.0% | 15.4% |
| api / client_data | 1.1941× / 1.2929× | 0.0% | 7.2% |
| api / window_callback | 1.1940× / 1.1761× | 0.0% | 0.0% |
| api / trace_scan | 1.1640× / 1.1529× | 0.0% | 0.0% |
| api / multiple_window_callbacks | 1.0982× / 1.0824× | 0.0% | 0.0% |
| api / progress_scan | 1.0576× / 1.0510× | 0.0% | 0.0% |
| api / bind_and_columns | 1.0072× / 1.0368× | 0.0% | 0.0% |
| api / column_metadata | 0.2861× / 0.3123× | 0.0% | 0.0% |
| **Transfer and maintenance** | | | |
| parity-maintenance / backup_4096_to_512 | 1.6953× / 2.0923× | 23.5% | 42.6% |
| parity-maintenance / backup_1024_to_4096 | 2.0396× / 2.0328× | 21.6% | 41.2% |
| parity-maintenance / vacuum_into_1024 | 1.8601× / 1.8906× | 15.4% | 36.5% |
| parity-maintenance / vacuum_into_4096 | 1.6035× / 1.5741× | 0.2% | 25.2% |
| parity-maintenance / generated_transfer_resident | 1.3726× / 1.4024× | 0.0% | 14.4% |
| parity-maintenance / generated_transfer_nonempty | 1.3396× / 1.1113× | 0.0% | 10.4% |
| parity-maintenance / generated_transfer_no_index | 1.3323× / 1.2883× | 0.0% | 9.9% |
| parity-maintenance / generated_transfer_narrow | 1.2963× / 1.2939× | 0.0% | 7.4% |
| parity-maintenance / generated_stored_transfer | 1.2728× / 1.1310× | 0.0% | 5.7% |
| parity-maintenance / generated_transfer_small_pages | 1.2291× / 1.2461× | 0.0% | 3.7% |
| parity-maintenance / generated_transfer_overflow | 1.1778× / 1.1714× | 0.0% | 0.0% |
| parity-maintenance / backup_same_4096 | 1.1208× / 0.7460× | 0.0% | 0.0% |
| **FTS writes and merge** | | | |
| extensions / fts5 / insert / memory / one batch transaction | 6.6574× / 6.8320× | 76.6% | 82.4% |
| fts-maintenance / update-batch / memory | 6.8014× / 6.8100× | 76.5% | 82.4% |
| extensions / fts5 / delete / memory / one batch transaction | 6.0558× / 6.0476× | 73.6% | 80.2% |
| fts-merge / crisis-inserts / WAL/NORMAL | 4.5722× / 4.3202× | 65.0% | 73.8% |
| fts-maintenance / wal-update-batch / WAL/NORMAL | 4.5305× / 4.4881× | 64.7% | 73.5% |
| fts-maintenance / wal-update-batch / WAL/FULL | 4.1882× / 4.2107× | 62.0% | 71.5% |
| extensions / fts4 / insert / memory / one batch transaction | 3.7695× / 4.0793× | 60.8% | 70.6% |
| extensions / fts4 / delete / memory / one batch transaction | 3.8100× / 3.8830× | 58.8% | 69.1% |
| fts-merge / default-inserts-normal / WAL/NORMAL | 3.4700× / 3.7088× | 56.9% | 67.6% |
| fts-maintenance / delete-threshold / memory | 3.1170× / 3.0161× | 48.7% | 61.5% |
| fts-maintenance / detail-none / memory | 2.2846× / 2.5058× | 36.1% | 52.1% |
| fts-merge / default-inserts-full / WAL/FULL | 2.4622× / 2.4572× | 35.0% | 51.3% |
| fts-maintenance / detail-column / memory | 2.2615× / 2.4187× | 33.8% | 50.4% |
| fts-maintenance / update-commits / memory | 2.4090× / 2.2507× | 33.6% | 50.2% |
| fts-maintenance / delete-batch / memory | 2.2042× / 2.2090× | 27.6% | 45.7% |
| fts-maintenance / insert-commits / memory | 2.1115× / 2.1485× | 25.5% | 44.1% |
| fts-merge / optimize / WAL/NORMAL | 2.0106× / 2.1101× | 24.2% | 43.1% |
| fts-maintenance / delete-commits / memory | 1.9928× / 2.1076× | 24.1% | 43.1% |
| fts-merge / complete-16 / WAL/NORMAL | 2.1006× / 2.0800× | 23.8% | 42.9% |
| extensions / fts4 / wal-update-commits / WAL/NORMAL / one commit per operation | 1.8443× / 1.8800× | 14.9% | 36.2% |
| fts-merge / step-none / WAL/NORMAL | 1.7321× / 1.5963× | 7.6% | 30.7% |
| fts-merge / step-tombstones / WAL/NORMAL | 1.5943× / 1.6486× | 2.9% | 27.2% |
| fts-merge / step-1 / WAL/NORMAL | 1.0733× / 1.5428× | 0.0% | 22.2% |
| fts-maintenance / wal-update-commits / WAL/NORMAL | 1.5262× / 1.5082× | 0.0% | 21.4% |
| extensions / fts4 / wal-update-commits / WAL/FULL / one commit per operation | 1.4636× / 1.4491× | 0.0% | 18.0% |
| fts-maintenance / wal-update-commits / WAL/FULL | 1.4099× / 1.4561× | 0.0% | 17.6% |
| fts-merge / step-column / WAL/NORMAL | 1.3421× / 1.4215× | 0.0% | 15.6% |
| fts-merge / step-16 / WAL/NORMAL | 1.2241× / 1.3589× | 0.0% | 11.7% |
| extensions / fts5 / wal-update-commits / WAL/NORMAL / one commit per operation | 1.3548× / 1.3201× | 0.0% | 11.4% |
| fts-merge / resume-native / WAL/NORMAL | 1.3465× / 1.1157× | 0.0% | 10.9% |
| extensions / fts5 / wal-update-commits / WAL/FULL / one commit per operation | 1.2757× / 1.2496× | 0.0% | 5.9% |
| extensions / fts4 / update / memory / one batch transaction | 1.1566× / 1.2235× | 0.0% | 1.9% |
| extensions / fts5 / update / memory / one batch transaction | 1.1974× / 1.2091× | 0.0% | 0.7% |
| extensions / fts5 / update-changing / memory / one batch transaction | 1.1333× / 1.1524× | 0.0% | 0.0% |
| extensions / fts5 / wal-update-batch / WAL/FULL / one batch transaction | 1.1251× / 1.1488× | 0.0% | 0.0% |
| extensions / fts5 / wal-update-batch / WAL/NORMAL / one batch transaction | 1.0977× / 1.0865× | 0.0% | 0.0% |
| extensions / fts4 / wal-update-batch / WAL/FULL / one batch transaction | 0.9814× / 1.0155× | 0.0% | 0.0% |
| extensions / fts4 / update-changing / memory / one batch transaction | 0.9933× / 1.0078× | 0.0% | 0.0% |
| extensions / fts4 / wal-update-batch / WAL/NORMAL / one batch transaction | 0.9680× / 1.0043× | 0.0% | 0.0% |
| **Storage controls** | | | |
| m2-vfs / shared_owner_churn | 56.2426× / 52.2768× | 97.2% | 97.9% |
| m2-vfs / database_already_held_shared_lock | 2.0072× / 2.0018× | 20.3% | 40.2% |
| m2-vfs / already_held_shared_lock | 1.9978× / 2.0000× | 20.0% | 40.0% |
| m3-pager / hot_16_pages / native-default | 1.8975× / 1.8652× | 15.7% | 36.8% |
| m3-pager-basic / resident_page_pin_read_unpin | 1.8416× / 1.8071× | 13.1% | 34.8% |
| m2-vfs / database_shared_owner_churn | 1.7973× / 1.6129× | 11.0% | 33.2% |
| m4-btree / cursor_scan_copy_payload | 1.4921× / 1.5746× | 0.0% | 23.8% |
| m3-pager / growing_wal_300_commits / FULL / native-default | 1.4893× / 1.2737× | 0.0% | 19.4% |
| m4-btree / rowid_random_seek_copy_payload | 1.4504× / 1.2530× | 0.0% | 17.3% |
| m4-indexes / integer_index_random_prefix_seek_copy_record | 1.4363× / 1.4458× | 0.0% | 17.0% |
| m3-pager-basic / page1_transaction_commits / FULL / checkpoint inclusive | 1.4072× / 1.2008× | 0.0% | 14.7% |
| m3-pager / growing_wal_300_commits / NORMAL / native-default | 1.3659× / 1.3364× | 0.0% | 12.1% |
| m3-pager / growing_wal_3000_commits / NORMAL / native-default | 1.2959× / 1.3004× | 0.0% | 7.7% |
| m3-pager-basic / page1_transaction_commits / FULL | 1.2751× / 1.1794× | 0.0% | 5.9% |
| m3-pager-basic / page1_transaction_commits / NORMAL | 1.2316× / 1.2385× | 0.0% | 3.1% |
| m3-pager-basic / page1_transaction_commits / NORMAL / checkpoint inclusive | 1.2141× / 1.2282× | 0.0% | 2.3% |
| m4-indexes-owned / integer_index_owned_native_control | 1.1416× / 1.1404× | 0.0% | 0.0% |
| m3-pager / cyclic_64_pages_cache_8 / native-default | 1.0949× / 1.1324× | 0.0% | 0.0% |
| m3-pager / cyclic_64_pages_cache_8_copy_range / native-default | 1.0891× / 1.1043× | 0.0% | 0.0% |
| m3-pager / growing_wal_300_commits / FULL / conservative-psow-0 | 1.0536× / 1.1026× | 0.0% | 0.0% |
| m2-vfs / shared_lock_unlock | 1.0954× / 1.0985× | 0.0% | 0.0% |
| m2-vfs / database_shared_lock_unlock | 1.0877× / 1.0847× | 0.0% | 0.0% |
| m3-pager / growing_wal_3000_commits / FULL / native-default | 1.0849× / 0.8174× | 0.0% | 0.0% |
| m3-pager / hot_16_pages_copy_range / native-default | 1.0721× / 0.9631× | 0.0% | 0.0% |
| m3-pager / growing_wal_3000_commits / FULL / conservative-psow-0 | 1.0548× / 1.0666× | 0.0% | 0.0% |
| m2-vfs / file_length | 1.0614× / 1.0548× | 0.0% | 0.0% |
| m4-btree / insert_3000_single_transaction / NORMAL | 1.0484× / 0.9579× | 0.0% | 0.0% |
| m2-vfs / canonical_path_has_moved | 1.0137× / 1.0237× | 0.0% | 0.0% |
| m2-vfs / warm_pread_4096 | 1.0224× / 1.0086× | 0.0% | 0.0% |
| m2-vfs / warm_pwrite_4096 | 1.0180× / 1.0155× | 0.0% | 0.0% |
| m4-btree / rowid_random_seek_owned_native_control | 0.9719× / 1.0047× | 0.0% | 0.0% |
| m3-pager / batch_16_pages / FULL / native-default | 0.9971× / 0.9954× | 0.0% | 0.0% |
| m4-btree / insert_3000_single_transaction / FULL | 0.9923× / 0.9839× | 0.0% | 0.0% |
| m3-pager / batch_16_pages / FULL / conservative-psow-0 | 0.9626× / 0.9911× | 0.0% | 0.0% |
| m3-pager / batch_16_pages / NORMAL / native-default | 0.9398× / 0.9485× | 0.0% | 0.0% |
| m4-btree / cursor_scan_owned_native_control | 0.5218× / 0.5278× | 0.0% | 0.0% |
| m3-savepoints / unchanged_savepoint_rollback / NORMAL | 0.2357× / 0.2333× | 0.0% | 0.0% |
| **Primitive controls** | | | |
| m1-codecs-representative / packed_record_header_decode | 2.7586× / 2.4260× | 42.0% | 56.5% |
| m1-codecs-representative / exact_span_page_edge_decode | 1.6798× / 1.7110× | 6.5% | 29.9% |
| m1-codecs-representative / mixed_1_9_byte_decode | 1.6196× / 1.4903× | 1.2% | 25.9% |
| m1-codecs-representative / packed_record_header_encode_decode | 1.4124× / 1.5503× | 0.0% | 22.6% |
| m1-codecs-representative / original_6_7_byte_decode | 1.2500× / 1.4059× | 0.0% | 14.6% |
| m1-codecs-representative / packed_record_header_encode | 1.3534× / 1.2817× | 0.0% | 11.3% |
| m1-codecs-checksums / wal_checksum_8_big_endian | 1.3479× / 1.3446× | 0.0% | 11.0% |
| m1-codecs-checksums / wal_checksum_8_little_endian | 1.3471× / 1.3442× | 0.0% | 10.9% |
| m1-codecs-values / text_utf16be_dense_to_utf8 | 1.2643× / 1.3178× | 0.0% | 8.9% |
| m1-codecs-values / text_utf16be_to_utf8 | 1.3050× / 1.2706× | 0.0% | 8.0% |
| m1-codecs-values / decimal_whitespace_utf8 | 1.2789× / 1.1809× | 0.0% | 6.2% |
| m1-codecs-records / record_wide_numeric_encode_owned | 1.0716× / 1.2007× | 0.0% | 0.1% |
| m1-codecs-records / record_wide_alternating_nulls_encode_owned | 1.1845× / 1.0331× | 0.0% | 0.0% |
| m1-codecs-values / text_utf16le_dense_to_utf8 | 1.1587× / 1.1689× | 0.0% | 0.0% |
| m1-codecs-values / decimal_signed_utf8 | 1.1266× / 1.1591× | 0.0% | 0.0% |
| m1-codecs-values / decimal_affinity_utf16le | 1.0872× / 1.1582× | 0.0% | 0.0% |
| m1-codecs-values / integer_affinity_utf16le | 1.1556× / 1.0507× | 0.0% | 0.0% |
| m1-codecs-values / decimal_exponent_utf8 | 1.1479× / 1.1391× | 0.0% | 0.0% |
| m1-codecs-checksums / wal_checksum_24_big_endian | 1.1144× / 1.1130× | 0.0% | 0.0% |
| m1-codecs-checksums / wal_checksum_24_little_endian | 1.0958× / 1.1084× | 0.0% | 0.0% |
| m1-codecs-values / text_utf16be_short_to_utf8 | 1.0709× / 1.0672× | 0.0% | 0.0% |
| m1-codecs-values / decimal_affinity_utf8 | 1.0069× / 1.0698× | 0.0% | 0.0% |
| m1-codecs-values / text_utf8_to_utf16le | 1.0598× / 1.0605× | 0.0% | 0.0% |
| m1-codecs-values / text_utf16le_short_to_utf8 | 1.0200× / 1.0474× | 0.0% | 0.0% |
| m1-codecs-values / text_utf16be_long_to_utf8 | 1.0473× / 1.0385× | 0.0% | 0.0% |
| m1-codecs-checksums / wal_checksum_512_little_endian | 1.0340× / 1.0445× | 0.0% | 0.0% |
| m1-codecs-values / text_utf16le_to_utf8 | 1.0138× / 1.0347× | 0.0% | 0.0% |
| m1-codecs-checksums / wal_checksum_65536_little_endian | 1.0310× / 1.0061× | 0.0% | 0.0% |
| m1-codecs-records / record_wide_mixed_numeric_encode_owned | 1.0199× / 1.0251× | 0.0% | 0.0% |
| m1-codecs-checksums / wal_checksum_40_little_endian | 1.0083× / 1.0184× | 0.0% | 0.0% |
| m1-codecs-checksums / wal_checksum_4096_little_endian | 1.0086× / 1.0006× | 0.0% | 0.0% |
| m1-codecs-records / record_wide_mixed_numeric_decode_owned | 1.0067× / 0.9985× | 0.0% | 0.0% |
| m1-codecs-checksums / wal_checksum_40_big_endian | 0.9944× / 1.0060× | 0.0% | 0.0% |
| m1-codecs-comparisons / mixed_storage_class_compare | 0.9972× / 1.0038× | 0.0% | 0.0% |
| m1-codecs-values / declared_affinity_blob | 0.9981× / 0.7692× | 0.0% | 0.0% |
| m1-codecs-values / declared_affinity_numeric | 0.9818× / 0.9066× | 0.0% | 0.0% |
| m1-codecs-records / record_wide_numeric_decode_owned | 0.9572× / 0.9527× | 0.0% | 0.0% |
| m1-codecs-values / integer_boundary_utf8 | 0.9564× / 0.9517× | 0.0% | 0.0% |
| m1-codecs-records / record_wide_header_decode_owned | 0.9095× / 0.9362× | 0.0% | 0.0% |
| m1-codecs-values / text_utf16be_ascii_to_utf8 | 0.8629× / 0.9198× | 0.0% | 0.0% |
| m1-codecs-values / declared_affinity_text | 0.9167× / 0.9166× | 0.0% | 0.0% |
| m1-codecs-values / declared_affinity_integer | 0.8750× / 0.7288× | 0.0% | 0.0% |
| m1-codecs-records / record_wide_constants_decode_owned | 0.8382× / 0.8194× | 0.0% | 0.0% |
| m1-codecs-records / record_wide_alternating_nulls_decode_owned | 0.8014× / 0.8303× | 0.0% | 0.0% |
| m1-codecs-values / integer_affinity_utf8 | 0.7922× / 0.7359× | 0.0% | 0.0% |
| m1-codecs-values / declared_affinity_real | 0.7856× / 0.7858× | 0.0% | 0.0% |
| m1-codecs-records / record_wide_constants_encode_owned | 0.7408× / 0.7774× | 0.0% | 0.0% |
| m1-codecs-checksums / wal_checksum_512_big_endian | 0.7625× / 0.7697× | 0.0% | 0.0% |
| m1-codecs-records / record_wide_all_nulls_encode_owned | 0.7505× / 0.7201× | 0.0% | 0.0% |
| m1-codecs-checksums / wal_checksum_4096_big_endian | 0.7417× / 0.7476× | 0.0% | 0.0% |
| m1-codecs-checksums / wal_checksum_65536_big_endian | 0.7357× / 0.7331× | 0.0% | 0.0% |
| m1-codecs-records / record_wide_header_encode_owned | 0.7345× / 0.7208× | 0.0% | 0.0% |
| m1-codecs-values / declared_affinity_varchar | 0.6531× / 0.7266× | 0.0% | 0.0% |
| m1-codecs-values / decimal_long_utf8 | 0.7108× / 0.7102× | 0.0% | 0.0% |
| m1-codecs-records / record_wide_all_nulls_decode_owned | 0.7047× / 0.7095× | 0.0% | 0.0% |
| m1-codecs-records / record_numeric_row_decode_owned | 0.6522× / 0.7085× | 0.0% | 0.0% |
| m1-codecs-values / text_utf16le_ascii_to_utf8 | 0.6437× / 0.6524× | 0.0% | 0.0% |
| m1-codecs-representative / mixed_1_9_byte_encode | 0.6514× / 0.6485× | 0.0% | 0.0% |
| m1-codecs-representative / mixed_1_9_byte_encode_decode | 0.5349× / 0.6132× | 0.0% | 0.0% |
| m1-codecs-representative / exact_span_page_edge_encode | 0.5676× / 0.5690× | 0.0% | 0.0% |
| m1-codecs-records / record_numeric_row_encode_owned | 0.4376× / 0.5401× | 0.0% | 0.0% |
| m1-codecs-representative / exact_span_page_edge_encode_decode | 0.5109× / 0.5175× | 0.0% | 0.0% |
| m1-codecs / varint_encode_decode | 0.5129× / 0.5001× | 0.0% | 0.0% |
| m1-codecs-records / record_text_blob_row_encode_owned | 0.5016× / 0.5052× | 0.0% | 0.0% |
| m1-codecs-representative / original_6_7_byte_encode | 0.4967× / 0.5017× | 0.0% | 0.0% |
| m1-codecs-representative / original_6_7_byte_encode_decode | 0.4331× / 0.4883× | 0.0% | 0.0% |
| m1-codecs-values / declared_affinity | 0.4554× / 0.4589× | 0.0% | 0.0% |
| m1-codecs-values / declared_affinity_late_int | 0.4472× / 0.4556× | 0.0% | 0.0% |
| m1-codecs-records / record_text_blob_row_decode_owned | 0.4379× / 0.4504× | 0.0% | 0.0% |
| **Ordinary SQL and DML controls** | | | |
| m7-dml / after_insert_trigger_audit / NORMAL | 1.2686× / 1.3881× | 0.0% | 13.5% |
| m7-dml / update_with_unaffected_index / NORMAL | 1.3418× / 1.3365× | 0.0% | 10.6% |
| m7-dml-long / update_with_unaffected_index / NORMAL | 1.2986× / 1.3108× | 0.0% | 8.5% |
| sql / batched_insert / NORMAL | 1.3039× / 1.2407× | 0.0% | 8.0% |
| sql / single_insert_commits / FULL | 1.2867× / 1.1981× | 0.0% | 6.7% |
| m7-dml / indexed_update_interior_all_values_changed / NORMAL | 1.2742× / 1.2366× | 0.0% | 5.8% |
| sql / single_insert_commits / NORMAL | 1.2670× / 1.2662× | 0.0% | 5.3% |
| m6-execution / prepared_expression_autocommit | 1.2204× / 1.2544× | 0.0% | 4.3% |
| sql / batched_insert / FULL | 1.2092× / 1.2376× | 0.0% | 3.0% |
| m7-dml-long / indexed_update_changed_rowid / NORMAL | 1.2301× / 1.2125× | 0.0% | 2.4% |
| m7-dml / strict_checked_generated_unique_insert / NORMAL | 1.2298× / 1.1958× | 0.0% | 2.4% |
| m6-execution / prepared_expression_held_read | 1.2294× / 1.2265× | 0.0% | 2.4% |
| m7-dml / indexed_update_changed_rowid / NORMAL | 1.1966× / 1.2227× | 0.0% | 1.9% |
| sql / prepare_finalize / NORMAL | 1.1740× / 1.2188× | 0.0% | 1.5% |
| m7-dml / indexed_update_moving_rowids / NORMAL | 1.2183× / 1.2017× | 0.0% | 1.5% |
| m6-execution / prepared_primary_key_lookup | 1.1424× / 1.1929× | 0.0% | 0.0% |
| m7-maintenance / create_index_with_two_existing_indexes / NORMAL | 1.1727× / 1.1415× | 0.0% | 0.0% |
| m7-dml / indexed_update_all_values_changed / NORMAL | 1.1618× / 1.1511× | 0.0% | 0.0% |
| m7-maintenance / add_nullable_column_128_rows / NORMAL | 1.0680× / 1.1597× | 0.0% | 0.0% |
| sql / prepared_primary_key_lookup / NORMAL | 1.1396× / 1.1589× | 0.0% | 0.0% |
| m7-dml-long / indexed_update_interior_all_values_changed / NORMAL | 1.1562× / 1.1545× | 0.0% | 0.0% |
| m7-dml-long / indexed_update_all_values_changed / NORMAL | 1.1415× / 1.1547× | 0.0% | 0.0% |
| m7-dml-long / indexed_update_same_rowid / NORMAL | 1.1374× / 1.1511× | 0.0% | 0.0% |
| m7-maintenance / create_index_shuffled_keys / NORMAL | 1.1006× / 1.1468× | 0.0% | 0.0% |
| m7-dml-long / indexed_update_interior_pages / NORMAL | 1.1257× / 1.1127× | 0.0% | 0.0% |
| m6-execution / prepared_narrow_scan_unordered | 1.1064× / 1.0219× | 0.0% | 0.0% |
| m6-execution / prepared_narrow_scan_ordered | 1.1019× / 1.0707× | 0.0% | 0.0% |
| m7-dml / indexed_update_same_rowid / NORMAL | 1.0904× / 1.0746× | 0.0% | 0.0% |
| m7-dml / foreign_key_parent_lookup_insert / NORMAL | 1.0899× / 1.0898× | 0.0% | 0.0% |
| m7-dml-long / indexed_update_moving_rowids / NORMAL | 1.0646× / 1.0626× | 0.0% | 0.0% |
| m7-dml / indexed_update_interior_pages / NORMAL | 0.9973× / 1.0068× | 0.0% | 0.0% |
| m7-maintenance / add_nullable_column_1000_rows / NORMAL | 0.8722× / 0.9290× | 0.0% | 0.0% |
| m6-execution / prepared_wide_projection_scan_unordered | 0.6253× / 0.5917× | 0.0% | 0.0% |
| m7-maintenance / blob_write_32_bytes_in_64k / NORMAL | 0.3789× / 0.0994× | 0.0% | 0.0% |
| m6-execution / sparse_parameter_name_and_index | 0.3418× / 0.3281× | 0.0% | 0.0% |

Regenerate with `python3 tools/report-m21-planning.py`; validate without writing with `python3 tools/report-m21-planning.py --check`. Both commands verify all three summaries, their manifests, 168 raw report hashes, ratio arithmetic, identities and threshold counts. Neither runs tests/benchmarks or modifies historical results.
