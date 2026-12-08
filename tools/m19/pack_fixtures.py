"""Rebuild the lossless archives used by the M19 parity project."""
import json
from pathlib import Path
import shutil
import tempfile
import zipfile


ROOT = Path(__file__).resolve().parents[2] / "tests/PumaDB.SqliteParityTests/UpstreamM19"
LEDGERS = ["admission.json", "manual-equivalents.json", "storage-schedules.json"]


def pack(name, members):
    with tempfile.NamedTemporaryFile(dir=ROOT, suffix=".zip", delete=False) as temporary:
        path = Path(temporary.name)
    try:
        with zipfile.ZipFile(path, "w") as archive:
            for member in sorted(members):
                info = zipfile.ZipInfo(member)  # Fixed timestamp for reproducible archives.
                info.create_system = 3
                info.external_attr = 0o100644 << 16
                info.compress_type = zipfile.ZIP_DEFLATED
                with (ROOT / member).open("rb") as source, archive.open(info, "w") as target:
                    shutil.copyfileobj(source, target, 1024 * 1024)
        path.replace(ROOT / name)
    finally:
        path.unlink(missing_ok=True)


if __name__ == "__main__":
    contracts = json.loads((ROOT / "fts-counter-contracts.json").read_bytes())
    calls = {entry["callsFile"] for entry in contracts["sources"].values()}
    pack("parity-ledgers.zip", LEDGERS)
    pack("fts-counter-contracts.zip", calls)
