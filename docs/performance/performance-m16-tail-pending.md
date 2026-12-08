# M16 pending-posting feasibility experiment

This serial explicit test uses one warmup and three reversed pairs per input/order. It models one term, 8,192 writes, four positions, tombstones, 512 savepoint writes and rollback, followed by the existing graph-consuming flush boundary. It is not SQL/native acceptance; no SQLite slowdown is claimed. Production keeps its current pending representation.

The graph directly consumes the tokenizer-owned list. The prototype appends delta bytes plus a latest-offset map and then materializes the graph needed by current consumers. The span-input rows are an aspirational producer contract, not an optimization already present in tokenization.

| Input / rowids | Append graph → packed, ms | Undo graph → packed, ms | Materialize graph → packed, ms | Complete graph → packed, ms | Complete allocation graph → packed, B | Logical charge graph → packed, B | Packed byte capacity, B |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Owned list / ascending | 8.095 → 1.323 | 0.449 → 0.117 | 0.000 → 3.962 | 8.558 → 5.423 | 1,213,072 → 2,631,512 | 444,928 → 275,072 | 131,072 |
| Owned list / permuted | 7.557 → 1.320 | 0.512 → 0.129 | 0.000 → 3.710 | 8.073 → 5.156 | 1,213,072 → 2,631,512 | 444,928 → 283,264 | 131,072 |
| Owned list / reused | 3.515 → 1.213 | 0.361 → 0.321 | 0.000 → 0.428 | 3.875 → 1.961 | 811,664 → 1,271,280 | 55,616 → 103,047 | 131,072 |
| Future span / ascending | 8.094 → 0.929 | 0.454 → 0.098 | 0.000 → 3.969 | 8.548 → 5.019 | 1,213,072 → 1,893,896 | 444,928 → 275,072 | 131,072 |
| Future span / permuted | 7.644 → 1.141 | 0.517 → 0.112 | 0.000 → 3.699 | 8.166 → 5.011 | 1,213,072 → 1,893,896 | 444,928 → 283,264 | 131,072 |
| Future span / reused | 3.662 → 0.938 | 0.377 → 0.107 | 0.000 → 0.429 | 4.040 → 1.475 | 811,664 → 533,664 | 55,616 → 103,047 | 131,072 |

Append throughput alone would give the wrong admission result: the producer and current flush boundary determine allocation and ownership costs. Reused rowids retain dead encoded bytes until compaction, while rollback must restore both offsets and the prior byte length. Logical charge above is a model estimate, not actual retained managed heap size.

Integration requires a span producer, packed query/flush consumers, bounded dead-byte reclamation and nested savepoint/flush/native-exchange proof. The experiment checks replacement/tombstone contents, extreme signed rowids and rollback charge but does not supply those production proofs.

The earlier prototype and direct-input receipts remain available. The latter overlapped the end of C8 qualification and is excluded from timing claims. This final receipt ran after the build finished, without another test or benchmark.

Final raw measurements (`benchmarks/results/m16-tail-pending-final.json`) · [Experimental test](../../tests/PumaDB.Tests/M16PendingExperiment.cs)
