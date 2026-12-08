#!/usr/bin/env python3
"""Fail-closed reconciliation of original goldens, native observations and owners."""
import argparse
import ast
import collections
import functools
import hashlib
import json
from pathlib import Path
import re
import fts_contracts

ROOT = Path(__file__).resolve().parents[2]
STATE = ROOT / "tests/PumaDB.SqliteParityTests/UpstreamM19"
ADAPTATIONS = {
    "Native statement pointers mapped to owned opaque handles; SQL, bindings, rows, status and original assertions remain independently observed",
    "Tcl prepared-statement cache disabled; each SQL command uses an owned prepared statement",
    "Tcl 8.5 infinity spelling normalized for json101-20.2/20.3; raw observations and IEEE bits retained",
}
FIXTURE_ADAPTATIONS = {
    "Mixed FTS writers use matching production lock and reserved-page offsets; the independent native original keeps the tester.tcl geometry":
        {"test/fts4merge3.test"},
    "Replay all 82 original SQLite blob inputs captured after fts5corrupt3-31.1; preserve 72 lengths of 2829 and ten of 3000, complete bytes, SQL and goldens":
        {"ext/fts5/test/fts5corrupt3.test"},
    "FTS corruption random inputs use the pinned SQLite ChaCha20 zero-seed algorithm and exact short-request consumption order; all original lengths and endian-specific corruption assertions remain":
        {"test/fts3corrupt4.test"},
    "FTS fixture random inputs use the pinned SQLite ChaCha20 zero-seed algorithm and exact short-request consumption order; all original lengths and endian-specific assertions remain":
        {"test/fts3corrupt4.test", "ext/fts5/test/fts5vocab2.test"},
    "FTS5 corruption reader fixture installs complete pinned-native shadow tables built from every actual original document; both engines then mutate identical native pages and retain full original assertions":
        {"ext/fts5/test/fts5corrupt2.test", "ext/fts5/test/fts5corruptA.test", "ext/fts5/test/fts5corrupt3.test"},
    "Owned FTS4 fixture enables SQLITE_TEST nodesize control; the requested size governs actual leaf writing and merging, and remains unavailable on ordinary connections":
        {"test/fts3corrupt.test", "test/fts3corrupt2.test", "test/fts3corrupt3.test", "test/fts3corrupt4.test", "test/fts3atoken.test", "test/fts3atoken2.test", "test/fts4check.test", "test/fts3comp1.test", "test/fts3defer3.test", "test/fts3prefix2.test",
         "test/fts4docid.test", "test/fts4lastrowid.test", "test/fts4noti.test", "test/fts4umlaut.test",
         "test/fts3sort.test", "test/fts4intck1.test", "test/fts4record.test",
         "test/fts3prefix.test", "test/fts3tok1.test", "test/fts4incr.test",
         "test/fts4growth.test", "test/fts4growth2.test", "test/fts4merge.test", "test/fts4merge5.test", "test/fts4merge4.test", "test/fts4merge3.test", "test/fts4opt.test", "test/fts4unicode.test", "test/fts3corrupt5.test", "test/fts3corrupt6.test", "test/fts3corrupt7.test", "test/fts3fuzz001.test", "test/fts3query.test", "test/fts3defer2.test",
         "test/fts3aa.test", "test/fts3ab.test", "test/fts3ac.test", "test/fts3ad.test",
         "test/fts3ae.test", "test/fts3af.test", "test/fts3ag.test", "test/fts3ah.test",
         "test/fts3ai.test", "test/fts3aj.test", "test/fts3ak.test", "test/fts3al.test",
         "test/fts3am.test", "test/fts3an.test", "test/fts3ao.test", "test/fts3b.test",
         "test/fts3c.test", "test/fts3d.test", "test/fts3e.test", "test/fts3f.test",
         "test/fts3aux1.test", "test/fts3aux2.test", "test/fts3conf.test", "test/fts3drop.test",
         "test/fts3dropmod.test", "test/fts3first.test", "test/fts3integrity.test", "test/fts3join.test",
         "test/fts3matchinfo.test", "test/fts3misc.test", "test/fts3near.test", "test/fts3rank.test",
         "test/fts4aa.test", "test/fts4content.test", "test/fts4langid.test", "test/fts4rename.test",
         "test/fts4upfrom.test", "test/fts4onepass.test", "test/fts4min.test", "test/fts-9fd058691.test", "test/fts3auto.test", "test/fts3expr.test", "test/fts3expr2.test", "test/fts3expr3.test", "test/fts3expr4.test", "test/fts3expr5.test", "test/fts3offsets.test", "test/fts3snippet2.test"},
    "The original zero-valued FTS grammar switch matches PumaDB's fixed basic FTS4 profile; enhanced grammar is not silently enabled":
        {"test/fts3auto.test", "test/fts3matchinfo.test", "test/fts3expr.test", "test/fts3expr2.test", "test/fts3expr3.test", "test/fts3expr4.test", "test/fts3expr5.test", "test/fts3offsets.test", "test/fts3snippet2.test", "test/fts3query.test", "test/fts3defer2.test", "test/fts3corrupt4.test", "test/fts3corrupt6.test"},
    "FTS4 incremental-reader comparison switches the real managed selective/deferred reader to its full-index fallback; original Genesis, rowid bounds, all timing repetitions and descending 10000-row phrase controls are retained":
        {"test/fts4incr.test"},
    "FTS fixture uses seed-one xorshift64* for SQL random inputs on both engines; original document counts, full signed rowid range, mutation loops and independently computed goldens are retained":
        {"ext/fts5/test/fts5bigid.test", "ext/fts5/test/fts5origintext5.test", "ext/fts5/test/fts5secure3.test"},
    "FTS5 prefix declaration equivalence saves and restores the real test VFS entropy stream; every original document and within-engine shadow-content checksum remains unchanged":
        {"ext/fts5/test/fts5prefix.test"},
    "Corrupt FTS images use an owned memory VFS with the original bytes and WAL header conversion; validation occurs when the original SQL accesses damage, while public Deserialize keeps its separate eager validation contract":
        {"test/fts3fuzz001.test", "test/fts3corrupt4.test", "test/fts3corrupt7.test", "ext/fts5/test/fts5corrupt3.test", "ext/fts5/test/fts5corrupt5.test", "ext/fts5/test/fts5corruptB.test"},
    "Corrupt images use an owned memory VFS with the original bytes and WAL header conversion; validation occurs when the original SQL accesses damage, while public Deserialize keeps its separate eager validation contract":
        {"test/fts3fuzz001.test", "test/fts3corrupt4.test", "test/fts3corrupt7.test", "ext/fts5/test/fts5corrupt3.test", "ext/fts5/test/fts5corrupt5.test", "ext/fts5/test/fts5corruptB.test"},
    "Existing FTS3 image declarations connect through the retained shared FTS4 posting reader with docsize disabled; the original image bytes remain unchanged and ordinary connections have no FTS3 module":
        {"test/fts3fuzz001.test", "test/fts3corrupt4.test", "test/fts3corrupt7.test"},
    "FTS corruption fixtures map EXTRA_SCHEMA_CHECKS to an owned connection switch for early rootpage checks; the original damaged image and all subsequent reader checks remain intact":
        {"test/fts3corrupt4.test", "test/fts3corrupt7.test"},
    "The next owned FTS corruption image uses the requested reserved-page location; operating-system lock offsets and ordinary database options remain unchanged":
        {"ext/fts5/test/fts5corruptB.test"},
    "FTS corrupt-table drop executes the original data/config repair and DROP through the owned API, restoring DEFENSIVE even on failure":
        {"ext/fts5/test/fts5corrupt8.test"},
    "Null failed-open Blob result has no owner to dispose": {"test/e_blobopen.test", "test/e_blobclose.test"},
    "Raw open maps to TryOpen and an owned Database or immutable ErrorInfo; failed results never masquerade as live connections, and close uses TryClose for live owners": {"test/capi3.test", "test/capi3c.test", "test/capi3e.test"},
    "Native failed-open pathname maps to an owned missing parent on both engines; actual open status, OS error and subsequent cleanup remain observed": {"test/capi3.test", "test/capi3c.test"},
    "Pinned non-codec sqlite3_key prelude has no encryption effect; the managed owner remains open and the complete following close-busy and statement schedule executes": {"test/capi3.test", "test/capi3c.test"},
    "bind static text fixture maps to an owned copy of the same input; native original static lifetime runs independently and managed ownership survival has dedicated API assertions": {"test/bind.test", "test/bindxfer.test"},
    "bestindexC series input uses the actual bounded managed virtual fixture; original IN-list constraints, joins, ranges and ordering remain unchanged": {"test/bestindexC.test"},
    "tabfunc01 uses owned series and typed-array input fixtures; all original constraints, bounds, mutations and SQL populations remain independently executed": {"test/tabfunc01.test"},
    "enc sole UTF16BE test comparator converts actual UTF8 callback bytes through public SQLite-compatible UTF16 utilities; no encoding-preference registry is simulated": {"test/enc.test"},
    "intreal imposter fixture aliases actual table/index roots with transient untyped metadata; original records, full boundary values and SQL remain unchanged": {"test/intreal.test"},
    "test_func registration boundaries use actual managed null-callback, arity and UTF-8 name checks; separate scalar/aggregate/window methods prevent the five invalid native callback combinations; the maximum-name/arity function is registered and queried unchanged": {"test/func.test"},
    "Tcl 8.5 infinity list spelling normalized for reviewed func/json501 numeric goldens; raw observations and IEEE bits retained": {"test/func.test", "test/func9.test", "test/json501.test"},
    "exists multi-client helper preserves separate OS-process and in-process permutations; every child executes the selected engine and all child SQL, typed rows, errors and counters are merged into the owning original assertion": {"test/exists.test", "test/busy2.test", "ext/fts5/test/fts5multiclient.test"},
    "savepoint6 nosync fixture uses WAL NORMAL; all four complete 1000-iteration savepoint and mutation schedules, original random inputs and Tcl model/integrity goldens remain unchanged": {"test/savepoint6.test"},
    "indexexpr2-3.3.3 retains exact indexed search and group-sort graph with the actual managed covering qualifier; native original graph and populated SQL/work controls remain independent": {"test/indexexpr2.test"},
    "sort4 helper retains native original C validation and maps managed partial stepping, early finalization and LIMIT replay to owned public statements; every consumed typed row and both original SQL strings are observed":
        {"test/sort4.test"},
    "attach2 soft-limit prelude saves and restores the actual managed buffer limit; native malloc totals and spill thresholds are not equated":
        {"test/attach2.test"},
    "attachment/sort soft-limit prelude saves and restores the actual managed buffer limit; native malloc totals and spill thresholds are not equated":
        {"test/attach2.test", "test/sort.test"},
    "sort fixture uses an actual 10240-byte managed query budget for the native 10-page PMA prelude; representation-specific run sizes are not equated and all original workloads remain complete":
        {"test/sort.test", "test/sort2.test", "test/sort4.test"},
    "sort native global mutex permutations have no managed ABI equivalent; the managed engine retains its normal synchronization and every original SQL/thread-limit workload executes":
        {"test/sort.test"},
    "sort fake native heap pointer is excluded as allocator ABI; managed records keep their normal ownership and the complete repeated SQL workload still executes":
        {"test/sort.test", "test/sort4.test"},
    "sort native sorter-only mmap threshold has no managed counterpart; managed bounded run files use their ordinary read path and every original SQL assertion remains retained":
        {"test/sort.test", "test/sort3.test"},
    "whereD reviewed private counters reset instrumentation; original SQL executes and named WAL owners verify covering versus table access, typed rows, bounded work and rollback": {"test/whereD.test"},
    "misc8 eval fixture executes all statements and cells with native separator, NULL, recursion-depth and direct-only contracts; original reentrant SQL and error goldens remain unchanged": {"test/misc8.test"},
    "where reviewed search-counter assertions reset native-only instrumentation; every original SQL executes and named WAL owners check actual bounded access and full-scan work":
        {"test/where.test"},
    "index-11.1 reviewed private search-counter reset retains all 50 inserts and the original query; independent WAL owners check actual indexed access, reset and rollback":
        {"test/index.test"},
    "schema test_collate registers/removes the public UTF-8 callback; original SQL tests invalidation and never invokes an encoding-specific comparison":
        {"test/schema.test"},
    "expridx1 imposter fixture aliases an existing index root with transient parsed WITHOUT ROWID metadata; all original index mutations execute through ordinary SQL and storage":
        {"test/expridx1.test"},
    "misc6 native static-nbytes binding maps to an owned managed UTF-8 prefix of the exact requested byte length; original hex8/hex16 conversion and step/column phases remain retained":
        {"test/misc6.test"},
    "misc6 hex8/hex16 fixtures retain test1.c byte caps, NUL termination and low-byte UTF-16 formatting through public managed value conversion":
        {"test/misc6.test"},
    "minmax2 resets native-only search instrumentation before its retained SQL assertions; separate counter owners verify actual extrema and full-scan work without fabricating a native count":
        {"test/minmax2.test"},
    "whereL does not invoke test1 registration functions; supported value callbacks are registered and all original builtins and constant-propagation SQL remain unchanged":
        {"test/whereL.test"},
    "rowvaluevtab/nulls1 echo fixture uses actual leading-index constraints, owned bound backing statements and single-column ordering; native query text and SQL assertions remain retained":
        {"test/rowvaluevtab.test", "test/nulls1.test"},
    "rowvalue5 invokes original Tcl xConnect/xBestIndex/xFilter callbacks; index-info constraints and owned filter SQL use actual managed planning and cursor APIs":
        {"test/rowvalue5.test", "test/vtabL.test", "test/fts4content.test", "test/bestindex1.test", "test/bestindex2.test", "test/bestindex3.test", "test/bestindex4.test", "test/bestindex5.test", "test/bestindex6.test", "test/bestindex7.test", "test/bestindex8.test", "test/bestindex9.test", "test/bestindexA.test", "test/bestindexB.test", "test/bestindexC.test", "test/bestindexD.test", "test/bestindexE.test", "test/bestindexF.test", "test/bestindexG.test", "ext/expert/expert1.test"},
    "Reviewed SQL-only optimizer permutations replace the actual supported managed mask; all-off and single-on do not claim unmapped native bits or return a fabricated native mask":
        {"test/join2.test", "test/window1.test", "test/unionall.test", "test/where3.test", "test/selectB.test", "test/transitive1.test", "test/tkt-18458b1a.test", "test/tkt-a7debbe0.test"},
    "alterqf five legacy string spellings use standard literals only in reviewed setup; exact SQL hashes and WAL owners retain native rename schema, constraints, indexes and trigger behavior":
        {"test/alterqf.test"},
    "alterqf DQS controls apply only to excluded private quote-fix calls and the reviewed five-literal strict fixture; public SQL and original rename golden remain retained":
        {"test/alterqf.test"},
    "alter2 raw legacy format writes retain modern format 4 and increment the actual schema cookie; original SQL and short-record/default/callback goldens remain unchanged":
        {"test/alter2.test"},
    "alter2 header reads inspect actual checkpointed WAL bytes; native original format goldens are retained and legacy-only boundaries have separate modern owners":
        {"test/alter2.test"},
    "alter3 legacy format enable omitted only in reviewed assertions; all original SQL executes and separate WAL owners verify checkpointed modern format 4, rows, errors and counters":
        {"test/alter3.test"},
    "Legacy ALTER file-header oracle retains original native journal setup; managed connections use WAL and legacy header assertions require individual exclusions and modern SQL owners":
        {"test/alter2.test", "test/alter3.test"},
    "autoindex1 native global warning registration is omitted only around excluded assertion 113; no managed log value is fabricated and all SQL plus real automatic-index work remains retained":
        {"test/autoindex1.test"},
    "autoindex4 excluded native all-off control disables every supported managed rewrite; exact native mask and unchanged SQL goldens have separate WAL owners, not an invented mask equivalent":
        {"test/autoindex4.test"},
    "delete/temptable closed-file reset removes orphaned WAL sidecars only after explicit main-file deletion; original read-only permissions, SQL and goldens remain unchanged":
        {"test/delete.test", "test/temptable.test"},
    "indexexpr1 legacy index fixture changes only six reviewed literal spellings; exact SQL hashes and original plus strict WAL owners retain every index, mutation and counter":
        {"test/indexexpr1.test"},
    "indexexpr1 DQS enable is confined to the reviewed expression-index fixture; subsequent strict SQL and subtype cases remain retained":
        {"test/indexexpr1.test"},
    "types3 value-conversion callbacks call public managed text/integer/real accessors and return the original immutable value; native Mem flags are not fabricated":
        {"test/types3.test", "test/func5.test", "test/intreal.test", "test/bind.test"},
    "types3-1.1 Tcl 8.5 format string internal tag normalized to the newer empty tag; raw tag and SQL TEXT result retained":
        {"test/types3.test"},
    "eval test_eval fixture uses a connection-local managed callback, original first-statement/first-cell execution, finalization errors and nested-call guard":
        {"test/eval.test"},
    "analyze7 wholenumber fixture retains all 256 original rows and index-specific ANALYZE statements with the tested native bounds and coercions":
        {"test/analyze7.test"},
    "whereF legacy JSON path spelling replaced only in the two reviewed correlated fixtures; exact SQL hashes and independent original/strict WAL owners required":
        {"test/whereF.test"},
    "coveridxscan global setting applies the actual covering-scan disable mask to every reopened managed connection and cannot be overridden by a local enable":
        {"test/coveridxscan.test"},
    "index6/index7 wholenumber input uses a test-only managed virtual table with original native bounds, coercions, rowids and order consumption; full populations and SQL goldens remain unchanged":
        {"test/index6.test", "test/index7.test", "test/percentile.test", "test/memdb.test"},
    "test_window callbacks use owned managed window registrations and original Tcl state, text arguments and text results; native pointer misuse remains excluded":
        {"test/window5.test"},
    "test_window sumint uses actual integer-only Step, Inverse, Value and Finish callbacks; aggregate-only sum replacement retains its window rejection":
        {"test/window5.test"},
    "orderby7 retained FTS4 setup preserves all original MATCH, DISTINCT and join SQL; native originals and exact replacement hashes have independent WAL owners":
        {"test/orderby7.test"},
    "check legacy CHECK string spelling replaced only in the two reviewed literals; original and strict SQL hashes plus independent WAL owners required":
        {"test/check.test"},
    "check DQS enable is confined to the reviewed two-literal CHECK fixture; every subsequent strict SQL assertion remains retained":
        {"test/check.test"},
    "e_fkey legacy ALTER setting omitted only in reviewed stateful assertions; original native legacy schema and retained modern rename/reset have independent WAL owners":
        {"test/e_fkey.test"},
    "attach exclusive-reader fixture uses WAL attach/detach; native rollback-lock goldens and independent WAL visibility owners remain required":
        {"test/attach.test"},
    "attach long URI fixture retains the original full filename and mutations with private cache; native shared-cache golden has an independent retained owner":
        {"test/attach.test"},
    "upsert1 legacy count_changes setting omitted only in reviewed stateful assertions; original native count rows and retained mutation rows/counters have independent WAL owners":
        {"test/upsert1.test"},
    "delete legacy count_changes settings omitted only in reviewed stateful assertions; exact SQL hashes and original-native plus modern WAL owners preserve every mutation, loop, row and counter":
        {"test/delete.test"},
    "where7 legacy count_changes result has a modern WAL owner; the exact original mutation schedule still executes and preserves subsequent changes counters":
        {"test/where7.test"},
    "insert2/update legacy count_changes settings omitted only in reviewed stateful assertions; exact SQL hashes and original-native plus modern WAL owners preserve every mutation, row, error and counter":
        {"test/insert2.test", "test/update.test"},
    "insert2 reviewed count_changes default reset executes an empty managed batch; exact native reset, adjacent assertion anchors, no rows and unchanged counters remain checked":
        {"test/insert2.test"},
    "select1 reviewed naming-default reset executes an empty managed batch; exact native reset, adjacent assertion anchors, no rows and unchanged counters remain checked":
        {"test/select1.test"},
    "select1 legacy column-name settings omitted only in reviewed assertions; independent original and modern owners preserve SQL, typed rows, labels and errors":
        {"test/select1.test"},
    "Internal affinity(column) fixture observes actual resolved managed column metadata; other internal functions and expression shapes remain unavailable":
        {"test/returning1.test", "test/subquery.test"},
    "select7 legacy empty string spelling replaced by single quotes only in the reviewed stateful assertion; exact original/replacement SQL hashes and independent WAL owners required":
        {"test/select7.test"},
    "select7 DQS enable is confined to the reviewed legacy-spelling fixture; following strict SQL executes normally":
        {"test/select7.test"},
    "join legacy quoted input replaces only the eleven reviewed pa literals; exact SQL hashes and native-original plus strict WAL owners retain all rows, counters and outer-join results":
        {"test/join.test"},
    "join DQS enable is confined to the reviewed eleven-literal fixture; adjacent strict SQL remains retained":
        {"test/join.test"},
    "schema4 retained FTS4 fixture executes the reviewed replacement SQL; original FTS3 goldens and stateful trigger/counter behavior have separate WAL owners":
        {"test/schema4.test"},
    "Connection-local optimizer disable mask controls real managed flattening, push-down, transitive, covering-scan and skip-scan paths; unmapped masks fail closed":
        {"test/selectB.test", "test/selectD.test", "test/transitive1.test", "test/unionall.test", "test/window1.test", "test/windowpushd.test", "test/coveridxscan.test", "test/orderby2.test", "test/skipscan1.test", "test/join2.test", "test/autoindex4.test", "test/where3.test"},
    "Connection-local optimizer disable mask controls real managed flattening, group-order, push-down, transitive, covering-scan and skip-scan paths; unmapped masks fail closed":
        {"test/selectB.test", "test/selectD.test", "test/transitive1.test", "test/unionall.test", "test/window1.test", "test/windowpushd.test", "test/coveridxscan.test", "test/orderby2.test", "test/skipscan1.test", "test/join2.test", "test/autoindex4.test", "test/where3.test", "test/eqp.test", "test/orderby1.test", "test/tkt-18458b1a.test", "test/tkt-a7debbe0.test"},
    "with6 order-by-subquery off matches the managed planner's existing refusal to infer outer ordering from a derived input; real sort/work controls remain separate":
        {"test/with6.test"},
    "with6 order-by-subquery off disables actual managed derived-order reuse; the original SQL, output ordering and native optimizer control are retained":
        {"test/with6.test"},
    "indexexpr2 explain assertion retains its exact table and three-index setup; independent WAL owners verify native Open roots and actual managed page writes":
        {"test/indexexpr2.test"},
    "indexexpr2 optional explain module is not installed; individually reviewed opcode assertions have native goldens and independent real-work owners":
        {"test/indexexpr2.test"},
    "with2 series input uses a test-only managed virtual table with native hidden-bound and signed-step semantics; original CTE SQL and goldens remain unchanged":
        {"test/with2.test"},
    "join8 series input uses the tested bounded managed virtual fixture; all eight 256-row populations and original outer-join assertions remain unchanged":
        {"test/join8.test"},
    "laststmtchanges literal exec_printf executes the complete batch and returns observed column names, cells, NULL spelling and SQL errors; format substitutions remain unmapped":
        {"test/laststmtchanges.test"},
    "types empty rekey prelude leaves the already-unencrypted database unchanged in both pinned non-codec engines; encryption and keyed calls remain unsupported":
        {"test/types.test"},
    "types record-size helpers traverse actual managed B-tree payloads through an independent pager and read cursor; original full integer, REAL, NULL and overflow-record goldens remain unchanged":
        {"test/types.test"},
    "with2 do_xfer_test resets native-only transfer instrumentation; managed SQL executes and named counter inspections have semantic/work equivalents":
        {"test/with2.test"},
    "select2 reviewed search-counter assertions reset native-only instrumentation; every original SQL executes and named owners check actual managed access work":
        {"test/select2.test"},
    "intpkey reviewed search-counter assertions reset native-only instrumentation; every original SQL executes and named owners check actual managed access work":
        {"test/intpkey.test"},
    "rowid PRNG controls save and restore an independent test-only VFS entropy stream; original inserts, every collision iteration and SQLITE_FULL golden execute unchanged":
        {"test/rowid.test"},
    "rowid reviewed search-counter assertions reset native-only instrumentation; all original SQL executes and named owners verify actual indexed-join work":
        {"test/rowid.test"},
    "altertab Tcl module invokes the original xConnect callback and maps absent xRename to catalog-only rename; scan/update helpers remain unmapped":
        {"test/altertab.test"},
    "echo schema/count fixture: test8.c backing declaration, owned rowid scan and non-pattern rename; mutations and callback logs remain unmapped":
        {"test/altercol.test", "test/altertab.test", "test/count.test", "test/fkey2.test", "test/without_rowid3.test"},
    "schema2 test_collate registers/removes the public UTF-8 callback; original SQL never invokes an encoding-specific comparison":
        {"test/schema2.test"},
    "misc1 batch-atomic guard is false for the WAL-only managed profile; the complete cwd transaction schedule remains enabled and journal-file observations have a named WAL equivalent":
        {"test/misc1.test"},
    "misc1 legacy column naming is omitted only in the reviewed original batch; complete prefix and native golden plus modern default labels, rows and WAL transactions have named owners":
        {"test/misc1.test"},
    "where8-5.1 disables only the optional native lookaside arena; all original wide-column SQL and lifetime assertions execute with ordinary managed allocation":
        {"test/where8.test"},
    "where8 reviewed private counters reset instrumentation; original SQL executes and named WAL owners verify indexed joins, scan visits, sorts, typed rows and bounded growth":
        {"test/where8.test"},
    "Native lookaside disabled in SQL-only prelude; managed allocations retain their normal lifetime and no arena counters are claimed":
        {"test/autoinc.test", "test/schema3.test", "test/triggerE.test", "test/exists.test", "test/busy2.test", "ext/fts5/test/fts5multiclient.test"},
    "Reviewed exact-plan exclusion retains original SQL and Tcl word-list golden inside its assertion":
        {"test/values.test", "test/count.test", "test/with3.test", "test/unionall2.test", "test/widetab1.test", "test/indexedby.test", "test/with1.test", "test/with6.test", "test/rowvalue4.test", "test/windowB.test", "test/subquery.test", "test/in4.test", "test/whereN.test", "test/pushdown.test", "test/selectA.test", "test/join5.test", "test/autoindex3.test", "test/autoindex1.test", "test/update.test", "test/whereL.test", "test/skipscan1.test", "test/tpch01.test", "test/bloom1.test", "test/orderbyB.test", "test/eqp.test", "test/where9.test", "test/cost.test"},
    "colname legacy naming settings/getters omitted only in reviewed assertions; complete original prefix, CREATE VIEW, typed rows and default metadata have independent WAL owners":
        {"test/colname.test"},
    "INTERNAL_FUNCTIONS control: named private helper assertions excluded; surrounding public SQL retained":
        {"test/alter.test", "test/altertab.test", "test/alterqf.test", "test/expr.test", "test/fkey2.test", "test/without_rowid3.test"},
    "DQS enable control: named read-only legacy assertions excluded; all adjacent strict SQL remains retained":
        {"test/expr.test", "test/window6.test"},
    "Tcl infinity spelling normalized for literal-2.3/2.4/3.4; raw observations and IEEE bits retained":
        {"test/literal.test"},
    "randstr fixture: seed=1 LCG32, test_func.c alphabet and 0..999 length bounds; original full populations retained on both engines":
        {"test/insert3.test", "test/trigger9.test", "test/index5.test", "test/trans.test", "test/savepoint2.test", "test/incrblob.test", "test/interrupt.test", "test/memdb.test"},
    "memdb random fixture uses seed-zero signed LCG64 on both engines; all nine growth and rollback iterations, full signatures and 256 random-order deletions remain unchanged":
        {"test/memdb.test"},
    "savepoint2 random fixture uses seed-zero signed LCG64 on both engines; all twenty nested rollback schedules, row predicates and complete hash/integrity checks remain unchanged":
        {"test/savepoint2.test"},
    "echo schema fixture: test8.c backing-table declaration and connection-local registration; scans and mutations fail closed":
        {"test/altercol.test"},
    "INTERNAL_FUNCTIONS control: private rename function assertion explicitly excluded; default public inaccessibility retained":
        {"test/altercol.test"},
    "DQS enable control: isolated legacy altercol-22.0 occurrence 2 excluded; following reset restores the native default profile":
        {"test/altercol.test"},
}


def sha(path):
    with path.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


def require(condition, message):
    if not condition:
        raise ValueError(message)


def digest_object(value):
    return hashlib.sha256(json.dumps(value, sort_keys=True, separators=(",", ":")).encode()).hexdigest()


@functools.lru_cache(maxsize=512)
def error_number(name):
    if isinstance(name, int):
        return name
    if isinstance(name, str) and name.isdecimal():
        return int(name)
    header = (ROOT / "vendor/sqlite/amalgamation/sqlite3.h").read_text()
    definitions = dict(re.findall(r"^#define\s+(SQLITE_\w+)\s+([^\n]+)", header, re.M))
    def expand(symbol):
        value = definitions[symbol].split("/*", 1)[0].strip()
        return "(" + re.sub(r"\bSQLITE_\w+\b", lambda m: expand(m[0]), value) + ")"
    expression = ast.parse(expand(name), mode="eval")
    allowed = (ast.Expression, ast.Constant, ast.BinOp, ast.BitOr, ast.LShift, ast.Add, ast.Sub)
    require(all(isinstance(n, allowed) for n in ast.walk(expression)), "Invalid native error expression")
    return eval(compile(expression, "sqlite3.h error constant", "eval"), {"__builtins__": {}})


def events(path):
    result = [json.loads(line) for line in path.read_text().split("\n") if line]
    require([e["sequence"] for e in result] == list(range(1, len(result) + 1)), "Event sequence gap/duplicate")
    require(result and result[-1]["kind"] == "complete" and result[-1]["status"] == "passed", "Incomplete or failed source execution")
    require(not any(e["kind"] in ("unsupported", "source-error", "transport-error") for e in result), "Unmapped helper or worker/source failure")
    return result


def normalized_root(value, fixture_root):
    variants = [(fixture_root, '/')]
    if re.match(r'^[A-Za-z]:[\\/]', fixture_root) or fixture_root.startswith('\\\\'):
        native = fixture_root.replace('/', '\\')
        variants += [(native, '\\'), (native.replace('\\', '\\\\'), '\\\\'),
                     (fixture_root.replace('\\', '/'), '/')]
    binary = isinstance(value, bytes)
    marker = b'${FIXTURE}' if binary else '${FIXTURE}'
    slash = b'/' if binary else '/'
    for root, separator in variants:
        if binary:
            root, separator = root.encode(), separator.encode()
        if value == root:
            return marker
        value = value.replace(root + separator, marker + slash)
    return value


def normalized(value, fixture_root=None):
    if isinstance(value, list):
        return [normalized(v, fixture_root) for v in value]
    if isinstance(value, dict):
        if fixture_root and value.get('Type')=='text-utf8':
            data=normalized_root(bytes.fromhex(value['Value']),fixture_root)
            return {k:(data.hex().upper() if k=='Value' else normalized(v,fixture_root)) for k,v in value.items() if k!='Bytes'}
        # Cell.Bytes is a transport budget estimate, never a SQL observation.
        return {k: normalized(v, fixture_root) for k, v in value.items() if not (k == "Bytes" and "Type" in value)}
    if fixture_root and isinstance(value, str):
        # Isolated workers must have different absolute directories. Preserve
        # every relative filename and raw receipt, including path-valued cells.
        return normalized_root(value, fixture_root)
    return value


def sort4_runtime_prelude(trace, cases, rules, source):
    if not any(r['normalizations'] == ['sort4-runtime-prelude'] for r in rules): return trace
    require(source == 'test/sort4.test' and [c['id'] for c in cases] ==
            ['sort4-init001','sort4-init002','sort4-1'] + ['sort4-2.'+str(i) for i in range(2,9)],
            'Original complete sorter permutation changed')
    selected = [(i,d) for i,(k,n,d) in enumerate(trace) if k=='sql-start' and n=='' and
                d['sql'] in ('PRAGMA compile_options',"SELECT strftime('%s')")]
    require(len(selected)==3 and [d['sql'] for _,d in selected] ==
            ['PRAGMA compile_options',"SELECT strftime('%s')","SELECT strftime('%s')"],
            'Original sorter feature guard or timeout observations changed')
    removed=set(); times=[]
    for at,call in selected:
        require(call['connection']=='db' and call['parameters']==[], 'Sorter prelude connection/parameters changed')
        indices=[]
        for i in range(at+1,len(trace)):
            k,n,d=trace[i]
            if k=='sql-end':
                require(n=='' and d['call']==call['call'] and d['tclCode']==0, 'Unfinished sorter guard')
                break
            require(k=='typed-row' and n=='' and d['call']==call['call'] and len(d['row'])==1
                    and d['row'][0]['Type']=='text-utf8', 'Sorter guard row shape changed')
            indices.append(i)
        require(indices,'Missing sorter guard result')
        texts=[bytes.fromhex(trace[i][2]['row'][0]['Value']).decode('utf-8') for i in indices]
        if call['sql']=='PRAGMA compile_options':
            require(all(trace[i][2]['columns']==['compile_options'] for i in indices)
                    and len(set(texts))==len(texts) and all(texts)
                    and 'MAX_WORKER_THREADS=8' in texts and not any('MAX_WORKER_THREADS=0' in t for t in texts),
                    'Native/managed worker capability guard changed')
            trace[indices[0]][2]['row'][0]['Value']='${WORKER_THREADS_ENABLED}'
            removed.update(indices[1:])
        else:
            require(len(indices)==1 and trace[indices[0]][2]['columns']==["strftime('%s')"]
                    and re.fullmatch(r'[0-9]{10}',texts[0]), 'Sorter timeout row changed')
            times.append(int(texts[0]))
            trace[indices[0]][2]['row'][0]['Value']='${CURRENT_EPOCH_SECONDS}'
    require(times[1]>=times[0], 'Original zero-timeout loop did not terminate normally')
    return [row for i,row in enumerate(trace) if i not in removed]


def original_row_orders(trace, cases, rules, source):
    """Normalize only original helper sorting or independently random order."""
    selected=[r for r in rules if r['normalizations'] in (['helper-sorted-select-rows'],['random-row-permutations'],['random-blob-sorted-rows'],['checksummed-random-sort-rows'],['sort4-random-payloads'])]
    if not selected:return trace
    wanted={name for rule in selected for name in rule['ids']}
    owners=collections.defaultdict(list)
    starts=collections.defaultdict(list)
    positions=collections.defaultdict(list)
    for case in cases:
        if case['id'] in wanted:owners[case['id']].append(case)
    for i,(kind,name,detail) in enumerate(trace):
        if name not in wanted:continue
        if kind=='sql-start':starts[name].append(detail)
        elif kind=='typed-row':positions[name,detail['call']].append(i)
    for rule in selected:
        checksum_population = None
        for name in rule['ids']:
            require(len(owners[name])==1,'Missing or duplicated original row-order owner')
            owner=owners[name][0];calls=starts[name]
            if rule['normalizations']==['sort4-random-payloads']:
                shapes={'sort4-2.2':(1000,100,[0,3,4]),'sort4-2.3':(100000,1000,[0,3,4]),
                        'sort4-2.4':(100000,1000,[0,2,3,4,5,6]),'sort4-2.5':(100000,100000,[1]),
                        'sort4-2.6':(100000,10,[1]),'sort4-2.7':(10000,10000,[1]),
                        'sort4-2.8':(100000,10000,[0,3,4])}
                require(source=='test/sort4.test' and name in shapes and owner['expected']=='' and owner['line']==174
                        and sha_text(owner['command'])==rule['commandSha256'][name] and len(calls)==10,
                        'Original repeated sort4 helper schedule changed')
                count,take,columns=shapes[name]
                names=['a']+['c'+str(c) for c in columns]+['b']
                sql='SELECT a, '+','.join(names[1:-1])+f', b FROM t1 WHERE rowid<={count} ORDER BY a;\n'+\
                    f'SELECT a FROM t1 WHERE rowid<={count} ORDER BY a LIMIT {take}'
                for call in calls:
                    require(call['sql']==sql and call['parameters']==[] and call['connection']=='db',
                            'Original sort4 query pair changed')
                    indices=positions[name,call['call']]
                    require(len(indices)==2*take,'Sort4 partial/full row population changed')
                    integers=[]
                    for ordinal,i in enumerate(indices):
                        row=trace[i][2];cells=row['row'];first=ordinal<take
                        require(row['columns']==(names if first else ['a']) and len(cells)==(len(names) if first else 1)
                                and cells[0]['Type']=='integer' and re.fullmatch(r'[0-9]+',cells[0]['Value'])
                                and 0<=int(cells[0]['Value'])<1000000000,'Sort4 integer types, bounds or labels changed')
                        value=int(cells[0]['Value'])
                        if first:
                            require(cells[-1]==cells[0] and (not integers or value>=integers[-1]),
                                    'Sort4 endpoint equality or ordering failed')
                            integers.append(value)
                            for cell,column in zip(cells[1:-1],columns):
                                length=4<<column
                                require(cell['Type']=='blob' and re.fullmatch('[0-9A-F]{'+str(2*length)+'}',cell['Value']),
                                        'Sort4 complete random payload length/type changed')
                                cell['Value']='${RANDOM_BLOB_'+str(length)+'_BYTES}'
                        else:
                            require(value==integers[ordinal-take],'Sort4 LIMIT replay integer sequence changed')
            elif rule['normalizations']==['checksummed-random-sort-rows']:
                setup=[d for k,n,d in trace if k=='sql-start' and n=='sort3-1.0']
                require(source=='test/sort3.test' and rule['ids']==['sort3-1.1','sort3-1.2']
                        and owner['expected']=='' and owner['line']==56
                        and sha_text(owner['command'])==rule['commandSha256'] and len(calls)==1
                        and calls[0]['sql']==' SELECT * FROM t11 ORDER BY b ' and calls[0]['parameters']==[]
                        and calls[0]['connection']=='db' and len(setup)==1
                        and sha_text(setup[0]['sql'])==rule['setupSqlSha256'] and setup[0]['parameters']==[],
                        'Original checksummed sorter schedule changed')
                indices=positions[name,calls[0]['call']]
                require(len(indices)==256,'Missing complete original checksummed population')
                population=[];previous=''
                for i in indices:
                    row=trace[i][2]
                    require(row['columns']==['a','b'] and len(row['row'])==2
                            and row['row'][0]['Type']=='blob' and re.fullmatch(r'[0-9A-F]{10000}',row['row'][0]['Value'])
                            and row['row'][1]['Type']=='text-utf8', 'Original checksum payload shape changed')
                    payload=bytes.fromhex(row['row'][0]['Value'])
                    i1,i2=1,2
                    for at in range(0,len(payload),2):
                        a,b=payload[at:at+2]
                        i1=((i2<<3)+(a if a<128 else a-256)) & 0x7fffffff
                        i2=((i1<<3)+(b if b<128 else b-256)) & 0x7fffffff
                    checksum=f'{i1} {i2}'
                    require(row['row'][1]['Value']==checksum.encode().hex().upper() and checksum>=previous,
                            'Original checksum or sorter order failed')
                    previous=checksum;population.append((row['row'][0]['Value'],checksum))
                    # PRNG bytes differ independently. Retain every original
                    # byte in the receipt and verify its checksum/order here,
                    # before canonicalizing only this random representation.
                    row['row']=[dict(Type='blob',Value='${CHECKED_RANDOM_5000_BYTES}'),
                                dict(Type='text-utf8',Value='${DERIVED_CHECKSUM}')]
                if checksum_population is not None:
                    require(population==checksum_population,'Sorter configuration changed the stored population')
                checksum_population=population
            elif rule['normalizations']==['random-blob-sorted-rows']:
                setup=[d for k,n,d in trace if k=='sql-start' and n=='orderby1-8.2']
                require(source=='test/orderby1.test' and name=='orderby1-8.3' and owner['expected']=='5000'
                        and sha_text(owner['command'])==rule['commandSha256'] and len(calls)==1
                        and calls[0]['sql']==' SELECT * FROM t1 ORDER BY a, b ' and calls[0]['parameters']==[]
                        and calls[0]['connection']=='db' and len(setup)==1
                        and sha_text(setup[0]['sql'])==rule['setupSqlSha256'] and setup[0]['parameters']==[],
                        'Original random-blob sort schedule changed')
                indices=positions[name,calls[0]['call']]
                require(len(indices)==10000,'Missing original random-blob sort rows')
                previous=None;rank=-1
                for position,i in enumerate(indices):
                    row=trace[i][2]
                    require(row['columns']==['a','b'] and len(row['row'])==2
                            and row['row'][0]==dict(Type='integer',Value=str(position//5000))
                            and row['row'][1]['Type']=='blob' and re.fullmatch(r'[0-9A-F]{1000}',row['row'][1]['Value']),
                            'Original random-blob population, labels or types changed')
                    value=row['row'][1]['Value']
                    if position%5000==0:previous=None;rank=-1
                    require(previous is None or value>=previous,'Original BLOB sort order changed')
                    if previous!=value:rank+=1
                    previous=value
                    # Independent random bytes have no cross-engine golden.
                    # Retain their exact length, ordering, group cardinality
                    # and duplicate pattern; preserve raw bytes in receipts.
                    row['row'][1]['Value']='${SORTED_RANDOM_BLOB:'+str(rank)+'}'
            elif rule['normalizations']==['random-row-permutations']:
                require(source=='test/where2.test' and name=='where2-2.4' and owner['expected']=='1'
                        and sha_text(owner['command'])==rule['commandSha256'] and len(calls)==4
                        and [sha_text(c['sql']) for c in calls]==rule['sqlCallsSha256']
                        and all(c['parameters']==[] and c['connection']=='db' for c in calls)
                        and len({c['sql'] for c in calls[1:]})==1
                        and calls[1]['sql']=='SELECT * FROM x1, x2 WHERE x=1 ORDER BY random()',
                        'Original random-permutation schedule changed')
                require(not positions[name,calls[0]['call']],'Unexpected setup result')
                sequences=[]
                for call in calls[1:]:
                    indices=positions[name,call['call']]
                    require(len(indices)==50,'Missing original random-permutation rows')
                    rows=[trace[i][2] for i in indices]
                    require(all(r['columns']==['a','b','x'] and len(r['row'])==3
                                and all(c['Type']=='integer' for c in r['row'])
                                and r['row'][1:]==[dict(Type='integer',Value='1')]*2 for r in rows),
                            'Random-permutation labels/types/payload changed')
                    values=[int(r['row'][0]['Value']) for r in rows]
                    require(sorted(values)==list(range(1,51)),'Random-permutation population or multiplicity changed')
                    sequences.append(values)
                    ordered=sorted((dict(r) for r in rows),key=lambda r:int(r['row'][0]['Value']))
                    for i,row in zip(indices,ordered):trace[i]=(trace[i][0],name,row)
                require(sequences[0]!=sequences[1] and sequences[1]!=sequences[2],
                        'Original random() evaluation did not change adjacent permutations')
            elif source == 'test/descidx3.test':
                command = re.fullmatch(r'\s*lsort \[execsql \{(.*)\}\]\s*', owner['command'], re.S)
                require(name == 'descidx3-4.1' and command is not None and len(calls) == 1
                        and calls[0]['sql'] == command[1] and calls[0]['parameters'] == []
                        and calls[0]['connection'] == 'db' and owner['expected'] == '2 3 4 6 8',
                        'Original descending-index sorted helper changed')
                indices = positions[name, calls[0]['call']]
                rows = [trace[i][2] for i in indices]
                require(all(r['columns'] == ['i'] and len(r['row']) == 1
                            and r['row'][0]['Type'] == 'integer' for r in rows),
                        'Original descending-index row shape changed')
                require(sorted(int(r['row'][0]['Value']) for r in rows) == [2, 3, 4, 6, 8],
                        'Original descending-index complete multiset changed')
                ordered = sorted((dict(r) for r in rows), key=lambda r: int(r['row'][0]['Value']))
                for i, row in zip(indices, ordered): trace[i] = (trace[i][0], name, row)
            else:
                command=re.fullmatch(r'\s*count_steps_sort \{(.*)\}\s*',owner['command'],re.S)
                golden=re.fullmatch(r'(?:(\d+(?: \d+)*) )?scan 0 sort 0',owner['expected'].strip())
                require(source=='test/where7.test' and re.fullmatch(r'where7-2\.\d+\.[12]',name)
                        and command is not None and golden is not None and len(calls)==1
                        and calls[0]['sql']==command[1] and calls[0]['parameters']==[]
                        and calls[0]['connection']=='db' and re.match(r'^\s*SELECT a FROM t[23]\b',command[1])
                        and not re.search(r'\bORDER\s+BY\b',command[1],re.I),
                        'Original integer-sorting helper changed')
                indices=positions[name,calls[0]['call']];rows=[trace[i][2] for i in indices]
                require(all(r['columns']==['a'] and len(r['row'])==1 and r['row'][0]['Type']=='integer' for r in rows),
                        'Original sorted helper labels/types changed')
                values=[int(r['row'][0]['Value']) for r in rows]
                require(sorted(values)==[int(x) for x in (golden[1] or '').split()],
                        'Original sorted helper rows or multiplicity changed')
                ordered=sorted((dict(r) for r in rows),key=lambda r:int(r['row'][0]['Value']))
                for i,row in zip(indices,ordered):trace[i]=(trace[i][0],name,row)
    return trace


def prepared_multisets(trace, rules):
    """Retain full typed rows when an original helper compares unordered sets.

    Only contiguous, successful, read-only SELECT-* step calls qualify. Keep
    every SQL/counter event and reassign the sorted cells to their original row
    positions; duplicates, storage classes, labels and REAL bits stay exact.
    """
    index = 0
    while index < len(trace):
        kind, name, first = trace[index]
        rule = next((r for r in rules if r['normalizations'] in (['unordered-prepared-select-rows'],['unordered-rowid-select-rows'])
                     and (name in r['ids'] or not name and r.get('includeSetup'))), None)
        projection='rowid' if rule and rule['normalizations']==['unordered-rowid-select-rows'] else r'\*'
        if not rule or kind!='sql-start' or first.get('parameters')!=[] or not re.match(r'^\s*SELECT\s+'+projection+r'\s+FROM\s+',first['sql'],re.I) or re.search(r'\bORDER\s+BY\b',first['sql'],re.I):
            index += 1
            continue
        positions, counters, cursor = [], [], index
        valid = True
        while cursor < len(trace):
            k,n,start=trace[cursor]
            if k!='sql-start' or n!=name or start.get('sql')!=first['sql'] or start.get('parameters')!=[]:
                break
            cursor += 1
            while cursor<len(trace) and trace[cursor][0]=='typed-row':
                if trace[cursor][2]['call']!=start['call']: valid=False
                positions.append(cursor);cursor+=1
            if cursor>=len(trace) or trace[cursor][0]!='sql-end' or trace[cursor][2]['call']!=start['call']:
                valid=False;break
            end=trace[cursor][2]
            if end['tclCode'] or end['extended'] or end['error']:valid=False
            counters.append({k:v for k,v in end.items() if k!='call'})
            cursor+=1
        if valid and counters and all(c==counters[0] for c in counters):
            rows=sorted(({k:v for k,v in trace[p][2].items() if k!='call'} for p in positions),key=lambda r:json.dumps(r,sort_keys=True))
            for position,row in zip(positions,rows):
                kind,owner,old=trace[position]
                trace[position]=(kind,owner,row | dict(call=old['call']))
        index=max(index+1,cursor)
    return trace


def sorted_setup_multisets(trace, cases, rules):
    """Match an original lsort assertion to its immediately preceding SQL call.

    This is deliberately separate from general unordered SQL: each expanded
    assertion names the exact SQL hash, projection and original helper body.
    All counters and complete typed rows (including duplicates) are retained.
    """
    for rule in rules:
        if rule['normalizations'] != ['sorted-setup-select-rows']:
            continue
        require(set(rule.get('sqlSha256', {})) == set(rule['ids']), 'Incomplete sorted setup SQL review')
        for name in rule['ids']:
            owners = [case for case in cases if case['id'] == name]
            require(len(owners) == 1 and owners[0]['line'] == rule.get('line')
                    and owners[0]['command'].strip() == 'lsort -integer $result',
                    'Original sorted setup assertion changed')
            observations = [i for i, (kind, case, _) in enumerate(trace) if kind == 'observation' and case == name]
            require(len(observations) == 1, 'Sorted setup assertion did not execute exactly once')
            end = observations[0] - 1
            require(end >= 0 and trace[end][0:2] == ('sql-end', ''), 'Missing adjacent setup SQL completion')
            detail = trace[end][2]
            require(not detail['tclCode'] and not detail['extended'] and not detail['error'], 'Sorted setup SQL failed')
            start = end - 1
            while start >= 0 and trace[start][0] == 'typed-row':
                require(trace[start][1] == '' and trace[start][2]['call'] == detail['call']
                        and trace[start][2]['columns'] == rule.get('columns'), 'Sorted setup row ownership or projection changed')
                start -= 1
            require(start >= 0 and trace[start][0:2] == ('sql-start', ''), 'Missing adjacent setup SQL start')
            query = trace[start][2]
            require(query['call'] == detail['call'] and query.get('parameters') == []
                    and sha_text(query['sql']) == rule['sqlSha256'][name]
                    and re.match(r'^\s*SELECT\s+', query['sql'], re.I)
                    and not re.search(r'\b(?:ORDER\s+BY|LIMIT)\b', query['sql'], re.I), 'Sorted setup SQL or bindings changed')
            positions = range(start + 1, end)
            rows = sorted((trace[p][2] for p in positions), key=lambda row: json.dumps(row, sort_keys=True))
            for position, row in zip(positions, rows):
                trace[position] = ('typed-row', '', row)
    return trace


def bounded_timers(trace, cases, rules):
    for rule in rules:
        if rule['normalizations'] != ['bounded-timer-parameter']:
            continue
        for name in rule['ids']:
            owners = [case for case in cases if case['id'] == name]
            require(len(owners) == 1 and sha_text(owners[0]['command']) == rule.get('commandSha256'),
                    'Original bounded-time assertion changed')
            matches = 0
            for kind, case, detail in trace:
                if kind != 'sql-start' or case != name:
                    continue
                parameters = detail.get('parameters', [])
                timed = [p for p in parameters if p['Name'] == rule.get('parameter')]
                if sha_text(detail['sql']) != rule.get('sqlSha256'):
                    require(not timed, 'Timer parameter used by another SQL statement')
                    continue
                require(len(parameters) == len(timed) == 1, 'Missing or extra timer binding')
                cell = timed[0]['Value']
                require(cell['Type'] == 'integer' and re.fullmatch(r'[0-9]+', cell['Value'])
                        and 0 <= int(cell['Value']) < rule['upperExclusive'], 'Original time bound failed')
                # Preserve the raw duration in the hashed worker receipt. The
                # original SQL checks the same strict bound on each engine.
                cell['Value'] = '${DURATION_BELOW_' + str(rule['upperExclusive']) + '}'
                matches += 1
            require(matches == 1, 'Original timer query did not execute exactly once')
    return trace


def random_order_invariants(trace, cases, rules):
    for rule in rules:
        if rule['normalizations'] != ['random-order-invariant']:
            continue
        for name in rule['ids']:
            owners=[case for case in cases if case['id']==name]
            require(len(owners)==1 and sha_text(owners[0]['command'])==rule.get('commandSha256'),
                    'Original random-order assertion changed')
            starts=[d for k,n,d in trace if k=='sql-start' and n==name]
            require(len(starts)==1 and sha_text(starts[0]['sql'])==rule.get('sqlSha256')
                    and starts[0].get('parameters',[])==[], 'Random-order SQL or bindings changed')
            rows=[d for k,n,d in trace if k=='typed-row' and n==name]
            require(len(rows)==rule['rows'] and all(d['call']==starts[0]['call'] and d['columns']==['y']
                    and len(d['row'])==1 for d in rows), 'Random-order population or labels changed')
            cells=[d['row'][0] for d in rows]
            require(all(c['Type']=='integer' and re.fullmatch(r'-?[0-9]+',c['Value'])
                    and -(1<<63)<int(c['Value'])<(1<<63) for c in cells), 'Invalid random integer')
            values=[int(c['Value']) for c in cells]
            require((values==sorted(values))==rule['ordered'], 'Original random-order invariant failed')
            # Independent PRNG streams cannot match byte-for-byte. Verify the
            # original ordering relation on every typed row first, then retain
            # the duplicate pattern. Raw values remain in the hashed receipts.
            identities={}
            for cell,value in zip(cells,values):
                cell['Value']='${RANDOM_'+str(identities.setdefault(value,len(identities)))+'}'
    return trace


def random_rowid_invariants(trace, cases, rules, source):
    for rule in rules:
        if rule['normalizations'] != ['random-rowid-invariant']:
            continue
        ids = ['rowid-12.2'] + ['rowid-12.3.' + str(i) for i in range(1, 100)] + ['rowid-12.4']
        require(source == 'test/rowid.test' and rule['ids'] == ids,
                'Unreviewed random-rowid population')
        allocated = set()
        for index, name in enumerate(ids):
            owners = [c for c in cases if c['id'] == name]
            expected = r'/\d+ b 9223372036854775807 a/' if index == 0 else str(index) if index < 100 else '1 {database or disk is full}'
            require(len(owners) == 1 and owners[0]['expected'] == expected
                    and sha_text(owners[0]['command']) == rule['commandSha256'][name],
                    'Original random-rowid command or golden changed')
            starts = [d for k, n, d in trace if k == 'sql-start' and n == name]
            ends = [d for k, n, d in trace if k == 'sql-end' and n == name]
            rows = [d for k, n, d in trace if k == 'typed-row' and n == name]
            observations = [d for k, n, d in trace if k == 'observation' and n == name]
            require(len(starts) == len(ends) == (1 if index == 0 else 2)
                    and [sha_text(d['sql']) for d in starts] == rule['sqlCallsSha256'][name]
                    and all(d.get('parameters', []) == [] and d['connection'] == 'db' for d in starts)
                    and all(a['call'] == b['call'] and b['connection'] == 'db' for a, b in zip(starts, ends)),
                    'Random-rowid SQL, bindings or call identity changed')
            require(len(observations) == 1 and observations[0]['returnCode'] == 0,
                    'Missing random-rowid observation')
            if index:
                prime = ends[0]
                require(prime['tclCode'] == prime['extended'] == 0 and prime['error'] == ''
                        and prime['changes'] == prime['lastInsertRowId'] == 1
                        and prime['totalChanges'] == 3 * index, 'Collision priming mutation changed')
            end = ends[-1]
            if index == 100:
                require(not rows and end['tclCode'] == 1 and end['extended'] == 13
                        and end['error'] == 'database or disk is full' and end['changes'] == 0
                        and end['totalChanges'] == 300 and end['lastInsertRowId'] == 1
                        and observations[0]['value'] == expected, 'Collision exhaustion did not retain SQLITE_FULL and counters')
                continue
            value = end['lastInsertRowId']
            require(type(value) is int and 1 <= value <= 1 << 62 and value != 2 and value not in allocated
                    and end['tclCode'] == end['extended'] == 0 and end['error'] == ''
                    and end['changes'] == 1 and end['totalChanges'] == 3 * index + 1,
                    'Invalid, duplicate or uncommitted random rowid')
            allocated.add(value)
            require(all(d['call'] == starts[-1]['call'] for d in rows), 'Random-rowid result call changed')
            token = '${RANDOM_ROWID_' + str(index) + '}'
            if index == 0:
                require(len(rows) == 2 and all(d['columns'] == ['x', 'y'] for d in rows)
                        and rows[0]['row'] == [dict(Type='integer', Value=str(value)), dict(Type='text-utf8', Value='62')]
                        and rows[1]['row'] == [dict(Type='integer', Value=str((1 << 63) - 1)), dict(Type='text-utf8', Value='61')]
                        and observations[0]['value'] == str(value) + ' b 9223372036854775807 a',
                        'Initial random-rowid rows, order or ownership changed')
                rows[0]['row'][0]['Value'] = token
                observations[0]['value'] = token + ' b 9223372036854775807 a'
            else:
                require(len(rows) == 1 and rows[0]['columns'] == ['count(*)']
                        and rows[0]['row'] == [dict(Type='integer', Value=str(index))]
                        and observations[0]['value'] == str(index), 'Collision iteration population changed')
            # Only independent entropy values differ. Every original insert,
            # count, error, counter and collision iteration remains verified.
            end['lastInsertRowId'] = token
    return trace


def integrity_invariants(trace, cases, rules, backend):
    for rule in rules:
        if rule['normalizations'] != ['integrity-error-invariant']:
            continue
        for name in rule['ids']:
            owners = [case for case in cases if case['id'] == name]
            require(len(owners) == 1 and owners[0]['expected'] == '0'
                    and sha_text(owners[0]['command']) == rule.get('commandSha256'),
                    'Original corruption assertion changed')
            starts = [d for k, n, d in trace if k == 'sql-start' and n == name]
            require(len(starts) == 1 and starts[0]['sql'].strip() == 'PRAGMA integrity_check'
                    and starts[0].get('parameters', []) == [], 'Corruption SQL or bindings changed')
            positions = [i for i, (k, n, d) in enumerate(trace) if k == 'typed-row' and n == name]
            require(positions, 'Missing corruption diagnostics')
            diagnostics = []
            for position in positions:
                detail = trace[position][2]
                require(detail['call'] == starts[0]['call'] and detail['columns'] == ['integrity_check']
                        and len(detail['row']) == 1 and detail['row'][0]['Type'] == 'text-utf8',
                        'Invalid corruption diagnostic shape')
                diagnostics.append(bytes.fromhex(detail['row'][0]['Value']).decode('utf-8'))
            require(diagnostics == rule['diagnostics'][backend]
                    and all(rule['index'] in value and value != 'ok' for value in diagnostics),
                    'Reviewed index corruption diagnostics changed')
            # The original assertion asks whether integrity_check detects
            # corruption after a collation change, not how many follow-on
            # diagnostics each B-tree traversal produces. Require the exact
            # reviewed diagnostics before comparing that detection invariant.
            kind, owner, detail = trace[positions[0]]
            trace[positions[0]] = (kind, owner, detail | dict(row=[dict(
                Type='integrity-error-invariant', Value=rule['index'])]))
            for position in reversed(positions[1:]):
                del trace[position]
    return trace


def legacy_name_resets(trace, rows, rules, backend, source):
    """Only reviewed, result-free resets to retained connection defaults."""
    for rule in rules:
        if rule['normalizations'] not in (['legacy-default-name-reset'], ['legacy-count-reset']):
            continue
        sql=rule.get('sql','')
        if rule['normalizations']==['legacy-count-reset']:
            allowed=source=='test/insert2.test' and rule['ids']==['insert2-1.3.2','insert2-1.4'] and sql=='PRAGMA count_changes=off;'
        else:
            allowed=source=='test/select1.test' and rule['ids']==['select1-6.9.16','select1-6.10'] and \
                re.fullmatch(r'\s*PRAGMA short_column_names=ON;\s*PRAGMA full_column_names=OFF;\s*',sql)
        require(allowed and rule.get('manualOwner') and sha_text(sql)==rule.get('sqlSha256'), 'Unreviewed legacy default reset')
        actual=sql if backend=='native' else ''
        positions=[i for i,row in enumerate(rows) if row['kind']=='sql-start' and row['id']==''
                   and json.loads(row['detail'])['sql']==actual]
        require(len(positions)==1,'Missing or repeated legacy reset')
        i=positions[0];start=json.loads(rows[i]['detail'])
        before=[r for r in rows[:i] if r['kind']=='assertion-end']
        after=[r for r in rows[i+1:] if r['kind']=='assertion-start']
        require(before and after and [before[-1]['id'],after[0]['id']]==rule['ids']
                and start['connection']=='db' and start.get('parameters',[])==[], 'Legacy reset anchor or binding drift')
        # No rows, callback, nested SQL, error or synthetic counter is allowed.
        require(rows[i+1]['kind']=='sql-end' and rows[i+1]['id']=='', 'Legacy reset produced observations')
        end=json.loads(rows[i+1]['detail'])
        require(end['call']==start['call'] and end['connection']=='db' and end['tclCode']==0
                and end['error']=='' and error_number(end['extended'])==0, 'Legacy reset execution failed')
        calls=[d for k,n,d in trace if k=='sql-start' and n=='' and d['sql']==actual]
        require(len(calls)==1,'Legacy reset missing from retained trace')
        if 'sqlHex' in calls[0]:
            require(calls[0]['sqlHex'].lower()==actual.encode('utf-8').hex(), 'Legacy reset SQL bytes drift')
            calls[0]['sqlHex']='${REVIEWED_RESET_BYTES}'
        calls[0]['sql']='${REVIEWED_COUNT_RESET}' if rule['normalizations']==['legacy-count-reset'] else '${REVIEWED_DEFAULT_NAME_RESET}'
    return trace


def imposter_root_inputs(trace, cases, rules, source):
    """Compare four reviewed fixture handles without equating page allocation."""
    for rule in rules:
        if rule['normalizations'] != ['imposter-root-inputs']:
            continue
        ids=['expridx1-1.0.2','expridx1-2.1','expridx1-3.1','expridx1-4.1']
        require(source=='test/expridx1.test' and rule['ids']==ids
                and set(rule.get('fixtures',{}))==set(ids), 'Unreviewed imposter root profile')
        found=[]
        for at,(kind,name,start) in enumerate(trace):
            if kind!='sql-start' or 'SELECT rootpage FROM sqlite_schema' not in start.get('sql',''):
                continue
            require(name=='' and start['connection']=='db' and not start.get('parameters'), 'Changed imposter root query owner')
            require(at+3<len(trace), 'Incomplete imposter root query')
            row_kind,row_name,row=trace[at+1];end_kind,end_name,end=trace[at+2]
            next_kind,owner,create=trace[at+3]
            require(next_kind=='sql-start' and owner in ids and owner not in found,
                    'Imposter root lost its original consuming CREATE')
            fixture=rule['fixtures'][owner]
            require(start['sql']==fixture['rootSql'] and create['sql']==fixture['createSql']
                    and create['connection']=='db' and not create.get('parameters'), 'Changed imposter fixture SQL')
            require(row_kind=='typed-row' and row_name=='' and row['call']==start['call']
                    and row['columns']==['rootpage'] and len(row['row'])==1
                    and row['row'][0]['Type']=='integer' and 1<int(row['row'][0]['Value'])<=0xffffffff,
                    'Invalid real index root input')
            require(end_kind=='sql-end' and end_name=='' and end['call']==start['call']
                    and not end['tclCode'] and not end['extended'] and not end['error'], 'Failed imposter root lookup')
            require(sum(c['id']==owner for c in cases)==1, 'Missing original imposter assertion')
            trace[at+1]=(row_kind,row_name,row | dict(row=[dict(Type='fixture-index-root',Value=owner)]))
            found.append(owner)
        require(found==ids, 'Missing original imposter root inputs')
    return trace


def reconcile(native, managed, rules=(), fixture_roots=(None, None), exclusions=(), source=None):
    """No sampling, result rebasing, unknown skips or native-only coverage."""
    for rule in rules:
        require(rule.get("normalizations") in (["generated-column-labels"], ["legacy-qualified-column-labels"], ["query-plan-text"], ["unordered-prepared-select-rows"], ["unordered-rowid-select-rows"], ["sorted-setup-select-rows"], ["stable-page-count"], ["equivalent-program"], ["equivalent-opcode-sequence"], ["equivalent-order-count"], ["unordered-foreign-key-check"], ["bounded-timer-parameter"], ["random-order-invariant"], ["random-rowid-invariant"], ["integrity-error-invariant"], ["equal-database-content"], ["legacy-default-name-reset"], ["legacy-count-reset"], ["imposter-root-inputs"], ["helper-sorted-select-rows"], ["random-row-permutations"], ["random-blob-sorted-rows"], ["checksummed-random-sort-rows"], ["sort4-random-payloads"], ["sort4-runtime-prelude"], ["savepoint6-wal-durability"]) and rule.get("reason")
                and isinstance(rule.get("ids"), list) and rule["ids"]
                and all(isinstance(name, str) and name for name in rule["ids"]),
                "Unreviewed comparison profile")
    excluded = {(e['id'],e['occurrence']): e for e in exclusions}
    require(len(excluded)==len(exclusions), "Duplicate scope exclusion")
    for review in exclusions:
        require(review.get('reason') and review.get('commandSha256') and review.get('expectedSha256')
                and isinstance(review.get('line'),int), "Incomplete scope exclusion")
        if 'nonSqlBody' in review:
            alter_reopen=(source=='test/alter2.test' and review['id']=='alter2-6.1'
                          and review['nonSqlBody']=='alter2-modern-header-reopen'
                          and review.get('manualOwner')=='tests/PumaDB.SqliteParityTests/Cases/M19AlterFormatBoundaryTests.cs')
            schema_finalize=(source=='test/schema.test' and review['nonSqlBody']=='schema-legacy-finalize'
                             and review['id'] in {'schema-1.2','schema-1.4','schema-2.2','schema-2.4',
                                 'schema-3.2','schema-3.4','schema-4.2','schema-4.4','schema-5.4',
                                 'schema-6.4','schema-7.4','schema-8.2','schema-8.12'}
                             and review.get('manualOwner')=='tests/PumaDB.SqliteParityTests/Cases/M19SchemaReprepareTests.cs')
            require((alter_reopen or schema_finalize) and review['occurrence']==1 and review.get('executeBody')
                    and review.get('sqlCallsSha256')==[] and 'backendSqlCallsSha256' not in review,
                    'Unreviewed non-SQL fixture body')
        if 'executeBodyError' in review:
            require(review.get('executeBody') and isinstance(review['executeBodyError'],str)
                    and review['executeBodyError'], 'Unreviewed excluded body error')
        if 'backendSqlCallsSha256' in review:
            calls=review['backendSqlCallsSha256']
            require(review.get('executeBody') and review.get('manualOwner')
                    and set(calls)=={'native','puma'} and calls['native']==review.get('sqlCallsSha256')
                    and len(calls['native'])==len(calls['puma'])>0
                    and all(re.fullmatch(r'[0-9a-f]{64}',digest) for hashes in calls.values() for digest in hashes),
                    'Unreviewed stateful fixture SQL replacement')
        if 'nativeVmStepLimit' in review:
            commands=review.get('backendCommandSha256',{})
            require(set(commands)=={'native','puma'} and commands['native']==review['commandSha256']
                    and all(re.fullmatch(r'[0-9a-f]{64}',digest) for digest in commands.values())
                    and re.fullmatch(r'\+?[0-9]+',review['nativeVmStepLimit'])
                    and review.get('manualOwner') and not review.get('executeBody'),
                    'Unreviewed native VM-step counter equivalent')
    def extract(rows, fixture_root, backend):
        cases = []
        occurrences = collections.Counter()
        active = None
        trace = []
        calls = []
        seen_calls = set()
        retained_calls = {}
        plan_values = {}
        assertion_sql = []
        observations = 0
        body_errors = 0
        body_adaptations = []
        for row in rows:
            kind, name = row["kind"], row["id"]
            require(kind in ("sql-start", "sql-end", "typed-row", "observation", "assertion-start", "assertion-end", "adaptation", "complete", "unsupported", "source-error", "transport-error"), "Unknown event kind: " + kind)
            if kind in ("sql-start", "sql-end", "typed-row", "observation"):
                detail = normalized(json.loads(row["detail"]), fixture_root)
                if kind == "sql-end":
                    detail["extended"] = error_number(detail["extended"])
                    require(calls and calls[-1] == (detail["call"], detail["connection"]), "Missing SQL begin/end or nested call order")
                    calls.pop()
                elif kind == "sql-start":
                    if source == 'test/savepoint6.test' and name == '' and any(
                            r['normalizations'] == ['savepoint6-wal-durability'] for r in rules):
                        original = ' PRAGMA synchronous = off '
                        modern = ' PRAGMA synchronous = normal '
                        if detail['sql'] in (original, modern):
                            require(detail['sql'] == (original if backend == 'native' else modern)
                                    and detail['parameters'] == [] and detail['connection'] == 'db',
                                    'Savepoint fixture durability setup changed')
                            if 'sqlHex' in detail:
                                require(detail['sqlHex'].lower() == detail['sql'].encode('utf-8').hex(),
                                        'Savepoint fixture raw SQL differs from its reviewed text')
                            detail['sql'] = '${REVIEWED_SAVEPOINT_WAL_NORMAL_SETUP}'
                            if 'sqlHex' in detail:
                                detail['sqlHex'] = detail['sql'].encode('utf-8').hex().upper()
                    require(detail["call"] not in seen_calls, "Duplicate SQL call identity")
                    seen_calls.add(detail["call"])
                    calls.append((detail["call"], detail["connection"]))
                    if active is not None: assertion_sql.append(sha_text(detail['sql']))
                elif kind == "typed-row":
                    require(calls and calls[-1][0] == detail["call"], "Row without active SQL call")
                    require(len(detail["columns"]) == len(detail["row"]), "Column/row width mismatch")
                    for rule in rules:
                        if name not in rule["ids"]:continue
                        if rule['normalizations']==['legacy-qualified-column-labels']:
                            labels=rule['backendColumns'][name]
                            require(source=='test/misc1.test' and set(labels)=={'native','puma'}
                                    and len(labels['native'])==len(labels['puma'])
                                    and detail['columns']==labels[backend]
                                    and assertion_sql and assertion_sql[-1]==rule['sqlSha256'][name]
                                    and all(n==m or n.endswith('.'+m) for n,m in zip(labels['native'],labels['puma'])),
                                    'Reviewed legacy column labels or SQL changed')
                            detail['columns']=labels['puma']
                            continue
                        if rule["normalizations"] != ["generated-column-labels"]:continue
                        # Preserve width and all values. Raw unspecified labels
                        # stay in each immutable execution receipt.
                        detail["columns"] = list(range(len(detail["columns"])))
                elif kind == "observation":
                    require(active is not None and active["id"] == name, "Observation has no assertion owner")
                    observations += 1
                    for rule in rules:
                        if name in rule["ids"] and rule["normalizations"] == ["query-plan-text"]:
                            require(str(active["expected"]).startswith(("/", "~/")) and detail["returnCode"] == 0,
                                    "Missing original optimizer invariant")
                            if 'sharedPlanFrom' in rule:
                                # tpch01 checks three original regexes against
                                # one saved graph. Bind the later observations
                                # to that actual graph and exact original SQL.
                                starts=[(n,d) for k,n,d in trace if k=='sql-start']
                                owner=rule['sharedPlanFrom']
                                require(source=='test/tpch01.test' and owner=='tpch01-1.1'
                                        and name in ('tpch01-1.1b','tpch01-1.1c')
                                        and active['command'].strip()=='set ::eqpres'
                                        and active['line']==rule.get('lines',{}).get(name)
                                        and detail['value']==plan_values.get(owner)
                                        and starts and starts[-1][0]==owner
                                        and sha_text(starts[-1][1]['sql'])==rule.get('sqlSha256')
                                        and not starts[-1][1].get('parameters')
                                        and any(c['id']==owner for c in cases),
                                        'Saved original optimizer graph changed or has no executing owner')
                            else:
                                require(any(k == "sql-start" and n == name and re.search(r"\bEXPLAIN\s+QUERY\s+PLAN\b", d["sql"], re.I)
                                            for k, n, d in trace), "Missing original optimizer invariant")
                            plan_values[name]=detail['value']
                            # Original do_test has already checked the exact
                            # reviewed invariant independently on each plan.
                            detail["value"] = "${ORIGINAL_PLAN_INVARIANT}"
                        elif name in rule['ids'] and rule['normalizations']==['equivalent-order-count']:
                            # window1's helper counts ORDER markers in the
                            # actual EQP. Preserve that invariant and both raw
                            # graphs without equating native/managed node IDs.
                            match=re.fullmatch(r'regexp -all ORDER \{(.*)\}',active['command'])
                            helper='proc do_ordercount_test {tn sql nOrderBy} {\n  set plan [execsql "EXPLAIN QUERY PLAN $sql"]\n  uplevel [list do_test $tn [list regexp -all ORDER $plan] $nOrderBy]\n}\n'
                            require(source=='test/window1.test' and active['line']==992
                                    and name in ['window1-23.'+str(i) for i in range(1,7)]
                                    and rule.get('helperSha256')==sha_text(helper)
                                    and sha_text(active['command'])==rule.get('backendCommandSha256',{}).get(backend)
                                    and match is not None and active['expected'] in ['0','1','2','3']
                                    and str(match[1].count('ORDER'))==active['expected']
                                    and detail==dict(returnCode=0,value=active['expected']),
                                    'Original window sort-count invariant changed or failed')
                            starts=[(n,d) for k,n,d in trace if k=='sql-start']
                            require(starts and starts[-1][0]=='' and starts[-1][1]['connection']=='db'
                                    and not starts[-1][1].get('parameters')
                                    and starts[-1][1]['sql'].startswith('EXPLAIN QUERY PLAN ')
                                    and sha_text(starts[-1][1]['sql'])==rule.get('testedSqlSha256'),
                                    'Window sort-count input changed')
                            ends=[d for k,n,d in trace if k=='sql-end' and d['call']==starts[-1][1]['call']]
                            require(len(ends)==1 and ends[0]['tclCode']==0 and ends[0]['error']=='',
                                    'Missing successful original window EXPLAIN')
                        elif name in rule['ids'] and rule['normalizations']==['equivalent-program']:
                            without_trace=rule.get('helper')=='explain_no_trace'
                            require('helper' not in rule or without_trace and source=='test/where3.test'
                                    and (name,active['line']) in [('where3-1.1.1',49),('where3-1.2.1',90)]
                                    and sha_text(active['command'])==rule.get('commandSha256'),
                                    'Unreviewed original program helper')
                            require(detail['returnCode']==0 and detail['value']==active['expected']
                                    and str(active['expected']).startswith('{} 1 ' if without_trace else '0 Init ')
                                    and ' Halt ' in active['expected'],
                                    'Original complete programs differ or are missing')
                            starts=[(n,d) for k,n,d in trace if k=='sql-start']
                            require(len(starts)>=2 and starts[-1][0]==name and starts[-2][0]==''
                                    and all(re.match(r'^\s*EXPLAIN\s+(?!QUERY\s+PLAN)',d['sql'],re.I) for _,d in starts[-2:])
                                    and sha_text(starts[-1][1]['sql'])==rule.get('testedSqlSha256')
                                    and sha_text(starts[-2][1]['sql'])==rule.get('referenceSqlSha256'),
                                    'Original program comparison inputs changed')
                            detail['value']='${ORIGINAL_PROGRAM_EQUALITY}'
                        elif name in rule['ids'] and rule['normalizations']==['equivalent-opcode-sequence']:
                            # selectB's original helper independently extracts both
                            # EXPLAIN opcode columns before do_test. Native row
                            # tracing omits EXPLAIN, so retain the actual two list
                            # values, exact SQL inputs and helper body provenance.
                            require(source=='test/selectB.test' and active['line']==29
                                    and active['command']=='\n    set ::vdbe1\n  '
                                    and detail['returnCode']==0 and detail['value']==active['expected']
                                    and re.fullmatch(r'Init(?: [A-Za-z][A-Za-z0-9]*)+',active['expected'])
                                    and 'Halt' in active['expected'].split(),
                                    'Original opcode sequence equality failed or changed')
                            starts=[(n,d) for k,n,d in trace if k=='sql-start']
                            require(len(starts)>=2 and all(n=='' and d['connection']=='db'
                                    and not d.get('parameters')
                                    and re.match(r'^\s*EXPLAIN\s+(?!QUERY\s+PLAN)',d['sql'],re.I)
                                    for n,d in starts[-2:])
                                    and sha_text(starts[-2][1]['sql'])==rule.get('testedSqlSha256')
                                    and sha_text(starts[-1][1]['sql'])==rule.get('referenceSqlSha256'),
                                    'Original opcode comparison inputs changed')
                            for _,d in starts[-2:]:
                                ends=[e for k,n,e in trace if k=='sql-end' and e['call']==d['call']]
                                require(len(ends)==1 and ends[0]['tclCode']==0 and ends[0]['error']=='',
                                        'Missing successful original EXPLAIN')
                            detail['value']='${ORIGINAL_PROGRAM_EQUALITY}'
                        elif name in rule['ids'] and rule['normalizations']==['equal-database-content']:
                            require(active['line']==rule.get('line')
                                    and re.fullmatch(r'[0-9a-f]{32}',active['expected'])
                                    and active['command']=='set x '+active['expected']
                                    and detail['returnCode']==0 and detail['value']==active['expected'],
                                    'Original database-content equality failed or changed')
                            # schema6 compares bytes across schema variants
                            # within each engine, excluding page 1. It does
                            # not require identical physical packing across
                            # different engines. Keep both raw digest values.
                            detail['value']='${ORIGINAL_DATABASE_CONTENT_EQUALITY}'
                if active is None or (active['id'],active['occurrence']) not in excluded:
                    if kind == 'sql-start': retained_calls[detail['call']]=len(retained_calls)+1
                    if kind in ('sql-start','sql-end','typed-row'): detail['call']=retained_calls[detail['call']]
                    trace.append((kind, name, detail))
            elif kind == "assertion-start":
                require(active is None, "Nested assertion requires explicit admission mapping")
                occurrences[name] += 1
                active = dict(id=name, occurrence=occurrences[name], **json.loads(row["detail"]))
                observations = 0
                body_errors = 0
                body_adaptations = []
                assertion_sql = []
            elif kind == "assertion-end":
                require(active is not None and active["id"] == name, "Missing assertion start/owner")
                review=excluded.get((name,active['occurrence']))
                if review:
                    require(active['line']==review['line'], "Scope exclusion source location drift")
                    for field in ('command','expected'):
                        digest=review['backendCommandSha256'][backend] if field=='command' and 'nativeVmStepLimit' in review else review[field+'Sha256']
                        require(hashlib.sha256(str(active[field]).encode()).hexdigest()==digest, "Scope exclusion body/golden drift")
                    if 'nativeVmStepLimit' in review:
                        bound=review['nativeVmStepLimit'];lower=bound.startswith('+')
                        match=re.fullmatch(r'if \{([0-9]+)'+('<' if lower else '>')+re.escape(bound)+r'\} \{\n      error "got \1, expected '+
                                           ('more than ' if lower else 'less than ')+re.escape(bound.lstrip('+'))+r'"\n    \}',active['command'])
                        require(match is not None and active['expected']=='' and not assertion_sql,
                                'Native VM-step equivalent changed its bound, body or SQL')
                    require(row['status']==('passed' if backend=='native' else 'excluded'), "Excluded native golden failed or managed exclusion executed")
                    require(observations==(1 if backend=='native' else 0), "Scope exclusion observation mismatch")
                    if review.get('executeBody'):
                        expected_sql=review['backendSqlCallsSha256'][backend] if 'backendSqlCallsSha256' in review else review.get('sqlCallsSha256')
                        require(assertion_sql==expected_sql and (assertion_sql or review.get('nonSqlBody')),
                                'Architecture exclusion did not preserve every original SQL call')
                    if review.get('nonSqlBody')=='schema-legacy-finalize':
                        require(active['command'].strip()=='sqlite3_finalize $::STMT'
                                and active['expected']=='SQLITE_SCHEMA' and not body_adaptations,
                                'Original legacy finalize body changed')
                    if review.get('nonSqlBody')=='alter2-modern-header-reopen':
                        require(active['command']=='\n  db close\n  set_file_format 2\n  sqlite3 db test.db\n  get_file_format\n'
                                and active['expected']=='2' and active['line']==312,
                                'Original ALTER reopen body changed')
                        require(body_adaptations==([] if backend=='native' else [
                            'alter2 raw legacy format writes retain modern format 4 and increment the actual schema cookie; original SQL and short-record/default/callback goldens remain unchanged',
                            'alter2 header reads inspect actual checkpointed WAL bytes; native original format goldens are retained and legacy-only boundaries have separate modern owners']),
                            'ALTER reopen helper execution missing or changed')
                    require(body_errors == (1 if backend=='puma' and review.get('executeBodyError') else 0),
                            'Reviewed excluded body error missing or duplicated')
                else:
                    require(row["status"] == "passed", "Original golden failed: " + name)
                    require(observations == 1, "Original assertion body did not execute exactly once")
                if any(name in rule['ids'] and rule['normalizations']==['stable-page-count'] for rule in rules):
                    require(active['expected']=='1' and len(re.findall(r'PRAGMA\s+page_count',active['command'],re.I))==2
                            and re.search(r'ALTER\s+TABLE\s+\S+\s+DROP\s+COLUMN',active['command'],re.I), 'Missing original page-count invariant')
                    page_calls={d['call'] for k,n,d in trace if k=='sql-start' and n==name
                                and re.fullmatch(r'\s*PRAGMA\s+page_count\s*;?\s*',d['sql'],re.I)}
                    pages=[d for k,n,d in trace if k=='typed-row' and n==name and d['call'] in page_calls]
                    require(len(page_calls)==len(pages)==2 and all(d['columns']==['page_count'] and len(d['row'])==1
                            and d['row'][0]['Type']=='integer' for d in pages), 'Missing typed page counts')
                    require(pages[0]['row']==pages[1]['row'] and int(pages[0]['row'][0]['Value'])>0, 'Page count changed or invalid')
                    # Physical packing may differ. Preserve the original
                    # within-engine equality and all other rows/counters.
                    for detail in pages:detail['row']=[dict(Type='page-count-invariant',Value='stable-positive')]
                require(json.loads(row["detail"]) == {k: active[k] for k in ("command", "expected", "line")}, "Assertion metadata drift")
                if any(name in rule['ids'] and rule['normalizations']==['unordered-foreign-key-check'] for rule in rules):
                    require('lsort $res' in active['command'] and re.search(r'PRAGMA\s+foreign_key_check\s*;',active['command'],re.I),
                            'Missing original foreign-key multiset comparison')
                    positions=[i for i,(k,n,d) in enumerate(trace) if k=='typed-row' and n==name]
                    require(positions and all(trace[i][2]['columns']==['table','rowid','parent','fkid'] for i in positions),
                            'Foreign-key multiset profile contains other results')
                    cells=sorted(({k:v for k,v in trace[i][2].items() if k!='call'} for i in positions),key=lambda r:json.dumps(r,sort_keys=True))
                    for i,cell in zip(positions,cells):
                        k,n,d=trace[i];trace[i]=(k,n,cell|dict(call=d['call']))
                if review:
                    active.update(disposition='excluded',reason=review['reason'])
                    if 'nativeVmStepLimit' in review:
                        active.update(command='${REVIEWED_NATIVE_VMSTEP_BOUND}',backendCommandSha256=review['backendCommandSha256'])
                cases.append(active)
                active = None
            elif kind in ("unsupported", "source-error", "transport-error"):
                raise ValueError("Unmapped helper or failed execution: " + name)
            elif kind == "adaptation":
                if active is not None and name==active['id']: body_adaptations.append(row['detail'])
                if str(row['detail']).startswith('Reviewed excluded body error: '):
                    review=excluded.get((name,active['occurrence'])) if active is not None and active['id']==name else None
                    require(backend=='puma' and review is not None and review.get('executeBodyError')
                            and row['detail']=='Reviewed excluded body error: '+review['executeBodyError'],
                            'Unreviewed excluded body error')
                    body_errors+=1
                else:
                    require(row["detail"] in ADAPTATIONS or source in FIXTURE_ADAPTATIONS.get(row["detail"], ()), "Unreviewed adaptation")
            elif kind == "complete":
                require(row is rows[-1], "Events after completion")
        require(active is None, "Unfinished assertion")
        require(cases, "No original assertions executed")
        require(not calls, "Unfinished SQL call")
        require(rows[-1]["kind"] == "complete" and rows[-1]["status"] == "passed", "Missing completion")
        trace=legacy_name_resets(trace,rows,rules,backend,source)
        trace=random_rowid_invariants(trace,cases,rules,source)
        trace=imposter_root_inputs(trace,cases,rules,source)
        trace=original_row_orders(trace,cases,rules,source)
        trace=sort4_runtime_prelude(trace,cases,rules,source)
        return cases, integrity_invariants(random_order_invariants(bounded_timers(sorted_setup_multisets(prepared_multisets(trace,rules),cases,rules),cases,rules),cases,rules), cases, rules, backend)
    expected, native_trace = extract(native, fixture_roots[0], 'native')
    actual, managed_trace = extract(managed, fixture_roots[1], 'puma')
    for left,right in zip(expected,actual):
        if left['id']==right['id'] and any(left['id'] in rule['ids'] and rule['normalizations']==['equivalent-order-count'] for rule in rules):
            commands=dict(native=sha_text(left['command']),puma=sha_text(right['command']))
            for case in (left,right):case.update(command='${ORIGINAL_WINDOW_ORDER_COUNT}',backendCommandSha256=commands)
        if left['id']==right['id'] and any(left['id'] in rule['ids'] and rule['normalizations'] in (['equivalent-program'],['equivalent-opcode-sequence']) for rule in rules):
            hashes=dict(native=sha_text(left['expected']),puma=sha_text(right['expected']))
            # Preserve both exact architecture-specific expectations for
            # discovery; the source itself proves equality independently.
            for case in (left,right):case.update(expected='${ORIGINAL_PROGRAM_EQUALITY}',backendExpectedSha256=hashes)
        if left['id']==right['id'] and any(left['id'] in rule['ids'] and rule['normalizations']==['equal-database-content'] for rule in rules):
            commands=dict(native=sha_text(left['command']),puma=sha_text(right['command']))
            goldens=dict(native=sha_text(left['expected']),puma=sha_text(right['expected']))
            for case in (left,right):
                case.update(command='${ORIGINAL_DATABASE_CONTENT_COMPARISON}',expected='${ORIGINAL_DATABASE_CONTENT_EQUALITY}',
                            backendCommandSha256=commands,backendExpectedSha256=goldens)
    require(expected == actual, "Missing/extra/changed assertion or parameter expansion")
    if native_trace != managed_trace:
        index=next((i for i,(n,m) in enumerate(zip(native_trace,managed_trace)) if n!=m),min(len(native_trace),len(managed_trace)))
        native_detail=str(native_trace[index])[:1200] if index<len(native_trace) else '<end>'
        managed_detail=str(managed_trace[index])[:1200] if index<len(managed_trace) else '<end>'
        raise ValueError(f"Native/managed trace mismatch at {index}: native={native_detail}; managed={managed_detail}")
    return expected


def sha_text(value):
    return hashlib.sha256(value.encode('utf-8', 'surrogatepass')).hexdigest()


def event_chunks(path):
    """Bound memory by one original assertion; verify the real whole-file EOF.

    Setup between assertions stays in the preceding chunk. Chunk terminators
    only delimit calls to the existing strict reconciler; they grant no file
    completion. The actual final event, sequence and all intervening SQL are
    checked here before the streamed source can qualify.
    """
    chunk = []
    owns_assertion = False
    complete = False
    last_call = 0
    with path.open() as stream:
        for sequence, line in enumerate(stream, 1):
            row = json.loads(line)
            require(not complete and row['sequence'] == sequence, 'Missing/repeated event or events after completion')
            if row['kind'] == 'sql-start':
                call = json.loads(row['detail'])['call']
                require(call > last_call, 'Reused or reordered streamed SQL call')
                last_call = call
            if row['kind'] == 'assertion-start':
                if owns_assertion:
                    yield chunk + [dict(kind='complete', id='', detail=0, status='passed')]
                    chunk = []
                owns_assertion = True
            if row['kind'] == 'complete':
                require(row['status'] == 'passed', 'Failed streamed source completion')
                complete = True
            chunk.append(row)
    require(complete and owns_assertion, 'Missing streamed whole-source completion')
    yield chunk


def reconcile_savepoint_streams(native, managed, rules, roots):
    from itertools import zip_longest
    cases = []
    for left, right in zip_longest(event_chunks(native), event_chunks(managed)):
        require(left is not None and right is not None, 'Missing streamed assertion population')
        part = reconcile(left, right, rules, roots, source='test/savepoint6.test')
        require(len(part) == 1, 'Invalid streamed assertion boundary')
        cases.extend(part)
    # Four full original permutations, including temporary, nosync and the
    # ten-page cache, with two assertions per generated iteration. Never infer
    # completeness from a passing prefix or a smaller G(iterations) override.
    expected = ['savepoint6-1.1', 'savepoint6-1.2']
    for mode in ('normal', 'tempdb', 'nosync', 'smallcache'):
        expected.append(f'savepoint6-{mode}.setup')
        expected.extend(f'savepoint6-{mode}.{i}.{part}' for i in range(1000) for part in (1, 2))
    require([c['id'] for c in cases] == expected and all(c['occurrence'] == 1 for c in cases),
            'Original complete savepoint iterations/permutations changed')
    return cases


def validate_run(path, report, run):
    corpus = {f["path"]: f["sha256"] for f in json.loads((STATE / "corpus.json").read_text())["sqlite"]["files"]}
    source = ROOT / "vendor/sqlite/source" / run["path"]
    require(source.resolve().is_relative_to(ROOT / "vendor/sqlite/source"), "Invalid source scope")
    require(sha(source) == run["sha256"] == corpus[run["path"]], "Original source hash mismatch")
    backends = {r["backend"]: r for r in run["backends"]}
    require(len(run["backends"]) == 2 and set(backends) == {"native", "puma"}, "Both independent executions required")
    parsed = {}
    for backend, record in backends.items():
        require(record["complete"] and record["exitCode"] == 0 and not record["limit"] and not record.get("protocolError"), "Worker failure/budget/incomplete run")
        require(not record["unsupported"] and record["failed"] == 0
                and record["discovered"] == record["executed"] + record.get('excluded',0)
                and record["executed"] == record["passed"], "Unexecuted or failed cases")
        event_path = ROOT / record["events"]
        require(sha(event_path) == record["eventsSha256"], "Execution evidence hash mismatch")
        parsed[backend] = event_path if run['path'] == 'test/savepoint6.test' else events(event_path)
    profile_path = STATE / "comparison-profiles.json"
    profiles = json.loads(profile_path.read_text())["sources"] if profile_path.exists() else {}
    profile = profiles.get(run["path"])
    if profile:
        require(profile["sourceSha256"] == run["sha256"], "Comparison review source drift")
    fixture_roots = tuple(str((ROOT / backends[b]["events"]).parent) for b in ("native", "puma"))
    exclusion_path=path.parent/'harness/exclusions.json'
    review=None
    if exclusion_path.exists():
        require(sha(exclusion_path)==sha(STATE/'exclusions.json'), "Scope exclusion review drift")
        review=json.loads(exclusion_path.read_text())['sources'].get(run['path'])
        if review: require(review['sourceSha256']==run['sha256'] and review.get('scope'), "Scope exclusion source/reason drift")
    if run['path'] == 'test/savepoint6.test':
        require(not review and not report.get('until'), 'Savepoint stress requires all original assertions, without exclusions')
        cases = reconcile_savepoint_streams(parsed['native'], parsed['puma'], profile['rules'] if profile else (), fixture_roots)
    else:
        cases = reconcile(fts_contracts.apply(parsed["native"],run['path'],"native"),
                          fts_contracts.apply(parsed["puma"],run['path'],"puma"),
                          profile["rules"] if profile else (), fixture_roots, review['cases'] if review else (),run['path'])
    require(len(cases) == backends["native"]["executed"], "Case count disagrees with observations")
    until = report.get("until", "")
    require(not until or cases[-1]["id"] == until, "Requested source prefix was not reached")
    if review and not until:
        require({(c['id'],c['occurrence']) for c in cases if c.get('disposition')=='excluded'}
                =={(c['id'],c['occurrence']) for c in review['cases']}, "Unreached scope exclusion branch")
    return dict(path=run["path"], sourceSha256=run["sha256"], cases=cases, lane=report["lane"],
                executionReport=path.relative_to(ROOT).as_posix(), executionReportSha256=sha(path),
                runnerSha256=report["runnerSha256"], engineSha256=report["engineSha256"], nativeSha256=report["nativeSha256"], until=until,
                comparisonReview=profile, exclusionReview=review,
                ftsCounterReview=json.loads(fts_contracts.STATE.read_text())['sources'].get(run['path'])
                    if fts_contracts.STATE.exists() else None)


def validate_selection(report, path=None):
    require(report["completed"], "Run is incomplete")
    require(len(report["selected"]) == len(set(report["selected"])), "Duplicate selected source")
    require([r["path"] for r in report["runs"]] == report["selected"], "Incomplete shard")
    shard, shards = map(int, report.get("shard", "0/1").split("/"))
    require(0 <= shard < shards, "Invalid shard")
    require("population" in report or shards == 1, "Missing full shard population")
    population = report.get("population", report["selected"])
    require(population == sorted(set(population)), "Repeated or unordered source population")
    require(report["selected"] == [f for f in population if int(hashlib.sha256(f.encode()).hexdigest(), 16) % shards == shard], "Shard population drift")
    if path is not None:
        harness = path.parent / "harness"
        for file, digest in report["harnessFiles"].items():
            source = (harness / file).resolve()
            require(source.is_relative_to(harness.resolve()) and sha(source) == digest, "Frozen harness hash mismatch: " + file)
        for key, file in (("runnerSha256", "runner.tcl"), ("nativeSha256", "testfixture"),
                          ("observerSha256", "m19observer.dylib"), ("engineSha256", "worker/PumaDB.dll")):
            require(report[key] == sha(harness / file), "Execution provenance mismatch: " + key)
        for key, file in (("launcherSha256", "launcher.py"), ("observerSourceSha256", "typed-observer.c")):
            if file in report["harnessFiles"]:
                require(report[key] == sha(harness / file), "Harness source provenance mismatch: " + key)
        corpus = json.loads((STATE / "corpus.json").read_text())
        profile = next(p for p in corpus["profiles"] if p["name"] == "m19-testfixture")
        if report["nativeSha256"] != profile["binarySha256"]:
            # Historical Mac receipts retain their original binary pin. A new
            # host must freeze and validate its own complete build contract.
            from native_profile import validate
            require('native-profile.json' in report['harnessFiles'], 'Missing frozen host-native profile')
            actual = json.loads((harness/'native-profile.json').read_text())
            require(actual['binarySha256'] == report['nativeSha256'], 'Unpinned native oracle')
            require(actual['engineAmalgamationSha256'] == sha(ROOT/'vendor/sqlite/amalgamation/sqlite3.c'), 'Native amalgamation drift')
            require(actual['observerSourceSha256'] == report['observerSourceSha256'], 'Native observer source drift')
            validate(actual, corpus)
        require(report["seed"] == 0, "Unreviewed generator seed")


def validate_report(path):
    report = json.loads(path.read_text())
    validate_selection(report, path)
    return [validate_run(path, report, run) for run in report["runs"]]


def admit(records):
    path = STATE / "admission.json"
    prior = json.loads(path.read_text()) if path.exists() else dict(schemaVersion=1, files=[])
    by_path = {r["path"]: r for r in prior["files"]}
    legacy = collections.defaultdict(list)
    for case in json.loads((STATE.parent / "Upstream/cases.json").read_text())["cases"]:
        legacy[(case.get("upstreamPath"), case["id"])].append(case["managedTest"])
    for record in records:
        record["owner"] = "tests/PumaDB.SqliteParityTests/Infrastructure/M19SourceTests.cs"
        record["setup"] = "Original file prelude and preceding assertions in original execution order; original tester.tcl and sourced helpers from the full frozen corpus."
        record["comparison"] = "Original Tcl goldens and independent native SQL/typed rows/REAL bits/columns/errors/counters/observations; exact order."
        record["coverage"] = ("Original-source prefix only; the remaining file is OPEN." if record.get("until") else
            "Executed default-profile original control flow; feature-guarded branches and other permutations remain separately open.")
        for case in record["cases"]:
            case["identity"] = digest_object(dict(path=record["path"], sourceSha256=record["sourceSha256"], assertion=case))
            case["managedTest"] = f'M19Source[{record["path"]}:{case["id"]}:{case["occurrence"]}]'
            # Original source and hashed execution receipts retain full text.
            # Avoid duplicating large generated SQL/goldens in NUnit discovery.
            for field in ("command", "expected"):
                case[field + "Sha256"] = sha_text(str(case.pop(field)))
            owners = legacy[(record["path"], case["id"])]
            if owners:
                case["historicalOwners"] = owners
        by_path[record["path"]] = record
    prior["files"] = [by_path[k] for k in sorted(by_path)]
    prior["comparisonProfilesSha256"] = sha(STATE / "comparison-profiles.json")
    prior["exclusionsSha256"] = sha(STATE / "exclusions.json")
    path.write_text(json.dumps(prior, indent=2) + "\n")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("report")
    parser.add_argument("--admit", action="store_true")
    args = parser.parse_args()
    records = validate_report((ROOT / args.report).resolve())
    if args.admit:
        admit(records)
    print(json.dumps(dict(files=len(records), assertions=sum(len(r["cases"]) for r in records), status="verified")))


if __name__ == "__main__":
    main()
