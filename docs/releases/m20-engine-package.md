# PumaDB engine for the M20 provider preview

This local development package contains the existing .NET 10 managed PumaDB
engine used by `PumaDB.Data.Sqlite`. Native assets are small operating-system
I/O bridges, not native SQLite execution backends. Windows x64 uses system
imports. The final package qualification records the included macOS arm64 and
Ubuntu 24.04 x64 assets; other RIDs are not qualified.

Persistent databases use WAL/FULL by default; WAL/NORMAL is explicit. Existing
writable rollback-format files require native SQLite recovery/verification and
conversion to WAL first. Shared cache, encrypted databases and arbitrary native
extensions remain outside the engine profile.

PumaDB's original code is licensed under the MIT License. The engine package
includes SQLite's public-domain notice. The separate provider includes the
Microsoft.Data.Sqlite MIT attribution and license.
