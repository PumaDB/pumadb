# SQLite upstream reference

Downloaded on 2026-10-13 from the [official download page](https://www.sqlite.org/download.html).
The latest stable release listed there was **3.54.0**, released 2026-10-09.
This is a pinned reference for the managed engine, tests, and benchmarks.

| Path | Contents |
| --- | --- |
| `source/` | Complete canonical source archive, including public tests, extensions, and build tools. |
| `amalgamation/` | Official generated `sqlite3.c`, `sqlite3.h`, `sqlite3ext.h`, and shell source. |
| `archives/` | Original, unmodified ZIP downloads for reproducibility. |
| [upstream.json](upstream.json) | URLs, archive sizes and SHA3-256 hashes, release date, source ID, and amalgamation hash. |

Both archive sizes and SHA3-256 hashes were verified against the download page before extraction;
ZIP CRC checks passed. The SHA3-256 of `amalgamation/sqlite3.c` also matches the
[release notes](https://www.sqlite.org/releaselog/3_54_0.html).
Archive top-level directory names were removed during extraction; file contents and stored permissions were preserved.

```text
SQLITE_SOURCE_ID:
2026-10-09 15:46:58 be8d059e9a49089ab2dce5ed26dd87aaf598fdc5fbe0b107c0dd758464bcd5e3

sqlite-src-3540000.zip SHA3-256:
a5c29342ca185abcda332448fbb27c536661245be27e20199b46c49099b0e15e

sqlite-amalgamation-3540000.zip SHA3-256:
7b670a62fdfbd672b75fef004cb703c8a3e87d3a5cc7d675b4a08337004a2d93

sqlite3.c SHA3-256:
8efd453d08a7cfc4c79de5923153036cdc4dcaa254d4f1e617be6a2a98828f9e
```

Use canonical files to understand and port individual subsystems. Use the amalgamation to
build the native comparison engine. Do not use the system SQLite installation as the reference:
its version and enabled features can differ. Downloaded optional extensions are reference material,
not a promise to port them; [design.md](../../docs/design/design.md) defines scope.

Keep these upstream files unchanged. Place native build products outside this directory.
For updates, download both matching releases, verify published size/hash and `SQLITE_SOURCE_ID`,
replace the extracted trees together, update the manifest, and rerun feature/differential baselines.
Record upstream changes affecting the port instead of automatically following trunk.

Upstream's public-domain notice is preserved in [source/LICENSE.md](source/LICENSE.md) and the source file headers.
See [todo.md](../../docs/todo.md) for implementation and validation tasks.
