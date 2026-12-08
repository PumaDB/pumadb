# M21.0 fresh macOS opportunity ledger

[Foundation report](performance-m21-foundation.md) · [Experiment contracts](performance-m21-experiments.md) · Machine-readable ledger (`benchmarks/results/m21-foundation-ledger.json`).

The 448 identities and original budgets are unchanged. Both independent unrounded ratios must be strictly below a threshold. Counts are cumulative and unweighted. Historical M20 movements use identical engine bytes; none is an optimization claim. Absolute times, units, allocations, raw report links, native contracts, source hashes, control membership, all historical flags and gained **and lost** passes are retained in the JSON.

| Disjoint group | Cases | Owner | <1× | <1.2× | <1.6× | <2× | <5× | Extra <1.6× at −10% / −20% / −30% |
| --- | ---: | --- | ---: | ---: | ---: | ---: | ---: | --- |
| Shared SQL preparation | 107 | M21.2 | 4 | 13 | 42 | 64 | 104 | 10 / 22 / 32 |
| Query and aggregate execution | 30 | M21.4 | 7 | 11 | 15 | 21 | 30 | 2 / 6 / 11 |
| JSON and scalar execution | 33 | M21.5 | 0 | 5 | 18 | 28 | 33 | 3 / 10 / 12 |
| FTS reads | 62 | M21.6 | 14 | 14 | 16 | 29 | 62 | 6 / 13 / 22 |
| RTREE | 10 | M21.9 | 1 | 3 | 3 | 9 | 10 | 4 / 6 / 7 |
| Managed callbacks and API | 14 | M21.9 | 1 | 4 | 8 | 11 | 14 | 2 / 3 / 6 |
| Transfer and maintenance | 12 | M21.10 | 0 | 1 | 8 | 10 | 12 | 0 / 2 / 4 |
| FTS writes and merge | 39 | M21.7/M21.8 | 0 | 6 | 16 | 19 | 36 | 3 / 3 / 11 |
| Storage controls | 37 | M21.10 | 3 | 20 | 27 | 34 | 36 | 5 / 7 / 9 |
| Primitive controls | 69 | M21.10 | 40 | 57 | 67 | 68 | 69 | 0 / 1 / 1 |
| Ordinary SQL and DML controls | 35 | protected common controls | 4 | 18 | 35 | 35 | 35 | 0 / 0 / 0 |

Sensitivity assumes unchanged native time and applies a uniform cut to every miss in one disjoint group. It measures arithmetic opportunity, **not predicted gains**. Candidate experiments can overlap these groups and must never be summed as independent wins.

| Threshold | M20 | M21 | Gained | Lost |
| --- | ---: | ---: | ---: | ---: |
| below1.0x | 72 | 74 | 5 | 3 |
| below1.2x | 163 | 152 | 3 | 14 |
| below1.6x | 261 | 255 | 3 | 9 |
| below2.0x | 331 | 328 | 5 | 8 |
| below5.0x | 440 | 441 | 1 | 0 |

## All 448 identities

Every row has one disjoint owner. `P` protects a common control or a current <1.6× pass. Cuts reach the boundary only; strict passing needs a larger saving and repeatable headroom.

| ID | Family / scenario | Ratios 1 / 2 | Cut to 1.2× | Cut to 1.6× | Protected |
| --- | --- | ---: | ---: | ---: | --- |
| | **Shared SQL preparation — M21.2** | | | | |
| S272 | builtins / json_each / prepare | 5.6531× / 5.6658× | 78.8% | 71.8% |  |
| S274 | builtins / json_tree / prepare | 5.5533× / 5.6598× | 78.8% | 71.7% |  |
| S435 | parity-functions / json_filtered_key / prepare | 5.3679× / 5.6074× | 78.6% | 71.5% |  |
| S192 | queries / join / prepare | 4.6379× / 4.6902× | 74.4% | 65.9% | P |
| S276 | builtins / jsonb_each / prepare | 3.9982× / 4.0487× | 70.4% | 60.5% |  |
| S278 | builtins / jsonb_tree / prepare | 3.9428× / 3.9994× | 70.0% | 60.0% |  |
| S427 | parity-functions / percentiles_unsorted / prepare | 3.7485× / 3.8101× | 68.5% | 58.0% |  |
| S425 | parity-functions / aggregate_covering_control / prepare | 3.6183× / 3.6447× | 67.1% | 56.1% |  |
| S413 | parity-functions / median_unsorted / prepare | 3.3877× / 3.5105× | 65.8% | 54.4% |  |
| S421 | parity-functions / median_expression / prepare | 3.2890× / 3.4615× | 65.3% | 53.8% |  |
| S194 | queries / left_join / prepare | 3.4001× / 3.4344× | 65.1% | 53.4% |  |
| S282 | builtins / pragma_indexes / prepare | 3.2475× / 3.3484× | 64.2% | 52.2% |  |
| S417 | parity-functions / median_covering_filtered / prepare | 3.0341× / 3.2455× | 63.0% | 50.7% |  |
| S419 | parity-functions / median_distinct / prepare | 2.8935× / 3.0903× | 61.2% | 48.2% |  |
| S423 | parity-functions / median_index_range / prepare | 2.9202× / 3.0544× | 60.7% | 47.6% |  |
| S208 | queries / correlated_subquery / prepare | 2.9921× / 3.0270× | 60.4% | 47.1% |  |
| S212 | queries / union_all / prepare | 2.9361× / 2.9894× | 59.9% | 46.5% |  |
| S218 | queries / recursive_cte / prepare | 2.9072× / 2.9611× | 59.5% | 46.0% |  |
| S415 | parity-functions / median_table_scan / prepare | 2.7671× / 2.9513× | 59.3% | 45.8% |  |
| S210 | queries / derived_table / prepare | 2.8856× / 2.8624× | 58.4% | 44.6% |  |
| S264 | builtins / json_pretty / prepare | 2.8338× / 2.8744× | 58.3% | 44.3% |  |
| S429 | parity-functions / percentiles_grouped / prepare | 2.6531× / 2.8662× | 58.1% | 44.2% |  |
| S196 | queries / full_join / prepare | 2.8002× / 2.7241× | 57.1% | 42.9% |  |
| S188 | queries / aggregate / prepare | 2.6566× / 2.6502× | 54.8% | 39.8% | P |
| S214 | queries / intersect / prepare | 2.5261× / 2.5957× | 53.8% | 38.4% |  |
| S216 | queries / cte_materialized / prepare | 2.5144× / 2.5163× | 52.3% | 36.4% |  |
| S266 | builtins / json_aggregate / prepare | 2.4855× / 2.4736× | 51.7% | 35.6% |  |
| S230 | builtins / unicode / prepare | 2.4163× / 2.4659× | 51.3% | 35.1% |  |
| S268 | builtins / jsonb_aggregate / prepare | 2.4375× / 2.4649× | 51.3% | 35.1% |  |
| S280 | builtins / pragma_tables / prepare | 2.3359× / 2.3811× | 49.6% | 32.8% |  |
| S204 | queries / partial_index / prepare | 2.3317× / 2.3300× | 48.5% | 31.4% |  |
| S411 | parity-functions / math_transcendental / prepare | 2.3293× / 2.1927× | 48.5% | 31.3% |  |
| S226 | builtins / core_numeric / prepare | 2.3137× / 2.2321× | 48.1% | 30.8% |  |
| S409 | parity-functions / math_numeric / prepare | 2.2160× / 2.2403× | 46.4% | 28.6% |  |
| S224 | builtins / core_text / prepare | 2.1503× / 2.2173× | 45.9% | 27.8% |  |
| S202 | queries / expression_index / prepare | 2.1282× / 2.1980× | 45.4% | 27.2% |  |
| S252 | builtins / json_validate / prepare | 2.1518× / 2.1228× | 44.2% | 25.6% |  |
| S200 | queries / covering_range / prepare | 2.1087× / 2.0512× | 43.1% | 24.1% |  |
| S260 | builtins / json_patch / prepare | 2.1063× / 2.0364× | 43.0% | 24.0% |  |
| S256 | builtins / json_mutate / prepare | 2.0828× / 2.0958× | 42.7% | 23.7% |  |
| S258 | builtins / jsonb_mutate / prepare | 2.0925× / 2.0706× | 42.7% | 23.5% |  |
| S262 | builtins / json_insert_array / prepare | 2.0145× / 2.0356× | 41.0% | 21.4% |  |
| S232 | builtins / format_integer / prepare | 2.0252× / 2.0284× | 40.8% | 21.1% |  |
| S206 | queries / or_in / prepare | 1.9804× / 1.9635× | 39.4% | 19.2% |  |
| S198 | queries / distinct_collation / prepare | 1.9207× / 1.9740× | 39.2% | 18.9% |  |
| S244 | builtins / jsonb_extract / prepare | 1.9688× / 1.9462× | 39.0% | 18.7% |  |
| S228 | builtins / concat / prepare | 1.8892× / 1.9664× | 39.0% | 18.6% |  |
| S250 | builtins / jsonb_construct / prepare | 1.8696× / 1.9549× | 38.6% | 18.2% |  |
| S242 | builtins / json_text_extract / prepare | 1.9055× / 1.9543× | 38.6% | 18.1% |  |
| S248 | builtins / json_construct / prepare | 1.8905× / 1.8808× | 36.5% | 15.4% |  |
| S190 | queries / sort_top100 / prepare | 1.8867× / 1.8548× | 36.4% | 15.2% | P |
| S254 | builtins / json5 / prepare | 1.8491× / 1.8780× | 36.1% | 14.8% |  |
| S234 | builtins / format_real / prepare | 1.8416× / 1.8578× | 35.4% | 13.9% |  |
| S240 | builtins / date_diff / prepare | 1.8546× / 1.8303× | 35.3% | 13.7% |  |
| S236 | builtins / date_parse / prepare | 1.7613× / 1.8160× | 33.9% | 11.9% |  |
| S246 | builtins / json_operators / prepare | 1.7120× / 1.7588× | 31.8% | 9.0% |  |
| S238 | builtins / date_format / prepare | 1.7174× / 1.7417× | 31.1% | 8.1% |  |
| S186 | queries / scan / prepare | 1.7272× / 1.7387× | 31.0% | 8.0% | P |
| S433 | parity-functions / percentiles_sliding_128 / prepare | 1.6646× / 1.6943× | 29.2% | 5.6% |  |
| S149 | m5-prepare / first_statement_quoted_semicolon_tail / autocommit / string | 1.6693× / 1.6924× | 29.1% | 5.5% |  |
| S147 | m5-prepare / first_statement_quoted_semicolon_tail / held_read / string | 1.6818× / 1.6843× | 28.8% | 5.0% |  |
| S118 | m5-prepare / table_point_query / autocommit / preencoded_utf8 | 1.6427× / 1.6159× | 27.0% | 2.6% |  |
| S115 | m5-prepare / table_point_query / held_read / string | 1.6363× / 1.5807× | 26.7% | 2.2% |  |
| S117 | m5-prepare / table_point_query / autocommit / string | 1.6281× / 1.5932× | 26.3% | 1.7% |  |
| S116 | m5-prepare / table_point_query / held_read / preencoded_utf8 | 1.6263× / 1.6019× | 26.2% | 1.6% |  |
| S270 | builtins / json_window / prepare | 1.4561× / 1.5910× | 24.6% | 0.0% | P |
| S431 | parity-functions / median_sliding_32 / prepare | 1.4817× / 1.5469× | 22.4% | 0.0% | P |
| S145 | m5-prepare / first_statement_long_tail_read_sql / autocommit / string / full SQL materialized | 1.4565× / 1.3909× | 17.6% | 0.0% | P |
| S139 | m5-prepare / first_statement_late_unicode_tail / held_read / string | 1.4517× / 1.4069× | 17.3% | 0.0% | P |
| S141 | m5-prepare / first_statement_late_unicode_tail / autocommit / string | 1.4495× / 1.4091× | 17.2% | 0.0% | P |
| S222 | queries / window_frame / prepare | 1.4408× / 1.4251× | 16.7% | 0.0% | P |
| S137 | m5-prepare / first_statement_long_tail / autocommit / string | 1.4247× / 1.4402× | 16.7% | 0.0% | P |
| S143 | m5-prepare / first_statement_long_tail_read_sql / held_read / string / full SQL materialized | 1.4324× / 1.4095× | 16.2% | 0.0% | P |
| S135 | m5-prepare / first_statement_long_tail / held_read / string | 1.4302× / 1.4064× | 16.1% | 0.0% | P |
| S132 | m5-prepare / table_query_24_indexes / held_read / preencoded_utf8 | 1.3993× / 1.3136× | 14.2% | 0.0% | P |
| S120 | m5-prepare / wide_projection_16 / held_read / preencoded_utf8 | 1.3868× / 1.3713× | 13.5% | 0.0% | P |
| S131 | m5-prepare / table_query_24_indexes / held_read / string | 1.2996× / 1.3861× | 13.4% | 0.0% | P |
| S133 | m5-prepare / table_query_24_indexes / autocommit / string | 1.2495× / 1.3642× | 12.0% | 0.0% | P |
| S148 | m5-prepare / first_statement_quoted_semicolon_tail / held_read / preencoded_utf8 | 1.3617× / 1.3565× | 11.9% | 0.0% | P |
| S119 | m5-prepare / wide_projection_16 / held_read / string | 1.3585× / 1.3388× | 11.7% | 0.0% | P |
| S121 | m5-prepare / wide_projection_16 / autocommit / string | 1.3141× / 1.3582× | 11.6% | 0.0% | P |
| S150 | m5-prepare / first_statement_quoted_semicolon_tail / autocommit / preencoded_utf8 | 1.3565× / 1.3527× | 11.5% | 0.0% | P |
| S122 | m5-prepare / wide_projection_16 / autocommit / preencoded_utf8 | 1.3308× / 1.3468× | 10.9% | 0.0% | P |
| S134 | m5-prepare / table_query_24_indexes / autocommit / preencoded_utf8 | 1.2793× / 1.3454× | 10.8% | 0.0% | P |
| S124 | m5-prepare / named_projection_16 / held_read / preencoded_utf8 | 1.2666× / 1.3323× | 9.9% | 0.0% | P |
| S123 | m5-prepare / named_projection_16 / held_read / string | 1.2450× / 1.3278× | 9.6% | 0.0% | P |
| S220 | queries / window_rank / prepare | 1.3134× / 1.2740× | 8.6% | 0.0% | P |
| S126 | m5-prepare / named_projection_16 / autocommit / preencoded_utf8 | 1.2923× / 1.3111× | 8.5% | 0.0% | P |
| S125 | m5-prepare / named_projection_16 / autocommit / string | 1.2529× / 1.2869× | 6.8% | 0.0% | P |
| S146 | m5-prepare / first_statement_long_tail_read_sql / autocommit / preencoded_utf8 / full SQL materialized | 1.2413× / 1.1807× | 3.3% | 0.0% | P |
| S144 | m5-prepare / first_statement_long_tail_read_sql / held_read / preencoded_utf8 / full SQL materialized | 1.2177× / 1.2135× | 1.5% | 0.0% | P |
| S138 | m5-prepare / first_statement_long_tail / autocommit / preencoded_utf8 | 1.2104× / 1.1700× | 0.9% | 0.0% | P |
| S140 | m5-prepare / first_statement_late_unicode_tail / held_read / preencoded_utf8 | 1.2045× / 1.1731× | 0.4% | 0.0% | P |
| S109 | m5-prepare / aliased_expression / autocommit / string | 1.2009× / 1.1255× | 0.1% | 0.0% | P |
| S142 | m5-prepare / first_statement_late_unicode_tail / autocommit / preencoded_utf8 | 1.1862× / 1.1624× | 0.0% | 0.0% | P |
| S110 | m5-prepare / aliased_expression / autocommit / preencoded_utf8 | 1.1631× / 1.1842× | 0.0% | 0.0% | P |
| S136 | m5-prepare / first_statement_long_tail / held_read / preencoded_utf8 | 1.1708× / 1.1422× | 0.0% | 0.0% | P |
| S108 | m5-prepare / aliased_expression / held_read / preencoded_utf8 | 1.1552× / 1.1688× | 0.0% | 0.0% | P |
| S113 | m5-prepare / unaliased_expression / autocommit / string | 1.1442× / 1.0691× | 0.0% | 0.0% | P |
| S107 | m5-prepare / aliased_expression / held_read / string | 1.1359× / 1.1300× | 0.0% | 0.0% | P |
| S114 | m5-prepare / unaliased_expression / autocommit / preencoded_utf8 | 1.1337× / 1.0822× | 0.0% | 0.0% | P |
| S112 | m5-prepare / unaliased_expression / held_read / preencoded_utf8 | 1.1177× / 1.1105× | 0.0% | 0.0% | P |
| S111 | m5-prepare / unaliased_expression / held_read / string | 1.0754× / 1.0667× | 0.0% | 0.0% | P |
| S128 | m5-prepare / named_projection_64 / held_read / preencoded_utf8 | 0.6127× / 0.5800× | 0.0% | 0.0% | P |
| S129 | m5-prepare / named_projection_64 / autocommit / string | 0.6050× / 0.5849× | 0.0% | 0.0% | P |
| S127 | m5-prepare / named_projection_64 / held_read / string | 0.6004× / 0.5774× | 0.0% | 0.0% | P |
| S130 | m5-prepare / named_projection_64 / autocommit / preencoded_utf8 | 0.5992× / 0.5902× | 0.0% | 0.0% | P |
| | **Query and aggregate execution — M21.4** | | | | |
| S213 | queries / union_all / execute | 2.8213× / 2.8367× | 57.7% | 43.6% |  |
| S195 | queries / left_join / execute | 2.3441× / 2.3730× | 49.4% | 32.6% |  |
| S193 | queries / join / execute | 2.3594× / 2.3326× | 49.1% | 32.2% | P |
| S418 | parity-functions / median_covering_filtered / execute | 2.2853× / 2.3499× | 48.9% | 31.9% |  |
| S211 | queries / derived_table / execute | 2.2170× / 2.2372× | 46.4% | 28.5% |  |
| S207 | queries / or_in / execute | 2.0155× / 2.0531× | 41.6% | 22.1% |  |
| S422 | parity-functions / median_expression / execute | 1.9853× / 2.0244× | 40.7% | 21.0% |  |
| S191 | queries / sort_top100 / execute | 1.9769× / 2.0085× | 40.3% | 20.3% | P |
| S209 | queries / correlated_subquery / execute | 1.9834× / 2.0014× | 40.0% | 20.1% |  |
| S424 | parity-functions / median_index_range / execute | 1.8982× / 1.9285× | 37.8% | 17.0% |  |
| S205 | queries / partial_index / execute | 1.9163× / 1.9085× | 37.4% | 16.5% |  |
| S201 | queries / covering_range / execute | 1.7963× / 1.8457× | 35.0% | 13.3% |  |
| S203 | queries / expression_index / execute | 1.8404× / 1.8390× | 34.8% | 13.1% |  |
| S217 | queries / cte_materialized / execute | 1.5319× / 1.7071× | 29.7% | 6.3% |  |
| S189 | queries / aggregate / execute | 1.5105× / 1.6064× | 25.3% | 0.4% | P |
| S221 | queries / window_rank / execute | 1.4643× / 1.5141× | 20.7% | 0.0% | P |
| S416 | parity-functions / median_table_scan / execute | 1.4948× / 1.5115× | 20.6% | 0.0% | P |
| S197 | queries / full_join / execute | 1.4910× / 1.4858× | 19.5% | 0.0% | P |
| S219 | queries / recursive_cte / execute | 1.3632× / 1.3233× | 12.0% | 0.0% | P |
| S426 | parity-functions / aggregate_covering_control / execute | 1.1564× / 1.1850× | 0.0% | 0.0% | P |
| S414 | parity-functions / median_unsorted / execute | 1.1296× / 1.1223× | 0.0% | 0.0% | P |
| S420 | parity-functions / median_distinct / execute | 1.0872× / 1.0924× | 0.0% | 0.0% | P |
| S223 | queries / window_frame / execute | 1.0419× / 1.0462× | 0.0% | 0.0% | P |
| S199 | queries / distinct_collation / execute | 0.9763× / 0.9902× | 0.0% | 0.0% | P |
| S430 | parity-functions / percentiles_grouped / execute | 0.8147× / 0.8320× | 0.0% | 0.0% | P |
| S187 | queries / scan / execute | 0.7602× / 0.7911× | 0.0% | 0.0% | P |
| S434 | parity-functions / percentiles_sliding_128 / execute | 0.7278× / 0.7243× | 0.0% | 0.0% | P |
| S428 | parity-functions / percentiles_unsorted / execute | 0.6993× / 0.6848× | 0.0% | 0.0% | P |
| S432 | parity-functions / median_sliding_32 / execute | 0.6695× / 0.6636× | 0.0% | 0.0% | P |
| S215 | queries / intersect / execute | 0.4834× / 0.4762× | 0.0% | 0.0% | P |
| | **JSON and scalar execution — M21.5** | | | | |
| S436 | parity-functions / json_filtered_key / execute | 2.7752× / 2.6625× | 56.8% | 42.3% |  |
| S273 | builtins / json_each / execute | 2.4510× / 2.4377× | 51.0% | 34.7% |  |
| S277 | builtins / jsonb_each / execute | 2.3714× / 2.2051× | 49.4% | 32.5% |  |
| S261 | builtins / json_patch / execute | 2.0820× / 1.8951× | 42.4% | 23.2% |  |
| S265 | builtins / json_pretty / execute | 2.0234× / 1.9775× | 40.7% | 20.9% |  |
| S235 | builtins / format_real / execute | 1.9473× / 1.9974× | 39.9% | 19.9% |  |
| S257 | builtins / json_mutate / execute | 1.9790× / 1.8943× | 39.4% | 19.1% |  |
| S247 | builtins / json_operators / execute | 1.9290× / 1.7545× | 37.8% | 17.1% |  |
| S263 | builtins / json_insert_array / execute | 1.9169× / 1.7863× | 37.4% | 16.5% |  |
| S243 | builtins / json_text_extract / execute | 1.8931× / 1.7289× | 36.6% | 15.5% |  |
| S259 | builtins / jsonb_mutate / execute | 1.8106× / 1.8478× | 35.1% | 13.4% |  |
| S279 | builtins / jsonb_tree / execute | 1.8070× / 1.8136× | 33.8% | 11.8% |  |
| S253 | builtins / json_validate / execute | 1.7504× / 1.6026× | 31.4% | 8.6% |  |
| S249 | builtins / json_construct / execute | 1.6937× / 1.7117× | 29.9% | 6.5% |  |
| S275 | builtins / json_tree / execute | 1.6093× / 1.4635× | 25.4% | 0.6% |  |
| S269 | builtins / jsonb_aggregate / execute | 1.5681× / 1.5609× | 23.5% | 0.0% | P |
| S245 | builtins / jsonb_extract / execute | 1.5676× / 1.5211× | 23.5% | 0.0% | P |
| S233 | builtins / format_integer / execute | 1.5434× / 1.5614× | 23.1% | 0.0% | P |
| S237 | builtins / date_parse / execute | 1.5559× / 1.5598× | 23.1% | 0.0% | P |
| S231 | builtins / unicode / execute | 1.4228× / 1.5335× | 21.7% | 0.0% | P |
| S267 | builtins / json_aggregate / execute | 1.5105× / 1.4769× | 20.6% | 0.0% | P |
| S283 | builtins / pragma_indexes / execute | 1.4488× / 1.4919× | 19.6% | 0.0% | P |
| S281 | builtins / pragma_tables / execute | 1.3871× / 1.4032× | 14.5% | 0.0% | P |
| S412 | parity-functions / math_transcendental / execute | 1.3354× / 1.3548× | 11.4% | 0.0% | P |
| S271 | builtins / json_window / execute | 1.2775× / 1.2914× | 7.1% | 0.0% | P |
| S241 | builtins / date_diff / execute | 1.2596× / 1.2054× | 4.7% | 0.0% | P |
| S255 | builtins / json5 / execute | 1.2503× / 1.1534× | 4.0% | 0.0% | P |
| S251 | builtins / jsonb_construct / execute | 1.2388× / 1.2469× | 3.8% | 0.0% | P |
| S410 | parity-functions / math_numeric / execute | 1.1052× / 1.1702× | 0.0% | 0.0% | P |
| S239 | builtins / date_format / execute | 1.1072× / 1.1130× | 0.0% | 0.0% | P |
| S229 | builtins / concat / execute | 1.0787× / 1.0599× | 0.0% | 0.0% | P |
| S225 | builtins / core_text / execute | 1.0479× / 1.0584× | 0.0% | 0.0% | P |
| S227 | builtins / core_numeric / execute | 1.0106× / 0.7571× | 0.0% | 0.0% | P |
| | **FTS reads — M21.6** | | | | |
| S316 | extensions / fts4 / rowid-point / memory / one batch transaction | 3.9137× / 3.7595× | 69.3% | 59.1% |  |
| S354 | fts-lookup / common-cold | 3.4026× / 3.5374× | 66.1% | 54.8% |  |
| S358 | fts-lookup / common-large-cold | 3.5108× / 3.5123× | 65.8% | 54.4% |  |
| S310 | extensions / fts4 / prefix / memory / one batch transaction | 3.3870× / 3.3618× | 64.6% | 52.8% |  |
| S363 | fts-lookup / prefix-indexed | 3.1748× / 3.2983× | 63.6% | 51.5% |  |
| S330 | extensions / fts5 / rowid-point / memory / one batch transaction | 3.2015× / 3.0558× | 62.5% | 50.0% |  |
| S362 | fts-lookup / prefix-cold | 3.0218× / 3.0435× | 60.6% | 47.4% |  |
| S373 | fts-lookup / common-limit-offset | 2.8477× / 2.8979× | 58.6% | 44.8% |  |
| S326 | extensions / fts5 / prefix-indexed / memory / one batch transaction | 2.8413× / 2.7936× | 57.8% | 43.7% |  |
| S324 | extensions / fts5 / prefix / memory / one batch transaction | 2.8004× / 2.8073× | 57.3% | 43.0% |  |
| S350 | fts-lookup / rare-cold | 2.4500× / 2.7563× | 56.5% | 42.0% |  |
| S367 | fts-lookup / contentless-deleted | 2.6158× / 2.5368× | 54.1% | 38.8% |  |
| S349 | fts-lookup / rare-small | 2.3462× / 2.6000× | 53.8% | 38.5% |  |
| S322 | extensions / fts5 / term / memory / one batch transaction | 2.5190× / 2.4891× | 52.4% | 36.5% | P |
| S351 | fts-lookup / absent-cold | 2.5176× / 2.3444× | 52.3% | 36.4% |  |
| S371 | fts-lookup / common-limit-deleted | 2.3731× / 2.5154× | 52.3% | 36.4% |  |
| S317 | extensions / fts4 / snippet / memory / one batch transaction | 2.5036× / 2.4692× | 52.1% | 36.1% |  |
| S379 | fts-lookup / common-desc-deleted | 2.4455× / 2.4939× | 51.9% | 35.8% |  |
| S359 | fts-lookup / common-large-warm | 2.4806× / 2.4930× | 51.9% | 35.8% |  |
| S365 | fts-lookup / detail-none | 2.1647× / 2.4500× | 51.0% | 34.7% |  |
| S381 | fts-lookup / common-desc-scan | 2.3527× / 2.4444× | 50.9% | 34.5% |  |
| S355 | fts-lookup / common-warm | 2.3788× / 2.4356× | 50.7% | 34.3% |  |
| S323 | extensions / fts5 / phrase / memory / one batch transaction | 2.3571× / 2.3932× | 49.9% | 33.1% |  |
| S385 | fts-lookup / common-desc-multilevel | 2.3448× / 2.3781× | 49.5% | 32.7% |  |
| S361 | fts-lookup / boolean-cold | 2.2640× / 2.1759× | 47.0% | 29.3% |  |
| S366 | fts-lookup / detail-column | 2.2125× / 2.1706× | 45.8% | 27.7% |  |
| S387 | fts-lookup / common-desc-no-index | 1.9585× / 2.2113× | 45.7% | 27.6% |  |
| S378 | fts-lookup / common-desc-column | 2.1839× / 2.0824× | 45.1% | 26.7% |  |
| S370 | fts-lookup / common-limit-column | 2.1409× / 2.1782× | 44.9% | 26.5% |  |
| S360 | fts-lookup / common-limit | 2.0833× / 2.1667× | 44.6% | 26.2% |  |
| S356 | fts-lookup / phrase-cold | 1.9429× / 2.1634× | 44.5% | 26.0% |  |
| S375 | fts-lookup / common-limit-desc | 2.1428× / 2.1424× | 44.0% | 25.3% |  |
| S374 | fts-lookup / common-limit-rowid | 1.9193× / 2.0625× | 41.8% | 22.4% |  |
| S308 | extensions / fts4 / term / memory / one batch transaction | 1.9813× / 1.9443× | 39.4% | 19.2% | P |
| S312 | extensions / fts4 / prefix-indexed / memory / one batch transaction | 1.9555× / 1.9365× | 38.6% | 18.2% |  |
| S364 | fts-lookup / rank-cold | 1.8619× / 1.7768× | 35.5% | 14.1% |  |
| S353 | fts-lookup / rotating-terms | 1.8318× / 1.8414× | 34.8% | 13.1% |  |
| S369 | fts-lookup / common-limit-none | 1.7827× / 1.8324× | 34.5% | 12.7% |  |
| S377 | fts-lookup / common-desc-none | 1.7977× / 1.6913× | 33.2% | 11.0% |  |
| S384 | fts-lookup / common-rowid-multilevel | 1.7683× / 1.7894× | 32.9% | 10.6% |  |
| S332 | extensions / fts5 / snippet / memory / one batch transaction | 1.7591× / 1.7288× | 31.8% | 9.0% |  |
| S383 | fts-lookup / common-rowid-segments | 1.7226× / 1.5288× | 30.3% | 7.1% |  |
| S372 | fts-lookup / common-limit-segments | 1.6000× / 1.6978× | 29.3% | 5.8% |  |
| S380 | fts-lookup / common-desc-segments | 1.5982× / 1.6509× | 27.3% | 3.1% |  |
| S331 | extensions / fts5 / rank-top10 / memory / one batch transaction | 1.6388× / 1.6314× | 26.8% | 2.4% |  |
| S397 | fts-lookup / cached-desc-scan | 1.6072× / 1.6269× | 26.2% | 1.7% |  |
| S382 | fts-lookup / common-desc-rowid | 1.4056× / 1.5718× | 23.7% | 0.0% | P |
| S309 | extensions / fts4 / phrase / memory / one batch transaction | 1.5046× / 1.4690× | 20.2% | 0.0% | P |
| S386 | fts-lookup / common-rowid-no-index | 0.7207× / 0.6995× | 0.0% | 0.0% | P |
| S395 | fts-lookup / cached-column-detail | 0.5670× / 0.5428× | 0.0% | 0.0% | P |
| S392 | fts-lookup / cached-column | 0.5635× / 0.5567× | 0.0% | 0.0% | P |
| S396 | fts-lookup / cached-deleted | 0.5582× / 0.5510× | 0.0% | 0.0% | P |
| S389 | fts-lookup / cached-asc | 0.5526× / 0.5276× | 0.0% | 0.0% | P |
| S390 | fts-lookup / cached-rowid | 0.4470× / 0.4398× | 0.0% | 0.0% | P |
| S388 | fts-lookup / cached-desc | 0.3685× / 0.3641× | 0.0% | 0.0% | P |
| S376 | fts-lookup / common-desc-warm | 0.3166× / 0.3223× | 0.0% | 0.0% | P |
| S394 | fts-lookup / cached-none | 0.3029× / 0.3029× | 0.0% | 0.0% | P |
| S393 | fts-lookup / cached-prefix | 0.2985× / 0.2973× | 0.0% | 0.0% | P |
| S352 | fts-lookup / rare-warm | 0.2787× / 0.2743× | 0.0% | 0.0% | P |
| S368 | fts-lookup / common-limit-warm | 0.1600× / 0.1565× | 0.0% | 0.0% | P |
| S391 | fts-lookup / cached-desc-rowid | 0.1589× / 0.1577× | 0.0% | 0.0% | P |
| S357 | fts-lookup / phrase-warm | 0.1545× / 0.1554× | 0.0% | 0.0% | P |
| | **RTREE — M21.9** | | | | |
| S303 | extensions / rtree / delete / memory / one batch transaction | 2.1235× / 2.0891× | 43.5% | 24.7% |  |
| S299 | extensions / rtree / point / memory / one batch transaction | 1.9580× / 1.9010× | 38.7% | 18.3% | P |
| S302 | extensions / rtree / insert / memory / one batch transaction | 1.7807× / 1.7662× | 32.6% | 10.1% |  |
| S298 | extensions / rtree / range / memory / one batch transaction | 1.7628× / 1.6968× | 31.9% | 9.2% | P |
| S301 | extensions / rtree / update-changing / memory / one batch transaction | 1.7051× / 1.6677× | 29.6% | 6.2% | P |
| S306 | extensions / rtree / wal-update-batch / WAL/FULL / one batch transaction | 1.6250× / 1.6976× | 29.3% | 5.7% |  |
| S304 | extensions / rtree / wal-update-batch / WAL/NORMAL / one batch transaction | 1.6694× / 1.6497× | 28.1% | 4.2% |  |
| S305 | extensions / rtree / wal-update-commits / WAL/NORMAL / one commit per operation | 1.1121× / 1.1147× | 0.0% | 0.0% | P |
| S307 | extensions / rtree / wal-update-commits / WAL/FULL / one commit per operation | 1.0331× / 1.1101× | 0.0% | 0.0% | P |
| S300 | extensions / rtree / update / memory / one batch transaction | 0.7108× / 0.6885× | 0.0% | 0.0% | P |
| | **Managed callbacks and API — M21.9** | | | | |
| S295 | api / scalar_callback_scan | 2.2825× / 2.2643× | 47.4% | 29.9% |  |
| S287 | api / custom_collation_sort | 2.1031× / 2.0217× | 42.9% | 23.9% |  |
| S285 | api / aggregate_callback | 1.9763× / 2.0673× | 42.0% | 22.6% |  |
| S294 | api / custom_collation_distinct | 1.8088× / 1.7687× | 33.7% | 11.5% |  |
| S284 | api / scalar_callback | 1.6378× / 1.7015× | 29.5% | 6.0% |  |
| S293 | api / format_helper | 1.4956× / 1.6993× | 29.4% | 5.8% |  |
| S297 | api / custom_collation_partitions | 1.5906× / 1.5301× | 24.6% | 0.0% | P |
| S292 | api / client_data | 1.3614× / 1.3287× | 11.9% | 0.0% | P |
| S286 | api / window_callback | 1.2504× / 1.2050× | 4.0% | 0.0% | P |
| S290 | api / trace_scan | 1.1917× / 1.2319× | 2.6% | 0.0% | P |
| S296 | api / multiple_window_callbacks | 1.1737× / 1.0985× | 0.0% | 0.0% | P |
| S291 | api / progress_scan | 1.0325× / 1.0759× | 0.0% | 0.0% | P |
| S288 | api / bind_and_columns | 1.0304× / 0.9947× | 0.0% | 0.0% | P |
| S289 | api / column_metadata | 0.2869× / 0.2970× | 0.0% | 0.0% | P |
| | **Transfer and maintenance — M21.10** | | | | |
| S438 | parity-maintenance / backup_1024_to_4096 | 2.0788× / 1.9736× | 42.3% | 23.0% |  |
| S439 | parity-maintenance / backup_4096_to_512 | 2.0300× / 2.0063× | 40.9% | 21.2% |  |
| S441 | parity-maintenance / vacuum_into_1024 | 1.8746× / 1.9189× | 37.5% | 16.6% |  |
| S440 | parity-maintenance / vacuum_into_4096 | 1.8460× / 1.5912× | 35.0% | 13.3% |  |
| S443 | parity-maintenance / generated_transfer_resident | 1.4137× / 1.4195× | 15.5% | 0.0% | P |
| S444 | parity-maintenance / generated_transfer_narrow | 1.3102× / 1.3128× | 8.6% | 0.0% | P |
| S445 | parity-maintenance / generated_transfer_no_index | 1.2679× / 1.2988× | 7.6% | 0.0% | P |
| S448 | parity-maintenance / generated_transfer_small_pages | 1.2055× / 1.2847× | 6.6% | 0.0% | P |
| S447 | parity-maintenance / generated_transfer_nonempty | 1.2822× / 1.0812× | 6.4% | 0.0% | P |
| S442 | parity-maintenance / generated_stored_transfer | 1.1712× / 1.2443× | 3.6% | 0.0% | P |
| S437 | parity-maintenance / backup_same_4096 | 1.2348× / 1.1919× | 2.8% | 0.0% | P |
| S446 | parity-maintenance / generated_transfer_overflow | 1.1497× / 1.1201× | 0.0% | 0.0% | P |
| | **FTS writes and merge — M21.7/M21.8** | | | | |
| S328 | extensions / fts5 / insert / memory / one batch transaction | 6.9297× / 6.9852× | 82.8% | 77.1% |  |
| S338 | fts-maintenance / update-batch / memory | 6.9585× / 6.9573× | 82.8% | 77.0% |  |
| S329 | extensions / fts5 / delete / memory / one batch transaction | 6.3355× / 6.1667× | 81.1% | 74.7% |  |
| S345 | fts-maintenance / wal-update-batch / WAL/NORMAL | 4.3983× / 4.3624× | 72.7% | 63.6% |  |
| S347 | fts-maintenance / wal-update-batch / WAL/FULL | 4.1549× / 4.1100× | 71.1% | 61.5% |  |
| S314 | extensions / fts4 / insert / memory / one batch transaction | 4.1271× / 4.0654× | 70.9% | 61.2% |  |
| S315 | extensions / fts4 / delete / memory / one batch transaction | 4.1160× / 3.9376× | 70.8% | 61.1% |  |
| S408 | fts-merge / crisis-inserts / WAL/NORMAL | 3.8088× / 3.7336× | 68.5% | 58.0% |  |
| S406 | fts-merge / default-inserts-normal / WAL/NORMAL | 3.5831× / 3.6065× | 66.7% | 55.6% |  |
| S342 | fts-maintenance / delete-threshold / memory | 2.9165× / 3.0216× | 60.3% | 47.0% |  |
| S407 | fts-merge / default-inserts-full / WAL/FULL | 2.5957× / 2.5958× | 53.8% | 38.4% |  |
| S337 | fts-maintenance / delete-batch / memory | 2.3652× / 2.4469× | 51.0% | 34.6% |  |
| S340 | fts-maintenance / update-commits / memory | 2.1808× / 2.2170× | 45.9% | 27.8% |  |
| S344 | fts-maintenance / detail-column / memory | 2.2034× / 2.1614× | 45.5% | 27.4% |  |
| S343 | fts-maintenance / detail-none / memory | 2.1923× / 2.1741× | 45.3% | 27.0% |  |
| S400 | fts-merge / complete-16 / WAL/NORMAL | 2.0646× / 2.0801× | 42.3% | 23.1% |  |
| S401 | fts-merge / optimize / WAL/NORMAL | 2.0798× / 2.0585× | 42.3% | 23.1% |  |
| S339 | fts-maintenance / insert-commits / memory | 1.9881× / 2.0415× | 41.2% | 21.6% |  |
| S341 | fts-maintenance / delete-commits / memory | 1.9702× / 2.0172× | 40.5% | 20.7% |  |
| S319 | extensions / fts4 / wal-update-commits / WAL/NORMAL / one commit per operation | 2.0009× / 1.9106× | 40.0% | 20.0% |  |
| S402 | fts-merge / step-none / WAL/NORMAL | 1.5368× / 1.7209× | 30.3% | 7.0% |  |
| S404 | fts-merge / step-tombstones / WAL/NORMAL | 1.6449× / 1.6914× | 29.1% | 5.4% |  |
| S321 | extensions / fts4 / wal-update-commits / WAL/FULL / one commit per operation | 1.6020× / 1.6429× | 27.0% | 2.6% |  |
| S346 | fts-maintenance / wal-update-commits / WAL/NORMAL | 1.5542× / 1.5523× | 22.8% | 0.0% | P |
| S336 | extensions / fts5 / wal-update-commits / WAL/FULL / one commit per operation | 1.3798× / 1.4281× | 16.0% | 0.0% | P |
| S398 | fts-merge / step-1 / WAL/NORMAL | 1.3309× / 1.4137× | 15.1% | 0.0% | P |
| S334 | extensions / fts5 / wal-update-commits / WAL/NORMAL / one commit per operation | 1.3610× / 1.4107× | 14.9% | 0.0% | P |
| S348 | fts-maintenance / wal-update-commits / WAL/FULL | 1.2396× / 1.3981× | 14.2% | 0.0% | P |
| S399 | fts-merge / step-16 / WAL/NORMAL | 1.1888× / 1.3324× | 9.9% | 0.0% | P |
| S405 | fts-merge / resume-native / WAL/NORMAL | 1.2814× / 1.2364× | 6.4% | 0.0% | P |
| S403 | fts-merge / step-column / WAL/NORMAL | 1.2725× / 1.1302× | 5.7% | 0.0% | P |
| S325 | extensions / fts5 / update / memory / one batch transaction | 1.2566× / 1.2333× | 4.5% | 0.0% | P |
| S311 | extensions / fts4 / update / memory / one batch transaction | 1.2428× / 1.2208× | 3.4% | 0.0% | P |
| S327 | extensions / fts5 / update-changing / memory / one batch transaction | 1.1772× / 1.1877× | 0.0% | 0.0% | P |
| S335 | extensions / fts5 / wal-update-batch / WAL/FULL / one batch transaction | 1.1543× / 1.1306× | 0.0% | 0.0% | P |
| S333 | extensions / fts5 / wal-update-batch / WAL/NORMAL / one batch transaction | 1.1335× / 1.1269× | 0.0% | 0.0% | P |
| S313 | extensions / fts4 / update-changing / memory / one batch transaction | 1.0505× / 1.0348× | 0.0% | 0.0% | P |
| S320 | extensions / fts4 / wal-update-batch / WAL/FULL / one batch transaction | 1.0200× / 1.0166× | 0.0% | 0.0% | P |
| S318 | extensions / fts4 / wal-update-batch / WAL/NORMAL / one batch transaction | 1.0106× / 1.0160× | 0.0% | 0.0% | P |
| | **Storage controls — M21.10** | | | | |
| S075 | m2-vfs / shared_owner_churn | 57.0206× / 57.2648× | 97.9% | 97.2% |  |
| S077 | m2-vfs / database_already_held_shared_lock | 1.9961× / 2.0075× | 40.2% | 20.3% |  |
| S074 | m2-vfs / already_held_shared_lock | 2.0035× / 1.9968× | 40.1% | 20.1% |  |
| S086 | m3-pager / hot_16_pages / native-default | 1.9027× / 1.9530× | 38.6% | 18.1% |  |
| S084 | m3-pager-basic / resident_page_pin_read_unpin | 1.4698× / 1.8680× | 35.8% | 14.3% |  |
| S078 | m2-vfs / database_shared_owner_churn | 1.7333× / 1.7243× | 30.8% | 7.7% |  |
| S102 | m4-btree / cursor_scan_copy_payload | 1.6650× / 1.5306× | 27.9% | 3.9% |  |
| S091 | m3-pager / growing_wal_300_commits / NORMAL / native-default | 1.6501× / 1.6555× | 27.5% | 3.3% |  |
| S080 | m3-pager-basic / page1_transaction_commits / NORMAL | 1.6193× / 1.6418× | 26.9% | 2.5% |  |
| S092 | m3-pager / growing_wal_3000_commits / NORMAL / native-default | 1.6050× / 1.5848× | 25.2% | 0.3% |  |
| S081 | m3-pager-basic / page1_transaction_commits / NORMAL / checkpoint inclusive | 1.5341× / 1.5413× | 22.1% | 0.0% | P |
| S105 | m4-indexes / integer_index_random_prefix_seek_copy_record | 1.4224× / 1.4098× | 15.6% | 0.0% | P |
| S101 | m4-btree / rowid_random_seek_copy_payload | 1.3982× / 1.2806× | 14.2% | 0.0% | P |
| S095 | m3-pager / growing_wal_3000_commits / FULL / native-default | 1.3896× / 1.2813× | 13.6% | 0.0% | P |
| S094 | m3-pager / growing_wal_300_commits / FULL / native-default | 1.2967× / 1.2937× | 7.5% | 0.0% | P |
| S083 | m3-pager-basic / page1_transaction_commits / FULL / checkpoint inclusive | 1.2501× / 1.2741× | 5.8% | 0.0% | P |
| S082 | m3-pager-basic / page1_transaction_commits / FULL | 1.2262× / 1.1953× | 2.1% | 0.0% | P |
| S106 | m4-indexes-owned / integer_index_owned_native_control | 1.1241× / 1.1532× | 0.0% | 0.0% | P |
| S097 | m3-pager / growing_wal_300_commits / FULL / conservative-psow-0 | 1.1223× / 1.1279× | 0.0% | 0.0% | P |
| S087 | m3-pager / cyclic_64_pages_cache_8 / native-default | 1.1079× / 1.1114× | 0.0% | 0.0% | P |
| S098 | m3-pager / growing_wal_3000_commits / FULL / conservative-psow-0 | 1.0986× / 1.1048× | 0.0% | 0.0% | P |
| S073 | m2-vfs / shared_lock_unlock | 1.0935× / 1.0965× | 0.0% | 0.0% | P |
| S089 | m3-pager / cyclic_64_pages_cache_8_copy_range / native-default | 1.0384× / 1.0935× | 0.0% | 0.0% | P |
| S079 | m2-vfs / database_shared_lock_unlock | 1.0853× / 1.0709× | 0.0% | 0.0% | P |
| S093 | m3-pager / batch_16_pages / FULL / native-default | 1.0800× / 1.0267× | 0.0% | 0.0% | P |
| S088 | m3-pager / hot_16_pages_copy_range / native-default | 1.0243× / 1.0737× | 0.0% | 0.0% | P |
| S072 | m2-vfs / file_length | 1.0556× / 1.0688× | 0.0% | 0.0% | P |
| S070 | m2-vfs / warm_pread_4096 | 1.0519× / 1.0057× | 0.0% | 0.0% | P |
| S071 | m2-vfs / warm_pwrite_4096 | 1.0291× / 1.0306× | 0.0% | 0.0% | P |
| S103 | m4-btree / rowid_random_seek_owned_native_control | 0.9788× / 1.0248× | 0.0% | 0.0% | P |
| S099 | m4-btree / insert_3000_single_transaction / NORMAL | 0.9465× / 1.0211× | 0.0% | 0.0% | P |
| S100 | m4-btree / insert_3000_single_transaction / FULL | 0.9071× / 1.0107× | 0.0% | 0.0% | P |
| S076 | m2-vfs / canonical_path_has_moved | 1.0079× / 0.8945× | 0.0% | 0.0% | P |
| S090 | m3-pager / batch_16_pages / NORMAL / native-default | 0.9985× / 1.0045× | 0.0% | 0.0% | P |
| S096 | m3-pager / batch_16_pages / FULL / conservative-psow-0 | 0.9895× / 0.9814× | 0.0% | 0.0% | P |
| S104 | m4-btree / cursor_scan_owned_native_control | 0.5668× / 0.6221× | 0.0% | 0.0% | P |
| S085 | m3-savepoints / unchanged_savepoint_rollback / NORMAL | 0.2314× / 0.2277× | 0.0% | 0.0% | P |
| | **Primitive controls — M21.10** | | | | |
| S009 | m1-codecs-representative / packed_record_header_decode | 2.2529× / 2.3667× | 49.3% | 32.4% |  |
| S012 | m1-codecs-representative / exact_span_page_edge_decode | 1.7270× / 1.9660× | 39.0% | 18.6% |  |
| S006 | m1-codecs-representative / mixed_1_9_byte_decode | 1.3336× / 1.4893× | 19.4% | 0.0% | P |
| S010 | m1-codecs-representative / packed_record_header_encode_decode | 1.4595× / 1.4017× | 17.8% | 0.0% | P |
| S008 | m1-codecs-representative / packed_record_header_encode | 1.3476× / 1.4351× | 16.4% | 0.0% | P |
| S042 | m1-codecs-values / text_utf16be_dense_to_utf8 | 1.3565× / 1.3862× | 13.4% | 0.0% | P |
| S059 | m1-codecs-checksums / wal_checksum_8_big_endian | 1.3491× / 1.3492× | 11.1% | 0.0% | P |
| S058 | m1-codecs-checksums / wal_checksum_8_little_endian | 1.3474× / 1.3390× | 10.9% | 0.0% | P |
| S022 | m1-codecs-records / record_wide_alternating_nulls_encode_owned | 1.2762× / 1.2253× | 6.0% | 0.0% | P |
| S003 | m1-codecs-representative / original_6_7_byte_decode | 1.2660× / 1.1623× | 5.2% | 0.0% | P |
| S054 | m1-codecs-values / decimal_exponent_utf8 | 1.2142× / 1.1372× | 1.2% | 0.0% | P |
| S053 | m1-codecs-values / decimal_whitespace_utf8 | 1.2029× / 1.2006× | 0.2% | 0.0% | P |
| S039 | m1-codecs-values / text_utf16be_to_utf8 | 1.1991× / 1.1816× | 0.0% | 0.0% | P |
| S052 | m1-codecs-values / decimal_signed_utf8 | 1.1380× / 1.1536× | 0.0% | 0.0% | P |
| S038 | m1-codecs-values / text_utf16le_dense_to_utf8 | 1.1244× / 1.1128× | 0.0% | 0.0% | P |
| S020 | m1-codecs-records / record_wide_numeric_encode_owned | 1.1228× / 1.0968× | 0.0% | 0.0% | P |
| S061 | m1-codecs-checksums / wal_checksum_24_big_endian | 1.1154× / 1.1190× | 0.0% | 0.0% | P |
| S060 | m1-codecs-checksums / wal_checksum_24_little_endian | 1.1079× / 1.1069× | 0.0% | 0.0% | P |
| S031 | m1-codecs-values / decimal_affinity_utf16le | 1.0745× / 1.0300× | 0.0% | 0.0% | P |
| S064 | m1-codecs-checksums / wal_checksum_512_little_endian | 1.0544× / 1.0401× | 0.0% | 0.0% | P |
| S037 | m1-codecs-values / text_utf16le_short_to_utf8 | 0.9346× / 1.0539× | 0.0% | 0.0% | P |
| S033 | m1-codecs-values / integer_affinity_utf16le | 1.0131× / 1.0506× | 0.0% | 0.0% | P |
| S057 | m1-codecs-comparisons / mixed_storage_class_compare | 1.0479× / 0.9902× | 0.0% | 0.0% | P |
| S062 | m1-codecs-checksums / wal_checksum_40_little_endian | 1.0110× / 1.0197× | 0.0% | 0.0% | P |
| S066 | m1-codecs-checksums / wal_checksum_4096_little_endian | 1.0145× / 1.0133× | 0.0% | 0.0% | P |
| S068 | m1-codecs-checksums / wal_checksum_65536_little_endian | 1.0102× / 1.0051× | 0.0% | 0.0% | P |
| S034 | m1-codecs-values / text_utf8_to_utf16le | 1.0079× / 0.9851× | 0.0% | 0.0% | P |
| S030 | m1-codecs-values / decimal_affinity_utf8 | 0.9779× / 1.0063× | 0.0% | 0.0% | P |
| S025 | m1-codecs-records / record_wide_mixed_numeric_decode_owned | 1.0018× / 0.9978× | 0.0% | 0.0% | P |
| S063 | m1-codecs-checksums / wal_checksum_40_big_endian | 0.9903× / 0.9977× | 0.0% | 0.0% | P |
| S055 | m1-codecs-values / integer_boundary_utf8 | 0.9897× / 0.9771× | 0.0% | 0.0% | P |
| S040 | m1-codecs-values / text_utf16be_short_to_utf8 | 0.9528× / 0.9851× | 0.0% | 0.0% | P |
| S043 | m1-codecs-values / text_utf16be_long_to_utf8 | 0.9747× / 0.9838× | 0.0% | 0.0% | P |
| S024 | m1-codecs-records / record_wide_mixed_numeric_encode_owned | 0.9059× / 0.9721× | 0.0% | 0.0% | P |
| S035 | m1-codecs-values / text_utf16le_to_utf8 | 0.9715× / 0.9228× | 0.0% | 0.0% | P |
| S050 | m1-codecs-values / declared_affinity_numeric | 0.8929× / 0.9603× | 0.0% | 0.0% | P |
| S021 | m1-codecs-records / record_wide_numeric_decode_owned | 0.9510× / 0.9557× | 0.0% | 0.0% | P |
| S019 | m1-codecs-records / record_wide_header_decode_owned | 0.9512× / 0.9182× | 0.0% | 0.0% | P |
| S028 | m1-codecs-records / record_wide_constants_encode_owned | 0.9197× / 0.9249× | 0.0% | 0.0% | P |
| S046 | m1-codecs-values / declared_affinity_text | 0.9167× / 0.9143× | 0.0% | 0.0% | P |
| S049 | m1-codecs-values / declared_affinity_real | 0.8572× / 0.7857× | 0.0% | 0.0% | P |
| S029 | m1-codecs-records / record_wide_constants_decode_owned | 0.8250× / 0.8394× | 0.0% | 0.0% | P |
| S023 | m1-codecs-records / record_wide_alternating_nulls_decode_owned | 0.8134× / 0.8101× | 0.0% | 0.0% | P |
| S041 | m1-codecs-values / text_utf16be_ascii_to_utf8 | 0.7716× / 0.7853× | 0.0% | 0.0% | P |
| S048 | m1-codecs-values / declared_affinity_blob | 0.7692× / 0.7693× | 0.0% | 0.0% | P |
| S065 | m1-codecs-checksums / wal_checksum_512_big_endian | 0.7603× / 0.7654× | 0.0% | 0.0% | P |
| S032 | m1-codecs-values / integer_affinity_utf8 | 0.7220× / 0.7579× | 0.0% | 0.0% | P |
| S018 | m1-codecs-records / record_wide_header_encode_owned | 0.7237× / 0.7560× | 0.0% | 0.0% | P |
| S067 | m1-codecs-checksums / wal_checksum_4096_big_endian | 0.7409× / 0.7416× | 0.0% | 0.0% | P |
| S069 | m1-codecs-checksums / wal_checksum_65536_big_endian | 0.7360× / 0.7361× | 0.0% | 0.0% | P |
| S047 | m1-codecs-values / declared_affinity_varchar | 0.6528× / 0.7109× | 0.0% | 0.0% | P |
| S005 | m1-codecs-representative / mixed_1_9_byte_encode | 0.7018× / 0.6611× | 0.0% | 0.0% | P |
| S027 | m1-codecs-records / record_wide_all_nulls_decode_owned | 0.7006× / 0.6746× | 0.0% | 0.0% | P |
| S045 | m1-codecs-values / declared_affinity_integer | 0.7000× / 0.7000× | 0.0% | 0.0% | P |
| S056 | m1-codecs-values / decimal_long_utf8 | 0.6957× / 0.6992× | 0.0% | 0.0% | P |
| S015 | m1-codecs-records / record_numeric_row_decode_owned | 0.6973× / 0.6886× | 0.0% | 0.0% | P |
| S026 | m1-codecs-records / record_wide_all_nulls_encode_owned | 0.6789× / 0.6740× | 0.0% | 0.0% | P |
| S011 | m1-codecs-representative / exact_span_page_edge_encode | 0.6075× / 0.6674× | 0.0% | 0.0% | P |
| S036 | m1-codecs-values / text_utf16le_ascii_to_utf8 | 0.5838× / 0.5775× | 0.0% | 0.0% | P |
| S013 | m1-codecs-representative / exact_span_page_edge_encode_decode | 0.5352× / 0.5497× | 0.0% | 0.0% | P |
| S007 | m1-codecs-representative / mixed_1_9_byte_encode_decode | 0.5221× / 0.5307× | 0.0% | 0.0% | P |
| S001 | m1-codecs / varint_encode_decode | 0.4843× / 0.5078× | 0.0% | 0.0% | P |
| S016 | m1-codecs-records / record_text_blob_row_encode_owned | 0.4829× / 0.5023× | 0.0% | 0.0% | P |
| S014 | m1-codecs-records / record_numeric_row_encode_owned | 0.4903× / 0.4797× | 0.0% | 0.0% | P |
| S051 | m1-codecs-values / declared_affinity_late_int | 0.4600× / 0.4425× | 0.0% | 0.0% | P |
| S017 | m1-codecs-records / record_text_blob_row_decode_owned | 0.4428× / 0.4590× | 0.0% | 0.0% | P |
| S004 | m1-codecs-representative / original_6_7_byte_encode_decode | 0.4509× / 0.3652× | 0.0% | 0.0% | P |
| S044 | m1-codecs-values / declared_affinity | 0.4348× / 0.4340× | 0.0% | 0.0% | P |
| S002 | m1-codecs-representative / original_6_7_byte_encode | 0.4280× / 0.4301× | 0.0% | 0.0% | P |
| | **Ordinary SQL and DML controls — protected common controls** | | | | |
| S184 | sql / single_insert_commits / NORMAL | 1.4856× / 1.4368× | 19.2% | 0.0% | P |
| S167 | m7-dml / update_with_unaffected_index / NORMAL | 1.4054× / 1.3621× | 14.6% | 0.0% | P |
| S178 | m7-maintenance / create_index_with_two_existing_indexes / NORMAL | 1.3503× / 1.1523× | 11.1% | 0.0% | P |
| S151 | m6-execution / prepared_expression_held_read | 1.3467× / 1.2695× | 10.9% | 0.0% | P |
| S174 | m7-dml-long / update_with_unaffected_index / NORMAL | 1.3414× / 1.3000× | 10.5% | 0.0% | P |
| S153 | m6-execution / prepared_primary_key_lookup | 1.1705× / 1.3331× | 10.0% | 0.0% | P |
| S182 | sql / batched_insert / NORMAL | 1.2567× / 1.2930× | 7.2% | 0.0% | P |
| S166 | m7-dml / indexed_update_interior_all_values_changed / NORMAL | 1.2666× / 1.2745× | 5.8% | 0.0% | P |
| S185 | sql / single_insert_commits / FULL | 1.1705× / 1.2726× | 5.7% | 0.0% | P |
| S158 | m7-dml / strict_checked_generated_unique_insert / NORMAL | 1.2126× / 1.2687× | 5.4% | 0.0% | P |
| S152 | m6-execution / prepared_expression_autocommit | 1.2660× / 1.2615× | 5.2% | 0.0% | P |
| S161 | m7-dml / indexed_update_changed_rowid / NORMAL | 1.2243× / 1.2435× | 3.5% | 0.0% | P |
| S169 | m7-dml-long / indexed_update_changed_rowid / NORMAL | 1.2379× / 1.2293× | 3.1% | 0.0% | P |
| S159 | m7-dml / after_insert_trigger_audit / NORMAL | 1.2276× / 1.2290× | 2.4% | 0.0% | P |
| S164 | m7-dml / indexed_update_moving_rowids / NORMAL | 1.2220× / 1.2152× | 1.8% | 0.0% | P |
| S183 | sql / batched_insert / FULL | 1.2099× / 1.2134× | 1.1% | 0.0% | P |
| S179 | m7-maintenance / create_index_shuffled_keys / NORMAL | 1.1416× / 1.2071× | 0.6% | 0.0% | P |
| S173 | m7-dml-long / indexed_update_interior_all_values_changed / NORMAL | 1.1713× / 1.1517× | 0.0% | 0.0% | P |
| S168 | m7-dml-long / indexed_update_same_rowid / NORMAL | 1.1320× / 1.1564× | 0.0% | 0.0% | P |
| S155 | m6-execution / prepared_narrow_scan_unordered | 1.0764× / 1.1539× | 0.0% | 0.0% | P |
| S172 | m7-dml-long / indexed_update_all_values_changed / NORMAL | 1.1505× / 1.1337× | 0.0% | 0.0% | P |
| S180 | sql / prepare_finalize / NORMAL | 1.1493× / 1.1356× | 0.0% | 0.0% | P |
| S154 | m6-execution / prepared_narrow_scan_ordered | 1.1460× / 1.1462× | 0.0% | 0.0% | P |
| S165 | m7-dml / indexed_update_all_values_changed / NORMAL | 1.1433× / 1.1403× | 0.0% | 0.0% | P |
| S181 | sql / prepared_primary_key_lookup / NORMAL | 1.1261× / 1.1279× | 0.0% | 0.0% | P |
| S170 | m7-dml-long / indexed_update_interior_pages / NORMAL | 1.1147× / 1.1025× | 0.0% | 0.0% | P |
| S176 | m7-maintenance / add_nullable_column_128_rows / NORMAL | 1.1053× / 1.0292× | 0.0% | 0.0% | P |
| S162 | m7-dml / foreign_key_parent_lookup_insert / NORMAL | 1.1007× / 1.0594× | 0.0% | 0.0% | P |
| S160 | m7-dml / indexed_update_same_rowid / NORMAL | 1.0711× / 1.0895× | 0.0% | 0.0% | P |
| S171 | m7-dml-long / indexed_update_moving_rowids / NORMAL | 1.0857× / 1.0794× | 0.0% | 0.0% | P |
| S163 | m7-dml / indexed_update_interior_pages / NORMAL | 1.0130× / 1.0373× | 0.0% | 0.0% | P |
| S177 | m7-maintenance / add_nullable_column_1000_rows / NORMAL | 0.9241× / 0.9298× | 0.0% | 0.0% | P |
| S156 | m6-execution / prepared_wide_projection_scan_unordered | 0.6226× / 0.6394× | 0.0% | 0.0% | P |
| S157 | m6-execution / sparse_parameter_name_and_index | 0.3409× / 0.3939× | 0.0% | 0.0% | P |
| S175 | m7-maintenance / blob_write_32_bytes_in_64k / NORMAL | 0.3642× / 0.3636× | 0.0% | 0.0% | P |

Regenerate with `python3 tools/report-m21-foundation.py`; verify with `--check`. Both validate the frozen source/engine/harness/native inputs, current raw observations, historical inputs, and all 448 identities. Supplemental measurements never replace primary rows.
