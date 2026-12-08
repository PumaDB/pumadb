# Upstream notices

The SQLite 3.53.4 source and Tcl tests are public domain. The starter ports derive
from `test/null.test` and `test/coalesce.test`, whose authors give this notice:

> The author disclaims copyright to this source code. In place of a legal notice,
> here is a blessing:
>
> May you do good and not evil.
> May you find forgiveness for yourself and forgive others.
> May you share freely, never taking more than you give.

The separately maintained SQL Logic Test repository has its own
[copyright/license notice](SQLLOGICTEST-COPYRIGHT.md). It offers several license
choices, including CC0; the M16.18 and M17 SLT ports use that offered option and retain the
notice. Reviewed original SLT fixtures are included under `Fixtures/SqlLogic`.

Archive/file hashes, official URLs, exact versions and download boundaries are
in [sources.json](sources.json). Original upstream code remains under ignored
`artifacts/upstream/`; no upstream harness or native reference enters PumaDB's
production package. TH3 and the dbsqlfuzz engine are not included.
