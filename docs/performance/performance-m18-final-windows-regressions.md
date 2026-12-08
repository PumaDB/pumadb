# M18 Windows regression review

[Final report](performance-m18.md). Original counts remain **76 / 135 / 231 / 320 / 441**, with Windows `HAS_MOVED` unavailable in the denominator of 448.

| Identity | Lost thresholds | Managed change % | Native-ratio change % | Assessment |
| --- | --- | ---: | ---: | --- |
| m5-prepare :: table_point_query / held_read / string | None; flag | +14.16 / +9.93 | +15.16 / +11.16 | Primary +14.2/+9.9%; follow-up +16.1/-6.2%. Identical final binaries change -8.4/-6.9%, and an identical UTF-8 point control flags +23.2/+9.3%. Allocation rises 2520 to 2528 B/prepare and collection placement changes. Preserve this measured small ownership cost; no stable >10% throughput regression is established. |
| m5-prepare :: table_query_24_indexes / autocommit / preencoded_utf8 | below1.2x | +39.20 / -6.09 | +36.29 / -6.46 | One-process +39.2%, other -6.1%; full preparation follow-up has no repeated >10% flag. Keep the lost 1.2x pass. |
| builtins :: core_numeric / execute | below1.2x | +8.34 / +0.47 | +7.56 / +0.40 | Primary +8.3/+0.5%, a one-pair boundary crossing. Numeric implementation is unchanged; preserve the 1.2x loss. |
| builtins :: unicode / execute | below2.0x | +17.37 / -0.24 | +17.46 / -0.05 | Primary +17.4/-0.2%, no repeated increase; preserve the 2x loss and original samples. |
| builtins :: json_validate / execute | below2.0x | +9.87 / +2.98 | +8.92 / +3.02 | Primary +9.9/+3.0%, below the repeated-significant rule. Preserve the 2x loss; other JSON gains do not restore it. |
| builtins :: json_aggregate / execute | below2.0x | +9.95 / +1.96 | +9.43 / +2.31 | Primary +9.95/+2.0%, below the repeated-significant rule. Preserve the 2x loss and original allocation/GC evidence. |
| builtins :: jsonb_each / execute | None; flag | +8.03 / +4.96 | +5.26 / +7.66 | Primary +8.0/+5.0% (second unrounded value 4.96%), with repeated native-relative +5.3/+7.7%. Keep this smaller watchpoint. |
| extensions :: fts5 / snippet / memory / one batch transaction | below1.6x | -0.15 / +0.79 | -0.44 / +1.04 | Managed -0.15/+0.79%, a small native-relative crossing of 1.6x. Full extension follow-up remains separate; keep the lost pass. |
| fts-merge :: step-column / WAL/NORMAL | below1.6x | +23.97 / +3.00 | +25.82 / -0.25 | Primary +24.0/+3.0%, not repeated; request geometry and completion retain separate controls. Keep the 1.6x loss. |
| fts-merge :: default-inserts-full / WAL/FULL | below2.0x | +8.30 / +8.73 | +9.78 / +8.46 | Primary +8.3/+8.7%, then +0.3/-1.5% in the full-family follow-up. Keep the primary 2x loss and FULL commit watchpoint; no durability policy changes. |

Original 447 measured plus one unavailable identity, denominator 448. No follow-up restores a lost pass.
Default RTREE changing update is +20.8/+57.7% in the primary common history, +1.3/+5.7% in the full watchlist follow-up. Identical final binaries show +11.2/-3.3%. Runtime-history variation is observed; no specific tiering event is inferred without tracing.
Untiered common FULL commits have managed -1.1/+2.9% but native-relative +5.6/+6.9%; preserve the ratio flag. Point reads and indexed writes have no repeated >5% flag under either runtime.
The native-input audit proves the two Linux-only helper edits preprocess identically on Windows; exact archived input and library hashes are retained. No oracle rebuild or production source change was needed.

The machine review (`benchmarks/results/m18-final-windows-qualification.json`) retains full times, ratios, allocations and all separate histories.
