#!/usr/bin/env python3
"""Verify successful M12 stages and collect portable evidence without test binaries."""
import argparse
from datetime import datetime, timezone
import hashlib
import json
from pathlib import Path
import shutil
import tarfile

ROOT = Path(__file__).resolve().parents[1]


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("--functional", required=True)
    p.add_argument("--fuzz", required=True)
    p.add_argument("--deployment", required=True)
    p.add_argument("--output", required=True)
    p.add_argument("--archive", required=True)
    args = p.parse_args()
    paths = {name: ROOT / getattr(args, name) for name in ("functional", "fuzz", "deployment")}
    stages = {name: json.loads(path.read_text()) for name, path in paths.items()}
    functional, fuzz, deployment = (stages[name] for name in ("functional", "fuzz", "deployment"))
    assert fuzz["complete"] and deployment["complete"]
    assert functional["productionSources"] == fuzz["productionSources"] == deployment["productionSources"]
    for name, value in functional["productionSources"].items():
        assert sha(ROOT / name) == value, name
    for config in ("Debug", "Release"):
        for suite in ("engine", "parity"):
            result = functional["tests"][suite + "-" + config]
            assert int(result["counters"]["failed"]) == 0
            assert int(result["counters"]["passed"]) == (13611 if suite == "parity" else int(functional["tests"]["engine-Release"]["counters"]["passed"]))
            assert int(result["counters"]["passed"]) >= 4000
        assert any(c["name"] == "parity-audit-" + config and c["exitCode"] == 0 for c in functional["commands"])
    assert len(fuzz["fuzz"]) == 12 and sum(c["cases"] for c in fuzz["fuzz"]) == 3072
    assert all(c["complete"] for c in fuzz["fuzz"])
    assert all(c["exitCode"] == 0 for c in deployment["commands"])
    output = ROOT / args.output
    archive = ROOT / args.archive
    assert not output.exists() and not archive.exists(), "Preserve earlier evidence"
    output.mkdir(parents=True)
    archive.parent.mkdir(parents=True, exist_ok=True)
    collected = {}

    def copy(source, relative):
        destination = output / relative
        destination.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(source, destination)
        collected[relative] = sha(destination)

    for name, stage in stages.items():
        copy(paths[name], name + ".json")
        for command in stage["commands"]:
            source = ROOT / command["log"]
            assert sha(source) == command["logSha256"], source
            copy(source, name + "/" + source.name)
    for file in (ROOT / "artifacts/native").glob("*/metadata.json"):
        copy(file, "native-metadata/" + file.parent.name + ".json")
    with tarfile.open(archive, "w:gz") as tar:
        for name, stage in stages.items():
            tar.add(paths[name].parent, arcname=name, filter=lambda member: None if any(part in ("aot", "trimmed") for part in Path(member.name).parts) else member)
    validation = dict(complete=True, createdUtc=datetime.now(timezone.utc).isoformat(),
        platform=functional["platform"], architecture=functional["architecture"],
        enginePassesPerConfiguration=int(functional["tests"]["engine-Release"]["counters"]["passed"]),
        parityPassesPerConfiguration=13611, fuzzInputs=3072,
        engineSkipped=functional["tests"]["engine-Release"]["skipped"],
        paritySkipped=functional["tests"]["parity-Release"]["skipped"],
        tests=functional["tests"], deployments=deployment["deployments"],
        productionSources=functional["productionSources"],
        previousAttemptFailures=[c for c in functional["commands"] if c["exitCode"]],
        earlierFailureResolution="When present, failed initial fuzz attempts are superseded by the complete fuzz stage with identical production sources. Functional failures are never accepted.",
        evidenceFiles=collected, fullEvidenceArchive=args.archive, archiveSha256=sha(archive))
    (output / "validation.json").write_text(json.dumps(validation, indent=2) + "\n")
    print(json.dumps({k: validation[k] for k in ("complete", "platform", "architecture", "enginePassesPerConfiguration", "parityPassesPerConfiguration", "fuzzInputs", "archiveSha256")}, indent=2))


if __name__ == "__main__":
    main()
