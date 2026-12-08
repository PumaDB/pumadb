# Local test artifact retention

The October 29, 2026 cleanup restored **444.3 GiB of available disk space**
after the M19 storage replays exhausted the volume. This is the measured free
space after cleanup, not a sum of reclaimed file sizes: APFS sharing and delayed
reclamation make that sum unreliable.

| Generated data | Cleanup | Evidence |
| --- | --- | --- |
| Obsolete build and Python caches in historical artifacts and `tmp/samples` | Removed 415 `bin`, `obj` and `__pycache__` trees; retained source files | Deletion receipt (`artifacts/m19-storage/cleanup-build-1326.json`) |
| Completed passing Tcl captures | Removed 119,795 disposable `testdir` working directories after checking their passing completion again; retained complete events, scripts and reports | Summary (`artifacts/m19-storage/cleanup-scratch-1327.json`), per-directory receipt (`artifacts/m19-storage/cleanup-scratch-1327.jsonl`) |
| Identical archived event traces | Replaced three initial duplicates and another 31,539 copies with hard links after full SHA-256 equality checks | Initial receipt (`artifacts/m19-storage/cleanup-1322.json`), bulk receipt (`artifacts/m19-storage/cleanup-deduplicate-1328.jsonl`) |
| Identical binaries in frozen benchmark snapshots with provenance | Replaced 6,602 duplicate DLL, PDB and native-library files with verified hard links | Receipt (`artifacts/m19-storage/cleanup-binaries-1329.jsonl`) |
| Disk-full diagnostic output | Losslessly compressed `tests-1315/run.log` and verified its decompressed hash; retained its TRX | Archive receipt (`artifacts/m19-storage/tests-1315/run.log.archive.json`) |

The final verification (`artifacts/m19-storage/cleanup-final-1330.json`)
confirms that all **2,686** artifact paths referenced by the M19 ledgers still
exist, all 25 files in the active frozen harness match their recorded hashes,
and all 18 engine copies in C202, C227 and C226-controls retain their expected
hashes. The 419-source storage selection also passes its independent check.
Source snapshots, acquired upstream corpora, performance reports, qualification
receipts and failed-run evidence remain available. The unsuccessful transparent
compression experiment and its disposable probe were removed.

For subsequent runs:

- Write each capture or frozen build into a new directory. Hard-linked archives
  are immutable; rebuild into a new snapshot rather than overwriting a file in
  an old one.
- Remove passing captures' working databases only after their complete event
  stream and qualification evidence have been retained. Keep failed images
  until the failure has been investigated.
- Use `tools/m19/deduplicate_artifacts.py` with an unused receipt path for exact
  trace deduplication, or `--scope frozen-binaries` for provenance-backed binary
  snapshots. It verifies complete contents before replacing an alias.
- `run_missing_storage.py` requires 50 GiB of free space before a cohort starts
  and records start/end free space. It also checks that every requested named
  result appears and passes. A disk-full or incomplete run receives no passing
  execution credit.
- Failed whole-source results retain one full diagnostic; subsequent generated
  names carry a bounded error summary, avoiding hundreds of megabytes of
  repeated failure text.

During the final full run, another **257** completed passing macOS Release
traces were transparently compressed on the local APFS volume. The exact
review (`artifacts/m19-final/apfs-alias-review-v101-r2.json`),
operation receipt (`artifacts/m19-final/apfs-trace-compression-v101.json`)
and independent verification (`artifacts/m19-final/trace-compression-verified-v101.json`)
account for **10.22 GiB** less allocated space. Every file was closed, at least
ten minutes old and smaller than the compression tool's 2 GiB limit. All
original paths, complete hashes, aliases, modes, owners and modification times
remain intact. Free space rose from about **26.53% to 27.08%** while Debug
testing continued. No additional external transfer was made.

A matching Debug pass compressed **257** completed passing traces and recovered
**10,968,817,664 allocated bytes (10.22 GiB)**. Its
review (`artifacts/m19-final/apfs-alias-review-v112.json`),
operation receipt (`artifacts/m19-final/apfs-trace-compression-v112.json`)
and independent full re-read (`artifacts/m19-final/trace-compression-verified-v112.json`)
verify every original path, hash, alias and metadata field. All traces were
closed, at least ten minutes old and below 2 GiB. Free space was **26.84%** at
the independent check while the remaining corpus continued. This changes only
local storage allocation and supplies no additional passing-test credit.

For Windows/Linux validation, `tools/run-disk-guarded.py` runs a command with
its temporary files inside a new evidence directory and samples free space
every half second. It stops the process tree at the larger of 25% free space
or 20% plus 5 GiB, leaving headroom above the 20% requirement. It records the
minimum observed free space, full command output and exit status; it never
deletes another run's artifacts. The Windows implementation uses a job object
so termination also works for the non-administrator SSH account.

```sh
python3 tools/run-disk-guarded.py --output artifacts/validation-new \
  -- dotnet test tests/PumaDB.Tests/PumaDB.Tests.csproj -c Release --no-build
```

Use `--path` for additional mounted filesystems that the command may write to.
For a VM, also monitor the host filesystem containing its virtual disk.
An interrupted command or a nonzero test exit status is not a passing run.

The [M19.14 Tcl port](m19-tcl-cross-platform.md) executes original-source owners
on Windows and Linux. The former blanket platform-skip runner is retired; its
historical receipts grant **zero passing assertion credit**. On memory-constrained
machines, partition actual source owners into bounded, non-overlapping cohorts
and reconcile every identity. Only original host guards and documented feature
boundaries may be skipped.
If Linux's large-file fixtures are scheduled separately, exclude `M19Linux`
from the first command and account for all twelve cases in the separate runs.

Storage runs 1315–1317 were interrupted or invalidated by disk exhaustion and
receive no passing execution credit. The subsequent
[M19.10 qualification](m19-storage-implementation.md) records the completed
replacement owners; the [M19.14 qualification](m19-three-platform-qualification.md)
tracks the fresh platform runs and their separate evidence. Cleanup never
turns an interrupted result into a passing test.

During M19.14, candidate v37 was superseded after additional full-corpus
diagnostic failures. Its owned workers were stopped and verified absent before
archiving 182 large trace paths (115 distinct files). The original 66.21 GB
is preserved in 2.71 GB of gzip data; decompression was checked against each
complete original SHA-256 before its raw path was removed. The
archive manifest (`artifacts/m19-final/retired-v37-trace-archives-v44.jsonl`)
maps every original path to its adjacent `events.jsonl.retired-v44.gz` file,
and the summary (`artifacts/m19-final/retired-v37-trace-archives-v44.summary.json`)
records the boundaries and observed free space. Decompress that adjacent
archive to restore a raw trace for inspection. Failed and interrupted traces
retain their original status; no v44 inputs or active traces were removed.

The v44 snapshot's directory filter initially omitted 34 historical evidence
files referenced by frozen audit ledgers. The files were restored byte for
byte from the retained originals, with a transitive dependency review and full
SHA-256 checks. The restoration manifest (`artifacts/m19-final/historical-input-restoration-v44.json`)
pins each file and the source snapshot; the transfer archive contains only
those historical inputs. Engine, test and source binaries were unchanged.
The original macOS audit failures remain in their full-suite TRX files. A
separate one-case rerun passes in Debug and Release, and final reconciliation
must explicitly join that rerun and restoration proof. Restoring an input
alone never grants a passing result or conceals the original failure.

## Additional v44 host qualification evidence

The Windows restoration manifest `historical-input-restoration-v45.json` pins
17,349 historical files (100,049,546,572 logical bytes). The 7,078,777,836-byte
transfer archive has SHA-256
`2f9d3245f283eddc1b61988a3ef94c062551ac4c4ba662f949534ab2ddff4fbe`.
The completed Windows installation receipt verifies every input; two historical
macOS-native references live in a separate reference folder so that current
host binaries remain unchanged. The three failed audit owners retain their
original results and require explicit passing reruns.

The duplicate local transfer archive was removed after destination verification,
with its complete Windows copy retained for direct transfer to Ubuntu after
benchmark timing. `historical-staging-archive-offload-v47.json` records that
boundary. Source inputs, manifests and test evidence remain intact.

The v46/v47 test supplements build against the unchanged v44 engine and worker.
Their provenance records every source override and binary hash. The stopped
v45 path-only rerun receives no final pass credit; its process receipt confirms
zero surviving descendants.

Additional macOS cleanup retains all paths and bytes for SHA-identical completed
traces using hard links. `passing-scratch-cleanup-v46.json` records removal of
ten closed, fully passing fixture working directories (5.05 GiB). Four uniquely
owned retired v37 traces were losslessly compressed with complete raw and gzip
hash verification; restore them from their adjacent `.retired-v47.gz` files.
No active or failed trace was discarded, and original result statuses remain.

## Interrupted v44 runs and local v49 archives

The macOS v44 corpus and companions stopped at the guard's 25% reserve;
the user-required 20% floor was preserved. Interrupted outputs retain their
original statuses. The replacement harness runs use new directories.

Nine closed passing runtime traces were retained byte for byte on the mounted
work volume before the larger transfer was rejected by automatic approval
review. Their original paths are symlinks; inspecting those raw traces requires
`/Volumes/work/pumadb-m19-qualification-20261031` to be mounted. The
receipt (`artifacts/m19-final/completed-trace-offload-v48.jsonl`) and
summary (`artifacts/m19-final/completed-trace-offload-v48.summary.json`)
pin all 32,569,242,525 bytes. Further external transfers were paused until the
separate eight-trace approval documented below.

The safer local-only cleanup archived 76 closed, superseded runtime files with
85 original aliases: 111,589,829,365 raw bytes are preserved in 3,884,155,372 gzip
bytes, reclaiming about 100.31 GiB. Every decompressed SHA-256 was verified
before removing a raw alias. All known historical inputs were excluded. The
manifest (`artifacts/m19-final/runtime-trace-archives-v49.jsonl`) maps paths
to adjacent `events.jsonl.retired-v49.gz` files; the
summary (`artifacts/m19-final/runtime-trace-archives-v49.summary.json`)
records observed space and the scope. Decompress the adjacent archive to restore
a raw trace. Failed and interrupted observations remain failed or interrupted.

## Final harness replays and further local retention

The same verified v45 archive was streamed directly from Windows to the
expanded Ubuntu VM; all 17,349 historical files were verified after extraction.
No second large local archive was required. The v49–v51 harness trees also
retain derived historical sibling files, with separate restoration receipts;
these copies grant no new execution credit.

A further current-run deduplication receipt (`artifacts/m19-final/completed-trace-dedup-v52.summary.json`)
records 41 byte-identical closed trace aliases and 7.40 GiB of recovered
allocation. Full SHA-256 equality, stable metadata and absence of open handles
were checked before each atomic hard-link replacement. Every original path
and byte remains available.

Nineteen more closed, superseded companion traces retain 5,076,023,052 raw bytes
in 403,501,355 gzip bytes. The manifest (`artifacts/m19-final/retired-companion-trace-archives-v54.jsonl`)
and summary (`artifacts/m19-final/retired-companion-trace-archives-v54.summary.json`)
record full raw/compressed hashes and the local reserve. Each adjacent
`events.jsonl.retired-v54.gz` restores its original trace; required historical
inputs and active traces were excluded.

The user explicitly approved the separate eight-trace manifest (`artifacts/m19-final/trace-offload-review-v53.json`).
Its completed transfer receipt (`artifacts/m19-final/reviewed-trace-offload-v53.summary.json`)
records **53,200,330,654 bytes (49.55 GiB)** and all **75** preserved local
aliases. Every destination was read back and SHA-256 verified before each
local alias became a symlink. The destination is
`/Volumes/work/pumadb-m19-qualification-20261031/historical-traces-v53`;
reading these historical inputs requires that volume to remain mounted.
The earlier, larger transfer rejected by automatic approval review was never
performed. This separately approved manifest defines the transfer's exact scope.

The macOS v49 corpus reached its 25% guard before that transfer finished.
Its interrupted corpus receives no final pass credit; five completed hour
campaigns remain independently valid. Five surviving detached children were
stopped with recorded ownership (`artifacts/m19-final/interrupted-macos-v49-retired-v58.json`).
The disk guard now freezes and stops POSIX descendants across session boundaries,
with a process test confirming that unrelated sessions survive.

Another local archive (`artifacts/m19-final/retired-runtime-trace-archives-v58.summary.json`)
retains 66,674,153,222 raw bytes in 2,316,221,072 gzip bytes across 136 distinct
traces and 152 aliases. Its manifest (`artifacts/m19-final/retired-runtime-trace-archives-v58.jsonl`)
pins original and compressed hashes; every decompressed hash was checked.
Adjacent `.retired-v58.gz` files restore the original bytes. Frozen input aliases
and active files were excluded.

The replacement macOS qualification uses disjoint batches in isolated Release
and Debug roots. Each batch must finish and match its exact discovery owner set
before closed successful runtime traces can become adjacent `.qualified-v60.gz`
archives. Per-batch manifests retain full raw/compressed hashes and round-trip
verification. This bounds disk growth while preserving every event byte;
failed, incomplete, open and immutable historical traces remain untouched.

Windows also uses transparent NTFS compression for four specifically inventoried
retired v37 runtime traces. Each file is held exclusively, hashed in full before
and after compression, and checked for unchanged size, identity and modification
time. The original paths remain directly readable. Compression runs with low I/O
priority and the same disk guard; it does not select current outputs or historical
inputs and gives no new passing-test credit. The per-file completion receipt is
`retired-windows-ntfs-compression-v65.json` on the Windows qualification host.
All four files completed on 2026-10-31, recovering **42,815,002,550 bytes
(39.88 GiB)**. Every original SHA-256 matched after compression.

On macOS, a further transparent APFS compression pass (`artifacts/m19-final/apfs-trace-compression-v85.json`)
preserves **145 historical traces through all 1,560 regular-file aliases**.
Their 50,037,931,957 logical bytes remain directly readable at the same paths;
compression recovered **46,870,876,160 allocated bytes (43.65 GiB)**.
The independent alias check (`artifacts/m19-final/apfs-alias-verification-v85.json`)
confirms their sizes, modification times, shared identities and compression
flags. Each file was closed and hashed before copying, after compression and
after atomic replacement of every enumerated alias. File modes and ownership
were preserved, and the 25% free-space reserve remained enforced.

The locally built [afsctool](https://github.com/RJVB/afsctool) utility runs only
on temporary copies before those checks. Its
provenance (`artifacts/m19-final/apfs-compressor-provenance-v85.json`)
pins the source commit, dependency and binary. Prior `ditto` attempts left
the originals unchanged; only their fully verified redundant temporary copies
were removed. This local compression creates no external-mount dependency and
grants no new passing-test credit.

A second completed APFS pass (`artifacts/m19-final/apfs-trace-compression-v86.json`)
uses the same checks for **1,876 smaller traces through 12,373 aliases**.
It preserves 58,837,226,675 logical bytes and reduces allocated storage by
**53,085,962,240 bytes (49.44 GiB)**. Its
independent alias audit (`artifacts/m19-final/apfs-alias-verification-v86.json`)
confirms all paths. Together the two passes preserve 2,021 distinct traces and
13,933 regular-file aliases, recovering about **93.09 GiB**. Available macOS
space was about **583 GiB (31.4%)** at completion while the full tests continued.

Ubuntu's v96 consolidation receipt (`artifacts/m19-final/linux-input-dedup-v96/frozen-input-dedup-v96.json`)
records **1,096 duplicate immutable input copies**, recovering
**24,923,803,648 allocated bytes (23.21 GiB)**. Each selected historical
`UpstreamM19` JSON/JSONL file was replaced atomically with a hard link to an
identical file on the same volume. Full hashes, mode, ownership, modification
time and extended attributes were checked before and after replacement.
Current and queued snapshots, runtime outputs and databases were excluded.
An independent verification (`artifacts/m19-final/linux-input-dedup-v96/frozen-input-dedup-verified-v96.json`)
checked every preserved path and all affected source-freeze manifests. Free
space rose from **29.35% to 35.60%** while the tests continued. These frozen
inputs remain immutable; consolidation gives no new execution credit and
creates no external-mount dependency.

Windows also completed transparent compression of 230 inactive historical inputs (`artifacts/m19-final/windows-input-compression-v97/windows-frozen-input-compression-v97.json`),
recovering **16,367,378,738 allocated bytes (15.24 GiB)**. The exact reviewed
manifest includes only uncompressed, single-link `UpstreamM19` JSON/JSONL files
of at least 32 MiB. Current, queued and active snapshots, benchmark inputs,
runtime outputs and databases were excluded. Exclusive handles and full
before/after hashes protect each operation; file identity, size, link count,
creation time, modification time and mode remain unchanged. The
independent verifier (`artifacts/m19-final/windows-input-compression-v97/windows-frozen-input-verified-v97.json`)
read every file again and checked all frozen manifests and allocated extents.
These files remain directly readable at their original paths. Ongoing tests
continued to consume space, so the guard's free-space observations remain the
reserve measure rather than the sum of recovered file allocations.

A further Windows pass transparently compressed **59** closed passing traces
from retired v37/v44 runs, saving **12.21 GiB** of allocated space. The
exact review (`artifacts/m19-final/windows-trace-space-v100-r2.json`),
operation receipt (`artifacts/m19-final/retired-windows-ntfs-compression-v100.json`)
and independent verification (`artifacts/m19-final/trace-compression-verified-v100.json`)
pin every complete hash and confirm unchanged file identity, size, creation
and modification times, mode and link count. Only the NTFS compression flag
changed. All evidence remains readable at its original local path. Free space
was 30.75% when compression finished and 28.94% at the later independent check
while other work continued; the 12.21 GiB figure is verified allocation saved,
not a claim about net free-space growth across that interval.

An additional pass compressed **38** closed passing native/managed traces from
the completed Windows original-source partitions, saving **21,870,293,084
allocated bytes (20.37 GiB)**. The narrow review (`artifacts/m19-final/windows-source-trace-review-v107-r2.json`)
pins both terminal partition receipts and the source owner that creates their
dedicated output tree. Active fault traces, all other remaining-owner output
trees, databases and test inputs were excluded. The
operation receipt (`artifacts/m19-final/source-windows-ntfs-compression-v107.json`)
and independent verification (`artifacts/m19-final/trace-compression-verified-v107.json`)
confirm every full hash, file identity, timestamp, mode, link count and allocated
extent. All original paths remain readable through transparent NTFS compression.

Four completed passing Windows `e_fts3.test` runtime traces were subsequently
compressed, recovering **42,815,002,550 allocated bytes (39.87 GiB)**. The
review (`artifacts/m19-final/windows-fts-trace-review-v111.json`) pins their
original source hash and excludes active output. The
operation (`artifacts/m19-final/fts-windows-ntfs-compression-v111.json`) used
exclusive handles and verified full hashes before and after compression;
independent verification (`artifacts/m19-final/trace-compression-verified-v111.json`)
re-read all four files and checked identities, sizes, times, modes, link counts
and allocation. The three downloaded receipts match their remote SHA-256
values. Free space was **28.43%** at verification while other tests continued.
The source partitions' historical failures retain their original status; this
storage maintenance grants no new passing coverage.

Ten more completed passing macOS captures' disposable `testdir` directories
were removed after checking their original source hashes, all backend results,
complete trace hashes, unchanged file metadata and absence of open handles.
The v113 cleanup (`artifacts/m19-final/passing-scratch-cleanup-v113.json`)
recovered **5,956,526,080 allocated bytes (5.55 GiB)** and independently
reverified the six retained reports and twelve complete traces afterward.
No failed capture, source, report or trace was removed.

Two later transparent APFS passes preserved another **20 traces / 52 aliases**
and **1,241 traces / 12,426 reviewed aliases**, saving **1,461,153,792 bytes
(1.36 GiB)** and **3,456,573,440 bytes (3.22 GiB)** respectively. Their
v116 verification (`artifacts/m19-final/trace-compression-verified-v116.json`)
and v118 verification (`artifacts/m19-final/trace-compression-verified-v118.json`)
re-read every complete SHA-256 and checked file metadata and allocation.
The second verifier also accounts for
one additional alias (`artifacts/m19-final/apfs-alias-growth-v118.json`)
created by the recorded v117 historical-input restoration after compression:
the first check stopped at that link-count difference; the follow-up checked
all 12,427 paths and accepted no unexplained change. All logical bytes and
original paths remain available locally. No further external transfer occurred.

Later local compression preserved the following completed evidence. Every pass
re-read the original SHA-256 values and checked file metadata; paths and logical
bytes remain unchanged. Windows receipts were independently copied and verified
in the v128 receipt collection (`artifacts/m19-final/windows-maintenance-v128/received-sha256.json`)
and the separate v133 savepoint collection (`artifacts/m19-final/windows-maintenance-v133/received-sha256.json`).

| Pass | Completed evidence | Allocated space recovered | Verification |
|---|---|---:|---|
| Windows v119 | 19 adapter traces | 14.85 GiB | Receipt (`artifacts/m19-final/windows-maintenance-v128/trace-compression-verified-v119.json`) |
| macOS v121 | 24 closed TRX reports | 1.70 GiB | Receipt (`artifacts/m19-final/trace-compression-verified-v121-r2.json`) |
| Windows v122 | 60 inactive frozen JSON inputs | 3.98 GiB | Receipt (`artifacts/m19-final/windows-maintenance-v128/windows-frozen-input-verified-v122.json`) |
| Windows v124 | Two closed original-source TRX reports | 0.56 GiB | Receipt (`artifacts/m19-final/windows-maintenance-v128/windows-report-verified-v124.json`) |
| macOS v127 | Four completed discovery files and ten index traces | 1.21 GiB | Receipt (`artifacts/m19-final/trace-compression-verified-v127.json`) |
| macOS v130 | Four completed v125/v129 discovery files | 0.75 GiB | Receipt (`artifacts/m19-final/trace-compression-verified-v130.json`) |
| macOS v132 | Twelve completed v89/v93/v95/v98/v99/v104 discovery files | 2.25 GiB | Receipt (`artifacts/m19-final/trace-compression-verified-v132.json`) |
| Windows v133 | Five completed Release savepoint traces | 18.08 GiB | Receipt (`artifacts/m19-final/windows-maintenance-v133/trace-compression-verified-v133.json`) |
| macOS v143 | Two completed v140 discovery files | 0.375 GiB | Receipt (`artifacts/m19-final/trace-compression-verified-v143.json`) |
| macOS v154 | Three completed discovery files and four passing pager-fault traces | 0.706 GiB | Receipt (`artifacts/m19-final/trace-compression-verified-v154.json`) |
| macOS v167 | Completed v146 Debug discovery | 0.195 GiB | Receipt (`artifacts/m19-final/trace-compression-verified-v167.json`) |
| macOS v170 | Two completed v155 discovery files | 0.375 GiB | Receipt (`artifacts/m19-final/trace-compression-verified-v170.json`) |
| macOS v184 | Two completed v159 discovery files | 0.375 GiB | Receipt (`artifacts/m19-final/trace-compression-verified-v184.json`) |
| macOS v197 | Two frozen corpus ledgers, retaining all 22 local aliases | 0.476 GiB | Receipt (`artifacts/m19-final/trace-compression-verified-v197.json`) |
| macOS v202 | Thirty completed historical discovery files | 5.62 GiB | Receipt (`artifacts/m19-final/trace-compression-verified-v202.json`) |

The first v121 preflight stopped before modifying any file because its extra
scratch reserve did not fit. Its replacement used the measured per-file scratch
requirement plus 64 MiB while preserving the 25% guard. Both receipts remain.
The Windows v126 scratch survey was read-only: no cleanup was performed after
completed tests released enough working space. These passes add no test credit
and make no further use of the external volume.

The later v274 discovery operation (`artifacts/m19-final/discovery-storage-v274.json`)
keeps six completed, byte-identical v208/v221/v253 discovery files at their
original paths while sharing one transparently compressed inode. The
v277 operation (`artifacts/m19-final/completed-evidence-compression-v277.json`)
compresses 34 additional immutable text files already pinned by the completed
v243 qualification. An independent reread (`artifacts/m19-final/local-evidence-storage-verified-v278.json`)
verifies all 40 logical file hashes and **3.409 GiB** of allocation saved across
the two operations. Existing evidence archives remain unchanged. The first
sandboxed compression attempt stopped at its hash check before replacing any
original; its diagnostic (`artifacts/m19-final/discovery-compression-diagnostic-v273.json`)
is retained. No further external transfer occurred.

The v304 operation (`artifacts/m19-final/discovery-storage-v304.json`)
shares the two completed v288 discovery files with that existing compressed
inode, recovering about 399 MiB. Completed source-test harness copies are also
deduplicated by their report-pinned hashes and permission modes: the
v253 pass (`artifacts/m19-final/completed-harness-storage-v309-253.json`)
retains all 3,060 paths from 340 completed source reports, recovering about
2.91 GiB; the v288 Release pass (`artifacts/m19-final/completed-harness-storage-v310-release.json`)
retains 1,530 paths from its 170 completed reports, recovering about 1.40 GiB.
After Debug completed, the second v288 pass (`artifacts/m19-final/completed-harness-storage-v309-288.json`)
verified all 340 source reports and recovered another 1.50 GiB from completed
harness copies. Original modification times are recorded in those receipts.
Active outputs, traces, fixture databases and source snapshots are untouched;
every retained harness path still has its original contents and permission mode.

The selected v315 build's two completed discovery files also share that same
verified storage; the v335 receipt (`artifacts/m19-final/discovery-storage-v335.json`)
records the hashes and approximately 405 MiB recovered. A separate
v313 preflight (`artifacts/m19-final/completed-harness-storage-v313-preflight.json`)
found no eligible copies in the older v221 directory and stopped before making
any replacement; its original diagnostic remains retained.
After v315 Release passed, the v336 operation (`artifacts/m19-final/completed-harness-storage-v336-release.json`)
verified all 170 completed source reports and recovered another 1.41 GiB by
sharing their identical harness copies. Active Debug outputs were untouched.
Once Debug also passed, the v337 operation (`artifacts/m19-final/completed-harness-storage-v337.json`)
verified all 340 source reports and recovered a further 1.50 GiB from completed
copies before performance timing began.

The completed v323 macOS evidence export (`artifacts/m19-final/macos-v323-final-evidence.json`)
adds a 298,953,923-byte local archive. Its
independent verification (`artifacts/m19-final/macos-v323-final-evidence-verified.json`)
checks all 27,098 members, 6,094 hardlinks, five supplying historical archives,
13,375 inherited files and all 40,253 qualification inputs. Large child traces
retain their pinned original locations. Creating this archive made no additional
external transfer; free macOS space remained above 25%.

The v130 discovery hashes also match the independently verified final macOS
evidence delta after compression; the
export recheck (`artifacts/m19-final/compressed-discovery-export-recheck-v130.json`)
records that unchanged relationship.

The closed, empty `fuzzy.log` generated by the original Tcl helper in the
repository root was retained under qualification artifacts (`artifacts/m19-final/local-fuzzy-log-retention-v134.json`),
with its inode, contents and metadata preserved.

The Windows v135 correction collection (`artifacts/m19-final/windows-v135-correction-evidence/received-sha256.json`)
contains twenty independently hash-verified result and diagnostic files for the
complete shared-source replay. The exact old Debug stack-overflow messages and
all ten historical full-source trace hashes remain separate from the passing
Release/Debug replacements. No failed result was rewritten or deleted.
