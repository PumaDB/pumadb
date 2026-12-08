"""Verify host-specific builds against the frozen SQLite fixture contract."""
import hashlib
import json
import platform


def sha(path):
    with path.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


def verify_engine(generated, canonical, host):
    if generated == canonical:
        return 'identical'
    # Jim Tcl's Windows executable probe can omit only this provenance comment.
    # Pin every remaining byte, including SQLite's embedded SOURCE_ID macro.
    unknown = (b'** The origin of the sources used to build this amalgamation\n'
               b'** is unknown.\n')
    start = canonical.index(b'** The content in this amalgamation comes from Fossil check-in\n')
    end = canonical.index(b'*/\n', start)
    if host == 'Windows' and generated.count(unknown) == 1 and \
            generated.replace(unknown, canonical[start:end], 1) == canonical:
        return 'windows-generator-origin-comment-only'
    raise ValueError('Generated testfixture engine differs from the pinned amalgamation')


def validate(metadata, corpus):
    reference = next(p for p in corpus['profiles'] if p['name'] == 'm19-testfixture')
    if metadata['sourceId'] != reference['sourceId']:
        raise ValueError('Native fixture source ID differs from the frozen corpus')
    if metadata['sourceArchiveSha256'] != corpus['sqlite']['archiveSha256']:
        raise ValueError('Native fixture source archive differs from the frozen corpus')
    expected = set(reference['compileOptions'])
    actual = set(metadata['options'])
    if metadata['platform'] == 'Windows':
        # These describe the real MSVC/Win32 ABI, not a feature permutation.
        expected.difference_update(('ATOMIC_INTRINSICS=1', 'HAVE_ISNAN', 'MUTEX_PTHREADS'))
        expected.update(('ATOMIC_INTRINSICS=0', 'MUTEX_W32'))
    elif metadata['platform'] not in ('Darwin', 'Linux'):
        raise ValueError('Unreviewed native fixture platform')
    for options in (expected, actual):
        compilers = {item for item in options if item.startswith('COMPILER=')}
        if len(compilers) != 1:
            raise ValueError('Missing or repeated native compiler identity')
        options.difference_update(compilers)
    if actual != expected:
        raise ValueError(f'Native fixture compile-option drift: added={sorted(actual-expected)}, removed={sorted(expected-actual)}')


def record(root, build, metadata):
    upstream = json.loads((root/'vendor/sqlite/upstream.json').read_text())
    archive = next(item['archive'] for item in upstream['archives'] if item['directory'] == 'source')
    generated = build/'sqlite3.c'
    canonical = root/'vendor/sqlite/amalgamation/sqlite3.c'
    equivalence = verify_engine(generated.read_bytes(), canonical.read_bytes(), platform.system())
    metadata.update(platform=platform.system(), sourceArchiveSha256=sha(root/'vendor/sqlite'/archive),
                    engineAmalgamationSha256=sha(canonical), generatedAmalgamationSha256=sha(generated),
                    amalgamationVerification=equivalence,
                    observerSourceSha256=sha(root/'tools/m19/typed-observer.c'))
    validate(metadata, json.loads((root/'tests/PumaDB.SqliteParityTests/UpstreamM19/corpus.json').read_text()))
    return metadata
