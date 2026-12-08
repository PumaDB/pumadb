# M18 planning inventory

Derived from the retained M14 synchronous summary (`benchmarks/results/m14-sync-final-summary.json`). These are existing macOS measurements, not a new benchmark run. The current core Release binary matches the measured binary. The [M18 research and priorities](performance-m18-plan.md) explain candidate mechanisms and risks; the [archived M18 roadmap](../archive/todo-m18-m19-2026-11-01.md) defines implementation and qualification tasks.

Both unrounded independent ratios must be strictly below each threshold. Counts are cumulative. Groups below are disjoint, so shared-code opportunities cannot be counted twice. Preparation rows from queries, built-ins and parity functions belong to shared SQL preparation, not their execution groups.

| Scenarios | <1× | <1.2× | <1.6× | <2× | <5× |
| ---: | ---: | ---: | ---: | ---: | ---: |
| 448 | 81 | 179 | 256 | 343 | 440 |

Goals: **at least 241 below 1.2× and 361 below 1.6×**, requiring **62 and 105 net new passes** from this baseline. Losses in previously passing rows subtract from gains.

## Disjoint opportunity groups

The last three columns are arithmetic opportunities: additional <1.6× passes if every current miss in that group became 10%, 20% or 30% faster with native time fixed. They are not predictions or permission to slow protected scenarios.

| Group | Scenarios | <1.2× | <1.6× | Misses <1.2× | Misses <1.6× | +passes at −10% | at −20% | at −30% |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Shared SQL preparation | 107 | 25 | 48 | 82 | 59 | 10 | 24 | 30 |
| Query and aggregate execution | 30 | 9 | 14 | 21 | 16 | 2 | 8 | 13 |
| JSON and scalar execution | 33 | 5 | 16 | 28 | 17 | 4 | 13 | 14 |
| FTS reads | 62 | 14 | 16 | 48 | 46 | 6 | 13 | 18 |
| RTREE | 10 | 2 | 4 | 8 | 6 | 2 | 6 | 6 |
| Managed callbacks and API | 14 | 4 | 10 | 10 | 4 | 1 | 4 | 4 |
| Transfer and maintenance | 12 | 1 | 7 | 11 | 5 | 2 | 4 | 5 |
| FTS writes and merge | 39 | 8 | 12 | 31 | 27 | 4 | 8 | 13 |
| Storage controls | 37 | 21 | 27 | 16 | 10 | 4 | 7 | 9 |
| Primitive controls | 69 | 58 | 67 | 11 | 2 | 0 | 0 | 1 |
| Ordinary SQL and DML controls | 35 | 32 | 35 | 3 | 0 | 0 | 0 | 0 |

## Arithmetic sensitivity

A uniform improvement is not a realistic implementation model. This table quantifies why a few small micro-optimizations cannot establish the requested milestone: even a hypothetical 25% reduction everywhere yields only 356 below 1.6×.

| Hypothetical managed-time reduction | Count <1.2× | Count <1.6× |
| ---: | ---: | ---: |
| 0% | 179 | 256 |
| 5% | 195 | 278 |
| 10% | 203 | 291 |
| 15% | 224 | 317 |
| 20% | 234 | 343 |
| 25% | 256 | 356 |
| 30% | 281 | 369 |

## All 448 identities

Cuts use the worse of the two ratios: `max(0, 1 - threshold / worstRatio)`. They reach the mathematical boundary; a strict pass requires more, plus measurement headroom. Zero means already passing unless a ratio is exactly on the boundary. Contract differences stay in the machine-readable inventory and original reports. A large ratio with a tiny denominator is not automatically a high-value target.

| Group / scenario | Ratio run 1 / 2 | Cut to 1.6× boundary | Cut to 1.2× boundary |
| --- | ---: | ---: | ---: |
| builtins / json_each / prepare | 4.8736× / 5.2909× | 69.8% | 77.3% |
| builtins / json_tree / prepare | 5.1441× / 4.9758× | 68.9% | 76.7% |
| parity-functions / json_filtered_key / prepare | 4.9125× / 4.7984× | 67.4% | 75.6% |
| queries / join / prepare | 3.9832× / 4.0702× | 60.7% | 70.5% |
| builtins / jsonb_each / prepare | 3.6970× / 3.7150× | 56.9% | 67.7% |
| builtins / jsonb_tree / prepare | 3.6146× / 3.6563× | 56.2% | 67.2% |
| parity-functions / percentiles_unsorted / prepare | 3.5118× / 3.4218× | 54.4% | 65.8% |
| queries / left_join / prepare | 3.3810× / 3.2500× | 52.7% | 64.5% |
| parity-functions / aggregate_covering_control / prepare | 3.2352× / 3.2787× | 51.2% | 63.4% |
| parity-functions / median_unsorted / prepare | 2.9942× / 2.8675× | 46.6% | 59.9% |
| builtins / pragma_indexes / prepare | 2.9368× / 2.9879× | 46.5% | 59.8% |
| parity-functions / median_expression / prepare | 2.9491× / 2.8858× | 45.7% | 59.3% |
| parity-functions / median_table_scan / prepare | 2.8341× / 2.7514× | 43.5% | 57.7% |
| parity-functions / median_index_range / prepare | 2.8306× / 2.7476× | 43.5% | 57.6% |
| queries / recursive_cte / prepare | 2.7955× / 2.8258× | 43.4% | 57.5% |
| queries / correlated_subquery / prepare | 2.7586× / 2.7599× | 42.0% | 56.5% |
| parity-functions / median_covering_filtered / prepare | 2.6985× / 2.7037× | 40.8% | 55.6% |
| parity-functions / percentiles_grouped / prepare | 2.6675× / 2.5744× | 40.0% | 55.0% |
| parity-functions / median_distinct / prepare | 2.6637× / 2.5183× | 39.9% | 55.0% |
| queries / full_join / prepare | 2.5383× / 2.6588× | 39.8% | 54.9% |
| queries / derived_table / prepare | 2.5756× / 2.6159× | 38.8% | 54.1% |
| builtins / json_pretty / prepare | 2.5608× / 2.5996× | 38.5% | 53.8% |
| queries / aggregate / prepare | 2.5636× / 2.5654× | 37.6% | 53.2% |
| queries / union_all / prepare | 2.5572× / 2.5477× | 37.4% | 53.1% |
| parity-functions / math_numeric / prepare | 2.5097× / 2.3352× | 36.2% | 52.2% |
| queries / cte_materialized / prepare | 2.5015× / 2.4703× | 36.0% | 52.0% |
| builtins / unicode / prepare | 2.4330× / 2.3291× | 34.2% | 50.7% |
| builtins / json_aggregate / prepare | 2.3724× / 2.3380× | 32.6% | 49.4% |
| builtins / jsonb_aggregate / prepare | 2.2787× / 2.3299× | 31.3% | 48.5% |
| builtins / core_numeric / prepare | 2.2269× / 2.2283× | 28.2% | 46.1% |
| parity-functions / math_transcendental / prepare | 2.2062× / 2.1683× | 27.5% | 45.6% |
| builtins / pragma_tables / prepare | 2.1558× / 2.1656× | 26.1% | 44.6% |
| builtins / json_validate / prepare | 2.1073× / 2.1127× | 24.3% | 43.2% |
| builtins / core_text / prepare | 2.0999× / 2.1086× | 24.1% | 43.1% |
| builtins / json_mutate / prepare | 1.9940× / 2.0440× | 21.7% | 41.3% |
| queries / partial_index / prepare | 1.9584× / 1.9846× | 19.4% | 39.5% |
| builtins / jsonb_mutate / prepare | 1.9658× / 1.9759× | 19.0% | 39.3% |
| builtins / json_insert_array / prepare | 1.9675× / 1.9679× | 18.7% | 39.0% |
| builtins / format_integer / prepare | 1.9426× / 1.9458× | 17.8% | 38.3% |
| builtins / json_patch / prepare | 1.8908× / 1.9215× | 16.7% | 37.5% |
| builtins / jsonb_extract / prepare | 1.9149× / 1.8934× | 16.4% | 37.3% |
| builtins / json_construct / prepare | 1.8476× / 1.8947× | 15.6% | 36.7% |
| builtins / concat / prepare | 1.7724× / 1.8799× | 14.9% | 36.2% |
| builtins / json_text_extract / prepare | 1.8522× / 1.8778× | 14.8% | 36.1% |
| queries / expression_index / prepare | 1.8548× / 1.8625× | 14.1% | 35.6% |
| builtins / json5 / prepare | 1.7652× / 1.8222× | 12.2% | 34.1% |
| builtins / date_diff / prepare | 1.8103× / 1.7925× | 11.6% | 33.7% |
| builtins / jsonb_construct / prepare | 1.7679× / 1.8044× | 11.3% | 33.5% |
| builtins / format_real / prepare | 1.8012× / 1.7640× | 11.2% | 33.4% |
| queries / covering_range / prepare | 1.7563× / 1.7298× | 8.9% | 31.7% |
| queries / or_in / prepare | 1.7463× / 1.7031× | 8.4% | 31.3% |
| builtins / date_parse / prepare | 1.6581× / 1.7211× | 7.0% | 30.3% |
| m5-prepare / first_statement_quoted_semicolon_tail / held_read / string | 1.6683× / 1.6193× | 4.1% | 28.1% |
| m5-prepare / first_statement_quoted_semicolon_tail / autocommit / string | 1.6434× / 1.6664× | 4.0% | 28.0% |
| queries / intersect / prepare | 1.6559× / 1.6554× | 3.4% | 27.5% |
| builtins / date_format / prepare | 1.5658× / 1.6246× | 1.5% | 26.1% |
| queries / distinct_collation / prepare | 1.6120× / 1.6130× | 0.8% | 25.6% |
| queries / sort_top100 / prepare | 1.6056× / 1.5519× | 0.3% | 25.3% |
| m5-prepare / table_point_query / held_read / string | 1.5052× / 1.6018× | 0.1% | 25.1% |
| m5-prepare / table_point_query / autocommit / preencoded_utf8 | 1.5155× / 1.5976× | 0.0% | 24.9% |
| parity-functions / percentiles_sliding_128 / prepare | 1.5680× / 1.5747× | 0.0% | 23.8% |
| builtins / json_operators / prepare | 1.5383× / 1.5595× | 0.0% | 23.1% |
| m5-prepare / table_point_query / autocommit / string | 1.5056× / 1.5557× | 0.0% | 22.9% |
| m5-prepare / table_point_query / held_read / preencoded_utf8 | 1.5429× / 1.5353× | 0.0% | 22.2% |
| queries / scan / prepare | 1.5042× / 1.5383× | 0.0% | 22.0% |
| builtins / json_window / prepare | 1.4047× / 1.4728× | 0.0% | 18.5% |
| parity-functions / median_sliding_32 / prepare | 1.4043× / 1.3658× | 0.0% | 14.5% |
| m5-prepare / first_statement_late_unicode_tail / autocommit / string | 1.3734× / 1.3868× | 0.0% | 13.5% |
| m5-prepare / first_statement_long_tail / autocommit / string | 1.3610× / 1.3801× | 0.0% | 13.1% |
| m5-prepare / first_statement_long_tail_read_sql / autocommit / string / full SQL materialized | 1.3676× / 1.3704× | 0.0% | 12.4% |
| queries / window_frame / prepare | 1.3607× / 1.3590× | 0.0% | 11.8% |
| m5-prepare / first_statement_long_tail / held_read / string | 1.3435× / 1.3605× | 0.0% | 11.8% |
| m5-prepare / first_statement_late_unicode_tail / held_read / string | 1.3250× / 1.3595× | 0.0% | 11.7% |
| m5-prepare / first_statement_long_tail_read_sql / held_read / string / full SQL materialized | 1.3447× / 1.3560× | 0.0% | 11.5% |
| m5-prepare / first_statement_quoted_semicolon_tail / held_read / preencoded_utf8 | 1.3372× / 1.2951× | 0.0% | 10.3% |
| m5-prepare / wide_projection_16 / held_read / preencoded_utf8 | 1.2405× / 1.3121× | 0.0% | 8.5% |
| m5-prepare / wide_projection_16 / held_read / string | 1.2906× / 1.2289× | 0.0% | 7.0% |
| m5-prepare / wide_projection_16 / autocommit / string | 1.2717× / 1.2863× | 0.0% | 6.7% |
| m5-prepare / first_statement_quoted_semicolon_tail / autocommit / preencoded_utf8 | 1.2805× / 1.2721× | 0.0% | 6.3% |
| m5-prepare / wide_projection_16 / autocommit / preencoded_utf8 | 1.2463× / 1.2245× | 0.0% | 3.7% |
| m5-prepare / table_query_24_indexes / held_read / string | 1.2424× / 1.1514× | 0.0% | 3.4% |
| m5-prepare / named_projection_16 / autocommit / preencoded_utf8 | 1.2133× / 1.1540× | 0.0% | 1.1% |
| m5-prepare / named_projection_16 / held_read / string | 1.1849× / 1.1568× | 0.0% | 0.0% |
| m5-prepare / table_query_24_indexes / autocommit / string | 1.0989× / 1.1820× | 0.0% | 0.0% |
| m5-prepare / named_projection_16 / held_read / preencoded_utf8 | 1.1741× / 1.1820× | 0.0% | 0.0% |
| m5-prepare / table_query_24_indexes / held_read / preencoded_utf8 | 1.1424× / 1.1713× | 0.0% | 0.0% |
| m5-prepare / first_statement_long_tail_read_sql / autocommit / preencoded_utf8 / full SQL materialized | 1.1673× / 1.1625× | 0.0% | 0.0% |
| m5-prepare / named_projection_16 / autocommit / string | 1.1279× / 1.1626× | 0.0% | 0.0% |
| m5-prepare / first_statement_long_tail_read_sql / held_read / preencoded_utf8 / full SQL materialized | 1.1615× / 1.1519× | 0.0% | 0.0% |
| m5-prepare / table_query_24_indexes / autocommit / preencoded_utf8 | 1.1202× / 1.1586× | 0.0% | 0.0% |
| queries / window_rank / prepare | 1.1409× / 1.1403× | 0.0% | 0.0% |
| m5-prepare / first_statement_long_tail / autocommit / preencoded_utf8 | 1.1240× / 1.1402× | 0.0% | 0.0% |
| m5-prepare / first_statement_late_unicode_tail / autocommit / preencoded_utf8 | 1.1318× / 1.1271× | 0.0% | 0.0% |
| m5-prepare / first_statement_long_tail / held_read / preencoded_utf8 | 1.1220× / 1.1272× | 0.0% | 0.0% |
| m5-prepare / aliased_expression / held_read / string | 1.1150× / 1.1257× | 0.0% | 0.0% |
| m5-prepare / first_statement_late_unicode_tail / held_read / preencoded_utf8 | 1.1164× / 1.1141× | 0.0% | 0.0% |
| m5-prepare / aliased_expression / held_read / preencoded_utf8 | 1.0627× / 1.0991× | 0.0% | 0.0% |
| m5-prepare / aliased_expression / autocommit / preencoded_utf8 | 1.0722× / 1.0918× | 0.0% | 0.0% |
| m5-prepare / unaliased_expression / autocommit / preencoded_utf8 | 1.0547× / 1.0901× | 0.0% | 0.0% |
| m5-prepare / aliased_expression / autocommit / string | 1.0517× / 1.0833× | 0.0% | 0.0% |
| m5-prepare / unaliased_expression / held_read / preencoded_utf8 | 1.0180× / 1.0318× | 0.0% | 0.0% |
| m5-prepare / unaliased_expression / autocommit / string | 1.0124× / 0.9905× | 0.0% | 0.0% |
| m5-prepare / unaliased_expression / held_read / string | 0.9899× / 1.0073× | 0.0% | 0.0% |
| m5-prepare / named_projection_64 / autocommit / string | 0.5802× / 0.5540× | 0.0% | 0.0% |
| m5-prepare / named_projection_64 / held_read / preencoded_utf8 | 0.5743× / 0.5597× | 0.0% | 0.0% |
| m5-prepare / named_projection_64 / held_read / string | 0.5711× / 0.5536× | 0.0% | 0.0% |
| m5-prepare / named_projection_64 / autocommit / preencoded_utf8 | 0.5711× / 0.5528× | 0.0% | 0.0% |
| queries / union_all / execute | 2.7353× / 2.7101× | 41.5% | 56.1% |
| queries / left_join / execute | 2.3115× / 2.2024× | 30.8% | 48.1% |
| queries / or_in / execute | 2.2902× / 2.0028× | 30.1% | 47.6% |
| parity-functions / median_covering_filtered / execute | 2.2630× / 2.2713× | 29.6% | 47.2% |
| queries / derived_table / execute | 2.2548× / 2.2517× | 29.0% | 46.8% |
| queries / join / execute | 2.2519× / 2.2523× | 29.0% | 46.7% |
| queries / correlated_subquery / execute | 2.1243× / 2.0934× | 24.7% | 43.5% |
| queries / partial_index / execute | 2.1048× / 2.1070× | 24.1% | 43.0% |
| parity-functions / median_index_range / execute | 1.9864× / 1.9235× | 19.5% | 39.6% |
| parity-functions / median_expression / execute | 1.8924× / 1.9449× | 17.7% | 38.3% |
| queries / expression_index / execute | 1.7773× / 1.9237× | 16.8% | 37.6% |
| queries / sort_top100 / execute | 1.9049× / 1.8967× | 16.0% | 37.0% |
| queries / covering_range / execute | 1.7935× / 1.7871× | 10.8% | 33.1% |
| queries / cte_materialized / execute | 1.6891× / 1.7919× | 10.7% | 33.0% |
| queries / aggregate / execute | 1.6064× / 1.6708× | 4.2% | 28.2% |
| queries / window_rank / execute | 1.6365× / 1.6485× | 2.9% | 27.2% |
| queries / full_join / execute | 1.4900× / 1.5091× | 0.0% | 20.5% |
| parity-functions / median_table_scan / execute | 1.3480× / 1.3438× | 0.0% | 11.0% |
| parity-functions / aggregate_covering_control / execute | 1.3108× / 1.3304× | 0.0% | 9.8% |
| queries / recursive_cte / execute | 1.2593× / 1.2184× | 0.0% | 4.7% |
| queries / window_frame / execute | 1.2098× / 1.1946× | 0.0% | 0.8% |
| parity-functions / median_unsorted / execute | 1.1444× / 1.1617× | 0.0% | 0.0% |
| parity-functions / median_distinct / execute | 1.0511× / 1.0611× | 0.0% | 0.0% |
| queries / distinct_collation / execute | 0.9943× / 1.0093× | 0.0% | 0.0% |
| parity-functions / percentiles_grouped / execute | 0.8775× / 0.8793× | 0.0% | 0.0% |
| queries / scan / execute | 0.7422× / 0.6976× | 0.0% | 0.0% |
| parity-functions / percentiles_sliding_128 / execute | 0.7314× / 0.7163× | 0.0% | 0.0% |
| parity-functions / percentiles_unsorted / execute | 0.7100× / 0.7100× | 0.0% | 0.0% |
| parity-functions / median_sliding_32 / execute | 0.6323× / 0.6378× | 0.0% | 0.0% |
| queries / intersect / execute | 0.5247× / 0.5163× | 0.0% | 0.0% |
| parity-functions / json_filtered_key / execute | 2.7648× / 2.7277× | 42.1% | 56.6% |
| builtins / json_each / execute | 2.4368× / 2.5566× | 37.4% | 53.1% |
| builtins / jsonb_each / execute | 2.3889× / 2.3824× | 33.0% | 49.8% |
| builtins / format_real / execute | 2.0100× / 1.9754× | 20.4% | 40.3% |
| builtins / json_pretty / execute | 1.9600× / 1.9455× | 18.4% | 38.8% |
| builtins / json_patch / execute | 1.9465× / 1.8661× | 17.8% | 38.4% |
| builtins / jsonb_mutate / execute | 1.8908× / 1.9454× | 17.8% | 38.3% |
| builtins / json_mutate / execute | 1.9387× / 1.9117× | 17.5% | 38.1% |
| builtins / json_insert_array / execute | 1.8758× / 1.8260× | 14.7% | 36.0% |
| builtins / jsonb_aggregate / execute | 1.8626× / 1.8460× | 14.1% | 35.6% |
| builtins / json_operators / execute | 1.8452× / 1.7208× | 13.3% | 35.0% |
| builtins / json_aggregate / execute | 1.8128× / 1.7889× | 11.7% | 33.8% |
| builtins / jsonb_tree / execute | 1.7966× / 1.8103× | 11.6% | 33.7% |
| builtins / json_construct / execute | 1.7260× / 1.6607× | 7.3% | 30.5% |
| builtins / json_text_extract / execute | 1.7047× / 1.6898× | 6.1% | 29.6% |
| builtins / date_parse / execute | 1.6158× / 1.5983× | 1.0% | 25.7% |
| builtins / json_window / execute | 1.6128× / 1.5810× | 0.8% | 25.6% |
| builtins / format_integer / execute | 1.5878× / 1.5848× | 0.0% | 24.4% |
| builtins / json_validate / execute | 1.5818× / 1.5375× | 0.0% | 24.1% |
| builtins / json_tree / execute | 1.5293× / 1.4953× | 0.0% | 21.5% |
| builtins / pragma_indexes / execute | 1.4800× / 1.5124× | 0.0% | 20.7% |
| builtins / jsonb_extract / execute | 1.4723× / 1.4705× | 0.0% | 18.5% |
| builtins / unicode / execute | 1.4532× / 1.3796× | 0.0% | 17.4% |
| builtins / pragma_tables / execute | 1.4333× / 1.4132× | 0.0% | 16.3% |
| parity-functions / math_transcendental / execute | 1.3362× / 1.3124× | 0.0% | 10.2% |
| builtins / json5 / execute | 1.2806× / 1.2633× | 0.0% | 6.3% |
| builtins / date_diff / execute | 1.2576× / 1.2622× | 0.0% | 4.9% |
| builtins / jsonb_construct / execute | 1.2156× / 1.2182× | 0.0% | 1.5% |
| parity-functions / math_numeric / execute | 1.0901× / 1.1401× | 0.0% | 0.0% |
| builtins / date_format / execute | 1.0826× / 1.1153× | 0.0% | 0.0% |
| builtins / concat / execute | 1.0307× / 1.0132× | 0.0% | 0.0% |
| builtins / core_numeric / execute | 0.9687× / 1.0203× | 0.0% | 0.0% |
| builtins / core_text / execute | 1.0200× / 1.0051× | 0.0% | 0.0% |
| extensions / fts4 / rowid-point / memory / one batch transaction | 3.8840× / 3.9534× | 59.5% | 69.6% |
| fts-lookup / common-large-cold | 3.4899× / 3.4625× | 54.2% | 65.6% |
| fts-lookup / common-cold | 3.4406× / 3.3643× | 53.5% | 65.1% |
| fts-lookup / prefix-indexed | 3.3693× / 3.3778× | 52.6% | 64.5% |
| extensions / fts4 / prefix / memory / one batch transaction | 3.3568× / 3.3758× | 52.6% | 64.5% |
| fts-lookup / prefix-cold | 3.3091× / 3.2708× | 51.6% | 63.7% |
| fts-lookup / rare-small | 2.7499× / 3.2643× | 51.0% | 63.2% |
| fts-lookup / common-limit-offset | 3.0309× / 3.0584× | 47.7% | 60.8% |
| fts-lookup / rare-cold | 3.0300× / 2.5666× | 47.2% | 60.4% |
| extensions / fts5 / rowid-point / memory / one batch transaction | 3.0236× / 3.0121× | 47.1% | 60.3% |
| fts-lookup / contentless-deleted | 2.9058× / 2.7882× | 44.9% | 58.7% |
| extensions / fts5 / prefix / memory / one batch transaction | 2.8212× / 2.7433× | 43.3% | 57.5% |
| extensions / fts5 / phrase / memory / one batch transaction | 2.8181× / 2.7831× | 43.2% | 57.4% |
| extensions / fts5 / prefix-indexed / memory / one batch transaction | 2.7875× / 2.6955× | 42.6% | 57.0% |
| fts-lookup / absent-cold | 2.6812× / 2.5059× | 40.3% | 55.2% |
| fts-lookup / common-desc-deleted | 2.5212× / 2.6312× | 39.2% | 54.4% |
| fts-lookup / common-desc-scan | 2.0756× / 2.5648× | 37.6% | 53.2% |
| fts-lookup / detail-column | 2.3765× / 2.5625× | 37.6% | 53.2% |
| extensions / fts5 / term / memory / one batch transaction | 2.4484× / 2.5161× | 36.4% | 52.3% |
| fts-lookup / boolean-cold | 2.4695× / 2.3500× | 35.2% | 51.4% |
| fts-lookup / detail-none | 2.4625× / 2.4437× | 35.0% | 51.3% |
| extensions / fts4 / snippet / memory / one batch transaction | 2.4580× / 2.4622× | 35.0% | 51.3% |
| fts-lookup / common-large-warm | 2.4108× / 2.4363× | 34.3% | 50.7% |
| fts-lookup / common-desc-multilevel | 2.3379× / 2.4281× | 34.1% | 50.6% |
| fts-lookup / common-warm | 2.4203× / 2.4259× | 34.0% | 50.5% |
| fts-lookup / common-limit-deleted | 2.4107× / 2.3583× | 33.6% | 50.2% |
| fts-lookup / common-desc-column | 1.9455× / 2.3935× | 33.2% | 49.9% |
| fts-lookup / common-limit-desc | 2.1250× / 2.3063× | 30.6% | 48.0% |
| fts-lookup / phrase-cold | 2.0207× / 2.2750× | 29.7% | 47.3% |
| fts-lookup / common-limit-rowid | 2.1750× / 2.2367× | 28.5% | 46.3% |
| fts-lookup / common-limit | 2.0962× / 2.2308× | 28.3% | 46.2% |
| fts-lookup / common-desc-no-index | 2.1291× / 2.0827× | 24.9% | 43.6% |
| fts-lookup / common-limit-column | 1.9348× / 2.0772× | 23.0% | 42.2% |
| extensions / fts4 / prefix-indexed / memory / one batch transaction | 1.8737× / 1.9073× | 16.1% | 37.1% |
| extensions / fts4 / term / memory / one batch transaction | 1.8925× / 1.9049× | 16.0% | 37.0% |
| fts-lookup / common-desc-none | 1.6791× / 1.9046× | 16.0% | 37.0% |
| fts-lookup / rank-cold | 1.8333× / 1.8109× | 12.7% | 34.5% |
| extensions / fts4 / phrase / memory / one batch transaction | 1.7716× / 1.8110× | 11.7% | 33.7% |
| fts-lookup / common-desc-segments | 1.6544× / 1.8105× | 11.6% | 33.7% |
| fts-lookup / rotating-terms | 1.7844× / 1.8061× | 11.4% | 33.6% |
| fts-lookup / common-rowid-multilevel | 1.7333× / 1.7220× | 7.7% | 30.8% |
| fts-lookup / common-limit-none | 1.6100× / 1.7233× | 7.2% | 30.4% |
| extensions / fts5 / snippet / memory / one batch transaction | 1.6497× / 1.7196× | 7.0% | 30.2% |
| fts-lookup / cached-desc-scan | 1.6428× / 1.6798× | 4.8% | 28.6% |
| fts-lookup / common-rowid-segments | 1.6500× / 1.6115× | 3.0% | 27.3% |
| fts-lookup / common-desc-rowid | 1.6361× / 1.4889× | 2.2% | 26.7% |
| fts-lookup / common-limit-segments | 1.5581× / 1.5488× | 0.0% | 23.0% |
| extensions / fts5 / rank-top10 / memory / one batch transaction | 1.4920× / 1.5313× | 0.0% | 21.6% |
| fts-lookup / common-rowid-no-index | 0.7832× / 0.7630× | 0.0% | 0.0% |
| fts-lookup / cached-column-detail | 0.5785× / 0.5734× | 0.0% | 0.0% |
| fts-lookup / cached-column | 0.5744× / 0.5752× | 0.0% | 0.0% |
| fts-lookup / cached-deleted | 0.5677× / 0.5554× | 0.0% | 0.0% |
| fts-lookup / cached-asc | 0.5599× / 0.5583× | 0.0% | 0.0% |
| fts-lookup / cached-rowid | 0.4649× / 0.4626× | 0.0% | 0.0% |
| fts-lookup / cached-desc | 0.3898× / 0.3883× | 0.0% | 0.0% |
| fts-lookup / common-desc-warm | 0.3169× / 0.3160× | 0.0% | 0.0% |
| fts-lookup / cached-none | 0.3125× / 0.3085× | 0.0% | 0.0% |
| fts-lookup / cached-prefix | 0.3119× / 0.3120× | 0.0% | 0.0% |
| fts-lookup / rare-warm | 0.2723× / 0.2722× | 0.0% | 0.0% |
| fts-lookup / cached-desc-rowid | 0.1684× / 0.1684× | 0.0% | 0.0% |
| fts-lookup / phrase-warm | 0.1577× / 0.1572× | 0.0% | 0.0% |
| fts-lookup / common-limit-warm | 0.1521× / 0.1486× | 0.0% | 0.0% |
| extensions / rtree / delete / memory / one batch transaction | 1.8637× / 1.9399× | 17.5% | 38.1% |
| extensions / rtree / point / memory / one batch transaction | 1.8895× / 1.9278× | 17.0% | 37.8% |
| extensions / rtree / range / memory / one batch transaction | 1.8937× / 1.8986× | 15.7% | 36.8% |
| extensions / rtree / insert / memory / one batch transaction | 1.7737× / 1.8023× | 11.2% | 33.4% |
| extensions / rtree / update-changing / memory / one batch transaction | 1.5706× / 1.6222× | 1.4% | 26.0% |
| extensions / rtree / wal-update-batch / WAL/NORMAL / one batch transaction | 1.5704× / 1.6104× | 0.6% | 25.5% |
| extensions / rtree / wal-update-batch / WAL/FULL / one batch transaction | 1.5367× / 1.5727× | 0.0% | 23.7% |
| extensions / rtree / wal-update-commits / WAL/NORMAL / one commit per operation | 1.2418× / 1.1989× | 0.0% | 3.4% |
| extensions / rtree / wal-update-commits / WAL/FULL / one commit per operation | 1.1916× / 1.0969× | 0.0% | 0.0% |
| extensions / rtree / update / memory / one batch transaction | 0.6546× / 0.6810× | 0.0% | 0.0% |
| api / aggregate_callback | 1.9338× / 1.9826× | 19.3% | 39.5% |
| api / custom_collation_sort | 1.9566× / 1.9331× | 18.2% | 38.7% |
| api / custom_collation_distinct | 1.8051× / 1.7684× | 11.4% | 33.5% |
| api / scalar_callback | 1.5657× / 1.6479× | 2.9% | 27.2% |
| api / scalar_callback_scan | 1.5982× / 1.5423× | 0.0% | 24.9% |
| api / format_helper | 1.5364× / 1.5470× | 0.0% | 22.4% |
| api / custom_collation_partitions | 1.4542× / 1.4902× | 0.0% | 19.5% |
| api / client_data | 1.4853× / 1.2447× | 0.0% | 19.2% |
| api / window_callback | 1.3968× / 1.3670× | 0.0% | 14.1% |
| api / multiple_window_callbacks | 1.3559× / 1.3573× | 0.0% | 11.6% |
| api / trace_scan | 1.0288× / 1.0766× | 0.0% | 0.0% |
| api / progress_scan | 0.9557× / 1.0159× | 0.0% | 0.0% |
| api / bind_and_columns | 0.9148× / 0.9718× | 0.0% | 0.0% |
| api / column_metadata | 0.2872× / 0.2856× | 0.0% | 0.0% |
| parity-maintenance / backup_1024_to_4096 | 2.1062× / 2.1502× | 25.6% | 44.2% |
| parity-maintenance / vacuum_into_1024 | 1.7716× / 1.8034× | 11.3% | 33.5% |
| parity-maintenance / backup_4096_to_512 | 1.7296× / 1.7921× | 10.7% | 33.0% |
| parity-maintenance / vacuum_into_4096 | 1.7130× / 1.4516× | 6.6% | 29.9% |
| parity-maintenance / generated_transfer_no_index | 1.6340× / 1.1327× | 2.1% | 26.6% |
| parity-maintenance / generated_transfer_small_pages | 1.5984× / 1.3522× | 0.0% | 24.9% |
| parity-maintenance / generated_transfer_narrow | 1.4558× / 1.1711× | 0.0% | 17.6% |
| parity-maintenance / generated_transfer_resident | 1.3769× / 1.3341× | 0.0% | 12.9% |
| parity-maintenance / generated_stored_transfer | 1.2953× / 1.2707× | 0.0% | 7.4% |
| parity-maintenance / generated_transfer_nonempty | 1.1958× / 1.2254× | 0.0% | 2.1% |
| parity-maintenance / generated_transfer_overflow | 1.2090× / 1.1985× | 0.0% | 0.7% |
| parity-maintenance / backup_same_4096 | 1.0732× / 1.1303× | 0.0% | 0.0% |
| extensions / fts5 / insert / memory / one batch transaction | 6.6908× / 6.9170× | 76.9% | 82.7% |
| fts-maintenance / update-batch / memory | 6.8403× / 6.7284× | 76.6% | 82.5% |
| fts-merge / crisis-inserts / WAL/NORMAL | 5.7635× / 5.5680× | 72.2% | 79.2% |
| extensions / fts5 / delete / memory / one batch transaction | 5.6672× / 5.6928× | 71.9% | 78.9% |
| fts-merge / default-inserts-normal / WAL/NORMAL | 5.2453× / 5.2267× | 69.5% | 77.1% |
| fts-maintenance / wal-update-batch / WAL/NORMAL | 4.2074× / 4.1583× | 62.0% | 71.5% |
| extensions / fts4 / insert / memory / one batch transaction | 3.9791× / 4.1397× | 61.4% | 71.0% |
| fts-maintenance / wal-update-batch / WAL/FULL | 3.8235× / 4.0350× | 60.3% | 70.3% |
| extensions / fts4 / delete / memory / one batch transaction | 3.6766× / 3.7576× | 57.4% | 68.1% |
| fts-merge / default-inserts-full / WAL/FULL | 3.3164× / 3.4189× | 53.2% | 64.9% |
| fts-maintenance / detail-none / memory | 2.3067× / 3.0256× | 47.1% | 60.3% |
| fts-maintenance / delete-threshold / memory | 2.9077× / 2.7847× | 45.0% | 58.7% |
| fts-merge / complete-16 / WAL/NORMAL | 2.4659× / 2.4333× | 35.1% | 51.3% |
| fts-merge / optimize / WAL/NORMAL | 2.2560× / 2.3301× | 31.3% | 48.5% |
| fts-merge / step-none / WAL/NORMAL | 1.7156× / 2.2835× | 29.9% | 47.4% |
| fts-maintenance / update-commits / memory | 2.2378× / 2.2244× | 28.5% | 46.4% |
| fts-maintenance / detail-column / memory | 2.2309× / 2.1912× | 28.3% | 46.2% |
| fts-maintenance / insert-commits / memory | 2.0788× / 2.0427× | 23.0% | 42.3% |
| fts-maintenance / delete-batch / memory | 2.0686× / 2.0301× | 22.7% | 42.0% |
| extensions / fts4 / wal-update-commits / WAL/NORMAL / one commit per operation | 1.9892× / 1.9752× | 19.6% | 39.7% |
| fts-merge / step-tombstones / WAL/NORMAL | 1.9070× / 1.8379× | 16.1% | 37.1% |
| fts-maintenance / delete-commits / memory | 1.8715× / 1.9008× | 15.8% | 36.9% |
| extensions / fts4 / wal-update-commits / WAL/FULL / one commit per operation | 1.7691× / 1.7781× | 10.0% | 32.5% |
| fts-maintenance / wal-update-commits / WAL/FULL | 1.7344× / 1.7668× | 9.4% | 32.1% |
| extensions / fts5 / wal-update-commits / WAL/FULL / one commit per operation | 1.7010× / 1.6809× | 5.9% | 29.5% |
| fts-merge / resume-native / WAL/NORMAL | 1.6391× / 1.4039× | 2.4% | 26.8% |
| fts-maintenance / wal-update-commits / WAL/NORMAL | 1.6223× / 1.5884× | 1.4% | 26.0% |
| fts-merge / step-column / WAL/NORMAL | 1.5280× / 1.5757× | 0.0% | 23.8% |
| fts-merge / step-16 / WAL/NORMAL | 1.0404× / 1.5370× | 0.0% | 21.9% |
| extensions / fts5 / wal-update-commits / WAL/NORMAL / one commit per operation | 1.4885× / 1.4692× | 0.0% | 19.4% |
| fts-merge / step-1 / WAL/NORMAL | 1.4334× / 1.3219× | 0.0% | 16.3% |
| extensions / fts5 / update / memory / one batch transaction | 1.1055× / 1.1800× | 0.0% | 0.0% |
| extensions / fts4 / update / memory / one batch transaction | 1.1355× / 1.1789× | 0.0% | 0.0% |
| extensions / fts5 / update-changing / memory / one batch transaction | 1.0955× / 1.1324× | 0.0% | 0.0% |
| extensions / fts5 / wal-update-batch / WAL/FULL / one batch transaction | 1.0797× / 1.0986× | 0.0% | 0.0% |
| extensions / fts5 / wal-update-batch / WAL/NORMAL / one batch transaction | 1.0785× / 1.0957× | 0.0% | 0.0% |
| extensions / fts4 / update-changing / memory / one batch transaction | 0.9716× / 0.9959× | 0.0% | 0.0% |
| extensions / fts4 / wal-update-batch / WAL/FULL / one batch transaction | 0.9737× / 0.9648× | 0.0% | 0.0% |
| extensions / fts4 / wal-update-batch / WAL/NORMAL / one batch transaction | 0.9641× / 0.9681× | 0.0% | 0.0% |
| m2-vfs / shared_owner_churn | 57.8764× / 55.9726× | 97.2% | 97.9% |
| m2-vfs / database_already_held_shared_lock | 2.0074× / 1.9925× | 20.3% | 40.2% |
| m2-vfs / already_held_shared_lock | 2.0012× / 1.9910× | 20.0% | 40.0% |
| m3-pager / hot_16_pages / native-default | 1.8492× / 1.8655× | 14.2% | 35.7% |
| m3-pager-basic / resident_page_pin_read_unpin | 1.8581× / 1.8493× | 13.9% | 35.4% |
| m2-vfs / database_shared_owner_churn | 1.7880× / 1.7668× | 10.5% | 32.9% |
| m3-pager / growing_wal_300_commits / NORMAL / native-default | 1.7445× / 1.7276× | 8.3% | 31.2% |
| m4-btree / cursor_scan_copy_payload | 1.7433× / 1.5197× | 8.2% | 31.2% |
| m3-pager / growing_wal_3000_commits / NORMAL / native-default | 1.6749× / 1.6235× | 4.5% | 28.4% |
| m3-pager-basic / page1_transaction_commits / NORMAL | 1.6272× / 1.6117× | 1.7% | 26.3% |
| m3-pager-basic / page1_transaction_commits / NORMAL / checkpoint inclusive | 1.5691× / 1.5349× | 0.0% | 23.5% |
| m4-btree / rowid_random_seek_copy_payload | 1.4049× / 1.2223× | 0.0% | 14.6% |
| m4-indexes / integer_index_random_prefix_seek_copy_record | 1.3963× / 1.3912× | 0.0% | 14.1% |
| m3-pager-basic / page1_transaction_commits / FULL | 1.2355× / 1.0539× | 0.0% | 2.9% |
| m3-pager / growing_wal_300_commits / FULL / native-default | 1.2347× / 1.2072× | 0.0% | 2.8% |
| m3-pager-basic / page1_transaction_commits / FULL / checkpoint inclusive | 1.2045× / 1.0387× | 0.0% | 0.4% |
| m3-pager / growing_wal_300_commits / FULL / conservative-psow-0 | 1.1506× / 1.1036× | 0.0% | 0.0% |
| m4-indexes-owned / integer_index_owned_native_control | 1.1298× / 1.1503× | 0.0% | 0.0% |
| m3-pager / cyclic_64_pages_cache_8 / native-default | 1.1097× / 1.1078× | 0.0% | 0.0% |
| m3-pager / growing_wal_3000_commits / FULL / conservative-psow-0 | 1.0567× / 1.1016× | 0.0% | 0.0% |
| m2-vfs / shared_lock_unlock | 1.0879× / 1.0502× | 0.0% | 0.0% |
| m3-pager / hot_16_pages_copy_range / native-default | 1.0489× / 1.0835× | 0.0% | 0.0% |
| m3-pager / cyclic_64_pages_cache_8_copy_range / native-default | 1.0829× / 1.0711× | 0.0% | 0.0% |
| m2-vfs / database_shared_lock_unlock | 1.0723× / 1.0737× | 0.0% | 0.0% |
| m2-vfs / file_length | 1.0627× / 1.0408× | 0.0% | 0.0% |
| m2-vfs / warm_pread_4096 | 1.0502× / 1.0441× | 0.0% | 0.0% |
| m4-btree / insert_3000_single_transaction / FULL | 0.9808× / 1.0466× | 0.0% | 0.0% |
| m3-pager / batch_16_pages / FULL / native-default | 0.9940× / 1.0463× | 0.0% | 0.0% |
| m2-vfs / warm_pwrite_4096 | 1.0286× / 1.0209× | 0.0% | 0.0% |
| m2-vfs / canonical_path_has_moved | 1.0046× / 1.0124× | 0.0% | 0.0% |
| m3-pager / batch_16_pages / NORMAL / native-default | 0.9900× / 1.0110× | 0.0% | 0.0% |
| m4-btree / rowid_random_seek_owned_native_control | 0.9862× / 0.9898× | 0.0% | 0.0% |
| m4-btree / insert_3000_single_transaction / NORMAL | 0.8839× / 0.9887× | 0.0% | 0.0% |
| m3-pager / batch_16_pages / FULL / conservative-psow-0 | 0.9857× / 0.9846× | 0.0% | 0.0% |
| m4-btree / cursor_scan_owned_native_control | 0.6033× / 0.5297× | 0.0% | 0.0% |
| m3-pager / growing_wal_3000_commits / FULL / native-default | 0.3681× / 0.4055× | 0.0% | 0.0% |
| m3-savepoints / unchanged_savepoint_rollback / NORMAL | 0.2333× / 0.2335× | 0.0% | 0.0% |
| m1-codecs-representative / packed_record_header_decode | 2.4671× / 2.3679× | 35.1% | 51.4% |
| m1-codecs-representative / exact_span_page_edge_decode | 2.0715× / 1.5961× | 22.8% | 42.1% |
| m1-codecs-representative / packed_record_header_encode_decode | 1.5710× / 1.4943× | 0.0% | 23.6% |
| m1-codecs-representative / mixed_1_9_byte_decode | 1.5660× / 1.4293× | 0.0% | 23.4% |
| m1-codecs-representative / packed_record_header_encode | 1.3732× / 1.3801× | 0.0% | 13.1% |
| m1-codecs-values / text_utf16be_dense_to_utf8 | 1.3111× / 1.3472× | 0.0% | 10.9% |
| m1-codecs-checksums / wal_checksum_8_big_endian | 1.3465× / 1.3468× | 0.0% | 10.9% |
| m1-codecs-representative / original_6_7_byte_decode | 1.3310× / 1.3416× | 0.0% | 10.6% |
| m1-codecs-checksums / wal_checksum_8_little_endian | 1.3346× / 1.3399× | 0.0% | 10.4% |
| m1-codecs-values / decimal_whitespace_utf8 | 1.1748× / 1.3110× | 0.0% | 8.5% |
| m1-codecs-values / text_utf16be_to_utf8 | 1.2234× / 1.2163× | 0.0% | 1.9% |
| m1-codecs-values / decimal_signed_utf8 | 1.1179× / 1.1798× | 0.0% | 0.0% |
| m1-codecs-values / decimal_exponent_utf8 | 1.1701× / 1.1732× | 0.0% | 0.0% |
| m1-codecs-records / record_wide_alternating_nulls_encode_owned | 1.1337× / 1.1642× | 0.0% | 0.0% |
| m1-codecs-values / integer_affinity_utf16le | 1.1218× / 1.0871× | 0.0% | 0.0% |
| m1-codecs-values / text_utf16le_dense_to_utf8 | 1.1180× / 1.1066× | 0.0% | 0.0% |
| m1-codecs-records / record_wide_numeric_encode_owned | 0.9704× / 1.1166× | 0.0% | 0.0% |
| m1-codecs-checksums / wal_checksum_24_big_endian | 1.1119× / 1.1008× | 0.0% | 0.0% |
| m1-codecs-checksums / wal_checksum_24_little_endian | 1.1053× / 1.1104× | 0.0% | 0.0% |
| m1-codecs-values / decimal_affinity_utf16le | 1.0775× / 1.0413× | 0.0% | 0.0% |
| m1-codecs-comparisons / mixed_storage_class_compare | 1.0451× / 1.0599× | 0.0% | 0.0% |
| m1-codecs-values / decimal_affinity_utf8 | 1.0297× / 1.0578× | 0.0% | 0.0% |
| m1-codecs-checksums / wal_checksum_512_little_endian | 1.0426× / 1.0417× | 0.0% | 0.0% |
| m1-codecs-values / declared_affinity_numeric | 1.0354× / 0.8860× | 0.0% | 0.0% |
| m1-codecs-values / text_utf8_to_utf16le | 1.0276× / 1.0156× | 0.0% | 0.0% |
| m1-codecs-values / text_utf16le_short_to_utf8 | 1.0050× / 1.0275× | 0.0% | 0.0% |
| m1-codecs-records / record_wide_mixed_numeric_decode_owned | 1.0241× / 1.0066× | 0.0% | 0.0% |
| m1-codecs-checksums / wal_checksum_65536_little_endian | 1.0182× / 1.0128× | 0.0% | 0.0% |
| m1-codecs-checksums / wal_checksum_4096_little_endian | 1.0131× / 1.0114× | 0.0% | 0.0% |
| m1-codecs-checksums / wal_checksum_40_little_endian | 1.0050× / 1.0126× | 0.0% | 0.0% |
| m1-codecs-records / record_wide_mixed_numeric_encode_owned | 1.0125× / 0.9746× | 0.0% | 0.0% |
| m1-codecs-checksums / wal_checksum_40_big_endian | 0.9899× / 0.9989× | 0.0% | 0.0% |
| m1-codecs-values / declared_affinity_text | 0.9989× / 0.9166× | 0.0% | 0.0% |
| m1-codecs-values / text_utf16be_short_to_utf8 | 0.9796× / 0.9634× | 0.0% | 0.0% |
| m1-codecs-values / text_utf16be_long_to_utf8 | 0.9647× / 0.9759× | 0.0% | 0.0% |
| m1-codecs-values / integer_boundary_utf8 | 0.9522× / 0.9710× | 0.0% | 0.0% |
| m1-codecs-records / record_wide_numeric_decode_owned | 0.9581× / 0.9623× | 0.0% | 0.0% |
| m1-codecs-records / record_wide_header_decode_owned | 0.9312× / 0.9510× | 0.0% | 0.0% |
| m1-codecs-values / text_utf16le_to_utf8 | 0.9443× / 0.9429× | 0.0% | 0.0% |
| m1-codecs-values / declared_affinity_varchar | 0.9011× / 0.7311× | 0.0% | 0.0% |
| m1-codecs-records / record_wide_constants_encode_owned | 0.7966× / 0.8948× | 0.0% | 0.0% |
| m1-codecs-records / record_wide_constants_decode_owned | 0.8319× / 0.8381× | 0.0% | 0.0% |
| m1-codecs-records / record_wide_alternating_nulls_decode_owned | 0.8365× / 0.8063× | 0.0% | 0.0% |
| m1-codecs-values / text_utf16be_ascii_to_utf8 | 0.8019× / 0.7863× | 0.0% | 0.0% |
| m1-codecs-values / integer_affinity_utf8 | 0.7581× / 0.7907× | 0.0% | 0.0% |
| m1-codecs-values / declared_affinity_real | 0.7902× / 0.7823× | 0.0% | 0.0% |
| m1-codecs-values / declared_affinity_integer | 0.7766× / 0.7779× | 0.0% | 0.0% |
| m1-codecs-checksums / wal_checksum_512_big_endian | 0.7664× / 0.7695× | 0.0% | 0.0% |
| m1-codecs-values / declared_affinity_blob | 0.6185× / 0.7692× | 0.0% | 0.0% |
| m1-codecs-checksums / wal_checksum_4096_big_endian | 0.7378× / 0.7425× | 0.0% | 0.0% |
| m1-codecs-values / decimal_long_utf8 | 0.7121× / 0.7409× | 0.0% | 0.0% |
| m1-codecs-checksums / wal_checksum_65536_big_endian | 0.7357× / 0.7367× | 0.0% | 0.0% |
| m1-codecs-records / record_wide_header_encode_owned | 0.6960× / 0.7210× | 0.0% | 0.0% |
| m1-codecs-records / record_wide_all_nulls_decode_owned | 0.7031× / 0.7161× | 0.0% | 0.0% |
| m1-codecs-records / record_numeric_row_decode_owned | 0.6593× / 0.7065× | 0.0% | 0.0% |
| m1-codecs-representative / mixed_1_9_byte_encode | 0.6610× / 0.6655× | 0.0% | 0.0% |
| m1-codecs-representative / exact_span_page_edge_encode | 0.6480× / 0.6513× | 0.0% | 0.0% |
| m1-codecs-records / record_wide_all_nulls_encode_owned | 0.6249× / 0.6355× | 0.0% | 0.0% |
| m1-codecs-values / text_utf16le_ascii_to_utf8 | 0.5809× / 0.5990× | 0.0% | 0.0% |
| m1-codecs-representative / mixed_1_9_byte_encode_decode | 0.5385× / 0.5303× | 0.0% | 0.0% |
| m1-codecs-records / record_numeric_row_encode_owned | 0.5258× / 0.4936× | 0.0% | 0.0% |
| m1-codecs-representative / exact_span_page_edge_encode_decode | 0.4911× / 0.5224× | 0.0% | 0.0% |
| m1-codecs-records / record_text_blob_row_encode_owned | 0.5024× / 0.4951× | 0.0% | 0.0% |
| m1-codecs-representative / original_6_7_byte_encode | 0.4966× / 0.4293× | 0.0% | 0.0% |
| m1-codecs-representative / original_6_7_byte_encode_decode | 0.4459× / 0.4875× | 0.0% | 0.0% |
| m1-codecs / varint_encode_decode | 0.4866× / 0.4870× | 0.0% | 0.0% |
| m1-codecs-records / record_text_blob_row_decode_owned | 0.4494× / 0.4801× | 0.0% | 0.0% |
| m1-codecs-values / declared_affinity | 0.4762× / 0.4765× | 0.0% | 0.0% |
| m1-codecs-values / declared_affinity_late_int | 0.4065× / 0.4389× | 0.0% | 0.0% |
| sql / single_insert_commits / NORMAL | 1.4453× / 1.4551× | 0.0% | 17.5% |
| m7-dml / update_with_unaffected_index / NORMAL | 1.2046× / 1.2382× | 0.0% | 3.1% |
| m7-dml / indexed_update_interior_all_values_changed / NORMAL | 1.1488× / 1.2055× | 0.0% | 0.5% |
| m6-execution / prepared_expression_autocommit | 1.1206× / 1.1889× | 0.0% | 0.0% |
| m7-dml-long / update_with_unaffected_index / NORMAL | 1.1660× / 1.1754× | 0.0% | 0.0% |
| sql / batched_insert / NORMAL | 1.1412× / 1.1732× | 0.0% | 0.0% |
| m7-dml / strict_checked_generated_unique_insert / NORMAL | 1.1283× / 1.1654× | 0.0% | 0.0% |
| m7-dml-long / indexed_update_changed_rowid / NORMAL | 1.1536× / 1.1627× | 0.0% | 0.0% |
| m7-maintenance / create_index_with_two_existing_indexes / NORMAL | 1.1550× / 1.1050× | 0.0% | 0.0% |
| m7-dml / indexed_update_changed_rowid / NORMAL | 1.1341× / 1.1528× | 0.0% | 0.0% |
| sql / single_insert_commits / FULL | 1.0973× / 1.1483× | 0.0% | 0.0% |
| m7-dml / indexed_update_moving_rowids / NORMAL | 1.1320× / 1.1416× | 0.0% | 0.0% |
| m7-dml / after_insert_trigger_audit / NORMAL | 1.0918× / 1.1274× | 0.0% | 0.0% |
| m6-execution / prepared_primary_key_lookup | 1.0899× / 1.1145× | 0.0% | 0.0% |
| m6-execution / prepared_expression_held_read | 1.0797× / 1.1071× | 0.0% | 0.0% |
| sql / prepare_finalize / NORMAL | 1.0717× / 1.0941× | 0.0% | 0.0% |
| m7-dml / indexed_update_all_values_changed / NORMAL | 1.0326× / 1.0941× | 0.0% | 0.0% |
| sql / batched_insert / FULL | 1.0876× / 1.0381× | 0.0% | 0.0% |
| sql / prepared_primary_key_lookup / NORMAL | 1.0732× / 1.0759× | 0.0% | 0.0% |
| m7-maintenance / create_index_shuffled_keys / NORMAL | 1.0473× / 1.0721× | 0.0% | 0.0% |
| m7-dml-long / indexed_update_interior_all_values_changed / NORMAL | 1.0508× / 1.0709× | 0.0% | 0.0% |
| m6-execution / prepared_narrow_scan_ordered | 1.0481× / 1.0640× | 0.0% | 0.0% |
| m7-dml-long / indexed_update_all_values_changed / NORMAL | 1.0297× / 1.0621× | 0.0% | 0.0% |
| m7-dml-long / indexed_update_same_rowid / NORMAL | 1.0456× / 1.0536× | 0.0% | 0.0% |
| m6-execution / prepared_narrow_scan_unordered | 1.0427× / 1.0429× | 0.0% | 0.0% |
| m7-dml-long / indexed_update_interior_pages / NORMAL | 1.0273× / 1.0403× | 0.0% | 0.0% |
| m7-dml / indexed_update_same_rowid / NORMAL | 0.9926× / 1.0341× | 0.0% | 0.0% |
| m7-dml-long / indexed_update_moving_rowids / NORMAL | 1.0091× / 0.9994× | 0.0% | 0.0% |
| m7-dml / foreign_key_parent_lookup_insert / NORMAL | 0.9522× / 0.9745× | 0.0% | 0.0% |
| m7-dml / indexed_update_interior_pages / NORMAL | 0.9154× / 0.9469× | 0.0% | 0.0% |
| m7-maintenance / add_nullable_column_128_rows / NORMAL | 0.9093× / 0.9444× | 0.0% | 0.0% |
| m7-maintenance / add_nullable_column_1000_rows / NORMAL | 0.8419× / 0.7771× | 0.0% | 0.0% |
| m6-execution / prepared_wide_projection_scan_unordered | 0.6315× / 0.5966× | 0.0% | 0.0% |
| m6-execution / sparse_parameter_name_and_index | 0.3932× / 0.3502× | 0.0% | 0.0% |
| m7-maintenance / blob_write_32_bytes_in_64k / NORMAL | 0.3640× / 0.3434× | 0.0% | 0.0% |

Core SHA-256: `7f1cdb7328a604f9de145b93a47e4798b51a0d7fc34119eb95d7f50b3351c576`. Baseline summary SHA-256: `93f097b2c1c27ce34ad93247125d8d6cf2f109e81e049da33fded5a4711e55af`.

Machine-readable inventory (`benchmarks/results/m18-planning-inventory.json`). Regenerate with `python3 tools/report-m18-planning.py`; this command performs no tests or benchmarks and does not update historical measurement files.
