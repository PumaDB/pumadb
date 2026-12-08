#!/bin/sh
# Source this in SSH shells; prefer the prepared user-local tools when present.
# A normal supported Ubuntu host may instead use system clang/Python/.NET.
PUMADB_TOOLS="$HOME/.pumadb-tools"
if [ -x "$PUMADB_TOOLS/dotnet-10.0.401/dotnet" ]; then
    export DOTNET_ROOT="$PUMADB_TOOLS/dotnet-10.0.401"
    export PATH="$DOTNET_ROOT:$PATH"
fi
if [ -d "$PUMADB_TOOLS/bin" ]; then export PATH="$PUMADB_TOOLS/bin:$PATH"; fi
if [ -d "$PUMADB_TOOLS/dotnet-tools" ]; then export PATH="$PUMADB_TOOLS/dotnet-tools:$PATH"; fi
export DOTNET_CLI_TELEMETRY_OPTOUT=1
export DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE=true
