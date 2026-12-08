"""Blocking-lock workloads using real timeout and acknowledged process owners."""
import re


def timed_writer_evidence(events):
    rows = [(r['kind'], r['detail']) for r in events if r['kind'].startswith('storage-timed-writer-')]
    assert [kind for kind, _ in rows] == ['storage-timed-writer-held', 'storage-timed-writer-joined'] * 2
    processes = set()
    for i, values in enumerate(('3, 4', '7, 8')):
        held = re.fullmatch(r'pid ([1-9][0-9]*) before \{(.*)\} after \{(.*)\} holdMilliseconds 2000', rows[i*2][1], re.S)
        assert held, 'Missing acknowledged original writer program'
        process, before, after = held.groups()
        assert process not in processes and rows[i*2+1][1] == 'pid ' + process
        processes.add(process)
        assert 'BEGIN EXCLUSIVE;' in before and f'INSERT INTO x1 VALUES({values});' in before
        assert 'COMMIT' in after
    return 2


def wal_set_lock(source):
    excluded = {}
    # IVfs has no xSleep hook. Keep the real public timeout, BUSY and elapsed
    # bounds; do not synthesize a native-private callback count from a timer.
    for identity in ('2.$tn.15.$bSleep', '3.2', '3.5', '3.8'):
        pattern = r'^\s*do_test ' + re.escape(identity) + r' \{\n.*?^ *\} \$(?:bSleep|bExpect)\n'
        source, count = re.subn(pattern, '\n# Native-only xSleep diagnostic stays in the original control.\n', source,
                               count=1, flags=re.M | re.S)
        assert count == 1, identity
    for identity in ('2.1.15.1', '2.2.15.1', '3.2', '3.5', '3.8'):
        excluded['walsetlk-' + identity] = 'Native VFS xSleep callback observation. Both public WAL counterparts retain every real 1000/1100/5000/2147483647 ms timeout, all elapsed bounds, SQL and lock results.'
    # This VFS only observes the excluded xSleep counter. Real platform
    # files/locks and the production busy timeout remain unchanged.
    source = re.sub(r'^ *testvfs tvfs -fullshm 1\n', '', source, flags=re.M)
    source = re.sub(r'^ *tvfs (?:script xSleep_callback|filter xSleep|delete)\n', '', source, flags=re.M)
    source = source.replace(' -vfs tvfs', '')

    # A startup delay cannot prove the child acquired its lock. Split at the
    # original hold point and acknowledge BEGIN/INSERT before starting 2000ms.
    pattern = r'testfixture_nb done \{\n(.*?)\n  after 2000\n(.*?)\n\}\n\nafter 500 \{set ok 1\}\nvwait ok'
    def replace(match):
        before, after = match.groups()
        assert 'BEGIN EXCLUSIVE;' in before and 'COMMIT' in after
        return 'set ::m19_timed_writer [m19_start_timed_writer {\n' + before + '\n} {\n' + after + '\n}]'
    source, count = re.subn(pattern, replace, source, flags=re.S)
    assert count == 2
    for identity in ('3.4', '3.7'):
        pattern = r'(do_test ' + re.escape(identity) + r' \{.*?\n\} \{1\})'
        source, count = re.subn(pattern, r'\1\nm19_finish_timed_writer $::m19_timed_writer', source, count=1, flags=re.S)
        assert count == 1
    return source, ('Retain all corrupted shared-memory recovery operations, both process and in-process '
        'writer/checkpoint/read-mark permutations, all original rows, all actual timeout requests '
        '(1000/1100/5000/2147483647 ms), the >1s/<4s contention bounds, and both successful delayed '
        'writer upgrades. Replace only each 500ms startup guess with an acknowledgment of the original '
        'child BEGIN/INSERT before its unchanged 2000ms lock hold. Join each child and require its original '
        'COMMIT before continuing. Native VFS xSleep callback assertions remain native-only because IVfs '
        'has no equivalent method; real timeout behavior is never replaced with a callback simulation. '
        'The unchanged native original separately retains all xSleep observations.'), excluded
