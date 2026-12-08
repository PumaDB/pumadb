# M21 preparation attribution: all 107 identities

Instrumentation changes timing and allocation; phases are inclusive of nested prepares. Tokenization/grammar/parameter assignment share one timer. Type/dependency/demand and virtual setup are attributed by semantic/planning/binding phases plus visit/callback counts, not invented separate CPU percentages. Native comparisons use original uninstrumented harness ratios and pinned source ownership.

M5 rows with equal SQL/input share a diagnostic observation across transaction and full-SQL-access variants; the 448 timing identities remain separate. Values below are baseline → candidate **instrumented microseconds per warm preparation**, not acceptance timing or CPU samples. Full phase bytes, counts and source hashes are in the machine-readable attribution (`benchmarks/results/m21-p3-preparation-attribution.json`).

| ID | Scenario | Lex/grammar | AST | Resolution | Loop planning | Binding | AST share |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: |
| S107 | aliased_expression / held_read / string | 0.333 → 0.339 | 0.102 → 0.104 | 0.169 → 0.167 | 0.030 → 0.028 | 0.009 → 0.009 | 13.0% |
| S108 | aliased_expression / held_read / preencoded_utf8 | 0.339 → 0.330 | 0.066 → 0.066 | 0.172 → 0.160 | 0.030 → 0.028 | 0.009 → 0.009 | 8.6% |
| S109 | aliased_expression / autocommit / string | 0.333 → 0.339 | 0.102 → 0.104 | 0.169 → 0.167 | 0.030 → 0.028 | 0.009 → 0.009 | 13.0% |
| S110 | aliased_expression / autocommit / preencoded_utf8 | 0.339 → 0.330 | 0.066 → 0.066 | 0.172 → 0.160 | 0.030 → 0.028 | 0.009 → 0.009 | 8.6% |
| S111 | unaliased_expression / held_read / string | 0.290 → 0.268 | 0.082 → 0.071 | 0.191 → 0.162 | 0.043 → 0.036 | 0.009 → 0.009 | 10.8% |
| S112 | unaliased_expression / held_read / preencoded_utf8 | 0.277 → 0.273 | 0.079 → 0.073 | 0.183 → 0.173 | 0.030 → 0.028 | 0.009 → 0.009 | 10.7% |
| S113 | unaliased_expression / autocommit / string | 0.290 → 0.268 | 0.082 → 0.071 | 0.191 → 0.162 | 0.043 → 0.036 | 0.009 → 0.009 | 10.8% |
| S114 | unaliased_expression / autocommit / preencoded_utf8 | 0.277 → 0.273 | 0.079 → 0.073 | 0.183 → 0.173 | 0.030 → 0.028 | 0.009 → 0.009 | 10.7% |
| S115 | table_point_query / held_read / string | 0.367 → 0.361 | 0.098 → 0.096 | 0.269 → 0.255 | 0.022 → 0.020 | 0.106 → 0.104 | 9.4% |
| S116 | table_point_query / held_read / preencoded_utf8 | 0.372 → 0.371 | 0.094 → 0.093 | 0.269 → 0.253 | 0.021 → 0.020 | 0.099 → 0.099 | 8.9% |
| S117 | table_point_query / autocommit / string | 0.367 → 0.361 | 0.098 → 0.096 | 0.269 → 0.255 | 0.022 → 0.020 | 0.106 → 0.104 | 9.4% |
| S118 | table_point_query / autocommit / preencoded_utf8 | 0.372 → 0.371 | 0.094 → 0.093 | 0.269 → 0.253 | 0.021 → 0.020 | 0.099 → 0.099 | 8.9% |
| S119 | wide_projection_16 / held_read / string | 2.516 → 2.511 | 0.577 → 0.554 | 1.866 → 1.842 | 0.027 → 0.023 | 0.458 → 0.477 | 10.1% |
| S120 | wide_projection_16 / held_read / preencoded_utf8 | 2.590 → 2.478 | 0.584 → 0.534 | 1.968 → 1.824 | 0.024 → 0.022 | 0.551 → 0.513 | 9.6% |
| S121 | wide_projection_16 / autocommit / string | 2.516 → 2.511 | 0.577 → 0.554 | 1.866 → 1.842 | 0.027 → 0.023 | 0.458 → 0.477 | 10.1% |
| S122 | wide_projection_16 / autocommit / preencoded_utf8 | 2.590 → 2.478 | 0.584 → 0.534 | 1.968 → 1.824 | 0.024 → 0.022 | 0.551 → 0.513 | 9.6% |
| S123 | named_projection_16 / held_read / string | 2.689 → 2.649 | 0.534 → 0.524 | 1.911 → 1.843 | 0.022 → 0.022 | 0.504 → 0.489 | 9.0% |
| S124 | named_projection_16 / held_read / preencoded_utf8 | 2.610 → 2.638 | 0.568 → 0.557 | 1.908 → 1.845 | 0.024 → 0.023 | 0.507 → 0.498 | 9.6% |
| S125 | named_projection_16 / autocommit / string | 2.689 → 2.649 | 0.534 → 0.524 | 1.911 → 1.843 | 0.022 → 0.022 | 0.504 → 0.489 | 9.0% |
| S126 | named_projection_16 / autocommit / preencoded_utf8 | 2.610 → 2.638 | 0.568 → 0.557 | 1.908 → 1.845 | 0.024 → 0.023 | 0.507 → 0.498 | 9.6% |
| S127 | named_projection_64 / held_read / string | 10.920 → 11.240 | 2.176 → 2.154 | 7.062 → 6.862 | 0.031 → 0.035 | 1.515 → 1.402 | 9.8% |
| S128 | named_projection_64 / held_read / preencoded_utf8 | 10.874 → 11.279 | 2.328 → 2.213 | 7.131 → 6.798 | 0.033 → 0.036 | 1.482 → 1.435 | 10.3% |
| S129 | named_projection_64 / autocommit / string | 10.920 → 11.240 | 2.176 → 2.154 | 7.062 → 6.862 | 0.031 → 0.035 | 1.515 → 1.402 | 9.8% |
| S130 | named_projection_64 / autocommit / preencoded_utf8 | 10.874 → 11.279 | 2.328 → 2.213 | 7.131 → 6.798 | 0.033 → 0.036 | 1.482 → 1.435 | 10.3% |
| S131 | table_query_24_indexes / held_read / string | 0.621 → 0.596 | 0.236 → 0.222 | 0.479 → 0.467 | 0.030 → 0.031 | 4.079 → 3.959 | 4.1% |
| S132 | table_query_24_indexes / held_read / preencoded_utf8 | 0.617 → 0.587 | 0.203 → 0.220 | 0.475 → 0.455 | 0.030 → 0.032 | 4.049 → 4.008 | 3.6% |
| S133 | table_query_24_indexes / autocommit / string | 0.621 → 0.596 | 0.236 → 0.222 | 0.479 → 0.467 | 0.030 → 0.031 | 4.079 → 3.959 | 4.1% |
| S134 | table_query_24_indexes / autocommit / preencoded_utf8 | 0.617 → 0.587 | 0.203 → 0.220 | 0.475 → 0.455 | 0.030 → 0.032 | 4.049 → 4.008 | 3.6% |
| S135 | first_statement_long_tail / held_read / string | 0.364 → 0.332 | 0.069 → 0.082 | 0.194 → 0.168 | 0.031 → 0.043 | 0.009 → 0.009 | 6.2% |
| S136 | first_statement_long_tail / held_read / preencoded_utf8 | 0.368 → 0.360 | 0.089 → 0.074 | 0.185 → 0.177 | 0.034 → 0.035 | 0.009 → 0.009 | 8.5% |
| S137 | first_statement_long_tail / autocommit / string | 0.364 → 0.332 | 0.069 → 0.082 | 0.194 → 0.168 | 0.031 → 0.043 | 0.009 → 0.009 | 6.2% |
| S138 | first_statement_long_tail / autocommit / preencoded_utf8 | 0.368 → 0.360 | 0.089 → 0.074 | 0.185 → 0.177 | 0.034 → 0.035 | 0.009 → 0.009 | 8.5% |
| S139 | first_statement_late_unicode_tail / held_read / string | 0.339 → 0.327 | 0.152 → 0.070 | 0.176 → 0.214 | 0.031 → 0.054 | 0.009 → 0.009 | 13.3% |
| S140 | first_statement_late_unicode_tail / held_read / preencoded_utf8 | 0.375 → 0.351 | 0.072 → 0.098 | 0.185 → 0.179 | 0.032 → 0.034 | 0.009 → 0.009 | 7.2% |
| S141 | first_statement_late_unicode_tail / autocommit / string | 0.339 → 0.327 | 0.152 → 0.070 | 0.176 → 0.214 | 0.031 → 0.054 | 0.009 → 0.009 | 13.3% |
| S142 | first_statement_late_unicode_tail / autocommit / preencoded_utf8 | 0.375 → 0.351 | 0.072 → 0.098 | 0.185 → 0.179 | 0.032 → 0.034 | 0.009 → 0.009 | 7.2% |
| S143 | first_statement_long_tail_read_sql / held_read / string / full SQL materialized | 0.364 → 0.332 | 0.069 → 0.082 | 0.194 → 0.168 | 0.031 → 0.043 | 0.009 → 0.009 | 6.2% |
| S144 | first_statement_long_tail_read_sql / held_read / preencoded_utf8 / full SQL materialized | 0.368 → 0.360 | 0.089 → 0.074 | 0.185 → 0.177 | 0.034 → 0.035 | 0.009 → 0.009 | 8.5% |
| S145 | first_statement_long_tail_read_sql / autocommit / string / full SQL materialized | 0.364 → 0.332 | 0.069 → 0.082 | 0.194 → 0.168 | 0.031 → 0.043 | 0.009 → 0.009 | 6.2% |
| S146 | first_statement_long_tail_read_sql / autocommit / preencoded_utf8 / full SQL materialized | 0.368 → 0.360 | 0.089 → 0.074 | 0.185 → 0.177 | 0.034 → 0.035 | 0.009 → 0.009 | 8.5% |
| S147 | first_statement_quoted_semicolon_tail / held_read / string | 0.269 → 0.226 | 0.075 → 0.098 | 0.083 → 0.076 | 0.023 → 0.024 | 0.009 → 0.009 | 8.1% |
| S148 | first_statement_quoted_semicolon_tail / held_read / preencoded_utf8 | 0.242 → 0.237 | 0.080 → 0.076 | 0.118 → 0.088 | 0.027 → 0.033 | 0.009 → 0.009 | 9.9% |
| S149 | first_statement_quoted_semicolon_tail / autocommit / string | 0.269 → 0.226 | 0.075 → 0.098 | 0.083 → 0.076 | 0.023 → 0.024 | 0.009 → 0.009 | 8.1% |
| S150 | first_statement_quoted_semicolon_tail / autocommit / preencoded_utf8 | 0.242 → 0.237 | 0.080 → 0.076 | 0.118 → 0.088 | 0.027 → 0.033 | 0.009 → 0.009 | 9.9% |
| S186 | scan / prepare | 0.460 → 0.368 | 0.160 → 0.157 | 0.371 → 0.324 | 0.025 → 0.026 | 0.134 → 0.138 | 11.9% |
| S188 | aggregate / prepare | 0.674 → 0.732 | 0.444 → 0.483 | 0.950 → 0.974 | 0.041 → 0.044 | 1.605 → 1.945 | 11.4% |
| S190 | sort_top100 / prepare | 0.459 → 0.467 | 0.209 → 0.225 | 0.396 → 0.368 | 0.029 → 0.031 | 0.783 → 0.835 | 9.9% |
| S192 | join / prepare | 0.747 → 0.746 | 0.500 → 0.503 | 1.624 → 1.511 | 4.602 → 4.416 | 0.498 → 0.499 | 6.1% |
| S194 | left_join / prepare | 0.720 → 0.696 | 0.558 → 0.536 | 1.410 → 1.221 | 0.176 → 0.154 | 1.715 → 1.679 | 11.7% |
| S196 | full_join / prepare | 0.660 → 0.758 | 0.588 → 0.472 | 1.399 → 1.239 | 0.119 → 0.129 | 1.600 → 1.647 | 12.9% |
| S198 | distinct_collation / prepare | 0.334 → 0.342 | 0.174 → 0.153 | 0.255 → 0.445 | 0.026 → 0.029 | 1.027 → 0.773 | 8.7% |
| S200 | covering_range / prepare | 0.614 → 0.613 | 0.283 → 0.342 | 0.653 → 0.621 | 0.029 → 0.029 | 1.800 → 1.760 | 8.0% |
| S202 | expression_index / prepare | 0.377 → 0.376 | 0.138 → 0.143 | 0.333 → 0.320 | 0.023 → 0.023 | 1.149 → 1.217 | 6.2% |
| S204 | partial_index / prepare | 0.502 → 0.496 | 0.193 → 0.189 | 0.527 → 0.502 | 0.025 → 0.024 | 1.509 → 1.525 | 6.4% |
| S206 | or_in / prepare | 0.578 → 0.653 | 0.270 → 0.274 | 0.513 → 0.496 | 0.029 → 0.070 | 2.671 → 2.596 | 6.3% |
| S208 | correlated_subquery / prepare | 0.726 → 0.751 | 0.238 → 0.300 | 1.657 → 1.655 | 0.037 → 0.037 | 2.426 → 2.279 | 4.5% |
| S210 | derived_table / prepare | 0.962 → 1.055 | 0.707 → 0.735 | 1.774 → 1.653 | 0.735 → 0.747 | 1.876 → 1.811 | 11.3% |
| S212 | union_all / prepare | 0.622 → 0.654 | 0.368 → 0.417 | 0.776 → 0.769 | 0.029 → 0.030 | 1.744 → 1.554 | 9.9% |
| S214 | intersect / prepare | 0.648 → 0.652 | 0.446 → 0.436 | 0.825 → 0.767 | 0.029 → 0.032 | 2.659 → 2.561 | 9.2% |
| S216 | cte_materialized / prepare | 1.287 → 1.320 | 0.943 → 0.884 | 2.968 → 2.796 | 1.592 → 1.631 | 2.149 → 2.173 | 10.3% |
| S218 | recursive_cte / prepare | 0.926 → 0.928 | 0.953 → 0.999 | 2.168 → 2.168 | 0.028 → 0.030 | 1.199 → 1.234 | 17.2% |
| S220 | window_rank / prepare | 0.873 → 0.868 | 0.380 → 0.338 | 1.236 → 1.175 | 0.040 → 0.042 | 1.021 → 1.180 | 10.1% |
| S222 | window_frame / prepare | 1.023 → 1.040 | 0.433 → 0.441 | 1.200 → 1.195 | 0.040 → 0.037 | 1.067 → 0.961 | 10.8% |
| S224 | core_text / prepare | 0.924 → 0.939 | 0.592 → 0.630 | 1.112 → 1.113 | 0.033 → 0.034 | 0.743 → 0.752 | 16.4% |
| S226 | core_numeric / prepare | 0.759 → 0.757 | 0.615 → 0.631 | 1.188 → 1.193 | 0.032 → 0.033 | 0.731 → 0.709 | 17.5% |
| S228 | concat / prepare | 0.453 → 0.451 | 0.395 → 0.390 | 0.491 → 0.471 | 0.029 → 0.031 | 0.292 → 0.292 | 21.4% |
| S230 | unicode / prepare | 0.675 → 0.650 | 0.617 → 0.623 | 1.215 → 1.182 | 0.035 → 0.033 | 0.664 → 0.637 | 18.1% |
| S232 | format_integer / prepare | 0.429 → 0.417 | 0.253 → 0.254 | 0.516 → 0.527 | 0.031 → 0.029 | 0.342 → 0.343 | 14.4% |
| S234 | format_real / prepare | 0.478 → 0.470 | 0.437 → 0.413 | 0.526 → 0.515 | 0.031 → 0.031 | 0.323 → 0.329 | 22.0% |
| S236 | date_parse / prepare | 0.683 → 0.673 | 0.505 → 0.511 | 0.765 → 0.733 | 0.030 → 0.030 | 0.435 → 0.438 | 19.1% |
| S238 | date_format / prepare | 0.495 → 0.483 | 0.358 → 0.356 | 0.485 → 0.480 | 0.029 → 0.030 | 0.384 → 0.391 | 18.5% |
| S240 | date_diff / prepare | 0.499 → 0.501 | 0.420 → 0.429 | 0.640 → 0.624 | 0.035 → 0.033 | 0.336 → 0.334 | 19.8% |
| S242 | json_text_extract / prepare | 0.484 → 0.477 | 0.411 → 0.419 | 0.634 → 0.599 | 0.030 → 0.030 | 0.331 → 0.335 | 19.8% |
| S244 | jsonb_extract / prepare | 0.474 → 0.488 | 0.413 → 0.433 | 0.597 → 0.596 | 0.030 → 0.030 | 0.328 → 0.333 | 20.4% |
| S246 | json_operators / prepare | 0.397 → 0.389 | 0.200 → 0.204 | 0.322 → 0.327 | 0.022 → 0.020 | 0.479 → 0.477 | 12.1% |
| S248 | json_construct / prepare | 0.569 → 0.571 | 0.445 → 0.450 | 0.710 → 0.710 | 0.030 → 0.031 | 0.388 → 0.385 | 18.7% |
| S250 | jsonb_construct / prepare | 0.554 → 0.553 | 0.434 → 0.442 | 0.741 → 0.685 | 0.029 → 0.029 | 0.426 → 0.425 | 18.2% |
| S252 | json_validate / prepare | 0.582 → 0.621 | 0.398 → 0.421 | 0.834 → 0.812 | 0.030 → 0.029 | 0.387 → 0.387 | 16.4% |
| S254 | json5 / prepare | 0.501 → 0.504 | 0.471 → 0.485 | 0.570 → 0.581 | 0.031 → 0.031 | 0.333 → 0.343 | 22.6% |
| S256 | json_mutate / prepare | 0.611 → 0.600 | 0.542 → 0.562 | 0.812 → 0.805 | 0.032 → 0.029 | 0.370 → 0.368 | 20.7% |
| S258 | jsonb_mutate / prepare | 0.609 → 0.609 | 0.487 → 0.508 | 0.791 → 0.791 | 0.031 → 0.030 | 0.402 → 0.416 | 19.0% |
| S260 | json_patch / prepare | 0.350 → 0.354 | 0.222 → 0.224 | 0.366 → 0.359 | 0.030 → 0.028 | 0.267 → 0.265 | 15.2% |
| S262 | json_insert_array / prepare | 0.627 → 0.638 | 0.416 → 0.429 | 0.795 → 0.755 | 0.030 → 0.029 | 0.346 → 0.352 | 17.3% |
| S264 | json_pretty / prepare | 0.427 → 0.436 | 0.356 → 0.278 | 0.550 → 0.506 | 0.032 → 0.030 | 1.094 → 1.137 | 13.4% |
| S266 | json_aggregate / prepare | 0.749 → 0.730 | 0.442 → 0.517 | 1.549 → 1.508 | 0.039 → 0.035 | 1.731 → 1.771 | 9.4% |
| S268 | jsonb_aggregate / prepare | 0.784 → 0.742 | 0.513 → 0.513 | 1.543 → 1.508 | 0.037 → 0.035 | 1.693 → 1.730 | 10.7% |
| S270 | json_window / prepare | 0.835 → 0.849 | 0.377 → 0.391 | 1.263 → 1.138 | 0.039 → 0.083 | 0.896 → 0.864 | 10.4% |
| S272 | json_each / prepare | 0.890 → 0.963 | 0.660 → 0.702 | 3.193 → 2.909 | 4.138 → 4.028 | 0.575 → 0.609 | 6.8% |
| S274 | json_tree / prepare | 0.976 → 0.941 | 0.687 → 0.690 | 3.256 → 2.727 | 3.282 → 3.257 | 0.683 → 0.659 | 7.5% |
| S276 | jsonb_each / prepare | 0.430 → 0.443 | 0.265 → 0.280 | 1.529 → 1.372 | 0.043 → 0.042 | 1.071 → 1.127 | 7.5% |
| S278 | jsonb_tree / prepare | 0.430 → 0.444 | 0.278 → 0.278 | 1.497 → 1.414 | 0.042 → 0.042 | 1.024 → 1.080 | 7.8% |
| S280 | pragma_tables / prepare | 0.618 → 0.633 | 0.376 → 0.329 | 1.010 → 0.854 | 0.047 → 0.045 | 1.180 → 1.105 | 11.0% |
| S282 | pragma_indexes / prepare | 0.647 → 0.741 | 0.499 → 0.437 | 1.987 → 1.732 | 0.044 → 0.044 | 1.355 → 1.429 | 10.5% |
| S409 | math_numeric / prepare | 1.045 → 1.032 | 1.224 → 1.195 | 1.558 → 1.512 | 0.036 → 0.039 | 0.704 → 0.677 | 25.6% |
| S411 | math_transcendental / prepare | 0.923 → 0.934 | 0.767 → 0.769 | 1.384 → 1.388 | 0.038 → 0.039 | 0.619 → 0.629 | 19.5% |
| S413 | median_unsorted / prepare | 0.322 → 0.323 | 0.186 → 0.213 | 0.530 → 0.463 | 0.036 → 0.034 | 1.179 → 1.142 | 7.6% |
| S415 | median_table_scan / prepare | 0.341 → 0.344 | 0.179 → 0.173 | 0.530 → 0.512 | 0.032 → 0.033 | 0.610 → 0.599 | 9.6% |
| S417 | median_covering_filtered / prepare | 0.596 → 0.607 | 0.239 → 0.226 | 0.699 → 0.669 | 0.035 → 0.033 | 1.334 → 1.373 | 7.6% |
| S419 | median_distinct / prepare | 0.380 → 0.350 | 0.181 → 0.182 | 0.553 → 0.546 | 0.035 → 0.033 | 1.103 → 1.180 | 7.4% |
| S421 | median_expression / prepare | 0.575 → 0.590 | 0.453 → 0.463 | 0.998 → 1.017 | 0.040 → 0.037 | 1.856 → 1.853 | 11.0% |
| S423 | median_index_range / prepare | 0.404 → 0.472 | 0.201 → 0.209 | 0.701 → 0.628 | 0.036 → 0.032 | 1.284 → 1.243 | 7.1% |
| S425 | aggregate_covering_control / prepare | 0.549 → 0.553 | 0.392 → 0.398 | 1.256 → 1.122 | 0.039 → 0.038 | 1.679 → 1.829 | 9.5% |
| S427 | percentiles_unsorted / prepare | 0.708 → 0.714 | 0.613 → 0.610 | 1.292 → 1.268 | 0.039 → 0.039 | 2.108 → 2.153 | 12.4% |
| S429 | percentiles_grouped / prepare | 0.634 → 0.698 | 0.483 → 0.491 | 1.086 → 1.026 | 0.040 → 0.039 | 1.648 → 1.546 | 11.8% |
| S431 | median_sliding_32 / prepare | 0.722 → 0.724 | 0.271 → 0.450 | 1.067 → 1.032 | 0.044 → 0.040 | 0.902 → 0.809 | 8.3% |
| S433 | percentiles_sliding_128 / prepare | 1.168 → 1.156 | 0.619 → 0.682 | 2.207 → 2.194 | 0.059 → 0.043 | 1.150 → 1.081 | 11.3% |
| S435 | json_filtered_key / prepare | 0.721 → 0.735 | 0.595 → 0.543 | 2.525 → 2.292 | 2.896 → 2.984 | 0.472 → 0.462 | 8.0% |
