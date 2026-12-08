"""Keep the native marker, seed bytes and real 64-bit file offset exact."""
from pathlib import Path
import tempfile
import unittest

from sparse_fixture import create, MARKER, OFFSET


class SparseFixtureTests(unittest.TestCase):
    def test_real_sparse_image_preserves_the_seed_and_original_c_nul(self):
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder)/'test.db'
            seed = b'SQLite format 3\x00'+bytes(range(256))*4
            path.write_bytes(seed)
            result = create(path, 5000)
            self.assertEqual(result['offset'], 5242880000)
            self.assertEqual(path.stat().st_size, OFFSET + 14)
            self.assertLess(result['allocatedBytes'], 3 * 1024 * 1024)
            self.assertEqual(result['markerHex'], '48656c6c6f2c20576f726c642100')
            with path.open('rb') as stream:
                self.assertEqual(stream.read(len(seed)), seed)
                stream.seek(OFFSET-4096)
                self.assertEqual(stream.read(), bytes(4096)+MARKER)

    def test_invalid_size_name_or_seed_cannot_receive_a_large_write(self):
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder)/'test.db'
            for value in (0, 2, 4999, 5001, -5000):
                seed = b'SQLite format 3\x00'+bytes(512)
                path.write_bytes(seed)
                with self.assertRaises(ValueError): create(path, value)
                self.assertEqual(path.read_bytes(), seed)
            for seed in (b'', b'not a database!!'+bytes(512)):
                path.write_bytes(seed)
                with self.assertRaises(ValueError): create(path, 5000)
                self.assertEqual(path.read_bytes(), seed)
            other = Path(folder)/'other.db'
            other.write_bytes(b'SQLite format 3\x00'+bytes(512))
            with self.assertRaises(ValueError): create(other, 5000)
            self.assertEqual(other.stat().st_size, 528)
