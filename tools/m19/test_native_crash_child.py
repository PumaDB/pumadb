"""An unexpected child exit cannot masquerade as a deliberate power cut."""
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest
from native_crash_child import admit_instance


class NativeCrashStatus(unittest.TestCase):
    def test_pid_reuse_requires_a_distinct_os_creation_time(self):
        seen = set()
        admit_instance(seen, 123, 100)
        admit_instance(seen, 123, 200)
        for pid, started in ((123, 100), (0, 300), (123, 0)):
            with self.assertRaises(AssertionError):
                admit_instance(seen, pid, started)
        self.assertEqual(seen, {(123, 100), (123, 200)})

    def test_real_child_status_is_preserved_and_only_expected_cut_is_normalized(self):
        with tempfile.TemporaryDirectory(prefix='m19-native-exit-') as directory:
            for code, normalized in ((0, 0), (-1, 255), (7, 127)):
                receipt = Path(directory)/f'{code}.json'
                result = subprocess.run([sys.executable, str(Path(__file__).with_name('native_crash_child.py')),
                    str(receipt), sys.executable, '-c', f'raise SystemExit({code})'], timeout=15)
                self.assertEqual(result.returncode, normalized)
                record = json.loads(receipt.read_text())
                self.assertEqual(record['exitCode'], (0xffffffff if os.name == 'nt' else 255) if code == -1 else code)
                self.assertEqual(record['normalizedExitCode'], normalized)
                self.assertGreater(record['pid'], 0)
                self.assertNotEqual(record['pid'], os.getpid())
                if os.name == 'nt':
                    self.assertGreater(record['creationTime100ns'], 0)
                before = receipt.read_bytes()
                reused = subprocess.run([sys.executable, str(Path(__file__).with_name('native_crash_child.py')),
                    str(receipt), sys.executable, '-c', 'raise SystemExit(0)'], timeout=15, capture_output=True)
                self.assertNotEqual(reused.returncode, 0)
                self.assertEqual(receipt.read_bytes(), before)


if __name__ == '__main__':
    unittest.main()
