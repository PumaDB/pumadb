#!/usr/bin/env python3
"""Exercise real child-tree ownership and resource accounting on each host."""
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import time
import unittest

from host import resident_bytes, start, stop


def alive(pid):
    if os.name == 'nt':
        import ctypes as c
        from ctypes import wintypes as w
        api = c.WinDLL('kernel32', use_last_error=True)
        api.OpenProcess.argtypes = [w.DWORD, w.BOOL, w.DWORD]
        api.OpenProcess.restype = w.HANDLE
        api.WaitForSingleObject.argtypes = [w.HANDLE, w.DWORD]
        api.CloseHandle.argtypes = [w.HANDLE]
        handle = api.OpenProcess(0x100000, False, pid)
        if not handle:
            if c.get_last_error() == 87:
                return False
            raise c.WinError(c.get_last_error())
        try:
            return api.WaitForSingleObject(handle, 0) == 258
        finally:
            api.CloseHandle(handle)
    result = subprocess.run(['ps', '-p', str(pid), '-o', 'stat='], capture_output=True, text=True)
    return result.returncode == 0 and not result.stdout.strip().startswith('Z')


class ProcessOwnership(unittest.TestCase):
    def test_live_tree_memory_and_termination(self):
        self.child_tree(False)

    def test_descendant_after_launcher_exit_is_still_owned(self):
        self.child_tree(True)

    def child_tree(self, exit_parent):
        with tempfile.TemporaryDirectory(prefix='m19-supervisor-') as directory:
            root = Path(directory)
            child = root/'child.py'
            child.write_text('import os, sys, time\nfrom pathlib import Path\n'
                'memory = bytearray(64 * 1024 * 1024)\n'
                'Path(sys.argv[1]).write_text(str(os.getpid()))\n'
                'time.sleep(60)\n', encoding='utf-8')
            parent = root/'parent.py'
            parent.write_text('import subprocess, sys, time\n'
                'subprocess.Popen([sys.executable, sys.argv[1], sys.argv[2]])\n' +
                ('' if exit_parent else 'time.sleep(60)\n'), encoding='utf-8')
            marker = root/'pid'
            process = start([sys.executable, str(parent), str(child), str(marker)],
                            stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
            pid = None
            try:
                deadline = time.monotonic() + 15
                while (not marker.exists() or not marker.read_text()) and time.monotonic() < deadline:
                    time.sleep(.02)
                pid = int(marker.read_text())
                if exit_parent:
                    self.assertEqual(process.wait(timeout=15), 0)
                self.assertTrue(alive(pid))
                self.assertGreater(resident_bytes(process.pid), 60 * 1024 * 1024)
            finally:
                stop(process, descendants=True)
            if os.name != 'nt':
                deadline = time.monotonic() + 5
                while alive(pid) and time.monotonic() < deadline:
                    time.sleep(.02)
            self.assertFalse(alive(pid), 'The supervisor left an owned descendant alive')

    def test_child_failure_is_preserved(self):
        process = start([sys.executable, '-c', 'raise SystemExit(23)'])
        try:
            self.assertEqual(process.wait(timeout=15), 23)
        finally:
            stop(process)


if __name__ == '__main__':
    unittest.main()
