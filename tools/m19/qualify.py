#!/usr/bin/env python3
"""Qualify individual complete sources; keep every rejected source explicitly open."""
import argparse
import json

from admission import ROOT, admit, sha, validate_run, validate_selection


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("report")
    parser.add_argument("--admit", action="store_true")
    parser.add_argument("--output", help="New receipt path for requalification; preserve the earlier rejection")
    args = parser.parse_args()
    path = (ROOT / args.report).resolve()
    report = json.loads(path.read_text())
    validate_selection(report, path)
    passing, pending = [], []
    for run in report["runs"]:
        try:
            passing.append(validate_run(path, report, run))
        except (ValueError, KeyError) as error:
            pending.append(dict(path=run["path"], disposition="open", reason=str(error),
                                backends=run["backends"]))
    result = dict(sourceReport=args.report, sourceReportSha256=sha(path),
                  selectedFiles=len(report["selected"]), qualifiedFiles=len(passing),
                  qualifiedAssertions=sum(sum(c.get('disposition')!='excluded' for c in r['cases']) for r in passing),
                  reviewedExclusions=sum(sum(c.get('disposition')=='excluded' for c in r['cases']) for r in passing), openFiles=len(pending),
                  qualified=[dict(path=r["path"], assertions=sum(c.get('disposition')!='excluded' for c in r['cases']),
                                  exclusions=sum(c.get('disposition')=='excluded' for c in r['cases'])) for r in passing], pending=pending)
    output = (ROOT / args.output).resolve() if args.output else path.parent / "qualification.json"
    if output.exists():
        raise SystemExit(f"Qualification receipt already exists: {output}; choose --output to preserve it")
    output.write_text(json.dumps(result, indent=2) + "\n")
    if args.admit:
        admit(passing)
    print(json.dumps({k: v for k, v in result.items() if k not in ("qualified", "pending")}, indent=2))


if __name__ == "__main__":
    main()
