# M21 preparation attribution: all 107 identities

Instrumentation changes timing and allocation; phases are inclusive of nested prepares. Tokenization/grammar/parameter assignment share one timer. Type/dependency/demand and virtual setup are attributed by semantic/planning/binding phases plus visit/callback counts, not invented separate CPU percentages. Native comparisons use original uninstrumented harness ratios and pinned source ownership.

M5 rows with equal SQL/input share a diagnostic observation across transaction and full-SQL-access variants; the 448 timing identities remain separate. Values below are baseline → candidate **instrumented microseconds per warm preparation**, not acceptance timing or CPU samples. Full phase bytes, counts and source hashes are in the machine-readable attribution (`benchmarks/results/m21-preparation-attribution.json`).

| ID | Scenario | Lex/grammar | AST | Resolution | Loop planning | Binding | AST share |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: |
| S107 | aliased_expression / held_read / string | 0.333 → 0.335 | 0.102 → 0.078 | 0.169 → 0.169 | 0.030 → 0.029 | 0.009 → 0.009 | 13.0% |
| S108 | aliased_expression / held_read / preencoded_utf8 | 0.339 → 0.328 | 0.066 → 0.065 | 0.172 → 0.166 | 0.030 → 0.028 | 0.009 → 0.009 | 8.6% |
| S109 | aliased_expression / autocommit / string | 0.333 → 0.335 | 0.102 → 0.078 | 0.169 → 0.169 | 0.030 → 0.029 | 0.009 → 0.009 | 13.0% |
| S110 | aliased_expression / autocommit / preencoded_utf8 | 0.339 → 0.328 | 0.066 → 0.065 | 0.172 → 0.166 | 0.030 → 0.028 | 0.009 → 0.009 | 8.6% |
| S111 | unaliased_expression / held_read / string | 0.290 → 0.284 | 0.082 → 0.082 | 0.191 → 0.168 | 0.043 → 0.028 | 0.009 → 0.009 | 10.8% |
| S112 | unaliased_expression / held_read / preencoded_utf8 | 0.277 → 0.281 | 0.079 → 0.110 | 0.183 → 0.168 | 0.030 → 0.028 | 0.009 → 0.009 | 10.7% |
| S113 | unaliased_expression / autocommit / string | 0.290 → 0.284 | 0.082 → 0.082 | 0.191 → 0.168 | 0.043 → 0.028 | 0.009 → 0.009 | 10.8% |
| S114 | unaliased_expression / autocommit / preencoded_utf8 | 0.277 → 0.281 | 0.079 → 0.110 | 0.183 → 0.168 | 0.030 → 0.028 | 0.009 → 0.009 | 10.7% |
| S115 | table_point_query / held_read / string | 0.367 → 0.372 | 0.098 → 0.095 | 0.269 → 0.270 | 0.022 → 0.020 | 0.106 → 0.106 | 9.4% |
| S116 | table_point_query / held_read / preencoded_utf8 | 0.372 → 0.367 | 0.094 → 0.092 | 0.269 → 0.268 | 0.021 → 0.020 | 0.099 → 0.107 | 8.9% |
| S117 | table_point_query / autocommit / string | 0.367 → 0.372 | 0.098 → 0.095 | 0.269 → 0.270 | 0.022 → 0.020 | 0.106 → 0.106 | 9.4% |
| S118 | table_point_query / autocommit / preencoded_utf8 | 0.372 → 0.367 | 0.094 → 0.092 | 0.269 → 0.268 | 0.021 → 0.020 | 0.099 → 0.107 | 8.9% |
| S119 | wide_projection_16 / held_read / string | 2.516 → 2.529 | 0.577 → 0.571 | 1.866 → 1.926 | 0.027 → 0.023 | 0.458 → 0.465 | 10.1% |
| S120 | wide_projection_16 / held_read / preencoded_utf8 | 2.590 → 2.505 | 0.584 → 0.549 | 1.968 → 1.942 | 0.024 → 0.023 | 0.551 → 0.495 | 9.6% |
| S121 | wide_projection_16 / autocommit / string | 2.516 → 2.529 | 0.577 → 0.571 | 1.866 → 1.926 | 0.027 → 0.023 | 0.458 → 0.465 | 10.1% |
| S122 | wide_projection_16 / autocommit / preencoded_utf8 | 2.590 → 2.505 | 0.584 → 0.549 | 1.968 → 1.942 | 0.024 → 0.023 | 0.551 → 0.495 | 9.6% |
| S123 | named_projection_16 / held_read / string | 2.689 → 2.677 | 0.534 → 0.526 | 1.911 → 1.962 | 0.022 → 0.023 | 0.504 → 0.488 | 9.0% |
| S124 | named_projection_16 / held_read / preencoded_utf8 | 2.610 → 2.687 | 0.568 → 0.535 | 1.908 → 1.929 | 0.024 → 0.023 | 0.507 → 0.499 | 9.6% |
| S125 | named_projection_16 / autocommit / string | 2.689 → 2.677 | 0.534 → 0.526 | 1.911 → 1.962 | 0.022 → 0.023 | 0.504 → 0.488 | 9.0% |
| S126 | named_projection_16 / autocommit / preencoded_utf8 | 2.610 → 2.687 | 0.568 → 0.535 | 1.908 → 1.929 | 0.024 → 0.023 | 0.507 → 0.499 | 9.6% |
| S127 | named_projection_64 / held_read / string | 10.920 → 10.957 | 2.176 → 2.358 | 7.062 → 6.831 | 0.031 → 0.032 | 1.515 → 1.398 | 9.8% |
| S128 | named_projection_64 / held_read / preencoded_utf8 | 10.874 → 11.151 | 2.328 → 2.216 | 7.131 → 6.830 | 0.033 → 0.034 | 1.482 → 1.360 | 10.3% |
| S129 | named_projection_64 / autocommit / string | 10.920 → 10.957 | 2.176 → 2.358 | 7.062 → 6.831 | 0.031 → 0.032 | 1.515 → 1.398 | 9.8% |
| S130 | named_projection_64 / autocommit / preencoded_utf8 | 10.874 → 11.151 | 2.328 → 2.216 | 7.131 → 6.830 | 0.033 → 0.034 | 1.482 → 1.360 | 10.3% |
| S131 | table_query_24_indexes / held_read / string | 0.621 → 0.597 | 0.236 → 0.194 | 0.479 → 0.470 | 0.030 → 0.030 | 4.079 → 3.872 | 4.1% |
| S132 | table_query_24_indexes / held_read / preencoded_utf8 | 0.617 → 0.595 | 0.203 → 0.242 | 0.475 → 0.469 | 0.030 → 0.030 | 4.049 → 3.839 | 3.6% |
| S133 | table_query_24_indexes / autocommit / string | 0.621 → 0.597 | 0.236 → 0.194 | 0.479 → 0.470 | 0.030 → 0.030 | 4.079 → 3.872 | 4.1% |
| S134 | table_query_24_indexes / autocommit / preencoded_utf8 | 0.617 → 0.595 | 0.203 → 0.242 | 0.475 → 0.469 | 0.030 → 0.030 | 4.049 → 3.839 | 3.6% |
| S135 | first_statement_long_tail / held_read / string | 0.364 → 0.339 | 0.069 → 0.070 | 0.194 → 0.173 | 0.031 → 0.029 | 0.009 → 0.009 | 6.2% |
| S136 | first_statement_long_tail / held_read / preencoded_utf8 | 0.368 → 0.374 | 0.089 → 0.074 | 0.185 → 0.180 | 0.034 → 0.030 | 0.009 → 0.009 | 8.5% |
| S137 | first_statement_long_tail / autocommit / string | 0.364 → 0.339 | 0.069 → 0.070 | 0.194 → 0.173 | 0.031 → 0.029 | 0.009 → 0.009 | 6.2% |
| S138 | first_statement_long_tail / autocommit / preencoded_utf8 | 0.368 → 0.374 | 0.089 → 0.074 | 0.185 → 0.180 | 0.034 → 0.030 | 0.009 → 0.009 | 8.5% |
| S139 | first_statement_late_unicode_tail / held_read / string | 0.339 → 0.335 | 0.152 → 0.068 | 0.176 → 0.169 | 0.031 → 0.028 | 0.009 → 0.009 | 13.3% |
| S140 | first_statement_late_unicode_tail / held_read / preencoded_utf8 | 0.375 → 0.356 | 0.072 → 0.074 | 0.185 → 0.177 | 0.032 → 0.053 | 0.009 → 0.009 | 7.2% |
| S141 | first_statement_late_unicode_tail / autocommit / string | 0.339 → 0.335 | 0.152 → 0.068 | 0.176 → 0.169 | 0.031 → 0.028 | 0.009 → 0.009 | 13.3% |
| S142 | first_statement_late_unicode_tail / autocommit / preencoded_utf8 | 0.375 → 0.356 | 0.072 → 0.074 | 0.185 → 0.177 | 0.032 → 0.053 | 0.009 → 0.009 | 7.2% |
| S143 | first_statement_long_tail_read_sql / held_read / string / full SQL materialized | 0.364 → 0.339 | 0.069 → 0.070 | 0.194 → 0.173 | 0.031 → 0.029 | 0.009 → 0.009 | 6.2% |
| S144 | first_statement_long_tail_read_sql / held_read / preencoded_utf8 / full SQL materialized | 0.368 → 0.374 | 0.089 → 0.074 | 0.185 → 0.180 | 0.034 → 0.030 | 0.009 → 0.009 | 8.5% |
| S145 | first_statement_long_tail_read_sql / autocommit / string / full SQL materialized | 0.364 → 0.339 | 0.069 → 0.070 | 0.194 → 0.173 | 0.031 → 0.029 | 0.009 → 0.009 | 6.2% |
| S146 | first_statement_long_tail_read_sql / autocommit / preencoded_utf8 / full SQL materialized | 0.368 → 0.374 | 0.089 → 0.074 | 0.185 → 0.180 | 0.034 → 0.030 | 0.009 → 0.009 | 8.5% |
| S147 | first_statement_quoted_semicolon_tail / held_read / string | 0.269 → 0.241 | 0.075 → 0.072 | 0.083 → 0.082 | 0.023 → 0.023 | 0.009 → 0.009 | 8.1% |
| S148 | first_statement_quoted_semicolon_tail / held_read / preencoded_utf8 | 0.242 → 0.248 | 0.080 → 0.075 | 0.118 → 0.088 | 0.027 → 0.026 | 0.009 → 0.009 | 9.9% |
| S149 | first_statement_quoted_semicolon_tail / autocommit / string | 0.269 → 0.241 | 0.075 → 0.072 | 0.083 → 0.082 | 0.023 → 0.023 | 0.009 → 0.009 | 8.1% |
| S150 | first_statement_quoted_semicolon_tail / autocommit / preencoded_utf8 | 0.242 → 0.248 | 0.080 → 0.075 | 0.118 → 0.088 | 0.027 → 0.026 | 0.009 → 0.009 | 9.9% |
| S186 | scan / prepare | 0.460 → 0.466 | 0.160 → 0.158 | 0.371 → 0.332 | 0.025 → 0.023 | 0.134 → 0.137 | 11.9% |
| S188 | aggregate / prepare | 0.674 → 0.601 | 0.444 → 0.453 | 0.950 → 1.213 | 0.041 → 0.039 | 1.605 → 1.608 | 11.4% |
| S190 | sort_top100 / prepare | 0.459 → 0.458 | 0.209 → 0.211 | 0.396 → 0.365 | 0.029 → 0.087 | 0.783 → 0.765 | 9.9% |
| S192 | join / prepare | 0.747 → 0.736 | 0.500 → 0.562 | 1.624 → 1.500 | 4.602 → 4.340 | 0.498 → 0.499 | 6.1% |
| S194 | left_join / prepare | 0.720 → 0.742 | 0.558 → 0.484 | 1.410 → 1.247 | 0.176 → 0.147 | 1.715 → 1.633 | 11.7% |
| S196 | full_join / prepare | 0.660 → 0.674 | 0.588 → 0.452 | 1.399 → 1.249 | 0.119 → 0.122 | 1.600 → 1.658 | 12.9% |
| S198 | distinct_collation / prepare | 0.334 → 0.349 | 0.174 → 0.177 | 0.255 → 0.253 | 0.026 → 0.025 | 1.027 → 1.036 | 8.7% |
| S200 | covering_range / prepare | 0.614 → 0.665 | 0.283 → 0.281 | 0.653 → 0.657 | 0.029 → 0.027 | 1.800 → 1.772 | 8.0% |
| S202 | expression_index / prepare | 0.377 → 0.369 | 0.138 → 0.141 | 0.333 → 0.331 | 0.023 → 0.021 | 1.149 → 1.168 | 6.2% |
| S204 | partial_index / prepare | 0.502 → 0.505 | 0.193 → 0.184 | 0.527 → 0.584 | 0.025 → 0.022 | 1.509 → 1.459 | 6.4% |
| S206 | or_in / prepare | 0.578 → 0.601 | 0.270 → 0.265 | 0.513 → 0.559 | 0.029 → 0.026 | 2.671 → 2.558 | 6.3% |
| S208 | correlated_subquery / prepare | 0.726 → 0.728 | 0.238 → 0.291 | 1.657 → 1.670 | 0.037 → 0.039 | 2.426 → 2.276 | 4.5% |
| S210 | derived_table / prepare | 0.962 → 0.997 | 0.707 → 0.679 | 1.774 → 1.728 | 0.735 → 0.754 | 1.876 → 1.825 | 11.3% |
| S212 | union_all / prepare | 0.622 → 0.637 | 0.368 → 0.423 | 0.776 → 0.793 | 0.029 → 0.028 | 1.744 → 1.536 | 9.9% |
| S214 | intersect / prepare | 0.648 → 0.651 | 0.446 → 0.384 | 0.825 → 0.760 | 0.029 → 0.030 | 2.659 → 2.726 | 9.2% |
| S216 | cte_materialized / prepare | 1.287 → 1.377 | 0.943 → 0.912 | 2.968 → 2.911 | 1.592 → 1.487 | 2.149 → 2.159 | 10.3% |
| S218 | recursive_cte / prepare | 0.926 → 0.953 | 0.953 → 0.964 | 2.168 → 2.295 | 0.028 → 0.031 | 1.199 → 1.224 | 17.2% |
| S220 | window_rank / prepare | 0.873 → 0.897 | 0.380 → 0.443 | 1.236 → 1.172 | 0.040 → 0.037 | 1.021 → 1.020 | 10.1% |
| S222 | window_frame / prepare | 1.023 → 1.094 | 0.433 → 0.467 | 1.200 → 1.206 | 0.040 → 0.036 | 1.067 → 0.795 | 10.8% |
| S224 | core_text / prepare | 0.924 → 0.823 | 0.592 → 0.870 | 1.112 → 1.098 | 0.033 → 0.033 | 0.743 → 0.506 | 16.4% |
| S226 | core_numeric / prepare | 0.759 → 0.753 | 0.615 → 0.581 | 1.188 → 1.164 | 0.032 → 0.034 | 0.731 → 0.716 | 17.5% |
| S228 | concat / prepare | 0.453 → 0.450 | 0.395 → 0.335 | 0.491 → 0.479 | 0.029 → 0.029 | 0.292 → 0.287 | 21.4% |
| S230 | unicode / prepare | 0.675 → 0.641 | 0.617 → 0.599 | 1.215 → 1.178 | 0.035 → 0.033 | 0.664 → 0.617 | 18.1% |
| S232 | format_integer / prepare | 0.429 → 0.413 | 0.253 → 0.250 | 0.516 → 0.495 | 0.031 → 0.030 | 0.342 → 0.334 | 14.4% |
| S234 | format_real / prepare | 0.478 → 0.485 | 0.437 → 0.408 | 0.526 → 0.510 | 0.031 → 0.032 | 0.323 → 0.323 | 22.0% |
| S236 | date_parse / prepare | 0.683 → 0.637 | 0.505 → 0.532 | 0.765 → 0.746 | 0.030 → 0.031 | 0.435 → 0.430 | 19.1% |
| S238 | date_format / prepare | 0.495 → 0.478 | 0.358 → 0.347 | 0.485 → 0.468 | 0.029 → 0.029 | 0.384 → 0.381 | 18.5% |
| S240 | date_diff / prepare | 0.499 → 0.495 | 0.420 → 0.408 | 0.640 → 0.636 | 0.035 → 0.033 | 0.336 → 0.388 | 19.8% |
| S242 | json_text_extract / prepare | 0.484 → 0.470 | 0.411 → 0.404 | 0.634 → 0.609 | 0.030 → 0.030 | 0.331 → 0.325 | 19.8% |
| S244 | jsonb_extract / prepare | 0.474 → 0.481 | 0.413 → 0.409 | 0.597 → 0.582 | 0.030 → 0.036 | 0.328 → 0.325 | 20.4% |
| S246 | json_operators / prepare | 0.397 → 0.390 | 0.200 → 0.204 | 0.322 → 0.329 | 0.022 → 0.020 | 0.479 → 0.467 | 12.1% |
| S248 | json_construct / prepare | 0.569 → 0.569 | 0.445 → 0.440 | 0.710 → 0.716 | 0.030 → 0.032 | 0.388 → 0.376 | 18.7% |
| S250 | jsonb_construct / prepare | 0.554 → 0.538 | 0.434 → 0.439 | 0.741 → 0.687 | 0.029 → 0.031 | 0.426 → 0.417 | 18.2% |
| S252 | json_validate / prepare | 0.582 → 0.619 | 0.398 → 0.407 | 0.834 → 0.823 | 0.030 → 0.030 | 0.387 → 0.382 | 16.4% |
| S254 | json5 / prepare | 0.501 → 0.504 | 0.471 → 0.463 | 0.570 → 0.572 | 0.031 → 0.033 | 0.333 → 0.341 | 22.6% |
| S256 | json_mutate / prepare | 0.611 → 0.600 | 0.542 → 0.536 | 0.812 → 0.804 | 0.032 → 0.032 | 0.370 → 0.361 | 20.7% |
| S258 | jsonb_mutate / prepare | 0.609 → 0.609 | 0.487 → 0.482 | 0.791 → 0.783 | 0.031 → 0.031 | 0.402 → 0.409 | 19.0% |
| S260 | json_patch / prepare | 0.350 → 0.351 | 0.222 → 0.222 | 0.366 → 0.359 | 0.030 → 0.031 | 0.267 → 0.261 | 15.2% |
| S262 | json_insert_array / prepare | 0.627 → 0.636 | 0.416 → 0.436 | 0.795 → 0.774 | 0.030 → 0.030 | 0.346 → 0.352 | 17.3% |
| S264 | json_pretty / prepare | 0.427 → 0.448 | 0.356 → 0.338 | 0.550 → 0.516 | 0.032 → 0.039 | 1.094 → 1.140 | 13.4% |
| S266 | json_aggregate / prepare | 0.749 → 0.742 | 0.442 → 0.503 | 1.549 → 1.457 | 0.039 → 0.036 | 1.731 → 1.739 | 9.4% |
| S268 | jsonb_aggregate / prepare | 0.784 → 0.749 | 0.513 → 0.495 | 1.543 → 1.466 | 0.037 → 0.036 | 1.693 → 1.727 | 10.7% |
| S270 | json_window / prepare | 0.835 → 0.841 | 0.377 → 0.360 | 1.263 → 1.100 | 0.039 → 0.089 | 0.896 → 0.834 | 10.4% |
| S272 | json_each / prepare | 0.890 → 0.975 | 0.660 → 0.653 | 3.193 → 2.871 | 4.138 → 4.040 | 0.575 → 0.553 | 6.8% |
| S274 | json_tree / prepare | 0.976 → 0.924 | 0.687 → 0.709 | 3.256 → 2.730 | 3.282 → 3.212 | 0.683 → 0.650 | 7.5% |
| S276 | jsonb_each / prepare | 0.430 → 0.438 | 0.265 → 0.268 | 1.529 → 1.345 | 0.043 → 0.042 | 1.071 → 1.119 | 7.5% |
| S278 | jsonb_tree / prepare | 0.430 → 0.433 | 0.278 → 0.266 | 1.497 → 1.404 | 0.042 → 0.041 | 1.024 → 1.015 | 7.8% |
| S280 | pragma_tables / prepare | 0.618 → 0.628 | 0.376 → 0.329 | 1.010 → 0.866 | 0.047 → 0.045 | 1.180 → 1.230 | 11.0% |
| S282 | pragma_indexes / prepare | 0.647 → 0.655 | 0.499 → 0.430 | 1.987 → 1.831 | 0.044 → 0.045 | 1.355 → 1.408 | 10.5% |
| S409 | math_numeric / prepare | 1.045 → 1.128 | 1.224 → 0.862 | 1.558 → 1.551 | 0.036 → 0.035 | 0.704 → 0.684 | 25.6% |
| S411 | math_transcendental / prepare | 0.923 → 0.982 | 0.767 → 0.789 | 1.384 → 1.628 | 0.038 → 0.036 | 0.619 → 0.610 | 19.5% |
| S413 | median_unsorted / prepare | 0.322 → 0.347 | 0.186 → 0.181 | 0.530 → 0.484 | 0.036 → 0.033 | 1.179 → 1.054 | 7.6% |
| S415 | median_table_scan / prepare | 0.341 → 0.336 | 0.179 → 0.172 | 0.530 → 0.530 | 0.032 → 0.032 | 0.610 → 0.595 | 9.6% |
| S417 | median_covering_filtered / prepare | 0.596 → 0.559 | 0.239 → 0.230 | 0.699 → 0.704 | 0.035 → 0.034 | 1.334 → 1.349 | 7.6% |
| S419 | median_distinct / prepare | 0.380 → 0.344 | 0.181 → 0.178 | 0.553 → 0.555 | 0.035 → 0.032 | 1.103 → 1.156 | 7.4% |
| S421 | median_expression / prepare | 0.575 → 0.571 | 0.453 → 0.500 | 0.998 → 1.022 | 0.040 → 0.037 | 1.856 → 1.831 | 11.0% |
| S423 | median_index_range / prepare | 0.404 → 0.395 | 0.201 → 0.204 | 0.701 → 0.636 | 0.036 → 0.031 | 1.284 → 1.198 | 7.1% |
| S425 | aggregate_covering_control / prepare | 0.549 → 0.545 | 0.392 → 0.420 | 1.256 → 1.131 | 0.039 → 0.034 | 1.679 → 1.806 | 9.5% |
| S427 | percentiles_unsorted / prepare | 0.708 → 0.707 | 0.613 → 0.650 | 1.292 → 1.298 | 0.039 → 0.038 | 2.108 → 2.144 | 12.4% |
| S429 | percentiles_grouped / prepare | 0.634 → 0.722 | 0.483 → 0.508 | 1.086 → 1.065 | 0.040 → 0.039 | 1.648 → 1.596 | 11.8% |
| S431 | median_sliding_32 / prepare | 0.722 → 0.722 | 0.271 → 0.470 | 1.067 → 1.053 | 0.044 → 0.040 | 0.902 → 0.817 | 8.3% |
| S433 | percentiles_sliding_128 / prepare | 1.168 → 1.311 | 0.619 → 0.814 | 2.207 → 2.470 | 0.059 → 0.046 | 1.150 → 1.205 | 11.3% |
| S435 | json_filtered_key / prepare | 0.721 → 0.846 | 0.595 → 0.643 | 2.525 → 2.679 | 2.896 → 3.405 | 0.472 → 0.597 | 8.0% |
