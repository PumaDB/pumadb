#!/usr/bin/env python3
"""Qualify complete FTS originals without hiding failed/unqualified sources."""
import argparse
import json

from admission import ROOT, admit, sha, validate_run, validate_selection


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('report')
    parser.add_argument('--output', required=True)
    parser.add_argument('--admit', action='store_true')
    args = parser.parse_args()
    path, output = ROOT / args.report, ROOT / args.output
    if output.exists():
        parser.error('Preserve the prior qualification receipt')
    report = json.loads(path.read_text())
    validate_selection(report, path)
    if report.get('until'):
        parser.error('A prefix cannot qualify as a complete FTS schedule')
    qualified, pending = [], []
    for run in report['runs']:
        name = run['path']
        if not (name.startswith(('test/fts', 'ext/fts5/test/fts5')) or name == 'test/e_fts3.test'):
            parser.error('Source outside FTS scope: ' + name)
        try:
            record = validate_run(path, report, run)
            if not record['cases']:
                raise ValueError('Zero-case run requires a source/guard review, not admission')
            qualified.append(record)
        except (ValueError, AssertionError) as error:
            pending.append(dict(path=name, reason=str(error)))
    summary = dict(sourceReport=args.report, sourceReportSha256=sha(path),
        engineSha256=report['engineSha256'], selectedFiles=len(report['runs']),
        qualifiedFiles=len(qualified), qualifiedAssertions=sum(len(r['cases']) for r in qualified),
        openFiles=len(pending), admitted=args.admit,
        qualified=[dict(path=r['path'], assertions=len(r['cases']),
                        exclusions=sum(c.get('disposition') == 'excluded' for c in r['cases'])) for r in qualified],
        pending=pending)
    if args.admit and qualified:
        admit(qualified)
    output.write_text(json.dumps(summary, indent=2) + '\n')
    print(json.dumps(summary, indent=2))


if __name__ == '__main__':
    main()
