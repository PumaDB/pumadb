#!/usr/bin/env python3
"""Summarize sampled managed preparation stacks; never use these as timings."""
import argparse
import collections
import hashlib
import json
from pathlib import Path


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('profile', type=Path)
    parser.add_argument('output', type=Path)
    parser.add_argument('--engine', type=Path, required=True)
    args = parser.parse_args()
    assert not args.output.exists(), 'Preserve prior profile summaries.'
    data = json.loads(args.profile.read_text())
    names = [frame['name'] for frame in data['shared']['frames']]
    roots = {i for i, name in enumerate(names) if 'PumaDB.Api.Database.PrepareCore(' in name}
    assert roots, 'The trace contains no managed preparation frames.'
    inclusive, exclusive = collections.Counter(), collections.Counter()
    total = 0
    for profile in data['profiles']:
        assert profile['type'] == 'evented' and profile['unit'] == 'milliseconds'
        stack, previous = [], profile['startValue']
        for event in profile['events']:
            elapsed = event['at'] - previous
            assert elapsed >= 0
            if roots.intersection(stack):
                total += elapsed
                # dotnet-trace appends CPU_TIME beneath the sampled method.
                # Attribute its self time to that method; retain unresolved
                # UNMANAGED_CODE_TIME explicitly instead of guessing a callee.
                leaf = stack[-2] if names[stack[-1]] == 'CPU_TIME' else stack[-1]
                exclusive[leaf] += elapsed
                for frame in set(stack):
                    inclusive[frame] += elapsed
            if event['type'] == 'O':
                stack.append(event['frame'])
            else:
                assert stack.pop() == event['frame']
            previous = event['at']
        assert not stack
    assert total > 0
    output = dict(kind='sampled-preparation-stack-summary', profile=str(args.profile),
        profileSha256=digest(args.profile), engineSha256=digest(args.engine),
        sampledPreparationMilliseconds=total,
        caveat='Diagnostic sampled thread time, including warmups and fixture setup. CPU_TIME self samples are attributed to the sampled method; unresolved UNMANAGED_CODE_TIME remains explicit. Inclusive percentages overlap; inlined frames may be attributed to their caller. Not qualification timing or exact phase attribution.',
        frames=[dict(name=names[i], inclusivePercent=100*inclusive[i]/total,
            exclusivePercent=100*exclusive[i]/total) for i in sorted(inclusive, key=inclusive.get, reverse=True)])
    args.output.write_text(json.dumps(output, indent=2) + '\n')
    for row in output['frames']:
        if row['name'].startswith('PumaDB!') and row['inclusivePercent'] >= 3:
            print(f"{row['inclusivePercent']:6.2f}% inclusive, {row['exclusivePercent']:6.2f}% exclusive: {row['name'].split('(')[0]}")


if __name__ == '__main__':
    main()
