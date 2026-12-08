# M19.10 storage parity work

The [local artifact cleanup and retention record](artifact-retention.md)
documents the disk-full interruption of runs 1315–1317, the cleanup that
restored 444.3 GiB of free space, and the verification of retained evidence.

M19.10 is **complete for the retained local macOS scope**. All 419 selected
original scripts, drivers and helper files (100,933 lines) have explicit
dispositions. The final independent census (`artifacts/m19-storage/completion-1346.json`)
finds **349,499/349,499 required named owners passing**, with none missing or
latest-failing. It checks actual named results across 324 historical TRX files;
this is not a claim that the whole population ran afresh on one engine build.
The closing validation below records the fresh replay and regression checks.

The eight implemented actual-host sources await M19.14. The two aggregate
campaign drivers now have separate [M19.13 full execution qualification](m19-permutations-reconciliation.md);
the historical M19.10 source review still grants them zero execution credit. Earlier sections
are implementation history: references there to open work describe that stage,
not the final coverage state.

The pinned SQLite source remains unchanged. Execution in this work is on
macOS arm64; genuine Windows/Linux branches remain for M19.14.

## Completed source owners

`UpstreamM19/storage-schedules.json` records 178 complete source schedules:
175,215 original assertion occurrences, of which 174,662 are retained under each
of WAL/NORMAL and WAL/FULL. The original native execution independently retains
excluded assertions (553 occurrences across these ordinary sources). Every retained assertion has a named NUnit owner per mode,
with original source spans, command hashes, separate physical-layout goldens,
and hashed execution receipts. Full source execution is required; an interrupted
capture, watchdog limit, unsupported helper or passing prefix receives no credit.

The set includes `btree01`, `btree02`, `e_walauto`, `e_walckpt`, `e_walhook`,
`mmap3`, `mmap4`, `mmapcorrupt`, `pagesize`, `readonly`, `savepoint5`, `savepoint7`,
`autovacuum2`, `vacuum-into`, `vacuum2`, `vacuum4`, `vacuum5`, `vacuum6`,
`wal5` through `wal9`, `wal64k`, `walbig`, `walckptnoop`, `walcksum`, `walhook`,
`waliter`, `waloverwrite`, `walpersist`, `walrestart`, and `walslow`.

Later complete owners add `vacuum`, `walro`, `walro2`, `walbak`, `e_wal`,
`walprotocol2`, `nockpt`, `incrvacuum3`, `shortread1`, `pragma6`, `tempdb2`,
`securedel2`, `rollback`, `rollback2`, `altercorrupt`, `incrcorrupt`, and
`corrupt4/5/6/7/8/9/A/B/D/F/G/H/I/J/M/N`, `rdonly`, `lock3`, `lock7`,
`default`, `descidx2`, `interrupt2`, `tkt1512/2409/2920/3918`, and `tkt-5d863f876e`.
The later owners add `varint`, `bigrow`, `rowallock`, `external_reader`,
`tkt3093`, `tkt-f7b4edec`, `walshared`, `tkt1667`, `savepoint2`, and
`tkt-2d1a5c67d`, `pager3/4`, `savepoint6`, `walcrash4`, and `wal` through `wal3`. The ledger contains **349,324 named
source-policy cases**. Admission requires complete source executions.

`storage-resource-faults.json` separately records 87 complete fault sources,
**1,656 blocks and 335,371 managed assertions**. Native control runs pass
347,394 tests; the TEMP-trigger control has an explicit allocation-neutral
correction described below, with its two unchanged-original failures preserved. These counts describe
different fault models; they are not equivalent allocation counts. Every managed
loop must reach its terminal successful iteration, retain cleanup and ordinary
assertions, and record any zero-resource path explicitly. The 174 source-policy
NUnit owners include `cffault`, `tempfault`, `walrofault`, `withM` and the other
complete sources listed in that ledger.

Recent source admissions include `corrupt`, `corruptC`, `corruptL`, `pcache2`,
`cachespill`, `walprotocol`, `thread1/2`, `lock4`, `tkt4018`,
`tkt-f3e5abed55`, `stmt`, `mutex1`, and `tkt2854/3793`. The large corruption
NUnit replay passes **224,100 named cases** (`tests-586`). Core replay passes
**4,972 tests**, with twelve actual Windows skips (`tests-587`). The earlier API
and new process/thread/cache cohort passes **1,008 cases** (`tests-596`). The
mutex, file-handle and `walfault` replay passes all **46 cases** (`tests-607`).
The new `tkt2854/3793` captures pass every original and retained policy assertion
(`schedules-608/610`, `qualification-609/611`); all 130 named policy cases pass
in `tests-628`.

`storage-reconciliation.json` explicitly reconciles 66 already implemented
sources against **6,233 existing or supplemental named cases**, with source, owner,
mapping and receipt hashes (latest reconciliation is `reconciliation-1342`; supplemental validation includes `tests-1011/1018/1076/1083/1341`). Included C helpers reuse
their driver's named cases without counting them twice. It adds no assertions.
Shared cache arena controls
remain distinct from private WAL counterparts. The actual dedicated-thread
owners prove original operation order, distinct live OS threads, connection
identity transfers and zero live owners after halt. `stmt` observes actual VFS
handle counts and zero after close. `walfault` retains 123 blocks, including its
full large populations; twelve recovery blocks must reach real I/O or shared
memory failures. Only nine rollback-mode-switch fault blocks are excluded.
The v95 cross-platform review restores the original helper's close-before-restore
step in recovery blocks 2/6/7/11. Eager Open still occurs inside the injected
body, but Windows can now restore the saved image after the prior owner closes.
No workload, fault family or SQL golden changes. Fresh independent macOS captures
pass 1,685 NORMAL / 1,846 FULL assertions and the original native 6,010 checks;
the four WAL/TEMP-trigger owners pass Release and Debug on all three platforms.
The [final qualification record](m19-three-platform-qualification.md) retains
the independent verification and failed historical controls.

The complete backup I/O source now qualifies. The unchanged native source passes
**86,468 checks** (`nativefaults-612`). The focused diagnostic regressions fail
under both policies (`tests-614`): `TryStep` prematurely updated the destination
error. Following `backup.c`, fatal results now remain on the backup until
`Finish`, repeated `TryStep` calls return that result, and explicit finish/close
ends the handle lifetime. All **89** neighboring API and maintenance/fault
checks pass (`tests-615`). The full fixture also exposed copying of the reserved
lock page. Six geometry/policy reproductions fail in `tests-619`; skipping that
page while retaining its step-budget position, as `backup.c` does, passes all
**95** related controls (`tests-620`). All twelve backup fault permutations pass
**28,121 NORMAL / 28,557 FULL** assertions (`faults-623`, `qualification-625`).
Every position retains its original conditional assertion sequence and checks
complete persisted old/new contents; a successful finish must publish the new
image. Failures after publication may leave that complete new image. The original
only requires integrity on these error paths; no partial image is accepted.
All **22** Python evidence-validation tests pass (`python-624`). Both fault-source
NUnit owners pass in `tests-628`. The complete `backup.test` port restores all
122 reserved-page assertions, including all forty source/destination geometry
permutations and the catalog-crossing fixture. Native rollback mode independently
checks its page-size replacement contract; the managed profiles exercise actual
WAL copies. All five captures pass 868/868 (`schedules-630`). The native-backed
BUSY result for the competing destination writer corrects a stale earlier adapter
expectation; the failed replay is preserved in `tests-628`. Complete and earlier
backup owners then pass all **3,228** cases (`tests-633`). The current full core
suite passes **4,980**, with twelve actual Windows skips (`tests-627`).

Large fixtures retain their original populations: waliter's three shared-memory
blocks, 10,000-frame checkpoint and 3,999 held-reader updates; walslow's nine seeds,
3,722 assertions, 200 MiB invalid WAL, 65,536 rows and independent processes;
walbig's sparse 5,000 MiB image and indexed rows above 4 GiB; and wal64k's actual
64 KiB allocation quantum, second-block growth and 8,200-row workload. The
64 KiB allocation adapter does not claim that macOS has 64 KiB host pages.

The complete `e_vacuum` owner adds 49 retained assertions from all 50 originals
(`schedules-663`, `qualification-664`). It preserves both 128-row/400-byte indexed
tables, every fragmentation mutation, auto-vacuum mode, physical file-size check,
and native dbstat/integrity inspection of the actual checkpointed image. Native
VACUUM leaves two fragments and the managed rebuild one; both start above 100.
The inspector preserves the original helper's t1-only query and uses the image's
actual reserved-page position. Two random-data freelist goldens are checked
against their original run-specific expression, not a value frozen from another
run. Only the in-place rollback page-size conversion is excluded; a verified
VACUUM INTO copy supplies the later 2048-byte WAL fixture. All 156 new and
neighboring VACUUM/JNI/load-extension policy cases pass in `tests-666`.

`mmap1` now retains all 84 assertions in every profile (`schedules-681`): all six
limits, twelve process/in-process arrangements, deterministic 500-byte payloads,
live incremental-BLOB and prepared cursors, root relocation and million-byte
VACUUM truncation. Checkpointing exposes real main-file mapping and truncation.
Managed VFS observations require actual mapping calls within the configured cap,
or real positional reads and no mappings when disabled. Native private read
counts remain independently checked. Separate exact B-tree page and FULL frame
counts preserve physical differences. SQLite independently verifies every final
regrown image's integrity and full payload lengths. Earlier setup/expectation
failures remain in `schedules-675/676/677/679`; no product change was needed.

Complete `multiplex2`, `sharedlock`, `shared2`, `shared3`, `tempdb` and `shared9`
owners pass all five profiles (`schedules-678/682/686/685/690/693`). They restore
both real multi-process arrangements, complete 512-row/4000-byte growths,
64-row table/index cursor snapshots, ten-page private cache pressure, both
5000/10000-byte dirty payloads and all 128 double-500-byte vacuum rows. WAL
readers retain committed snapshots rather than shared-cache dirty reads or
table-lock errors. `shared9` also checks that the held child retains its old
snapshot after the writer commits and that neither busy handler runs. Temporary
rollback checks actual descriptors (native main/WAL: 2; managed main/WAL/SHM: 3),
all surviving rows and zero handles after close. Native originals separately
retain their shared-cache, journal and optional multiplex mechanisms.

All six Tcl thread originals and their 24 engine/policy counterparts now have
complete owners: three ten-thread digest chains; ten workers with six attachment
orders and 100 mutation rounds; three full 30-second cache phases with two
5000-row images; 250 reader/writer pairs; 20-second metadata/open churn; and
498 simultaneous-open races followed by five seconds of attached transactions.
The 32-minute replay (`tests-665`) passes **184 of 185**. Its sole failure is
the native SQL observer entering a Tcl interpreter from another thread, confirmed
by the crash stack in `native-thread-observer-671.json`. A direct assertion
recorder leaves the original SQLite calls untouched; all six unchanged native
sources pass in `tests-674`. That fixed rerun and the 184 passing names are
reconciled separately, preserving the failed receipt. No failed named test gains
credit from another case's success. `tests-653` retains earlier adapter failures;
bounded retries now handle real managed eager-open/ATTACH BUSY results, and all
managed schedules pass in `tests-665`.

Mixed-source reconciliation pins every line of `intarray`, `closure01`, `dbdata`,
`dbpage`, `stat`, `loadext` and the JNI sanity source. The 52 ordinary SQL controls
pass in `tests-667`; the restored `half(5)` registration/lifetime cases bring
`loadext` to seven identities and fourteen passing policy cases (`tests-669`).
Optional module-dependent queries remain explicit exclusions. Reviewing the
actual Java implementation corrects an earlier OOM assumption: `--oom` dispatches
to `NoopCommand`, so the JNI source has no fault schedule to port. Its six SQL
identities pass under both policies; no JVM execution is claimed.

`M19MultiProcessScheduleTests` also runs the complete `mptest/multiwrite01.test`
and `crash01.test` schedules, including all nine `crash02.subtest` invocations,
with six independent processes, acknowledged SQL batches, original waits and
actual process termination without database disposal. Both engines and both
durability policies execute. A separate unchanged native C mptest run preserves
the multiwrite driver's 81 original matches. Both configuration drivers now pass with every child workload: `config01` retains
8192/16384-byte pages; `config02` retains seven workload/crash rounds, six
page-size changes (512–16384 bytes), mmap settings and auto-vacuum settings.
At each original page-size boundary the adapter joins every process, uses
VACUUM INTO with the requested geometry, checks the catalog, and reopens all
six processes. In-place WAL page-size changes are unsupported. The four
rollback-mode selectors are the only excluded configuration controls. All
16 engine/policy cases pass in `tests-219`; the unchanged C configurations
independently pass 163 and 627 tests in `native-mptest-216`.

The mmap2-derived managed matrix preserves positions 1–19 under both policies,
the complete 64-row UNIQUE workload, actual mapping failures, logged fallback,
cleanup/reopen and native integrity of the exported image. It counts managed Map
operations independently of native mmap/mremap. It does not claim to cover all
native allocator or syscall permutations.

The `threadtest5.c` file-backed port runs all 100 tasks on four dedicated
threads, 10,000 candidates and both EXCEPT checks, with the fixed 1,230-prime
population (including the original treatment of 1). The shared-memory VFS
permutation also passes: native uses memdb with its actual MEMORY journal,
while PumaDB shares a named MemoryVfs under WAL. This is a recorded semantic
boundary, not a physical durability claim. All eight cases pass in `tests-211`;
the unchanged native default-memory driver passes in `native-thread5-213`.

The `threadtest3.c` ports retain checkpoint starvation, WAL writers/readers and
recovery, digest snapshots, dynamic triggers, index creation/deletion,
connection churn, WITHOUT ROWID rollback/readers, the 10,000-row CGT workload,
and concurrent VACUUM. The unchanged C reference retains its shared-cache and
synchronous=OFF controls. API ports use independent WAL connections under
NORMAL/FULL. Long runs use frozen binaries and record source, owner and engine
hashes. The ten-worker stress1 and fourteen retained-worker stress2 ports now pass,
retaining original 10/60-second durations, payloads and reopen batches.
`tests-194` preserves two native schema-reprepare failures; the exact missing-t1
adapter accepts only that diagnostic with native ERROR or SCHEMA. All four
stress1 profiles pass in `tests-205`; all four full stress2 profiles already
passed in `tests-194`. The unchanged C controls pass in `native-thread3-171`.
All eight `threadtest4` API cases pass in `tests-231`: two and ten workers,
all six attachment orders, original 400-row/3000-byte populations and N×N
rounds, rollback, per-worker VACUUM, early finalization of the unbounded join,
and alternating transactional deletes. The unchanged C ten-worker MULTITHREAD
reference hit its ten-retry VACUUM limit in `native-thread4-224`; all four
unchanged configurations pass in `native-thread4-233`. Both receipts remain.
The API port uses independent WAL caches; the native C run separately retains
its shared-cache and synchronous=OFF contracts.

The full `tool/rollback-test.c` WAL workflow passes all twelve engine/policy/
UTF-8, UTF-16LE and UTF-16BE cases in `tests-242`. It retains all 1024 indexed
alphabet rows, spills the uncommitted update to actual WAL frames, terminates
the acknowledged worker and verifies recovery with both engines. The unchanged
C tool independently passes all twelve new/check/crash-wal/check operations
in `native-rollback-238`. Its misspelled `PRAGMA pagesize` does not change page
geometry; receipts report the actual header. Rollback-journal crash selection
is excluded. This process-cut workflow is not a substitute for the separate
sector-level power-loss schedules in `walcrash*`.

`backup_malloc` adds all six original fault blocks, including the 128-row indexed
backup with a source mutation between steps, TEMP destination initialization and
16 KiB-page backup. `nativefaults-356` passes all 1,868 original native tests;
`faults-358` passes 2,195 NORMAL and 2,209 FULL managed assertions, qualified in
`qualification-360`. `mallocC` retains all eight CREATE statements (32 roots),
auto-vacuum, original result checks and every reached-fault rollback. An explicit
private-undo flush before the original ROLLBACK exposes actual resource faults.
`faults-361` passes 77 assertions per mode; the unchanged native allocator run
passes 2,508. Qualification `-362` and the two named NUnit owners (`tests-371`)
pass. These managed resource positions do not claim parser heap-allocation
equivalence. Earlier captures with a Tcl scope error remain failed evidence.

The test-only power-loss write-list has seven passing model contract tests
(`tests-367`): read-your-writes, per-file versus sequential sync, normal close,
full-sector tears, omission, atomic/safe-append/sequential restrictions and
queued truncation. Complete `walcrash4` execution passes all 201 assertions in
each of its five profiles. Qualification `-381` uses the immutable
`schedules-374/complete-walcrash4.json` snapshot, containing only the completed
source; the enclosing multi-source report remains incomplete after a later
`walcrash3` failure. Each of the 200 managed child cuts requires exit 255, a
unique seed/action receipt and independent native integrity of a copied crash
image. The original 170,000-byte payload and all ten table-count geometries
remain. The children explicitly use FULL in both parent profiles; this is not
NORMAL committed-transaction durability evidence.

`pager4` passes all six retained assertions in `schedules-377`; `qualification-379`
records all eleven original native cases and the five rollback/OFF/MEMORY
exclusions. Its original connection remains alive across rename, replacement
and restoration. Native WAL permits the two writes because `databaseIsUnmoved`
is called only by the rollback-journal branch; PumaDB deliberately retains its
stricter write protection. Both exact outcomes are checked. The SQL boundary
now presents the canonical readonly message while storage callers retain the
detailed explanation. All ten memory/POSIX regression controls pass in `tests-378`.

The `walcrash3` prefix exposed a real crash-recovery defect: size-limit truncation
preceded replacement of the old WAL header, leaving a valid old commit prefix
that could overwrite newer checkpointed pages. The six red controls in
`tests-383` recover version **3 (NORMAL)** or **1 (FULL)** after version 24 was
checkpointed, and reject benign truncation errors. `WalLog` now follows
`wal.c:walFrames/walLimitSize`: limit size only after the first new commit, retain
all new frames/padding, and log optional size/truncate failures without failing
the commit. All six controls pass in `tests-385`. Broad replay and fresh timing
of this fix remain pending.

The pinned `walcrash3` callback accepts three arguments although `test_vfs.c`
passes five to xWrite; native test_vfs reports that error asynchronously while
the strict managed wrapper fails it. The retained adapter accepts the unused
trailing arguments. Native truncation already occurs at the end of the commit,
so its next-write copy branch is not reached before the loop resets the flag.
No unexecuted conditional assertion receives passing credit; the new direct
post-truncate crash controls cover this boundary explicitly. Failed prefix
captures and the cancelled full capture are preserved.

`reservebytes` now passes all eleven original assertions in every profile
(`schedules-405`, `qualification-407`), preserving the 1000-row indexed fixture
and live second connection. The typed file control now records the requested
reserve until VACUUM repacks every tree. VACUUM INTO retains both an established
reserve and a larger pending request. Four direct tests failed before the fix
(`tests-398`) and pass afterward (`tests-399`), including 8/16/255-byte geometry,
WITHOUT ROWID data and native integrity of every persisted result.

`autovacuum` passes all 338 original/retained assertions in every profile
(`schedules-406`, `qualification-408`). All six overflow-deletion orders, the
528-root allocation/relocation schedule and the actual 64 KiB reserved-page
boundary remain. WAL page-count observations and four exact managed packing
counts are explicit adaptations; native fresh-file geometry is selected before
WAL fixes the header. `schedules-405` retains the prior adapter failures.

`autovacuum_ioerr2` adds all five legacy I/O blocks, including the repeated first
block and the 2502-row backup preparation: 1528 unchanged native tests and
717/801 managed NORMAL/FULL assertions (`nativefaults-395`, `faults-396`,
`qualification-397`). `ioerr3` retains all 100-row inserts, TEMP creation and its
actual managed soft-buffer-limit equivalent: 163 native tests, 243/258 managed
assertions, qualified in `-402`. Native heap accounting is not equated with the
managed resource model.

Incremental-vacuum review found unnecessary WAL amplification: removing one
free page rebuilt every freelist trunk. The new direct regression fails before
the fix with ten distinct WAL pages (`tests-411`). Partial incremental vacuum
now uses the `allocateBtreePage(BTALLOC_EXACT)` link-update design: remove a leaf
or promote a replacement trunk, preserving unrelated links and pointer maps.
The full freelist validation remains. Existing full-vacuum and complete-reclaim
paths retain their batching. The 78 maintenance/fault/reserve/link controls pass
in `tests-412`; the complete `incrvacuum2` validation is recorded below.


The later `corrupt2` and `corruptL` owners retain all 30 and 55 assertions,
respectively, in original native and both retained engine/policy profiles
(`schedules-519/539`, `qualification-520/542`). `corruptL` keeps every embedded
malformed image and both occurrences of its duplicate 18.1 identity. Exact
managed goldens record earlier validation and integrity diagnostic differences.
Its row-transfer difference is independently reproduced in SQLite by disabling
raw index transfer with `WHERE 1` (`probe-532`); all four destination rows and
destination integrity remain mandatory. After DROP INDEX, different freelist
allocation orders can postpone reaching an invalid page: the original 40000-byte
insert remains, with a separate 400000-byte control that must reach and reject
the damaged entry. No original SQL or malformed bytes are removed.

`pagerfault2` preserves all 8192 original preparation rows at every fault
position, checked by an ordered digest. Its two blocks pass 9886 managed
assertions and 539 unchanged native assertions (`faults-475`,
`qualification-506`). `indexfault` now forces real private-undo spill through a
20000-byte public budget. The corrected capture passes 8149 NORMAL and 8180
FULL assertions across 31 blocks (`faults-521`, `qualification-523`). Required
open, temporary-write and temporary-read blocks must each reach actual failures;
a passing sequence with zero reached resources cannot qualify. The older
`faults-504`/`qualification-507` evidence did not establish those spill faults
and is superseded. All nine native verdict callbacks are moved from the
swallowed fault body to the post-fault check; both unchanged and corrected
native executions pass 3582 assertions (`nativefaults-500`). The adapter follows
PumaDB's actual private-undo files; it does not claim an in-memory index sort
uses the external sorter. Sixteen Python admission tests pass (`python-526`).

New corruption regressions found and fixed four storage issues:

- Full auto-vacuum rejects a reserved final page, and incremental relocation
  rejects a page marked as a schema root (`btree.c:autoVacuumCommit` and
  `incrVacuumStep`). The four reproductions fail before and pass after the fix;
  128 related tests pass in `tests-515`.
- The pager masks reserved encoding bits before early pragma evaluation,
  matching `prepare.c:sqlite3InitOne`; invalid enum values no longer escape as
  .NET exceptions (`tests-524/525`).
- Catalog loading rejects sibling index roots that overlap. Under
  `writable_schema`, inspection remains possible while DML rejects ambiguous
  roots during preparation. This conservatively covers `btree.c`'s overlapping
  cursor protection; it is stricter than SQLite for `corruptN-4.2`, whose
  particular REPLACE succeeds natively. The current managed contract requires
  CORRUPT, all four original rows unchanged, zero change counters and autocommit.
  Ninety related tests pass in `tests-536`.
- Auto-vacuum freelist reuse checks persistent pointer-map ownership before
  overwriting the selected page. This supplies the ownership protection that
  SQLite obtains from pinned pager references. All four NORMAL/FULL root/child
  reproductions fail before and pass after; 89 related tests pass in
  `tests-534`. Pointer-map reads now use a scoped lease instead of allocating a
  copied page. Ordinary non-auto-vacuum allocation adds no pointer-map read.

These changes still require the final performance confirmation. The most recent
performance results below predate them; they are not presented as validation of
the new allocation and catalog checks.

## Corrections found

| Path | Correction and SQLite reference |
|---|---|
| Optional database mmap | Fall back to positional reads after mapping IOERR/NOMEM; disable repeated attempts and log once. `os_unix.c:unixRemapfile`. Copy/read failures still propagate. |
| Nested scalar callbacks | Release idle nested read snapshots when an outer statement owns no schema read. Real table readers and explicit transactions remain protected. `wal6.test`. |
| Initial DDL contention | Reserve the writer before CREATE/DROP/ALTER loads a stale snapshot; safely restart only an initial, unmutated auto-commit statement. `mptest/multiwrite01.test`. |
| POSIX descriptor churn | Reuse deferred descriptors only for the current device/inode and matching access mode. Keep kernel locks intact. `os_unix.c:findReusableFd`; 20,000-open read-only/read-write controls. |
| Checkpoint selection | Unnamed checkpoint visits attached schemas, returns main counters, continues after BUSY and stops after harder errors. `main.c:sqlite3Checkpoint`. |
| Checkpoint retry counts | Preserve the attempt counter across writer, reader and restart waits. Retain actual BUSY/error state; invalid modes preserve the previous error. `wal5.test`, `e_walckpt.test`. |
| WAL callback errors | Preserve committed data while returning the canonical hook result/error. `e_walhook.test`. |
| VACUUM INTO | Create writable output from a read-only source and inherit the schema's current synchronous/fullfsync settings. `vacuum.c`, `vacuum-into.test`. |
| VACUUM TEMP | Leave the temporary database's page layout unchanged. `vacuum5.test`. |
| VACUUM collations | Reorder application-collation index and WITHOUT ROWID keys using current comparisons. Keep the built-in ordered-copy path. `vacuum.c`, `vacuum2.test`. |
| Obsolete sequence table | Omit sqlite_sequence when no AUTOINCREMENT table remains, including VACUUM INTO. `vacuum.c` recreates it only as a side effect of retained table creation. |

| Read-only shared memory | Preserve real access modes, recover through a private index under READ0, retry the DMS race and prohibit writes/checkpoints through a read-only index. `walro`, `walro2`, `walrofault`. |
| FlushCache failure | Restore an interrupted WAL append from authoritative private pages. A failed restore still requires rollback. `cffault`. |
| Catalog identity | Validate persisted object/type/parent names, retaining explicit writable-schema bypasses. `prepare.c`, `build.c`, `corruptA/M`. |
| Index record bounds | Validate complete cold index records and overflow chains before caching their proof. `corruptG`. |
| Physical COMMIT failure | Roll back failed COMMIT/outermost RELEASE except BUSY. Preserve retryable BUSY and foreign-key failures. `vdbeaux.c:sqlite3VdbeHalt`. |
| Header interpretation | Use the low schema-format byte and canonical NOTADB diagnostics. Legacy formats 1–3 remain excluded. `prepare.c`. |
| Empty child pages | Reject empty non-root B-trees in point, cursor, count and recursive paths. `corruptN`. |
| Backup source writer | Return BUSY, preserve data and permit a later retry. `backup.c`, `walbak`. |
| Opening contention | Honor the busy handler for DMS initialization, WAL recovery and a closing owner's main-file PENDING lock. `os_unix.c`, `wal.c`. |
| Fresh immediate transaction | Release only the new read before invoking the busy handler. Keep native callback counts and preserve established readers. `btree.c:btreeBeginTrans`, `walprotocol2`. |
| Invalid freelist trunk | Reject a leaf count above usableSize/4−2 before treating a trunk as full. `btree.c:freePage2`, `corrupt4`. |
| Reset/finalize error state | Restore the statement's own failure after another statement changes connection error state. Successful reset clears it. `sqlite3VdbeReset`, `incrcorrupt`. |
| First writer after BEGIN | Safely retry unmutated first writes, including WITH DML, only if no transaction snapshot exists. BEGIN alone is not a B-tree read. `btreeBeginTrans`, `walthread1/2`. |
| Missing implicit index | Preserve the declared index with root 0 when its catalog entry is missing. Index-dependent operations return CORRUPT; ordinary table scans remain usable. `sqlite3OpenTableAndIndices`, `corruptI`. |
| Truncated base file | If no WAL database size is available, reject an in-header count exceeding the physical extent. WAL-backed growth remains valid. `lockBtree`, `incrcorrupt`. |
| Concurrent VACUUM | Reserve the writer before refreshing and validating the source catalog. Include peer commits made during the busy callback. `vacuum.c`, `tt3_vacuum.c`. |
| Orphan WAL | Delete an old WAL under the initialization lock when the main database is missing/empty, before publishing the eager empty header. Preserve SHM recovery. `pager.c:pagerOpenWalIfPresent`, `wal4`. |
| Future write format | Accept supported read versions with a future write version as read-only, including a live page-one reload. Reject future read versions. `btree.c:lockBtree`, `rdonly`. |
| Trailing path separators | Normalize trailing separators before VFS open, preserving file identity and conflicting locks. `lock3`. |
| Failed first write | Release only the new, unmutated read after initial BUSY; preserve explicit BEGIN and established reader snapshots. `lock7`, `btreeBeginTrans`. |
| Interrupted checkpoints | Poll interruption while copying synchronous checkpoint frames; do not publish completed backfill after cancellation. Preserve a recoverable WAL on interrupted close. Release only idle schema reads for nested TEMP cursors and expire the API interrupt only when no statement remains active. `wal.c`, `main.c`, `interrupt2`. |
| Overflow appends | Extend `balance_quick`/`balance_deeper` to overflow cells using their actual local cell size. Preserve full rightmost leaves instead of halving them and exhausting the page limit early. `btree.c`, `tkt2920`. |
| Single-row disk-full rollback | Prove undo-free, unindexed single-row INSERT independently of its expression fast path. FULL then rolls back the transaction; multi-row statements retain statement undo. `insert.c`, `vdbeaux.c`, `tkt2920`. |
| External WAL readers | Query POSIX `F_GETLK` over the five WAL reader bytes without consulting local process owners or releasing locks. Expose a typed `ExternalReader` file control; unsupported VFSes return NotFound. The complete `external_reader` source checks local and actual child-process readers. `os_unix.c:unixFcntlExternalReader`. |
| Custom VFS sector geometry | Use the WAL file's reported sector size (bounded as in `pager.c:sqlite3SectorSize`) for FULL commit padding. Built-in adapters keep their prior 4 KiB geometry. A whole-sector tear on the next uncommitted write must preserve the earlier commit. `wal.c:walFrames`, `wal-17`. |
| Checkpoint diagnostic | Return canonical `database table is locked` for a held local transaction, while preserving that transaction and allowing a successful checkpoint after COMMIT. `wal-15.3`. |
| Recovery notice | Emit `NoticeRecoverWal` after a reconstructed committed index, with its actual frame count and WAL path. Empty WALs and peers using an already valid index do not log recovery. Callback errors cannot fail recovery, and absent observers allocate no message. `wal.c:walIndexRecover`, `wal-23`. |
| Recovery contention during Open | Probe the RECOVER byte before consulting the busy handler after a failed header read. Propagate its I/O errors and preserve the extended BUSY code with the canonical diagnostic. Observe the actual partial recovery-header publication while all recovery locks remain held. `wal.c:walTryBeginRead`, `wal3-5`. |
| Unsupported WAL versions and close | Reject future WAL/index versions with CANTOPEN. Failed close-time checkpoints preserve the WAL and still release handles; explicit checkpoints continue reporting their errors. `pager.c:sqlite3PagerClose`, `wal2-10`. |
| Read-only WAL file | Retry a permission-denied writable WAL open as read-only, independently of main-file access. Allow reads and prohibit writes/checkpoints. `os_unix.c:unixOpen`, `wal2-13`. |
| Saturated WAL hash chain | Return CORRUPT after a full 8,192-slot probe instead of returning a missing or stale mapping. Preserve detailed storage diagnostics and the canonical SQL diagnostic. `wal.c:walFindFrame`, `wal2-11`. |
| POSIX sidecar permissions | Introduce `IVfs.OpenRelated`; native Unix adapters inherit main-file permission bits when opening new/empty WAL and SHM files, using descriptor-based fchmod to undo umask filtering. Existing nonempty sidecars retain their own permissions. Custom adapters default to ordinary Open. `os_unix.c:robust_open`, `wal2-12`. |
| VFS API errors | Report the canonical SQLite message at the database API while retaining the extended result and native errno. The underlying VFS exception retains its operation/path detail. `wal2-13`. |


Focused regressions captured the failures before the fixes. The complete engine
suite at `artifacts/m19-storage/tests-063/core-063.trx` passes **4,803 tests**, with
12 actual-platform skips. The 50 mapping/ownership/process controls pass in
`tests-057`; 64 schema-maintenance tests pass in `tests-060`. Complete source
receipt qualification precedes admission. All **10,570 storage-category NUnit tests** pass in `tests-067`, including
10,520 named source-policy owners and 50 mapping/ownership/process controls.
All 33 receipts also pass the stricter sequence/start/observation/end validator.
These early totals precede later owners and fixes. Core replay `tests-170`
passed 4,856 tests with 12 platform skips and two failures in an old moved-file
test. It expected a ROLLBACK after a failed physical COMMIT, whereas SQLite
already rolls that transaction back. The corrected expectation retains every
replacement-file byte check; all 86 focused controls pass in `tests-173`.

All six missing-index/truncation cases fail before their fixes (`tests-175`) and
pass with 63 storage/recovery controls (`tests-178`). All 156 focused retry,
opening, VACUUM, schema-maintenance and backup controls pass in `tests-187`.
Complete `walprotocol2` and `incrcorrupt` originals pass all five profiles in
`schedules-188`; `corruptI` passes all five in `schedules-189`.

Retain the initial thread failures: `tests-169` had six writer failures;
`tests-174` passes 14/16 and identifies VACUUM as the remaining path; all four
full VACUUM profiles pass in `tests-185`. The older 36-case replay `tests-151`
had one PASSIVE checkpoint timeout. That case passes in isolation with the
original timeout unchanged in `tests-164`. A clean whole-population replay
remains required; focused passes do not erase those failures.

The complete core replay `tests-214` passes **4,880 tests**, with 12 actual-platform
skips. Frozen replays include the storage worker; this fixes the packaging failures
preserved in `tests-210`. The later path/first-write changes pass all 109 API/VFS
controls in `tests-221`, after their focused red run in `tests-220`. Complete
`rdonly` passes all five profiles in `schedules-209`; `lock3` and `lock7` do so in
`schedules-222`. The orphan-WAL controls fail before the fix and pass afterward
(`tests-195/196`), as do both new/open and live-header read-only controls
(`tests-203/204`, `tests-207/208`). The complete `wal4` fault source is admitted
from native `native-faults-199` and managed `managed-faults-201`; its reviewed eager-open golden
requires one empty page, no schema and an absent or zero-byte fresh WAL.

The later complete schedules in `schedules-248/252` add eight sources.
The checkpoint/disk-full fixes pass all 18 focused controls in `storage-251`,
including native page-count, rollback and persisted integrity checks. The initial
source failures remain in `schedules-246/248`. The later complete core replay
`tests-280` passes **4,898 tests**, with 12 actual-platform skips. The 16,100-case
storage replay `tests-279` has eight stale managed physical-size goldens in
`vacuum5`, caused by the corrected, denser overflow append layout. All original
and retained `vacuum5` assertions pass in `schedules-284`; the refreshed owner
preserves every unchanged-sibling and TEMP no-op comparison. The full refreshed 86-source replay passes all 16,100 cases in `tests-288`; the later `pager3` and `savepoint6` owners have complete five-profile capture receipts.

Complete native and managed legacy fault receipts now include `savepointfault`,
`vtab_err`, `fkey_malloc`, and `incrblob_err` (`nativefaults-270/278`,
`managedfaults-277/283/285`). The older I/O adapter retains preparation, arming,
failure-result and requested reopen/checksum assertions at every managed
position. Raw BLOB helpers use symbolic IOERR results, verified against the
actual primary code. Foreign-key source 4 preserves the original helper's
intentional Tcl error-1 sentinel for the canonical constraint diagnostic.
Failed adapter captures are retained; they did not receive admission credit.
The blob source retains both complete 510,000-byte pointer-map/end-of-blob
workloads. Its large lane accommodates full trace files without sampling.

The `savepoint6` capture in `schedules-282` retains all four 1,000-iteration
model/integrity schedules. All five profiles pass 8,006 assertions each. Its earlier slow-lane capture
hit the trace-file budget and remains incomplete; the large lane preserves
every source iteration. Qualification `qualify-298` admits every original and retained assertion from `schedules-282`. The complete `walcrash2` API schedule passes all four engine/policy cases in `tests-295`: 1,023 acknowledged process cuts each, unchanged committed prefixes, complete 19-row uncommitted workloads and independent native integrity checks. The unchanged original independently passes all 1,025 assertions. The earlier `tests-287` native failures occurred before the cut loops because page size was configured after WAL initialization; the corrected fixture selects 1 KiB geometry before enabling WAL.

The later `mallocK` and `collate1` fault tails are admitted from
`nativefaults-289` and `managedfaults-290`: 48 blocks, 218 managed assertions,
and 3,545 independent native tests. Qualification-tool regression suite
`python-293` passes all 161 tests, including exact prefixed legacy I/O positions.
`pager3` retains all three ordinary SQL assertions under both policies; its
nine rollback/exclusive-locking controls and journal-file observations have
explicit per-identity exclusions. All twelve original assertions independently
pass in `schedules-297`.

The custom-sector regression preserves seven failures before the padding fix
(`tests-301`). All 22 sector/recovery/checkpoint controls pass afterward
(`tests-304`), including actual corruption of the sector overlapping the next
uncommitted WAL write. The built-in 4 KiB and NORMAL controls stay unchanged.
Complete `wal` passes all five profiles in `schedules-311`: 580 original
assertions and 575 retained per policy. Only the five explicit transitions from
unsupported journal modes are excluded. Recovery notices now report actual
committed frame counts; their exact real filenames are asserted before replay
metadata normalizes the owned fixture directory. Focused log tests first fail in
`tests-307`; complete core replay `tests-310` passes **4,912 tests**, with 12
actual-platform skips. Complete `wal3` now passes all five profiles in
`schedules-322`: 489 original assertions and 488 retained per policy. Its actual
partial-publication callback exposed the Open recovery-probe bug; the focused
regressions fail in `tests-318` and all 17 pass in `tests-320`.

Complete `wal2` passes all five profiles in `schedules-348`: 265 original
assertions and 237 retained per policy. Exclusions are twenty OFF sync assertions,
four private lock_status-only diagnostics, three rollback-mode/file-presence
assertions, and the peer-BUSY observation that depends on native exclusive-lock
elision and deferred exit. Supported exclusive-mode selectors and ordinary SQL
remain. Managed per-byte locking sequences are asserted explicitly. One empty
alignment-table page keeps the original full 8 MiB payload's next root at the
required >=8192 boundary despite denser managed packing. The section-15 sync
matrix checkpoints the original rollback-created base before observing WAL
restart; all eight NORMAL/FULL/fullfsync combinations retain their exact sync
goldens. No sync is omitted to obtain parity.

The same receipt restores the two supported locking-mode controls in `pager3`:
five retained assertions per policy, with only the DELETE selector and six
rollback-journal observations excluded. Its earlier three-assertion owner was
too narrow. Qualification `qualify-349` admits both sources and the corrected
`walrestart` padding bound. FULL may add up to three 1048-byte frames to cover
a 4096-byte sector; the racing checkpoint still must return exactly its earlier
captured frame count with zero backfill.

The unsupported-version/close regressions fail before the fix (`tests-330/332`)
and all ten pass afterward (`tests-335`). The hash/read-only regressions fail
in `tests-338`; permission inheritance has three failures with seven controls
passing in `tests-342`. All 31 combined controls pass in `tests-345`.
Complete core replay `tests-347` initially found two stale backup assertions:
the final temporary WAL close failure is now benign. The revised test verifies
actual fault consumption, allows success only at that final cleanup boundary,
and retains every old/new image and native integrity check. Complete replay
`tests-352` passes **4,933 tests**, with 12 actual-platform skips.

## Reviewed differences and exclusions

Managed FULL conservatively pads commits to a 4 KiB sector boundary. The native
macOS VFS advertises powersafe overwrite and omits that padding. Tests verify
explicit physical frame counts and checksum coverage for all padded frames;
row results, checkpoint status, busy attempts and durability remain asserted.
No sync or padding is disabled to match a native number.

The WAL reset-race adapter invokes the real checkpoint-header-read observer at
the original faultsim 660 boundary. Random index packing varies managed frame
counts; the racing checkpoint must return exactly its previously captured count
with zero backfill, followed by a complete checkpoint and integrity verification.

The raw-copy mmap corruption test retains its damaged bytes. Native SQLite copies
the malformed record opaquely; PumaDB's bounded decoder returns CORRUPT. That
stricter validation is recorded explicitly. Managed checkpoint counters remain
unsigned: no-progress is 0/0 rather than the native -1/-1 sentinel.

The ledger gives every excluded original ID and reason: rollback-mode transitions
and checkpoints, OFF/EXTRA durability permutations, exact rollback-journal xOpen
ordering, and the two per-transaction rollback-header counter assertions in
vacuum2. Their separable setup and subsequent WAL assertions remain. Checkpointed
images replace rollback-created base images where recovery depends on persisted
pages. wal64k explicitly flushes the unchanged uncommitted workload because
PumaDB's private undo does not spill into WAL automatically.

Corruption adapters persist complete inputs before changing raw bytes. Where
packing differs, they resolve and verify actual root/child/cell relationships.
The bounded managed decoder sometimes rejects a malformed record earlier than
SQLite's opaque copy/delete path; each such difference has an explicit golden.
No adapter repairs corruption to obtain a passing result.

The truncation/error-state adapter checkpoints and reopens the valid file,
loads its catalog, then applies the original damage. This recovers an empty
WAL index whose retained nPage cannot mask an external truncation. The loaded
catalog and live connection preserve every original prepare/step/finalize
boundary. SQLite's normal WAL nPage behavior remains unchanged.

The complete named-owner replay `tests-313` completed with **33,267 passes and
one failure** in the then-current 89-source ledger, including the full savepoint6 population. Its test-name
selector did not narrow the source enumeration; it is retained as a full replay
and is not described as a focused WAL result. The failure exposed the inadequate
FULL padding bound in `walrestart`; complete source capture `schedules-348`
passes its corrected bound. This does not relabel the older full replay as clean.
Candidate C209 freezes the engine after the recovery/version/close/read-only/
hash/permission fixes
(`c2e92b98aad50888896d6edbb87807f2e26ab00fea1360c61156944c8272e493`).
The replay completed before normal output directories were rebuilt; live
worker binaries were never overwritten. Timing controls run only when test
and build workers are idle.

The complete `tkt2686` disk-full sequence retains all 3,999 iterations and
passes 11,997 assertions in all five profiles (`schedules-409`, qualified `-416`).
`incrvacuum2` retains its entire 4,096-row/400-byte fixture and one-page shrink
loop: all 30 assertions pass in all profiles (`schedules-417`, qualified `-419`).
The NORMAL maximum remains three frames; conservative FULL sector padding has
separate exact physical goldens. `softheap1` adds all seven original limit and
rollback assertions in every profile (`schedules-435`, qualified `-438`).

`incrvacuum_ioerr` retains all four fault blocks and every reopen/integrity
cleanup. Original native execution passes 4,378 tests (`nativefaults-421`);
the independent managed runs pass 824 NORMAL and 845 FULL assertions
(`faults-423`, qualified `-424`). Both owners stay open with independent caches
and NORMAL locking in the fourth managed block. Native retains its original
shared pager and exclusive lock. The six named NUnit owners for this source,
`autovacuum_ioerr2` and `ioerr3` pass in `tests-431`. That replay also caught and
fixed a test-validator error: repeated legacy I/O blocks must be counted as
separate executions, not compared to a unique helper allowlist.

Reserved-byte rollback and retry plus full VACUUM/checkpoint crash injection
pass 12 cases (`tests-418`). Partial incremental-vacuum tests pass six cases
(`tests-420`), including before/after every real mutation boundary with free
and live tail pages, managed reopen, and native persisted-image integrity.
The proof validator now rejects missing/duplicate incremental-vacuum cleanup
assertions; all 13 Python storage contract tests pass (`python-425`). These
correctness results do not substitute for timing the latest engine changes.

Whole-source reviews additionally record five optional extension fault files,
the native allocator/mutex/PCACHE initialization callback fixture, and the
hot rollback-journal permission regression. `pcache` and `ioerr6` have verified
early guards in the frozen build profiles. These reviews add no passing or
skipped assertions; sources and reasons are hashed in the boundary/guard
ledgers (`source-boundaries-428`, `source-guards-430`).

The complete `walcrash3` capture (`schedules-394`, qualified `-486`) passes
**20,996 assertions in each of five profiles**. Both managed policies execute
all 9,998 seeded children, preserving actual cut receipts and native integrity
checks on copied images. The fixed post-publication size limit does not issue a
same-commit write after truncation, so the original conditional copy callback
receives no execution credit; the six direct size-limit controls exercise those
truncation boundaries separately. This is now complete source evidence, not
the earlier passing prefix.

`sortfault` retains all four configurations, 257-row index, full 300×10,000-byte
spill input and native-endian UTF-16 collation: 32,966 unchanged native tests and
29,785 NORMAL / 29,793 FULL managed assertions (`nativefaults-450`, `faults-451`).
The UTF-16 adapter contract passes in `tests-452`. `ioerr4` retains both owners
and all incremental-vacuum faults: 79 native, 42/51 managed (`nativefaults-454`,
`faults-453`, qualified `-456`). Their counts describe independent fault models.

`temptrigfault.tes` originally hard-codes five successful inserts; the unchanged
macOS native allocator run performs four and fails two final assertions.
`nativefaults-462` preserves that failure, then passes 1,489 checks with actual
successful-operation counts. The unchanged Windows original instead passes all
1,603 checks. The v95 supervisor and independent qualifier require those exact
host outcomes before running the allocation-neutral adaptation; unrelated
failures and incomplete runs are rejected. Under WAL, a failed second attached-file commit
can leave the first file committed. A native SQLite fault experiment
(`native-attached-459`) confirms this documented per-file behavior. The retained
adapter independently observes matching physical WAL-index headers and change
counters, checks publication order, and asserts exact complete rows and integrity
for each file after every position. It passes 84/138 managed assertions
(`faults-461`, qualified `-464`). This fixes an allocator-dependent expectation;
it does not add cross-file WAL atomicity. All four named IO4/TEMP NUnit owners
pass in `tests-467`.

`vacuummem` retains all 100,000 rows, three 100-byte blobs, three indexes and full
VACUUM; only three standalone C-allocator-total checks are excluded
(`schedules-466`, qualified `-469`). `imposter1` passes all eleven assertions in
every profile (`schedules-470`, qualified `-472`). Its transient root-alias fixture
now matches `build.c` by omitting implicit primary-key NOT NULL flags for imposters;
this is a test adapter correction, not a change to ordinary table constraints.

`symlink` passes all 38 assertions in every profile (`schedules-481`, qualified
`-483`). The new `NoFollowLinks` open option uses macOS `O_NOFOLLOW_ANY`, the
Linux component check plus `O_NOFOLLOW`, and inherited ATTACH policy. Default
opens keep their existing path. Custom VFS implementations fail closed unless
they implement the new method; MemoryVfs has no link namespace and Windows
retains SQLite's ignored-flag behavior. The ATTACH error now preserves its
filename, extended code and OS error. All eleven focused no-follow/file-error
controls pass in `tests-482`. Actual Linux/Windows checks remain for M19.14.

`lock2` preserves the acknowledged second process and all eleven assertions,
with explicit WAL reader/commit goldens (`schedules-485`, qualified `-487`).
`journal1` retains its complete eight-row orphan-sidecar workflow using real
flushed WAL bytes; `corruptK` retains all nine assertions and original damaged
payloads. Bounded record validation rejects overlapping BLOBs before native's
write-through-corruption operation. The final optional DBPAGE delivery is replaced
by identical raw bytes, with read-only opening of its damaged rollback-format
header (`schedules-490`, qualified `-492`). No damaged bytes are repaired.

`corruptE` passes all twenty assertions in each profile (`schedules-494`,
qualified `-495`). Its offsets were tied to format-1 packing. The retained
schedule still executes every setup statement and verifies all 256/205 rows and
ordered index keys, then uses the pinned original byte layout with only the
uncorrupted header promoted to WAL/format 4. Native verification confirms this
input before damage (`corruptE-fixture-491`); every B-tree byte and all eighteen
original corruption mutations remain unchanged. Both engines verify the loaded
image's complete rows and integrity. Exact managed diagnostics record earlier
bounded record/freeblock validation without accepting arbitrary errors.

Whole-source boundary reviews now cover 37 sources, including the optional
mmapwarm API and its dependent fixture, hot-journal PENDING-lock recovery,
rollback-only in-place VACUUM geometry restoration, and shared-cache-only duplicate
ATTACH rejection (`source-boundaries-484`). These reviews add no passing or skipped
assertions. The resource-proof validator's fourteen tests pass in `python-479`.

## Latest source and synchronization checks

Complete owners now include `shared8`, `sync`, `sync2`, `index5`, `incrblob2`,
`vtab1` and `vtab2`. Every full original and both retained policies passes
(`schedules-712/740/744/752`, `qualification-713/742/745/754`). The shared-cache
original retains its native arena behavior; private WAL peers have explicit
snapshot and missing-catalog expectations. The BLOB owner restores all eight
connection-lifetime cases without enabling unsupported dirty reads. The index
fixture retains all 100,000 original 100-byte inputs and inspects actual main-file
writes after a real checkpoint, with the unchanged forward-write threshold.

The two legacy C drivers now have complete owners (`native-legacy-707`,
`tests-710`, eight cases). `threadtest1` retains ten live workers, five database
pairs, all 10,000 inserts, sums/averages and point reads. Its old 2.5 ms native
busy window fails in the preserved `native-legacy-706` control; the compatibility
control uses the same callback with a two-second bound and joins all workers.
`threadtest2` retains all 50,000 independent open/insert/close attempts, records
actual success/BUSY results without retrying INSERT, and verifies complete
persisted contents. The original native OFF policy and the retained NORMAL/FULL
policies are separate observations. `main` and `lookaside` have complete mixed
source reviews with exact existing/new named owners (`reconciliation-767`).
Native allocator arenas/global configuration remain explicit API exclusions.

The full `tableapi` native fault loop passes 157 native tests, including the
native finish check (`nativefaults-721`). Each managed policy passes 30 assertions
and both terminal resource iterations (`managedfaults-722`, `qualification-725`).
Neither read-only result loop reaches an injected VFS resource. These zero-hit
paths do **not** claim managed heap-allocation failure coverage. An earlier
ordinary-owner rerun exposed SQL-observer allocations interfering with native
fault positions (`tests-729`, 56 failures). The allocation-free native recorder
restores all 156 named original assertions; the complete mixed cohort passes
349/349 (`tests-732`).

The savepoint trace verifier now normalizes the SQL byte representation before
comparison. The complete captured SQL/results were already passing; the failed
wrapper cohort (`tests-696`, 4,410 passed and 2,001 verifier failures) remains
preserved. All 8,006 fresh source-policy owners pass after that verifier fix
(`tests-730`). This is a harness correction, not a changed SQL golden.

Four additional engine fixes follow the original SQLite paths:

- RTREE checks a virtual `sqlite_stat1` through ordinary SQL, as
  `rtreeQueryStat1` does, and preserves its missing-column error instead of
  silently treating the table as absent. Valid virtual-statistics tables remain
  usable. ANALYZE rejects a conflicting virtual `sqlite_stat1` instead of adding
  a duplicate catalog row, following `openStatTable`'s corrupt-root boundary.
  Eight reproductions fail before the fix; all 38 targeted and neighboring
  checks pass afterward (`tests-716/718`). The complete `vtabK` source passes
  all twelve assertions in every profile (`schedules-720`, `qualification-724`).
- `synchronous=ON/YES/TRUE` now selects NORMAL, following
  `pragma.c:getSafetyLevel`. Schema scope and transaction restrictions remain;
  OFF/EXTRA remain unsupported. Large ordinary checkpoints now select the latest
  eligible frame for each page and write in page order, like `walIteratorNext`.
  The small-checkpoint allocation path, safe reader boundary, synchronization,
  and individual page fault/observer boundaries remain. Ten reproductions fail
  before the fixes; 105 focused and neighboring checks pass (`tests-736/738`).

The `vtab1` fixture now validates its declaration before querying columns, as
`test8.c:echoDeclareVtab` does. A declaration failure uses the original generic
constructor diagnostic and does not treat `%s%s` as a format string. Both exact
corrupt-catalog insertion and cleanup assertions execute. In `vtab2`, distinct
invalid UTF-8 identifiers round-trip through UTF-16 storage. Managed catalog
strings normalize that identifier and reject the absent module before publishing
another schema row; native reaches its malformed-schema collision first. The
exact dual diagnostic is accompanied by unchanged managed catalog, successful
insertion, and native integrity/MATCH on the persisted managed image
(`tests-750`, two policies). No arbitrary error or invalid persisted image is
accepted. The complete source retains all eighteen assertions.

Whole-source reviews add the mandatory `ENABLE_8_3_NAMES` guard in `multiplex3`
and the optional chunk-filename/truncation-only `multiplex4` source. All fixtures
were reviewed; these records add no executed assertions (`source-guards-715`,
`source-boundaries-715`). M19.10 remains open for the sources below and final
correctness/performance validation.

## Latest format, locking and recovery checks

The full `memdb1` source review now reconciles all 56 native assertions with
46 earlier named cases and 19 image-lifetime companions (`tests-766`). Both
engines require the actual `SQLITE_FULL` diagnostic; no trace normalization
remains. Complete `unixexcl`, `incrblob3` and `pragma4` schedules add actual
multi-process locking, raw header edits and invalid-view catalog probes
(`schedules-771/781`, `qualification-773/783`). The invalid-view probes found
that `table_list` must retain a zero-column view row when its validation SELECT
fails, while still propagating OOM. Focused regressions and full core replay
pass (`tests-778/782`).

`filefmt` retains all 41 assertions, every page geometry, both old-writer
fixtures and nested rollback. They found that the next write must repair a
stale page count before savepoints, including when a peer TRUNCATE checkpoint
leaves a nonzero page count in an empty shared WAL header. The repair follows
`btreeBeginTrans`; populated WAL snapshots keep their existing header-read
path. All fresh-owner and live-parent regressions plus 153 neighboring checks
pass (`tests-792/793`); every original and WAL assertion passes in
`schedules-796` and is admitted by `qualification-798`.

`zerodamage` retains all 400 random BLOBs and real 8192-byte sector overrides;
only three configurable native PSOW file-control assertions are excluded.
The two rollback mutation bodies retain their full rows and integrity under
WAL. Exact native/managed policy-specific WAL sizes pass (`schedules-799`).
`walnoshm` retains its full ordinary workload with an explicitly supported
SHM VFS counterpart; the original separately verifies its unsupported
version-1 VFS/heap-index contract (`schedules-803`).

The full 75-assertion `superlock` source uses the actual native test helper as
an external OS/SHM lock holder, while application SQL stays on the managed
worker. All process permutations and repeated main/WAL file swaps remain.
It found three managed defects: an internal recovery contention diagnostic,
checkpoint schema reads that prevented its busy result, and stale page caches
when repeated recovery reconstructed identical WAL headers. The fixes follow
`walIndexReadHdr`, `sqlite3WalCheckpoint` and `pagerBeginReadTransaction`:
recovery invalidates pages independently of header equality; checkpoint skips
catalog loading and distinguishes unavailable counters. The API keeps unsigned
zero counters with `HasFrameCounts=false`; SQL returns `1,-1,-1`.
All four focused regressions fail before the fix (`tests-806`), then all 45
neighboring cases pass (`tests-807`). The complete source passes every native
and managed assertion (`schedules-810`, `qualification-812`). Full core replay
passes **5,034 tests**, with twelve genuine platform skips (`tests-811`). All
**642 named policy cases** from these seven latest sources pass (`tests-813`).

C215 freezes the stale-header repair (`7d79fd6bf3aa28ec0b2a554d2651bd2dba372ea94afa9e983a6bdbd86dcf2b60`).
Its C202 common control (`m19-storage-common-801`) has no repeated >10% time
or ratio regression across 28 scenarios; cumulative <1/<1.2/<1.6/<2/<5× counts
are **1/9/17/22/28**. C212→C215 focused controls (`m19-storage-focus-802`)
cover 35 scenarios with counts **5/17/29/35/35**. Earlier generated-transfer
flags do not repeat, but growing-WAL FULL/native-default and `vacuum_into_4096`
raise new timing/ratio flags. Both remain tracked for confirmation. These
controls are not a new 448 census or the final milestone performance gate.

Three-platform qualification later found a harness lock-range mismatch in this
source. SQLite's `tester.tcl` relocates native main-file locks to 64 KiB; the
managed worker retains production locks at 1 GiB. The external native
superlock holder must use the managed range so its close cannot acquire an
unrelated EXCLUSIVE lock and run `sqlite3WalClose` behind an open managed
connection. The v93 runner applies that alignment only to the Puma superlock
fixture, leaving the original native control unchanged. All image swaps,
SQL and row expectations remain. A regression requires blocked access while
locked, retained WAL/SHM files on unlock, an invalidated header and successful
recovery. See the [qualification record](m19-three-platform-qualification.md)
for current host results and the failed Windows diagnostic.

## Latest transaction, resource and locking checks

Complete `trans` and `avtrans` schedules retain all forty growth/rollback rounds,
original randomized populations and signatures, three abandoned-writer cuts,
and actual synchronization/fullfsync checks after explicit TRUNCATE checkpoints.
Each child executes the complete generated SQL, acknowledges t2/t3 counts 0/1001,
flushes a complete uncommitted WAL frame, and is killed with SIGKILL before the
parent checks its original signatures and integrity. All five profiles pass
328/328 and 314/314 (`schedules-818/820`). Receipt validators require every
expected distinct process cut. The earlier avtrans native failures in 817/818
were an adapter setup error: auto-vacuum must be selected before WAL also for
reset_db's `./test.db` spelling. No engine change was needed for these sources.

`walseh1` retains all six original blocks and the fifty-row pair of 500-byte
BLOBs with a five-page cache. The independent resource model preserves the
original system-errno formula and reaches 34 mapping/SHM-lock fault positions
per policy across forty attempts, passing 41 assertions each (`faults-822`).
The five applicable blocks must actually reach faults; the rollback-only block
releases already-held resources and records zero new hits. The unchanged native
run passes all eight counted checks, but fault 650 is inactive on macOS
(`nativefaults-821`): actual Windows SEH remains in M19.14. These successful
native no-hit cases are not claimed as exception coverage. All **1,295** newly
admitted named tests and resource-injector controls pass (`tests-823`).

`tkt-fc62af4523` retains every indexed BLOB and both uncommitted updates in a
separate child. Its WAL counterpart verifies the live WAL survives the parent's
idempotent mode request, kills the child after an actual flush, then verifies
all committed contents, count and integrity. Native-original retains the
PERSIST/DELETE journal-deletion regression. All six assertions pass in all five
profiles (`schedules-831`). `avfs` retains all 50,000 seeded integers, 10,000
five-row inserts, both original VACUUM shrink thresholds, 300 1500-byte BLOBs,
physical growth bounds and all reopen/integrity checks on ordinary WAL files.
All sixteen native-original assertions and nine retained assertions per profile
pass (`schedules-832`); seven optional append-container/CLI assertions have exact
exclusions with native execution, not passing managed feature claims.

Reviewing `exclusive.test` uncovered a connection-default getter mismatch and
TEMP/private-memory locking-mode mismatches. `pragma.c` queries `dfltLockMode`
when unqualified, even for invalid values; `sqlite3PagerLockingMode` leaves
private/temporary images exclusive. The fixes preserve these rules without
adding locks to private images. Four reproductions fail before the fix
(`tests-824`); all six expanded file/memory/TEMP cases pass (`tests-828`). The
full core suite passes **5,040 tests**, with twelve genuine platform skips
(`tests-833`). C217 freezes this fix with engine SHA
`3724d7f7ab7456a0d04466f6bfeefbd17170e04e426cfbdcee5d9aad045d946b`.
This initial fix did not close the complete `exclusive` source; the later
full-source completion and additional lock-lifetime correction appear below.

C216's common controls have no repeated >10% flag and cumulative counts
**1/11/17/23/28** (`m19-storage-common-814`). Its 35 focused controls have counts
**4/17/29/34/35** (`m19-storage-focus-815`). They retain page-one NORMAL
checkpoint-inclusive, growing-WAL FULL/native-default and VACUUM INTO flags.
The isolated frozen C212/C216 `vacuum_into_4096` probe (`maintenance-probe-825`)
has four managed-time changes of approximately **−1.1%, +3.3%, −13.4%, +12.0%**;
the repeated managed regression does not reproduce in isolation. Candidate
slowdowns remain **2.245/1.940/1.791/1.804×**, with substantial native-time
variation. The original broader-control flag remains recorded; these isolated
samples do not replace the 448 census or prove a global regression gate.

The unchanged `malloc4` original and its lookaside-disabled supplement pass,
with all fourteen accessor stages at each actual position (`tests-844`). The
original terminates without a heap failure in this build; the separate supplement
requires reached failures after disabling lookaside before any SQL is cached.
Both managed policy owners retain every metadata/text/numeric conversion and
owned-text lifetime. Native allocator positions are not CLR failure counts.

The complete `diskfull`, `tkt2565` and `tkt-9d68c883` originals pass **876 native
checks** (`nativefaults-845`). Their real persistent FULL/I/O and transient memory
resource counterparts pass **688 assertions** (`faults-846/847`). Every fault
position retains integrity or rollback/reopen checks and releases its handles;
all three source-policy pairs plus nine injector controls pass (`tests-848`).

The formatter resource supplement checks the original 5362-byte result at twelve
capacities, sticky failure, reset, finish/disposal, terminators and sentinel bounds
(`tests-850`). All **2,868** existing `printf` owners and **230** `savepoint` owners
pass (`tests-851`). Full-source reviews reconcile both; savepoint's 24 excluded
assertions belong specifically to OFF or rollback-blocked-commit schedules.
Its later multi-client, attachment, authorization and BLOB lifetimes remain.

The complete `capi3` and `capi3c` originals now independently retain all **248 and
290** assertions, including corruption and allocator diagnostics. Ten supplemental
managed policy cases check format 5, both NULL catalog variants, unchanged corrupt
images and exhaustive catalog resource failures with owned error text. All older
C API, format and new owners pass **1,052 tests** (`tests-855`). The earlier failure
`tests-853` exposed a stale adapter expectation: the public failed-open message is
now canonical CANTOPEN and its ENOENT remains separately observable. The corrected
adapter checks both; no product change was required. These ten shared cases count
once across the two complete source reviews.

`ioerr2` retains all four fresh/reused and transient/persistent rollback loops,
32 composite-key rows with two 400-byte columns, all five reentrant reader callbacks
and updates, and the two-table 128-row auto-vacuum commit. The unchanged original
passes **3,412 checks** (`nativefaults-856`); both managed policies pass **9,948
assertions** (`faults-857`). All six blocks must reach actual resource failures and
every rollback/reentrant position preserves checksum, integrity and owned-resource
cleanup. The only omitted ordinary assertion is the deprecated global temporary
directory pragma. Native per-callback fault rearming and managed exhaustive VFS
positions are documented as distinct models. The evidence validator rejects a
missing cleanup or original position; all **26** Python controls pass.

C217 common controls (`m19-storage-common-834`) have cumulative <1/<1.2/<1.6/<2/<5×
counts **1/12/17/23/28**. Prepared primary-key reads are **1.1690/1.1180×**. The
aggregate prepare flag does not repeat in its isolated family control (`-839`).
The 35 focused controls (`m19-storage-focus-835`) have counts **5/15/31/34/35**;
the shuffled-index flag does not repeat in the complete maintenance-family
follow-up (`-840`), where managed time changes by **−21.20%/−1.87%**. That follow-up
raises a new two-existing-index creation flag (**+16.57%/+33.96%** managed time),
which remains pending confirmation. No engine code changed during these latest
fault/API additions. These controls are not a new 448-scenario result or a clean
final performance gate; the historical full census remains listed below.

The complete `exclusive2` source retains all **28** assertions and `exclusive`
retains all **53** (`schedules-860/868`). This includes the real 10,000-byte page
corruption, cached reads followed by forced reload, 64 variable-length rows,
all lock/read/write requests, actual handle counts, copied uncommitted WAL and
unchanged rollback-journal rejection. The full `exclusive` run exposed premature
release after `PRAGMA locking_mode=NORMAL`. Following `sqlite3PagerLockingMode`
and `pager_end_transaction`, the request now defers unlocking until a real
transaction finishes. The pragma no longer triggers an artificial catalog read.
Four native-backed reproductions fail before the fix (`tests-863`); all **34**
expanded controls pass (`tests-869`). A stale immediate-unlock expectation is
corrected, and `walnoshm` explicitly opens the same preexisting WAL snapshot in
both profiles. All **438** locking/resource owners pass (`tests-872`), and the
full core suite passes **5,046** with twelve platform skips (`tests-871`).

C218 (`047771e54a23a53531b3f348fde2c7f865ef58a0bcbd7277e20829c5ba2ce1fc`)
has no repeated >10% flag in either its 28 common controls (`-873`) or 35 focused
storage/maintenance controls (`-874`). Their cumulative <1/<1.2/<1.6/<2/<5×
counts are **1/11/17/22/28** and **5/16/31/35/35**. Prepared primary-key reads
are **1.1802/1.1409×**. The previously flagged two-existing-index creation does
not repeat: managed time changes **+4.06%/+2.74%**, with ratios
**1.2587/1.1939×**. These are filtered controls, not a new 448 census.

The full `oserror` native source now runs its original 20,000-open bound with
the `ENABLE_MISUSE` gate explicitly enabled in an isolated process. All original
open/unlink errors and actual native logger assertions remain. Both managed
policies reach real **EMFILE after 5,096 opens**, release all 10,192 live file
owners, then reopen with an empty catalog and successful integrity check.
Empty read-only admission and native logger ABI differences are explicit.
Directory, missing-parent and denied-parent errors retain actual errno values.
The WAL-as-directory case exposed a product bug: `File.Exists` ignored directories,
so failed admission could publish a new header before failing at WAL open.
The VFS now includes nonregular paths in its single existence operation, allowing
the real deletion failure before any header write. Both regressions fail before
and pass after the fix (`tests-877/878`). All **seven** complete OS-error owners
and **5,047** core tests pass, with twelve platform skips (`tests-879`). The Unix
existence control also checks empty files, existing and dangling symbolic links.

The complete `walmode` and `lock` owners retain **78/93** and **64/64** original
assertions (`schedules-883/892`, `qualification-884/893`). Only fifteen explicit
rollback-mode transitions/file observations are omitted from `walmode`; every
separable write, connection lifetime, private-memory/TEMP transaction and
attached-schema operation remains. Its final main/attached counts and integrity
are checked. The ordinary lock schedule retains its exact busy callback counts,
400 ms timeout, cached statements and live catalog cursor. Real peer lock
attempts replace the native private `lock_status` diagnostic.

`lock` exposed incorrect busy-callback invocation when promoting an already
owned read snapshot. Following `btree.c`'s `TRANS_NONE` retry gate, SQL-owned
reads now attempt promotion without invoking the busy handler. A read of a
different schema does not suppress retries, and incidental catalog binding does
not create a SQL read owner. Failed `BEGIN IMMEDIATE` also preserves the existing
cursor snapshot. The initial controls fail **6/10**, then **2/12** for the live
cursor extension (`tests-886/889`); all **60** expanded and neighboring controls
pass (`tests-890`). All **291** lock/WAL-mode/OS-error policy cases pass
(`tests-894`), and the full core suite passes **5,059**, with twelve actual
platform skips (`tests-900`).

The complete `expert1` review restores its contentless FTS5 shadow-table image
and the exact writable-schema collation fixture. All **24** ordinary SQL and
supplemental image/reopen cases pass (`tests-899`), including all ten rows,
registration of the unusual original collation and indexed lookup/integrity.
Optional expert recommendation/CLI contracts remain explicitly excluded. The
independent storage selection retains this reviewed source even though its
earlier review no longer routes unfinished work to M19.10.

C219 common controls (`-881`) have cumulative <1/<1.2/<1.6/<2/<5× counts
**1/12/17/23/28**, with no repeated >10% flag. C220
(`4b0df0fb449598c1396db16ec1b826f5283dd438f59f05320ca82d5f0677b4e7`)
records **1/10/17/23/28** common controls (`-902`) and **4/13/27/34/35**
focused storage/maintenance controls (`-903`). The focused run has no repeated
>10% flag. Prepared primary-key reads are **1.1173/1.1144×**. The common run
flags FULL single-row managed commit time (**+15.85%/+11.57%**) while its native
ratio changes **−4.22%/+4.36%**. The isolated paired SQL replay (`-904`) has no
repeated flag: FULL commits measure **1.1689/1.1351×**, managed time
**+14.54%/−2.18%**, and ratio change **−0.53%/+5.17%**. Preserve both receipts;
these filtered controls do not replace the final 448-scenario census.

## Restored syscall, timed lock, interoperability and PRAGMA tails

The complete `syscall` and `shared6` owners qualify in `schedules-907` and
`qualification-908`; all 154 named cases pass in `tests-910`. `syscall` retains
39 of 80 original assertions, including real native `open` EINTR injection at
all nineteen requested positions (sixteen reached faults followed by terminal
misses), TEMP cache pressure and multi-owner locks. The test-only Darwin shim
wraps actual system calls. The excluded assertions exercise SQLite's private
syscall registry, journal or chunk-size ABI. The one-byte legacy MSDOS file
acceptance difference has an explicit native/owned golden. `shared6` retains
38 of 39 assertions, all four owners and the full SQL; private WAL snapshot and
writer outcomes replace shared-cache arena locks. Newly successful writes are
retained in subsequent results.

`writecrash` has five passing owners (`tests-912`). The native original reaches
331 write-cut positions and 994 assertions; native WAL reaches 166/499 under
each policy, and Puma reaches 88/265 NORMAL and 89/268 FULL. Each child exits at
its actual selected VFS write without disposal; terminal success proves that
all positions were exhausted. The original 100 UNIQUE 900-byte rows and all
33 updates retain their full recovery checks. `walsetlk_recover` adds three
passing owners (`tests-914`): an acknowledged child holds the actual recovery
lock, the parent checks the 500 ms busy deadline and BUSY_RECOVERY result, then
releases/joins the child and verifies all rows from both engines.

`walsetlk` retains 45 of 50 original assertions (`schedules-919`,
`qualification-921`, `tests-923`). Both actual writer processes acknowledge
their held transactions, wait two seconds and successfully join. Deadlines
1000, 1100, 5000 and 0x7fffffff remain unchanged; only five private xSleep call
counts are excluded. The Tcl adapter now evaluates hexadecimal/octal/maximum
integer timeout values before sending SQL; its dedicated regression passes in
`tests-918`. Evidence-validation tests reject missing or reordered peer
acknowledgments (`python-929`, 28 passing controls).

`backcompat` now executes all 142 assertions in both writer directions under
both policies (`tests-931`, four passing source owners). Each run uses eight
distinct real native peers. It retains all indexed rows, actual uncommitted WAL
transfer/recovery, 2,304 FTS documents, 900 fourteen-token inserts, the complete
Genesis text multiplied sixfold, every incremental merge and all 200 RTREE
rectangles. The original Tcl lexical comparison accidentally excludes the WAL
branch at version 3.54; the port uses version comparison and restores all eight
assertions. Both peers use the production 1 GiB reserved/lock-page offset.
The managed FTS4 pending-buffer layout initially yields twelve segments versus
six native segments; this single physical golden remains explicit, and all
subsequent merges and integrity results pass. Historical executables remain
an unavailable version boundary, not claimed compatibility coverage.

`vacuum3` qualifies all four I/O blocks and both transient/persistent allocation
schedules: eight blocks, 801 NORMAL and 845 FULL managed assertions, and 5,756
unchanged-native control tests (`nativefaults-932`, `faults-935`,
`qualification-936`). Both NUnit owners pass (`tests-938`). All 93 ordinary
assertions, original seven-request geometry loops, 256 three-BLOB rows,
9,456-byte payloads, 129-row fault fixtures, UTF-16 and peer handles remain.
Physical file-size observations checkpoint actual WAL pages. WAL page-size
preservation is distinguished from native rollback VACUUM resizing.

The restored `pragma.test` storage tails exposed omitted attached schemas,
incorrect zero limits, missing per-row index diagnostics and unchecked binary
identity under nonbinary collations. They also exposed ALTER TABLE overwriting
directly edited catalog constraints with cached SQL. Six direct native
comparison regressions fail first (`tests-939`). The fixes follow
`pragma.c`/`util.c` and `alter.c`: share the error budget across schemas, count
each unreachable page despite grouping its diagnostics, support partial schema
checks, preserve original argument-token semantics, probe each row's actual
index entry and rewrite the stored SQL. The first full run caught malformed
UTF-8 replacement in that rewrite (`tests-946`); using the existing lossless
SQL decoder fixes it. The native-backed quick-check control also corrects an
old test expectation: quick_check retains index entry-count checks.

All 72 focused controls pass (`tests-948`); the complete core suite passes
**5,065 tests with 12 existing conditional skips** (`tests-951`). The complete
native source passes 233 assertions and each retained engine/policy run passes
221 (`schedules-950`, `qualification-953`). Only seven deprecated process-global
temporary-directory and five optional native VFS PRAGMA-callback assertions
are excluded. All attached unused-page, limit, UNIQUE/NOT NULL, swapped-index,
1,024-row fixed-byte corruption and final malformed-cell assertions remain.
The six richer owned corruption diagnostics are explicit goldens. All 442
named PRAGMA cases pass within `tests-954`. That cohort's 132 imposter/corruptL
failures were stale diagnostics; complete recaptures and replay pass
(`schedules-955`, `qualification-956`, `tests-957`), with imposter now using the
unchanged original row-ordinal patterns. Candidate C221 freezes these fixes
with engine SHA `d0b44d85c0018478fb4bb3df9acabee3baeb20bd58b662f1943a5996cba1b668`.

C220→C221 common controls (`m19-storage-common-958`) have no repeated >10%
managed-time or slowdown-ratio regression across 28 scenarios. Both-pair
cumulative counts below 1/1.2/1.6/2/5× are **1/9/16/22/28**, versus
**1/11/17/23/28** for the immediately previous engine. Prepared primary-key
reads measure **1.1285/1.1353×**, indexed same-rowid updates **1.1459/1.1665×**,
NORMAL single-row commits **1.2398/1.2450×**, and FULL commits
**1.0557/1.6604×**. The latter ratio is variable; managed time changes are
+6.31%/+8.67%, and neither the time nor ratio flag repeats above 10% in both
pairs. The 17 maintenance controls (`m19-storage-focus-960`) likewise have no
repeated flag, with cumulative counts **2/7/13/16/17**, versus
**2/6/13/16/17**. These focused controls do not constitute a fresh 448 census.

## Latest source and fault validation

C222 fixes incremental-vacuum integer parsing/overflow and prevents a prepared
`auto_vacuum` setter from changing a format already initialized by a peer's
metadata commit. The focused regressions pass 24 cases (`tests-963`), and the
full core suite passes **5,077**, with twelve existing conditional skips
(`tests-966`). The complete `incrvacuum` source passes all **167** original and
retained assertions (`schedules-967`, `qualification-968`); all **334** named
policy cases pass (`tests-970`). Evidence independently validates all 258
incremental-step/interleaved-write events. The explicit failed-prepare auto-vacuum
flag and corrupt physical/declared image-size boundaries remain documented.
The complete `sharedA` review and acknowledged live-thread counterpart pass all
five supplemental owners (`tests-973`).

The optional `quota` and `multiplex` sources now retain their separable fault
tails as well as their earlier complete independent SQL workloads. Native
originals pass **1,263 / 1,860** checks (`nativefaults-978`). The managed tails
pass **236 / 243** and **238 / 245** assertions under NORMAL/FULL, respectively
(`faults-980`, `qualification-981`). All **674** related named owners pass
(`tests-983`). Optional quota accounting and multiplex physical-chunk/global-VFS
registry contracts remain explicit exclusions; no reduced BLOB population is
credited as the original workload.

The complete `walvfs` source retains all **34** original assertions under both
policies and both engines (`schedules-990`, `qualification-991`). All **68**
named managed policy owners pass (`tests-992`). Actual VFS callbacks interrupt
the second checkpoint write, propagate an owned NoMemory result, and alter
mapped read marks to exercise bounded lock retries. An allocation-free native
recorder is necessary because the ordinary SQL observer would consume the
injected native allocation fault. Native sticky malloc-failure state, sequential
VFS behavior, eager-open timing and an unusable shared-memory mapping have
explicitly reviewed contract/physical-layout differences. No simulated mapping
or substituted smaller population is used.

The later M19.14 v98/v99 replay corrects physical goldens in this fixture and
in `walhook`/`waliter` that predate C224/C225 sector-neighbor protection. The
iterator's current managed frame counts are **10,010 NORMAL / 10,037 FULL**,
versus the unchanged native count of **10,000**. Ten unchanged neighboring
pages and 27 FULL padding frames account for the difference; every original
leaf image, update and integrity check remains. In `walvfs`, NORMAL's first
checkpoint contains three frames, and its live WAL occupies **8,416 / 12,608**
bytes under NORMAL/FULL. An 8,000-byte size limit cannot truncate that valid
recovery prefix. All **114** affected policy owners pass complete Release/Debug
replays on all three hosts. These corrections change the physical expectations
and their ledgers only; production code, native goldens and SQL are unchanged.
See the [qualification record](m19-three-platform-qualification.md) for the
retained original failures and final full-corpus gate.

C222's engine SHA-256 is
`eb27a03f7fcda0a6cc24a52d8dd3dc9e99fde510309a57215d704280caed7e21`.
Its C221→C222 paired 28-control run `m19-storage-common-976` initially flags FULL
single-row commits and aggregate prepare. That run remains recorded. The
unchanged-engine repeat `m19-storage-common-977` has **no repeated >10%**
elapsed-time or slowdown-ratio regression. Cumulative counts below
**1 / 1.2 / 1.6 / 2 / 5×** are **1 / 10 / 16 / 22 / 28**, versus baseline
**1 / 10 / 16 / 23 / 28**. These 28 common-operation controls are not a new
448-scenario census.

The full `shared_err` source exposed two `page_size` setter defects: live-peer
contention incorrectly returned BUSY, and a metadata-only commit did not fix an
otherwise empty catalog's page geometry. All six focused reproductions fail
before the correction (`tests-998`). Following `pragma.c` and
`sqlite3BtreeSetPageSize`, the request is now retained without forcing a resize
of an owned/fixed image; genuine checkpoint I/O failures still propagate.
All **88** focused and neighboring controls pass (`tests-1000`), followed by
**5,083** core tests and the same twelve conditional skips (`tests-1002`).
C223 freezes this change as SHA-256
`4bc341714a20c314b2c2b5d3b352df77e4e4baa900d3ce64eb605a7165be7e81`.

`shared_err` retains both full 200-row large-BLOB forward/reverse cursor
fixtures, all 1024 indexed rows, every owned I/O/allocation position and cleanup
assertion. The native original passes **8,699** checks (`nativefaults-988`).
NORMAL/FULL pass **14,422 / 14,572** managed assertions (`faults-1003`,
`qualification-1006`), and both complete NUnit owners pass (`tests-1011`). Only
native global shared-cache/thread-cleanup configuration has no managed resource.
The trace stores repeated large SQL payloads once with checked lossless
references; all SQL calls, rows, assertions and failure positions remain.
Earlier resource-budget failures (`faults-989/993`) are preserved as incomplete
negative evidence, not admitted. All **31** Python storage evidence tests pass
(`python-996`), including missing/reordered cleanup and invalid reference cases.

The complete native `resetdb` source passes **27** assertions; all **nine**
independent SQL assertions pass on both engines/policies (`schedules-1005`,
`qualification-1014`). The restored tail includes the four-row peer fixture,
ten two-BLOB rows and both indexes at 512-byte pages, and UTF-8/TEMP ownership.
Ten typed counterparts pass (`tests-1011`): full first-page corruption at both
original geometries, fresh empty owner creation, an active reader at its third
row, the exact original future-write-version header, and independent UTF-16 /
UTF-8 TEMP owners. The native in-place RESET_DATABASE contract is explicit;
PumaDB creates a fresh independent owner and does not mutate another live handle.
All 18 named ordinary policy cases pass (`tests-1018`); the complete source is reconciled with its typed companions (`reconciliation-1019`).

`storage-host-owners.json` pins eight complete host source reviews and **33**
compiled native/managed policy cases. All are genuinely skipped on macOS
(`tests-1011`), with **zero host passes** claimed. `storage-driver-routes.json`
pins both orchestration sources and every consumer; both campaigns remain open
in M19.13. These statuses remain separate from passing source schedules.

## Recent crash and sector corrections

The complete `savepoint4` source now has five passing NUnit owners, alongside
all 110 named retained `jrnlmode` cases (`tests-1049`). Its unchanged native
original executes **3,468** assertions. Every one of the 25 first-phase and
13 second-phase rounds remains, including both WAL/main-file targets in the
second phase: **51** independently terminated round/target groups per policy.
Managed NORMAL/FULL enumerate **72 / 76** actual child processes, including
**21 / 25** acknowledged power-loss cuts and all 51 terminal successes each
(`schedules-1038`, `qualification-1047`). Native WAL controls independently
enumerate **150 / 175** positions. Different operation counts are retained,
not forced equal. Full prospective count/MD5 signatures, original integrity
assertions, and independent native recovery reject partial images. A real
power-loss counterpart checkpoints its preimage and closes every parent handle
before the child starts; recovery never trusts a surviving process cache.
The invalid live-parent diagnostic captures (`1025/1028`) remain negative
evidence, and 32 Python evidence tests reject missing/reordered/mismatched
process receipts and missing round/terminal populations (`python-1046`).

These cuts exposed two engine defects. Following `pagerWriteLargeSector`,
commits with pages smaller than the declared device sector now retain unchanged
neighbor pages in the WAL. A torn checkpoint write can then recover the whole
affected sector. Expansion occurs after savepoint restoration and before header
publication. The exact six corrected regressions fail against frozen C223
(`tests-1033`); the earlier `1030/1031` page-lease assertion mistakes are not
valid before/after evidence. Following `pagerOpenWalIfPresent`, a malformed
main-file header can bootstrap geometry from a checksum-valid, committed WAL
page-one image. Uncommitted and checksum-invalid WALs remain rejected. Both
header regressions fail before this correction (`tests-1034`). All 37 focused
and neighboring tests pass (`tests-1035`).

The six initial full-suite failures (`tests-1039`) were physical-write control
assumptions: incremental vacuum must count actual byte changes separately from
required unchanged recovery copies; partial-checkpoint ordering needs untouched
whole sectors to make progress behind a pinned reader. Their corrected controls
pass all 28 cases (`tests-1043`). The full core suite subsequently passes
**5,091** tests, with the same twelve conditional skips (`tests-1050`).
C224 freezes the fixes as SHA-256
`ef66280aca8a13eaf3d2fbd1f5365b94cbc33f1e2e876c859c16e89390dda551`.
Its paired C223→C224 common-operation controls (`m19-storage-common-1044`)
have **no repeated >10%** elapsed-time or slowdown-ratio regression. Cumulative
counts below **1 / 1.2 / 1.6 / 2 / 5×** are **2 / 9 / 17 / 22 / 28**, versus
**2 / 10 / 17 / 23 / 28** for baseline. These are 28 controls, not a new 448 census.
The preceding C222→C223 check (`m19-storage-common-1013`) likewise had no repeated
regression: **1 / 10 / 16 / 22 / 28**, versus **1 / 11 / 17 / 23 / 28**.

`jrnlmode` retains all independent SQL, supported size-limit settings, three
full 32-row/three-column 1000-byte BLOB populations, update/commit sequences,
auto-vacuum, locking and TEMP ownership. Pure rollback selectors/file extents
have 42 explicit excluded identities; mixed workload observations instead check
all original rows or full payload counts. No rollback journal is simulated.
Native original passes **97** assertions and each retained engine/policy passes
**55** (`schedules-1042`, `qualification-1045`). Reconciliation now records
**64** complete earlier/process owners and **6,195** named cases (`1052`).

The sector-protection regression sweep is now resolved. C225 avoids rewriting
unchanged neighboring pages already protected by the current valid WAL generation;
resetting the generation removes that protection. Full captures `1060–1064` retain
the original workloads, checksums, error results and integrity assertions. Their
physical frame counts and damage offsets now cover every actual recovery copy.
The full NUnit replay passes **11,069** selected cases, including `savepoint4`,
`nolock` and `lock5` (`tests-1076`). The earlier failing captures remain evidence;
no failed prefix received admission credit. Core C225 passes **5,093** tests
with twelve conditional skips (`tests-1057`). Its C223→C225 paired common controls
(`m19-storage-common-1058`) show no repeated >10% elapsed-time or ratio regression:
cumulative counts below **1 / 1.2 / 1.6 / 2 / 5×** are **1 / 9 / 18 / 22 / 28**,
versus baseline **1 / 10 / 17 / 23 / 28**. These are 28 controls.

`nolock` retains all immutable/ordinary read-only permutations, the full 1,000-row
indexed population, real main-file locking observations and cold uncommitted WAL
copies. Its unsupported `nolock=1` selector is an explicit contract boundary.
`lock5` retains its full 10,000-row insertion, overflow/indexed populations, cache
pressure, private-reader visibility and cold copies. Pure optional lock-file
markers are excluded; no dotfile/flock/none VFS implementation is claimed.
The original native controls execute **25 / 36** assertions and each retained
engine/policy executes **24 / 30** (`schedules-1073`, `qualification-1075`).

`crash4` retains all twelve autocommits and all thirteen committed-prefix states,
fifty repeats per delay level, alternating main/WAL targets, and a successful
terminal child. The unchanged original executes **1,653** assertions. Each
retained engine/policy executes **303** assertions over **101** positions,
including 100 actual cuts. Every managed child has an acknowledged process
receipt; a cold native copy must match one complete allowed prefix. All five
NUnit owners pass (`schedules-1078`, `qualification-1079`, `tests-1083`).

`ioerr` retains its 129-row VACUUM populations, 1,299-column overflowing record
header, attached-file creation, cold uncommitted WAL copy, 500 indexed rows,
512-byte-page incremental vacuum, 2,048-byte sectors and all original overflow
payloads. Every managed I/O position closes all owners, checks cold integrity,
and acquires a fresh writer. Only two master/hot-rollback-journal protocol blocks
are excluded. The native original passes **10,806** tests; managed NORMAL/FULL
pass **1,639 / 1,942** assertions in fifteen blocks (`native-faults-1084`,
`faults-1086`, `qualification-1087`, `tests-1091`).

## Native syscall faults and unpublished schema ownership

`sysfault` now retains all 49 original fault blocks and the ordinary setup
assertion. The unchanged native original passes **1,428** tests. Managed
NORMAL/FULL pass **770 / 813** assertions at **769 / 812** real syscall positions
(`native-faults-1095`, `faults-1120`, `qualification-1121`). A separate native shim
redirects only PumaDB's assembly imports; Tcl and the runtime keep normal OS
calls. Each receipt records the installed syscall family, actual errno values,
visited calls, failure counts, persistence and position. Native allocation counts
are never equated with managed counts.

The original main-file locking body runs before native WAL mode. Its counterpart
therefore faults main-file fcntl calls, retaining all nine errnos in both ordinary
and exclusive modes. Direct boundary controls additionally exercise SHM byte
ranges. The unsupported fake rollback-journal marker and CHUNKSIZE/fallocate
allocation-hint ABI are explicit boundaries. Block 3 has no reached managed
allocation-hint syscall and receives no fault-hit credit. The mmap fixture is
checkpointed before saving so its original SELECT reaches an actual failed
mapping on main-file pages; both transient and persistent mapping blocks must
record hits. Directory-open denial retains PumaDB's stricter durability contract,
accepted only with actual `IOERR_DIR_FSYNC`, rather than any generic I/O error.
Every position cold-opens all original main/attached files with native SQLite,
checks integrity, acquires a new managed writer and requires zero live VFS owners.

The source exposed three defects, now fixed:

- Nonblocking macOS fcntl calls retried persistent `EINTR` indefinitely. They now
  follow `os_unix.c:osSetPosixAdvisoryLock` and `sqliteErrorFromPosixError`, returning
  retryable errors to the caller's busy policy. Query/unlock failures also return
  promptly; permission and I/O error identities retain their OS origin.
- macOS `fstat` with `ENOMEM` incorrectly reported database allocation failure.
  It now returns `IOERR_FSTAT`, as SQLite does, preserving the actual errno.
- An error while first loading the TEMP schema leaked its unpublished pager.
  TEMP/ATTACH initialization now disposes an unpublished pager and restores the
  connection's interrupt-owner list on failure. SQLite's TEMP B-tree is registered
  before later setup; its ATTACH failure path explicitly closes the new B-tree.

The persistent lock hang is captured in `system-probe-1093`. The original TEMP
leak fails both transient and persistent controls in `tests-1108`; all four
TEMP/ATTACH enumeration/retry controls pass after the fix (`tests-1110`). The
isolated native boundary test checks **152** errno/range/persistence observations,
including release/reacquisition after every failure. The new NUnit owners all
pass (`tests-1123`), as do all **78** earlier open/EINTR source cases (`tests-1124`).
The full core suite passes **5,097** tests with the same twelve conditional skips
(`tests-1118`). Thirty-five Python evidence tests pass, including negative checks
for dropped syscall positions, wrong errnos and missing cleanup (`python-1127`).

C226 is frozen with SHA-256
`09a136a6db4953ecca8e657c14775de5ce1d6fe968deaa9815d24f8eea8765e6`.
The identical-harness archive is `artifacts/performance/m19-c226-controls`
(`freeze-1129`); the earlier `common-1128` attempt refused a harness mismatch
before executing any scenario and has no performance credit. Paired C225→C226
common-operation measurement `m19-storage-common-1130` shows **no repeated >10%**
elapsed-time or slowdown-ratio regression. Cumulative counts below
**1 / 1.2 / 1.6 / 2 / 5×** are **1 / 11 / 17 / 23 / 28**, versus baseline
**1 / 9 / 17 / 23 / 28**. These are the 28 common-operation controls, not a new
448-scenario census; final full-population measurement remains required.

The complete `crash2` source retains its 32,032-row, three-column population,
all 1–8 KiB sectors, five co-resident-page CREATE rounds, 29 WAL-target and nine
main-target mutation rounds, and the initial 3072-byte/2048-byte-sector case.
All five executions pass **83/83** (`schedules-1132`, `qualification-1133`).
Each NORMAL counterpart records **72 real cuts + 44 terminal positions**;
each FULL counterpart records **101 cuts + 44 terminal positions**. Every cut
has an actual child status/managed receipt, independent native recovery, and
complete old/prospective schema and row signatures. No round loses its large
population after a terminal commit. The first diagnostic (`1131`) preserves a
Tcl variable collision that produced an invalid child SQL command; it has no
admission credit. All **166** named policy cases pass in `tests-1136`; Python
contract checks reject missing rounds, wrong sectors, mismatched digests and
unacknowledged child exits (`python-1134`, **36** passing checks).

The complete `crash6` page-size source passes **140/140** in all five profiles
(`schedules-1140`, `qualification-1143`), retaining all ten two-COMMIT 4096-byte
rounds, ten 2048-byte insert rounds, and thirty 32,000-row mutations across
1024–8192-byte pages. Each engine/policy records **60 actual cuts and 50 terminal
successes**. Every whole-schema/row digest must match the old image or one of
the actually reached original transaction prefixes. All **446** named crash2
and crash6 policy cases pass with the extended evidence validator (`tests-1145`).

`crash7` passes **293/293** in all five profiles after forwarding its original
twenty seed requests (`schedules-1156`, `qualification-1161`). The earlier
`1144` capture passes its assertions but has no admission credit because those
seed requests were not forwarded to native children. All 126 first-phase
main/WAL target and starting-geometry rounds retain their original 25–9456-byte
BLOBs and indexes. The final fixture retains 16,384 inserted rows, deletion of
odd rowids, all 8,192 survivors and twenty vacuum rounds. NORMAL records
**209 cuts + 146 terminals** and FULL **272 cuts + 146 terminals** per engine.
Every recovery preserves all BLOB bytes, the complete logical schema, row
counts, starting WAL geometry and native integrity. In-place rollback page-size
conversions remain an explicitly native-only contract; every requested page
size is still executed and recorded in the WAL counterpart.

A three-command reproducer (`native-empty-crash-1149.tcl`, result `1153`)
exposes an upstream **test6.c crash-helper bug**, not a demonstrated SQLite
engine bug. With SEQUENTIAL/SAFE_APPEND and an empty pending-write list,
`writeListSync` selects an element from zero entries and segfaults on arm64.
The FULL retained crash3 run `1139` correctly fails these exits; its unchanged
original and NORMAL native/managed source executions pass. An isolated copy
adds only a nonempty-list guard (`build_crash_fixture.py`, build `1154`);
three empty-list configurations now exit at the actual power-loss status 255
(`1157`). The vendor source, original control binary and SQLite engine are
unchanged. Only retained crash3 native children select the separately hashed
helper. Full requalification passes all five **991/991** populations in `1158`, admitted
by `qualification-1178`. Neither a passing prefix nor a segfault counts as an
acknowledged cut.

The VACUUM crash and empty-write-list boundary NUnit cohort passes all **596**
cases (`tests-1163`). The complete device source now has **1,982** named policy
cases; the combined crash3/malloc3 NUnit replay passes all **1,984** cases in `tests-1181`.

The complete `malloc.test` admits **74 retained blocks / 781 NORMAL + 923 FULL
assertions** (`faults-1180`, `qualification-1183`). Its unchanged, unobserved
native control passes **17,047** checks (`nativefaults-1146`). All 954 lines were
reviewed, including UTF-16 inputs/outputs/static ownership, aggregate and
aux-data callbacks, 1,024-row VACUUM, both 500-row count fixtures and every
original cleanup. Four rollback/global-lifecycle blocks (13/14/27/31), each
with two native allocator profiles, are explicitly excluded. The indexed
32-row pager-error fixture performs an actual failed WAL rollback before its
NOMEM reads. Each retained legacy fault position additionally closes all
handles, verifies zero VFS owners, recovers an independent copy with native
SQLite, reopens through PumaDB, checks integrity and acquires a new writer.
Both source-policy NUnit owners pass in **tests-1186**.

The original block-32 exclusive/peer-cache fixture rejects WAL with `BUSY` on
both engines (`malloc32-wal-1165`). Its retained counterpart keeps both warm
caches, indexed updates and peer integrity checks in NORMAL locking mode;
other owners retain real exclusive-mode faults. The first cold integrity run
also identified a **fixture mismatch, not engine corruption**: tester.tcl moves
the reserved lock page to 64 KiB, while the new managed allocation lane initially
used the production 1 GiB position. Native inspection then incorrectly treated
page 65 as reserved. The complete source now uses the original 64 KiB location.
A separate production-geometry control passes all three small/large-cache
cases and verifies all 500 complete records (`tests-1175`). Failed diagnostic
malloc captures `1164/1167/1171/1176` remain preserved and receive no admission credit for that source; the separate malloc3 population in `1176` is admitted.

The complete `malloc3.test` retains its full 703-line SQL/PREP/TEST program:
all **44 SQL instructions in both passes**, all native TEST repetitions and
duplicate names, rollback hooks, autocommit observations, complete catch-up
transactions, the live catalog cursor and every integrity assertion. Its
unchanged native control passes **5,743** checks (`native-faults-1168`). Managed
resource enumeration passes **2,636 NORMAL / 2,874 FULL** assertions
(`faults-1176`, `qualification-1179`), with **88 block occurrences**. Native
`test_malloc.c::faultsimStep` confirms that the original `-repeat 0` means a
single transient failure in both passes, despite the old source comments;
the managed driver preserves that behavior. Python and C# validators check the
entire instruction sequence and each recovered transaction, rather than
comparing allocator counts. Final cold reopen, writer acquisition and zero
file owners are additional checks. Both policy owners pass in the combined **1,984-case** NUnit replay `tests-1181`.

The complete `io.test` retains **26 ordinary assertions per policy**, versus
**28** in the unchanged native original (`schedules-1197`,
`qualification-1198`). All **52** NUnit cases pass in `tests-1210`; the first
replay exposed a numeric JSON parsing error in the new C# evidence validator,
fixed before the successful replay. Both engines publish the same frame
sequence: NORMAL **2/1/1/1/1/4/1/1/1/3**, FULL
**3/2/2/2/2/5/2/2/2/4**. These are actual WAL frames, including FULL padding,
not fabricated pager-write counters. Every original 2,048-row spill and
indexed cache fixture, 4,096-row rollback, device selector and active geometry
is retained. Independent cold native integrity rejects both deliberately
corrupted images while the warmed connections remain valid. Validators require
all 17 device observations, ten frame observations and two cold corruption
proofs; the 41 Python contract checks pass in `python-1204`. Only two
rollback-journal-header observations are excluded. Atomic-write branches remain
under the unchanged disabled native capability guard.

The complete `pagerfault.test` port is admitted: **6,938 NORMAL / 7,561 FULL**
checks in `faults-1212`, qualified in `qualification-1214`. The unchanged native
control passes **29,397** checks (`native-faults-1199`). Both NUnit policy owners
pass in `tests-1217`. Validators require all **360 fault-block occurrences**,
including duplicate block 21, the full **2,048 indexed 800+800-byte rows** at
512-byte geometry with a WAL index of at least 96 KiB, all **49 seeded crash
rounds** with sixteen reserved bytes, complete backup geometry observations,
and the actual write/unlock-only fault family. The fixture retains thirty
nested cursors, the 18,001-byte BLOB, 20,000-byte columns, 64 1,500-byte rows,
all savepoints and vacuum workloads. Five fault bodies containing only journal
mode changes are excluded, but each complete preparation executes separately.
The 17e child acknowledges its original committed Latham write and closes;
that setup is not claimed as a crash test. Memory/VFS resource injectors now
compose, so geometry and named-memory fixtures cannot bypass real faults.
The temporary backup mismatch uses the documented managed logical-repacking
extension: preserve the 4,096-byte destination while copying every 1,024-byte
source row. SQLite's original expects READONLY. This remains a contract
boundary, not a new engine defect.

The complete `walcrash.test` owner retains **2,970 assertions per policy**
(`schedules-1185`, `qualification-1221`), plus the unchanged native original.
All **792 original child groups** and all 99 seeds per phase remain, including
the two-child overwrite rounds, three/eleven/twelve-commit prefixes, and
512–16,384-byte device geometries. Each managed child enumerates actual sync
cuts through terminal success, records the complete prospective schema and row
digest before COMMIT, and requires native cold-copy and managed recovery of the
same whole old or reached committed prefix. NORMAL's explicit final checkpoint
exposes its sync boundary; no artificial per-commit checkpoint is inserted.
The **5,940-case NUnit replay `tests-1223` passes completely**. Process-launch
and capture durations are not engine performance ratios.

The complete `misc7.test` source passes **180 checks per policy**
(`faults-1241`, `qualify-1242`); unchanged native passes **1,195**
(`native-faults-1218`). Both full I/O-fault bodies, the 256-row/three-column
100-byte cache fixture, original 2,000 ms timeout and malformed roots remain.
Both original file-exhaustion SQL bodies execute in distinct managed processes
under a recorded 256-descriptor limit, release exactly one descriptor per retry
through success, preserve EMFILE and zero leaked owners, and verify all four
original rows plus integrity after recovery. The native control uses the same
explicit limit. A directory-sync EMFILE may return the documented stricter
IOERR_DIR_FSYNC instead of CANTOPEN; it is independently recorded, not converted
into a synthetic native result. Native-pointer/global allocator ABI and hot
rollback-journal observations remain explicit exclusions. The native run with
an impractically high inherited descriptor limit was stopped with an owned
receipt (`native-faults-1216`); it receives no completion credit.

The complete `shared.test` source passes **208 assertions per policy and engine**
(`schedules-1256`, `qualify-1257`), versus **210** unchanged originals.
It restores both loops, all **100 nested cursor scans**, fourteen nested
connection scans, attachment orders, UTF-16 opens, TEMP triggers, close
rollback and full memory-image populations. Private WAL readers observe
committed snapshots; newly permitted writes are retained, with four setup
probes explicitly rolled back to preserve the next original schema fixture.
Actual descriptor counts differ and have separate exact goldens. Named memory
images use an explicitly owned public MemoryVfs rather than a global shared
URI cache. The readonly-main attachment counterpart checks the original
(55,66) writes in its private memory image and isolation from the peer's memory
image; the unchanged original retains shared-URI visibility. Only two native
shared-arena-report assertions are excluded. Python/C# validators require the
full cursor/connection populations and zero final handles in both loops.
All **418** new `misc7` and `shared` NUnit cases pass in `tests-1261`. All **44** Python evidence-contract checks pass in
`python-1258`; missing, duplicated or reduced populations fail validation.

These sources exposed two production defects. A missing WAL in an EACCES
nonwritable POSIX directory lost SQLite's READONLY_DIRECTORY cause during a
read-only fallback. Following `os_unix.c::unixOpen`, the fix preserves that
cause only for the missing WAL; existing empty/valid WAL files with missing
SHM still return CANTOPEN. Four pre-fix failures (`tests-1233`) become twelve
passing native differential permission cases (`tests-1239`), including
unchanged file bytes, no sidecars and successful permission-restored recovery.
No extra filesystem operation is added to successful opens.

`main.c::sqlite3ParseUri` replaces inherited READONLY access bits for
`mode=memory`; PumaDB incorrectly retained them. `attach.c` also applies
ATTACH_WRITE/ATTACH_CREATE restrictions after parsing the URI, whereas PumaDB
applied them before parsing. Six focused pre-fix cases fail (`tests-1250`);
all **93** new and neighboring configuration/URI/permission controls pass in
`tests-1252`. `native-uri-1254` separately confirms the exact real native
configuration order. Literal `:memory:` retains its read-only contract,
private memory images remain isolated, the main file stays read-only, and
explicit attached-write restrictions cannot be bypassed by a URI. Full core validation passes **5,126 tests**, with twelve actual platform skips
(`tests-1262`). Candidate **C227** is frozen with the matched C226 harness
(`freeze-1263`, engine SHA `4d5b575d4a06ecde2eda037e1b970c39e9e48e45833f84c4f0599ff2362f8bcc`).
The established untiered 28 common controls (`m19-storage-common-1266`) have
no repeated >10% time-and-ratio regression. Cumulative counts are
**1 / 10 / 17 / 22 / 28**, versus **1 / 11 / 15 / 22 / 28** for C226.
The borderline FULL batch result clears in the SQL repeat (`sql-1268`), but
single FULL commits then flag +51/+54% elapsed and +36/+61% normalized.
An identical C227-vs-C227 SQL control (`identical-sql-1270`) also flags the
same scenario: +36/+22% elapsed and +19/+25% normalized, demonstrating
substantial I/O timing variability with identical engine and harness bytes.
This is evidence against attributing that flag to the two open-path fixes;
it does not establish a new stable commit latency. Default-runtime controls
`common-1264` and `default-1267` preserve large reversing FTS timing changes;
the latter and the identical-binary `identical-default-1269` have no repeated
regression flags. All raw histories are retained. These are focused controls,
not a new 448 census; final matched performance confirmation remains required.

`crash8` is complete (`schedules-1273`, `qualification-1274`, all **70** NUnit
cases in `tests-1277`). All 45 unchanged native assertions pass; 35 retained
assertions run under each policy. The full 22 crash groups enumerate actual
sync positions through terminal success, retaining six large indexed rows,
all ten tables, both attached seven-row images and all nine paired 64-row
900-byte rounds. Warm-parent, independent native cold-copy and fresh-parent
recovery must agree on complete per-file committed prefixes. All nine copied
uncommitted WAL images retain 64 rows and 57,600 bytes. Ten rollback-header or
master-journal-name observations are explicit exclusions, not invented WAL
successes. Earlier missing fixture-function/cache-flush adapter failures remain
in `schedules-1265/1271`. No production fix was needed for this source.

`storage-dynamic-schedules.json` adds the complete `crash.test` capture
(`schedules-1279`, `qualification-1284`): **890** unchanged native assertions,
**270 NORMAL / 276 FULL** assertions on both engines. The original journal
loops reach 99 bounded cuts and a 113th terminal position. Actual WAL loops
reach their third NORMAL or fourth FULL position; these different resource
counts are preserved rather than equated. NORMAL records 128 crash groups,
367 positions and 243 cuts; FULL records 130 groups, 486 positions and 362
cuts. All ten initial seeds, all 99 32,000-row mutation rounds, both attached
32,000-row tables, overflow/root relocation and CREATE/DROP workloads remain.
Each cut checks full schema and rowid/type/value digests against native cold
recovery, then restores the full baseline before the next random round. All
parents close before a WAL power-loss cut: retaining a live SHM index across
simulated loss of unsynchronized WAL writes is not a whole-system power-loss
model. `schedules-1276/1278` retain those adapter-development failures. The
fresh whole-source NUnit replay passes in `tests-1285` (8m13s). All **46** Python
protocol/evidence tests pass (`python-1283`), including removal, duplication,
partial-image and fabricated-terminal rejection.

## Final source owners and remaining platform obligations

The complete `walthread.test` port passes all **33** fresh NUnit owners
(`tests-1288`): all **57** unchanged native assertions and 32 engine/policy/
thread-or-process permutations. Stages 1–4 keep their full 20-second durations,
ten MD5 reader/writers plus a checkpoint owner, four open/close churn roles,
ten ordered recurrence writers, and the nine-row REPLACE/reader workload.
Stage 5 retains five simultaneous opens on a real **65,536 × 900-byte** WAL.
All workers use dedicated threads or acknowledged processes; every final image
passes independent native integrity. The prior `tests-1282` thread failures
were in the post-await leader-thread identity assertion; capturing that identity
before awaiting workers fixes the assertion. The complete fresh run, rather
than the previously passing process subset, supplies completion evidence.

The complete `pager1.test` source now qualifies (`schedules-1296`,
`qualification-1297`). The unchanged original passes **1,372** assertions;
native/managed NORMAL/FULL each pass **1,244**. The fresh NUnit replay passes
all **2,488** named policy cases (`tests-1300`). Its **128 explicitly excluded
occurrences** concern rollback/master-journal observations, in-memory OFF/MEMORY
mode switching, and 25 native `mxPathname` field boundaries. All independent
SQL remains. The path-dependent 25 original identities must still form the
complete consecutive range in each fresh native run.

Retained pager evidence checks all 22 attached/path permutations, all 15 raw
sector sizes, seven page geometries, 35 nested-query schedules, and full payloads.
All 126 indexed/unindexed UPDATE rounds copy an actual flushed uncommitted WAL
and check independent native recovery before managed reopen. The separate
1,024-row copy retains both 1,500-byte columns. The size-hint case actually
preallocates **20 MiB**, retains all **48 × 10,000-byte** rows and confirms that
WAL close/checkpoint reclaims the unused allocation to **494,592 bytes**.
Cross-geometry native WAL backup rejects the transfer; owned backup repacks the
complete catalog while retaining 4 KiB destination pages. Both outcomes and
contents are asserted explicitly. Native cache misses are **3 / 4 / 1**;
managed actual VFS read bytes are **2,448 / 3,572 / 1,124**. These are different
measurements, not comparable counters. An initially misselected observation
tracker was caught and corrected before admission. The final in-memory rollback
regression retains the full **31 → 16 → 31** page-count/max-page-count behavior.
No additional production change was required for these two source ports.

All 419 selected sources now have a source-level disposition. Eight implemented
actual-host sources await M19.14: `bigfile`, `bigfile2`, `bigsort`, `symlink2`,
`win32lock`, `win32longpath`, `win32nolock`, and `win32shm`. Their macOS guards
receive **zero host execution credit**. The orchestration-only `soak` and
`mallocAll` drivers have complete source/consumer reviews and explicit M19.13
campaign tasks, also with **zero campaign execution credit**. The final local
named-owner reconciliation and performance confirmation follow below; historical
failed/interrupted captures remain preserved.

## Performance history

Performance controls use frozen harnesses and report PumaDB/native elapsed-time
ratios. The C202→C204 full run (`m19-storage-069`) has cumulative candidate
counts **76 / 165 / 264 / 334 / 441** below **1 / 1.2 / 1.6 / 2 / 5×**, versus
**76 / 165 / 263 / 331 / 440** for baseline. It precedes later fixes and is not
final M19.10 evidence. Three codec timing flags and a growing-WAL FULL ratio
flag need confirmation. Native timing variation alone does not resolve a flag.

C202→C205 common controls (`m19-storage-common-113`) have no repeated >10%
time-and-ratio regression: cumulative counts **1 / 10 / 17 / 23 / 28**, versus
**1 / 10 / 17 / 22 / 28**. These are 28 controls, not the 448 census. C206 freezes
subsequent fixes (`824f3384b8b60998cf40433f6719dcc7c53f3227e4ca6fab7ce0af95057d3094`);
its full two-pair run `m19-storage-193` reports cumulative counts
**73 / 162 / 259 / 334 / 441**, versus baseline **74 / 163 / 261 / 339 / 441**.
The jsonb_extract preparation and common FTS LIMIT query need focused timing
confirmation. The earlier codec/growing-WAL flags do not repeat in this run,
but no noisy result is erased. C206 common controls `m19-storage-common-191`
(untiered) and `-192` (default runtime) show no repeated >10% time-and-ratio
regression. The full run predates the orphan-WAL/header/path/first-write fixes;
final correctness and performance confirmation remain open.

The later complete C202→C207 run `m19-storage-255` reports cumulative counts
**74 / 161 / 258 / 337 / 440** below **1 / 1.2 / 1.6 / 2 / 5×**, versus baseline
**71 / 171 / 261 / 334 / 441**. All 448 scenarios have two reversed-order pairs;
a threshold requires both unrounded ratios to be below it. This run predates
the external-reader control. Initial flags include alternating-NULL encoding,
FTS memory update/commit, common LIMIT queries and one-step WAL/NORMAL merging.
Those flags do not repeat in the four-family focused run `m19-storage-focus-258`.
That follow-up does flag WAL/FULL FTS update/commit: **2.0052 / 2.1151×**, versus
**1.7846 / 1.7386×**, with elapsed-time increases of **14.36% / 22.04%**.
The memory update fixture's earlier change correlates with collections crossing
the median; allocation and the per-operation median remain stable. The FULL
write flag still requires confirmation and investigation. No clean performance
gate or final milestone performance result is claimed from these runs.

C202→C209 common controls `m19-storage-common-355` contain 28 scenarios and two
reversed-order observations. There is no repeated >10% elapsed-time **or** ratio
regression. Cumulative counts below 1 / 1.2 / 1.6 / 2 / 5× are
**1 / 11 / 17 / 23 / 28**, versus **1 / 11 / 16 / 23 / 28** for baseline.
Prepared primary-key reads are **1.1380 / 1.1466×**, indexed same-rowid updates
**1.1728 / 1.1621×**, single-insert NORMAL commits **1.2206 / 1.2656×** and FULL
commits **1.1191 / 1.0539×**. This smaller control set does not include the earlier
WAL/FULL FTS maintenance flag and is not a new 448-scenario census.

The next frozen engine, C210 (SHA-256
`85c931bc69c8e8828a95ba5c8c52c72ee1c8ed25d938c24c35a96c6df2526c1a`),
includes the moved-file diagnostic and WAL size-limit recovery fixes. The full
core suite passes 4939 tests with 12 actual-platform skips (`tests-387`).
Its common control (`m19-storage-common-390`) has no repeated >10% elapsed-time
or slowdown-ratio regression across 28 scenarios; cumulative counts below
1/1.2/1.6/2/5× are **1/11/17/23/28**. The focused FTS/pager control
(`m19-storage-focus-391`) likewise has no repeated flag across 25 scenarios.
FULL FTS update/commit measures **1.7964/1.7586×** SQLite, so the earlier
2.0052/2.1151× flag does not repeat. Growing WAL with 3000 FULL commits measures
**0.9968/1.0699×** (native default) and **1.0105/1.0608×** (conservative native
PSOW=0). These are focused controls, not a new 448 census. They predate the
reserved-byte and partial incremental-vacuum changes; those still need timing.


C211 freezes the later corruption, incremental-vacuum and backup fixes (engine
SHA-256 `17282900af3081a5cacd9d86e120586c764f938f4efd837a908124430a871384`).
The clean paired common-operation run `m19-storage-common-635` has no repeated
>10% elapsed-time **or** ratio regression across its 28 scenarios. Cumulative
counts below 1/1.2/1.6/2/5× are **1/10/17/23/28**. Prepared primary-key reads are
**1.1665/1.1421×**, batched NORMAL inserts **1.2634/1.2753×**, FULL inserts
**1.1951/1.2201×**, indexed same-rowid updates **1.1470/1.1606×**, and single-row
commits **1.3048/1.3265× NORMAL / 1.1439/1.1076× FULL**.

The fresh full C202→C211 comparison `m19-storage-636` completes all **448** fixed
scenarios with both reversed-order pairs. Cumulative counts below
**1 / 1.2 / 1.6 / 2 / 5×** are **76 / 158 / 264 / 329 / 440**, versus
**75 / 160 / 258 / 339 / 440** for the matched baseline. These counts require
both unrounded observations strictly below the threshold. The full run flags
prepare/finalize, boolean-cold, common LIMIT/detail queries and the 16-step
NORMAL merge. The isolated 66-scenario follow-up `m19-storage-focus-641` does
not repeat those same flags, but flags detail-none, detail-column and
common-limit-rowid. Detail-column has repeated elapsed-time and ratio increases
of about 10%; the other two have ratio flags. These moving FTS flags remain
under review; the clean common-operation controls do not erase them or establish
a final milestone performance gate.


## Final C227 measurement and named-execution audit

The fresh complete C202→C227 census (`m19-storage-1303`) retains all **448**
identities, 112 raw reports and two reversed-order pairs. Cumulative candidate
counts below **1 / 1.2 / 1.6 / 2 / 5×** are **74 / 158 / 268 / 340 / 440**;
matched baseline counts are **80 / 165 / 265 / 336 / 440**. The
complete scenario table (`docs/performance/performance-m19-storage-1303-scenarios.md`)
retains raw managed/native times, allocations, all ratios and flags. This is a
correctness milestone, not attainment of the inherited performance target.

The full sweep flags wide-constant owned encoding, growing-WAL FULL commits,
CREATE INDEX with two existing indexes, FTS common LIMIT, two FTS merge cases,
and generated-column transfer. None of those seven flags repeats in the complete
159-scenario affected-family confirmation (`m19-storage-focus-1306`). That run
has three different ratio flags: declared BLOB affinity (managed essentially
unchanged while native is 18–19% faster), rare cold FTS lookup (managed +18%/+2%),
and VACUUM INTO 4096 (managed +9%/−22%, native −8%/−33%). They remain in the raw
history; follow-up results do not replace full-census threshold counts.
The 28 protected common controls (`m19-storage-common-1307`) have **no repeated
>10% managed-time or ratio regression**, with cumulative **1 / 10 / 17 / 23 / 28**
versus baseline **1 / 9 / 16 / 23 / 28**. Default-runtime history stays separate:
`default-1308` flags FTS5 changing updates and requires its isolated confirmation.

The final named-execution audit independently enumerates **349,499** ordinary,
resource-fault and dynamic NUnit owners. It found **72,370** names with complete
source captures but no recorded NUnit replay (`completion-1305`), including
41,992 `walcrash3` names and 100 owners across 50 fault sources. They remain open
until fresh replay. The checker searches all historical TRX filenames and uses
the latest actual result timestamp; its initial fixed-filename scan
(`completion-1304`) was incomplete and is not completion evidence. Historical
non-passing source captures and all performance flags remain preserved.

## Disk-full recovery and incremental-vacuum evidence

Runs 1315–1317 are invalidated by exhausted disk space; they do not establish
SQLite or engine failures. The [artifact cleanup](artifact-retention.md)
preserves their diagnostics and restores space for complete reruns. Repeated
whole-source failures now retain a bounded summary after the first full error.
The cohort runner records free space, checks every required named result, and
can use an isolated test assembly while another run keeps its frozen binaries.

The interrupted ordinary replay also exposed stale `incrvacuum2` physical WAL
goldens from before C224/C225 sector protection. The new full capture 1336
passes all **30 assertions in each of five profiles**. The original remains
unchanged. Both retained policies execute every original 4096-row/400-byte
fixture, one-page shrink, attached-schema case, 37-root transaction,
two-million-byte insert/delete and 64 KiB-page transaction.

The additional observer exposed a fixture initialization gap: `tester.tcl`
sets the native pending byte before the managed command adapter is installed.
The retained source now reapplies its actual **64 KiB reserved-page position**
before opening new images. This repairs the test fixture, not production code.
At every shrink, the observer validates the live WAL header, salts and frame
checksums using pinned upstream `wal_common.tcl`, compares latest payload bytes
with the prior checkpointed main image, and requires unchanged pages to share
sectors with changed pages. It checks actual one-free-page progress through
every pointer-map and pending-byte boundary, including the terminal no-op.

| Full one-page shrink population | Native, either policy | PumaDB NORMAL | PumaDB FULL |
| --- | ---: | ---: | ---: |
| Initial page / free-page count | 4215 / 4171 | 4208 / 4164 | 4208 / 4164 |
| Observed steps, including terminal no-op | 4172 | 4165 | 4165 |
| Maximum genuinely changed pages per shrink | 3 | 3 | 3 |
| First / maximum new WAL frames | 2 / 3 | 16 / 24 | 23 / 31 |
| First / maximum WAL extent, bytes | 1104 / 1640 | 8608 / 12896 | 12360 / 16648 |
| Final page / free-page count | 3 / 0 | 3 / 0 | 3 / 0 |

This preserves SQLite's `btree.c:incrVacuumStep`/`allocateBtreePage` regression
against rewriting preceding freelist trunks. PumaDB's extra frames protect
unchanged sector neighbors during checkpoint recovery, with FULL padding in
addition; they do not conceal extra logical page changes. The exact native and
managed goldens remain separate. All **49** Python storage-admission tests pass,
including omission, duplicate-position, bad-progress and excessive-rewrite
rejection tests. The shared adapter, chunksize/fallocate/I/O neighbors and reset
counterparts also pass **294/294** named checks in receipt 1341.

The complete missing ordinary-source replay (`tests-1340`) passes **30,284**
named checks: all 30,278 names missing from census 1305 and six already-covered
neighbors selected by the same complete-source filters. This includes the
updated 60 incremental-vacuum policy owners. The refreshed reconciliation
(`reconciliation-1342`, checked independently in `audit-1343`) still owns 66
sources and 6,233 distinct existing/supplemental names; repeated reset tests
add no coverage. Source selection, build guards, scope boundaries, host owners
and orchestration routes also pass their checks. Actual host/campaign work
continues to receive zero execution credit here.

The complete missing resource-fault replay (`tests-1334`) passes **100/100**
source-policy owners across all 50 selected sources, with no skips. Its
70-minute run includes the full original window-fault populations under both
policies; no fault positions or source loops were sampled.

The frozen worker remains C227. The isolated validator build has a separate
binary identity; all **303** recorded production
source/build inputs still match C227 provenance. No performance numbers are
collected concurrently with these source replays.

## Closing local validation

All five M19.10 tasks are complete within their stated scope. Final census 1346
checks the 419 source hashes and their explicit dispositions, current ledger and
receipt hashes, complete assertion identities, and the latest actual named
results. Ordinary coverage is **349,324** names across 178 complete sources;
resource coverage is **174** source-policy owners across 87 sources; the dynamic
crash source contributes one owner. The separately reconciled 66 API/process/
helper sources retain 6,233 named cases, with shared owners never counted as
new assertions.

| Fresh validation | Result |
| --- | --- |
| Missing ordinary cohorts, including corrected `incrvacuum2` (1340) | 30,284 passed; all 30,278 missing names plus six previously covered neighbors |
| Missing resource-fault cohorts (1334) | 100 passed; all 50 sources and both policies, no skips |
| Full `walcrash3` named replay (1333) | 41,992 passed; original native control and both retained native/managed policies, no skips |
| Shared adapter, chunksize/fallocate/I/O and reset companions (1341) | 294 passed |
| Core engine regression suite (1314) | 5,126 passed; 12 existing platform skips |
| Storage evidence/admission controls (1337) | 49 passed |
| Source selection, reconciliation, boundaries, build guards, host/campaign routes | Passed; host/campaign execution credit remains zero |

The 81-minute crash replay keeps all 9,998 seeded children per complete source
run and every native recovery/receipt check. The child explicitly uses FULL in
both parent-policy profiles; this is not a claim that NORMAL commits survive
power loss. The disk-full failures in 1315 remain in history, superseded by
actual later passing results for every affected name. No engine change was
needed for the final replay fixes: they corrected stale physical expectations
and the fixture's reserved-page initialization, with stronger byte-level proof.

The complete **448-scenario** C202→C227 performance census remains 1303; the
engine is unchanged, so the replay work does not replace or selectively revise
that population. Counts are cumulative, requiring both unrounded observations
strictly below each threshold:

| Slowdown versus native SQLite | C202 | C227 |
| --- | ---: | ---: |
| <1× | 80 | 74 |
| <1.2× | 165 | 158 |
| <1.6× | 265 | 268 |
| <2× | 336 | 340 |
| <5× | 440 | 440 |

The complete scenario table (`docs/performance/performance-m19-storage-1303-scenarios.md`)
retains times, allocations and all flags. All seven initial full-census flags
fail to repeat in the 159-scenario affected-family confirmation. The 28 protected
common-operation controls have no repeated >10% managed-time or slowdown-ratio
regression. This establishes a local regression check, not attainment of the
inherited <1.2× goal.

Default-runtime FTS history stays separate. The FTS5 update flag in 1308 moves to
FTS4 update in 1312, then to FTS4 term lookup in 1347. The identical C227 control
1349 and fresh C202→C227 repeat 1350 have **no repeated regression flags**. Large
within-engine swings remain: for example, the identical control records FTS5
term medians from about 11.95 to 55.42 ms. Sample transitions are consistent with
runtime warm-up/tiering, an inference rather than proof of a single cause.
These startup-sensitive measurements remain a future optimization/measurement
target; the flagged observations are preserved and are not called fixed code.

The final untiered FTS confirmation 1351 also has **no repeated regression
flags**, with these two observed slowdowns:

| Memory / one-batch operation | C227 slowdown versus SQLite |
| --- | ---: |
| FTS4 term lookup | 1.926× / 1.905× |
| FTS4 changing update | 1.054× / 1.016× |
| FTS5 term lookup | 2.560× / 2.441× |
| FTS5 changing update | 1.192× / 1.174× |

Actual Windows/Linux branch execution, large-host lanes and the two aggregate
campaigns remain explicit M19.14/M19.13 obligations. No current macOS skip,
successful compilation, helper-only review or individual consumer run closes
those later execution tasks.
