#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/.."
if [[ "$(uname -s)" != Darwin ]]; then
  echo "Current development verification targets local macOS only." >&2
  exit 1
fi
export DOTNET_CLI_TELEMETRY_OPTOUT=1
export DOTNET_CLI_HOME="${DOTNET_CLI_HOME:-/tmp/pumadb-dotnet}"
export NUGET_PACKAGES="${NUGET_PACKAGES:-${HOME}/.nuget/packages}"
job="${1:-all}"
build() {
  python3 tools/native/build.py
  python3 tools/generate-inventories.py
  python3 tools/parser/generate.py --check --verify-lemon
  python3 tools/parser/generate-functions.py --check
  python3 tools/parser/generate-runtime.py --check
  python3 tools/parser/generate-fts-unicode.py --check
  dotnet restore --disable-parallel
  dotnet build -c Release --no-restore --disable-build-servers -m:1
}
test() {
  dotnet test tests/PumaDB.Tests/PumaDB.Tests.csproj -c Release --no-restore --disable-build-servers -m:1 "$@"
}
benchmark() {
  python3 tools/run-benchmarks.py
  DOTNET_TieredCompilation=0 dotnet run --project benchmarks/PumaDB.PrimitiveBench -c Release --no-build --no-restore
  DOTNET_TieredCompilation=0 dotnet run --project benchmarks/PumaDB.VfsBench -c Release --no-build --no-restore
  DOTNET_TieredCompilation=0 dotnet run --project benchmarks/PumaDB.PagerBench -c Release --no-build --no-restore
  DOTNET_TieredCompilation=0 dotnet run --project benchmarks/PumaDB.PagerBench -c Release --no-build --no-restore -- --savepoints
  DOTNET_TieredCompilation=0 dotnet run --project benchmarks/PumaDB.PagerWorkloads -c Release --no-build --no-restore
  DOTNET_TieredCompilation=0 dotnet run --project benchmarks/PumaDB.BtreeBench -c Release --no-build --no-restore
  DOTNET_TieredCompilation=0 dotnet run --project benchmarks/PumaDB.BtreeBench -c Release --no-build --no-restore -- --indexes
  DOTNET_TieredCompilation=0 dotnet run --project benchmarks/PumaDB.SqlBench -c Release --no-build --no-restore
  DOTNET_TieredCompilation=0 dotnet run --project benchmarks/PumaDB.SqlBench -c Release --no-build --no-restore -- --prepare
  DOTNET_TieredCompilation=0 dotnet run --project benchmarks/PumaDB.SqlBench -c Release --no-build --no-restore -- --execution
  DOTNET_TieredCompilation=0 dotnet run --project benchmarks/PumaDB.SqlBench -c Release --no-build --no-restore -- --dml
  DOTNET_TieredCompilation=0 dotnet run --project benchmarks/PumaDB.SqlBench -c Release --no-build --no-restore -- --maintenance
  DOTNET_TieredCompilation=0 dotnet run --project benchmarks/PumaDB.SqlBench -c Release --no-build --no-restore -- --queries
  DOTNET_TieredCompilation=0 dotnet run --project benchmarks/PumaDB.SqlBench -c Release --no-build --no-restore -- --builtins
  DOTNET_TieredCompilation=0 dotnet run --project benchmarks/PumaDB.SqlBench -c Release --no-build --no-restore -- --api
  DOTNET_TieredCompilation=0 dotnet run --project benchmarks/PumaDB.SqlBench -c Release --no-build --no-restore -- --extensions
  DOTNET_TieredCompilation=0 dotnet run --project benchmarks/PumaDB.SqlBench -c Release --no-build --no-restore -- --fts-maintenance
  DOTNET_TieredCompilation=0 dotnet run --project benchmarks/PumaDB.SqlBench -c Release --no-build --no-restore -- --fts-lookup
  DOTNET_TieredCompilation=0 dotnet run --project benchmarks/PumaDB.SqlBench -c Release --no-build --no-restore -- --fts-merge
}
case "$job" in
  build) build ;;
  test) test --filter 'TestCategory!=Fault&TestCategory!=Interop&FullyQualifiedName!~StorageTests&FullyQualifiedName!~StorageEdgeTests&FullyQualifiedName!~WalRecoveryTests&FullyQualifiedName!~WalLockFailureTests&FullyQualifiedName!~VfsFaultTests&FullyQualifiedName!~VfsProcessTests' ;;
  fault) test --filter 'TestCategory=Fault|FullyQualifiedName~VfsFaultTests|FullyQualifiedName~StorageTests|FullyQualifiedName~StorageEdgeTests|FullyQualifiedName~WalRecoveryTests|FullyQualifiedName~WalLockFailureTests' ;;
  interop) test --filter 'TestCategory=Interop|TestCategory=Native|FullyQualifiedName~StorageProcessTests|FullyQualifiedName~VfsProcessTests|FullyQualifiedName~WalReadOnlyTests|FullyQualifiedName~PagerMmapTests|FullyQualifiedName~VfsMovedTests|FullyQualifiedName~StorageMovedTests|FullyQualifiedName~Native' ;;
  benchmark) build; benchmark ;;
  all) python3 tools/verify_release.py --tests-only --output "artifacts/release/local-tests-$(date -u +%Y%m%dT%H%M%SZ)"; benchmark ;;
  *) echo "Usage: $0 {all|build|test|fault|interop|benchmark}" >&2; exit 2 ;;
esac
