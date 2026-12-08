#!/usr/bin/env python3
"""Link every scope-inventory entry and managed opcode to existing acceptance evidence.

This checks inventory completeness and source/evidence links, not branch coverage
or a claim that every upstream SQLite test has been ported.
"""
import argparse
from collections import Counter
import hashlib
import json
from pathlib import Path
import re

ROOT = Path(__file__).resolve().parents[1]


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    api = json.loads((ROOT / "artifacts/inventories/api.json").read_text())
    features = json.loads((ROOT / "artifacts/inventories/features.json").read_text())
    tests = {p.stem: p.relative_to(ROOT).as_posix() for p in (ROOT / "tests").rglob("*Tests.cs")
             if not {"bin", "obj"}.intersection(p.parts)}
    def evidence(names):
        return [tests[n] for n in names]
    for row in api:
        for name in row["implementation"].split(";"):
            assert (ROOT / name.strip()).exists(), name
        named = re.findall(r"\b\w+Tests\b", row["verification"])
        row["testFiles"] = evidence(named) if named else evidence(["ScopePolicyTests", "BaselineTests"])
    # All native-visible retained PRAGMAs must have a concrete handler, not just
    # appear in the parser's metadata/list output.
    pragma_sources = list((ROOT / "src/PumaDB/Api").glob("Database.Pragma*.cs"))
    pragmas = []
    for row in features["pragmas"]:
        paths = [p.relative_to(ROOT).as_posix() for p in pragma_sources
                 if re.search(r'case\s+"' + re.escape(row["name"]) + r'"\s*:', p.read_text())]
        excluded = row["decision"].startswith("excluded")
        assert excluded or paths, "Missing retained PRAGMA handler: " + row["name"]
        pragmas.append(row | dict(implementation=paths, testFiles=evidence(
            ["ScopePolicyTests"] if excluded else ["RuntimeConfigurationTests", "RuntimeBehaviorTests", "SqlSchemaMaintenanceTests"])))
    catalog = (ROOT / "src/PumaDB/Sql/SqlFunctionCatalog.Generated.cs").read_text()
    functions = []
    for row in features["functions"]:
        excluded = row["decision"].startswith("excluded")
        name = row["name"]
        assert excluded or f'["{name}"]' in catalog, "Missing function metadata: " + name
        functions.append(row | dict(testFiles=evidence(["ScopePolicyTests"] if excluded else
            ["BuiltinFunctionTests", "JsonFunctionTests", "ManagedApiTests", "FtsTests", "RtreeTests"]),
            evidenceLevel="Overload inventory plus family differential tests; metadata alone does not establish execution coverage"))
    opcodes = []
    for enum, source, execution, test_names in (
        ("OpCode", "src/PumaDB/Vm/SqlProgram.cs", "src/PumaDB/Vm/VmMachine.cs",
         ["SqlEngineTests", "AdvancedQueryTests", "VmRuntimeOptimizationTests", "SqlTransactionTests"]),
        ("Code", "src/PumaDB/Vm/ProjectionProgram.cs", "src/PumaDB/Vm/ProjectionProgram.cs",
         ["SqlExpressionRuntimeTests", "BoundQueryExpressionTests", "VmRuntimeOptimizationTests"])):
        text = (ROOT / source).read_text()
        names = [n.strip() for n in re.search(r'enum ' + enum + r'\s*:\s*byte\s*\{([^}]+)\}', text)[1].split(',')]
        dispatch = (ROOT / execution).read_text()
        for name in names:
            assert re.search(r'\b' + enum + r'\.' + name + r'\b', dispatch), name
            opcodes.append(dict(name=enum + "." + name, declaration=source, implementation=execution, testFiles=evidence(test_names)))
    native_opcodes = sorted(set(re.findall(r'case OP_(\w+)', (ROOT / "vendor/sqlite/source/src/vdbe.c").read_text())))
    module_tests = {name: evidence(["ScopePolicyTests"] if name == "fts3" else
        ["RtreeTests", "ExtensionCompatibilityTests"] if name.startswith("rtree") else
        ["RuntimeConfigurationTests"] if name.startswith("pragma_") else
        ["FtsTests", "ExtensionCompatibilityTests", "ExtensionOptionsTests", "ExtensionRecoveryTests"])
        for name in (m["name"] for m in features["modules"])}
    platforms = {}
    production = None
    for name in ("macos", "windows", "linux"):
        path = ROOT / f"benchmarks/results/m12-qualification/{name}/validation.json"
        data = json.loads(path.read_text())
        assert data["complete"]
        if production is None:
            production = data["productionSources"]
        assert production == data["productionSources"]
        for file, sha in production.items():
            assert digest(ROOT / file) == sha, "M12 evidence is stale: " + file
        platforms[name] = dict(evidence=path.relative_to(ROOT).as_posix(), sha256=digest(path),
            enginePassesPerConfiguration=data["enginePassesPerConfiguration"],
            parityPassesPerConfiguration=data["parityPassesPerConfiguration"], fuzzInputs=data["fuzzInputs"],
            deployments=list(data["deployments"]), engineExclusions=len(data["engineSkipped"]),
            parityExclusions=len(data["paritySkipped"]))
    current_sources = {p.relative_to(ROOT).as_posix() for p in (ROOT / "src/PumaDB").rglob("*")
                       if p.is_file() and p.suffix in (".cs", ".csproj", ".c", ".h") and not {"bin", "obj"}.intersection(p.parts)}
    assert current_sources == set(production), "M12 production inventory is stale"
    checks = ["docs/reference/api-contract.md", "docs/reference/api-matrix.md", "docs/reference/feature-matrix.md",
              "docs/testing/m12-qualification.md", "tests/upstream-coverage.json", "tests/upstream-imports.json",
              "tests/PumaDB.SqliteParityTests/SkippedTests.md"]
    report = dict(schemaVersion=1, kind="m13-release-inventory-audit", complete=True,
        meaning="No unclassified inventory entry or broken implementation/test-family link. Family evidence is not exhaustive per-overload/branch/upstream-suite qualification.",
        sqliteSourceId=features["sourceId"],
        counts=dict(api=len(api), guards=len(features["guards"]), grammar=len(features["grammar"]),
                    functionOverloads=len(functions), pragmas=len(pragmas), modules=len(module_tests),
                    managedOpcodes=len(opcodes), nativeReferenceOpcodes=len(native_opcodes)),
        apiClassifications=dict(Counter(a["classification"] for a in api)), api=api, pragmas=pragmas, functions=functions,
        modules=[m | dict(testFiles=module_tests[m["name"]]) for m in features["modules"]],
        guards=[g | dict(evidence="docs/reference/feature-matrix.md", testFiles=evidence(["ScopePolicyTests", "BaselineTests"])) for g in features["guards"]],
        grammar=[g | dict(testFiles=evidence(["SqlParserTests", "SqlDmlGrammarTests", "AdvancedQueryTests"]),
                         scope="Active syntax excludes named product exceptions; imported parity cases are recorded separately") for g in features["grammar"]],
        managedOpcodes=opcodes, nativeReferenceOpcodes=native_opcodes,
        opcodeAdaptation="The native 189-case VDBE instruction ABI is not exposed or reproduced. 14 managed VM and 14 projection instructions plus typed query/DML pipelines implement SQL semantics; native EXPLAIN opcode identity is intentionally different.",
        platforms=platforms, productionSources=production,
        documents={p: digest(ROOT / p) for p in checks},
        openQualification=["Unimported upstream public tests and unavailable TH3", "Native macOS x64 / Windows and Linux arm64 hardware",
                           "Physical host/device power loss", "M14 async API", "Single-file deployment", "Overall <1.2x performance and remaining M15-M17 targets"],
        scopeDisposition="M13 preview audit complete; each listed qualification/performance limit remains explicit, not claimed as passing")
    path = ROOT / "benchmarks/results/m13-release-audit.json"
    encoded = json.dumps(report, indent=2) + "\n"
    if args.check:
        assert path.read_text() == encoded, "Audit stale; regenerate after reviewing the changes"
    else:
        path.write_text(encoded)
    print(json.dumps(report["counts"]))
    print("All entries classified, implementation/test-family links checked, and three-host M12 production hashes match.")


if __name__ == "__main__":
    main()
