# Managed SQL front end

The front end uses the SQLite 3.54.0 grammar pinned in this repository. Production
parsing and expression execution are managed C#; the native library is used only
by differential tests and paired benchmarks.

## Source mapping and generation

| Managed component | Pinned upstream reference |
| --- | --- |
| `SqlTokenizer` and generated keyword inventory | `src/tokenize.c`, generated `keywordhash.h` in `sqlite3.c` |
| `SqlGrammar.Generated.cs` and shift/reduce driver | `src/parse.y`, `tool/lemon.c`, `tool/lempar.c` |
| `SqlCompleteness` | `src/complete.c`, including the 3.54 `sqlite3_incomplete` packed status |
| Expression records, parser and name scopes | Expression actions in `parse.y`; binding rules in `resolve.c` and `expr.c` |
| `SqlSemanticValidator` | Prepare-time resolution/authorization; default-function checks in `build.c` |
| `ExpressionRuntime` | Scalar VDBE operations and the first SQL slice's functions/aggregates |
| `SqliteNumeric.Round` | `func.c` round, `util.c` decimal conversion and `printf.c` rounding |

Run `python3 tools/parser/generate.py --verify-lemon` to regenerate the C# tables.
Run with `--check --verify-lemon` to verify reproducibility without changing the
output. The generator compiles the pinned Lemon program in a temporary directory,
runs it against a copied, unmodified `parse.y`, and compares every emitted action,
lookahead, shift/reduce/default, fallback and production table with the released
amalgamation. No generated intermediate files enter `vendor/`.

`generate-functions.py` emits a separate prepare-time catalog from the verified
reference build: argument counts, scalar/aggregate classification and deterministic
flags for 126 registered function names. It verifies the pinned source ID and
version before generation; `--check` verifies the artifact. This metadata does not
claim that every function already has a managed implementation. The local build
verification checks both generated artifacts.

The generated artifact contains all 412 default grammar productions, 600 states
and 147 keywords. Precedence, fallback and wildcard behavior therefore follow the
pinned grammar. Reduction actions construct an owned syntax tree; expression and
schema semantics are explicit C# code. Recognizing a grammar production does not
mean its execution is implemented: advanced query planning, window execution and
the remaining functions retain their later milestone boundaries.

## Public contracts

`SqlParser.Parse` consumes the first nonempty statement, including a terminating
semicolon when present. `ParsedSqlStatement.TailOffset` and token ranges count
UTF-8 bytes. Trigger bodies retain internal semicolons; quoted identifiers,
comments and literal contents do not create statement boundaries. A NUL byte
terminates SQL input. Leading empty statements are skipped. `SqlParseException`
reports the result code and SQLite-style error offset; semantic errors without
an associated byte range report `-1`.

Named variables reuse case-sensitive parameter names. Numbered variables may
create gaps, anonymous variables follow the highest assigned slot, and the first
name assigned to an explicitly numbered slot wins. SQL length, variable number
and parser depth limits are checked before execution. Prepare also validates
expression depth, result-column count, function argument and trigger-body step
limits. `VdbeOperations` limits the emitted managed program and reports `NoMemory`
when exceeded. This compact VM has different instruction counts and allocation
growth from native VDBE, so the exact threshold for a given SQL statement differs.

`ExpressionParser.Parse(tokens, ref index)` translates the validated token stream
into immutable expression records. It preserves SQLite precedence, row values,
parameters, casts, collations, CASE, comparison/null semantics, IN/BETWEEN,
subqueries and trigger RAISE. Row-value UPDATE assignments preserve shared tuple/subquery
ownership so the right-hand side is evaluated once per source row. Aggregate ordering, FILTER and window clauses are
retained in the expression model; window execution belongs to M8.

`SqlNameScope` resolves local names before correlated outer references, detects
ambiguity, respects aliases and uses ASCII-only identifier folding. Affinity and
collation metadata remain attached to resolved columns, with explicit COLLATE
overrides and CAST/unary-plus affinity rules.

## Prepare and execution

The command compiler validates schema bindings before producing a managed
program. SELECT names, correlated references, DML target columns, ordered UPSERT conflict clauses, and functions in
DEFAULT/generated expressions participate in prepare-time authorization.
`READ` authorization returning `Ignore` rewrites the corresponding value to NULL;
`Deny` prevents preparation. Prepared subqueries retain their validated lexical
scope and authorization decisions. Double-quoted tokens remain identifiers; the
excluded double-quoted-string fallback is not introduced by expression parsing.

Runtime expressions use `SqlValue` for numeric conversion, integer overflow,
storage-class ordering and built-in collation behavior. Boolean expressions use
three-valued logic. Comparison affinity is applied separately from arithmetic
conversion. Scalar subqueries use managed compiled SELECT plans, and OLD/NEW
references resolve against the active trigger frame.

The implementation includes only the scalar and aggregate functions needed by
the first SQL slice and its schema semantics. M9 remains responsible for the
complete retained function inventory, including JSON and full date/time support.
The syntax tree and expression model preserve later grammar families without a
native execution fallback.

## Verification and performance

`SqlParserTests` exercises every major retained grammar family, native parameter
names/numbers, UTF-8 tails and error offsets, malformed literals and numeric
separators, limits, quoted/special names and complete/incomplete state behavior.
`SqlSemanticTests` covers ambiguous/correlated resolution, aliases, prepare-time
failure, authorization and limits. `SqlExpressionRuntimeTests` compares storage
classes and values against the pinned engine, including null propagation,
affinity, collations, row comparisons, arithmetic boundaries, rounding and
aggregate behavior.

`PumaDB.SqlBench` measures paired prepare/finalize, prepared primary-key lookup,
batched inserts and individual NORMAL/FULL commits. Its report keeps raw paired
samples, managed allocation counts, GC counts, source hash and the native build
metadata. Slowdown is managed median elapsed time divided by the pinned native
median. Native work is batched in C to avoid a per-row managed/native wrapper
penalty. A separate tokenizer diagnostic has no slowdown value because SQLite
does not export an equivalent standalone tokenizer API.

The [M4–M7 report](../performance/performance-m4-m7.md) records the measured ratios, allocation
costs, raw sample ranges and verification results for the delivered implementation.
