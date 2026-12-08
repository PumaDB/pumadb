"""Host ABI differences cannot silently broaden the native test profile."""
import json
from pathlib import Path
import unittest

from native_profile import validate, verify_engine

ROOT = Path(__file__).resolve().parents[2]


class NativeProfile(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.corpus = json.loads((ROOT/'tests/PumaDB.SqliteParityTests/UpstreamM19/corpus.json').read_text())
        cls.reference = next(p for p in cls.corpus['profiles'] if p['name'] == 'm19-testfixture')

    def metadata(self, host):
        result = dict(platform=host, sourceId=self.reference['sourceId'],
                      sourceArchiveSha256=self.corpus['sqlite']['archiveSha256'],
                      options=list(self.reference['compileOptions']))
        if host == 'Windows':
            result['options'] = [p for p in result['options'] if p not in
                ('ATOMIC_INTRINSICS=1', 'HAVE_ISNAN', 'MUTEX_PTHREADS')]
            result['options'] += ['ATOMIC_INTRINSICS=0', 'MUTEX_W32']
        return result

    def test_all_hosts_keep_the_same_features_and_limits(self):
        for host in ('Darwin', 'Linux', 'Windows'):
            validate(self.metadata(host), self.corpus)

    def test_optional_features_and_changed_limits_are_rejected(self):
        for host in ('Darwin', 'Linux', 'Windows'):
            for feature in ('ENABLE_GEOPOLY', 'ENABLE_DBSTAT_VTAB', 'ENABLE_COLUMN_METADATA', 'MAX_TRIGGER_DEPTH=100'):
                metadata = self.metadata(host)
                metadata['options'].append(feature)
                with self.assertRaisesRegex(ValueError, 'compile-option drift'):
                    validate(metadata, self.corpus)
            metadata = self.metadata(host)
            metadata['options'].remove('ENABLE_FTS5')
            with self.assertRaisesRegex(ValueError, 'compile-option drift'):
                validate(metadata, self.corpus)

    def test_source_archive_identity_and_unknown_platforms_are_rejected(self):
        for field in ('sourceId', 'sourceArchiveSha256', 'platform'):
            metadata = self.metadata('Linux')
            metadata[field] = 'changed'
            with self.assertRaises(ValueError):
                validate(metadata, self.corpus)

    def test_windows_generator_comment_cannot_hide_engine_changes(self):
        canonical = (ROOT/'vendor/sqlite/amalgamation/sqlite3.c').read_bytes()
        start = canonical.index(b'** The content in this amalgamation comes from Fossil check-in\n')
        end = canonical.index(b'*/\n', start)
        self.assertNotIn(b'#', canonical[start:end])
        generated = canonical[:start] + (b'** The origin of the sources used to build this amalgamation\n'
            b'** is unknown.\n') + canonical[end:]
        self.assertEqual(verify_engine(generated, canonical, 'Windows'), 'windows-generator-origin-comment-only')
        for changed, host in ((generated + b'\n', 'Windows'), (generated, 'Linux')):
            with self.assertRaisesRegex(ValueError, 'differs from the pinned amalgamation'):
                verify_engine(changed, canonical, host)


if __name__ == '__main__':
    unittest.main()
