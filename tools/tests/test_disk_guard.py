import importlib.util
import json
import os
from pathlib import Path
import signal
import subprocess
import sys
import tempfile
import time
import unittest
from unittest.mock import Mock, patch

SPEC = importlib.util.spec_from_file_location('disk_guard', Path(__file__).parents[1] / 'run-disk-guarded.py')
guard = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(guard)
GiB = 1 << 30


class DiskGuardTests(unittest.TestCase):
    def test_custom_margin_keeps_the_absolute_headroom(self):
        self.assertEqual(guard.reserve(100 * GiB, 21), 25 * GiB)
        self.assertEqual(guard.reserve(1000 * GiB, 21), 210 * GiB)
        self.assertEqual(guard.reserve(1000 * GiB), 250 * GiB)

    def test_windows_stop_waits_for_every_job_process(self):
        job = guard.WindowsJob.__new__(guard.WindowsJob)
        job.handle, job.api = 42, Mock()
        job.process_ids = Mock(return_value=[10, 20])
        job.api.OpenProcess.side_effect = [100, 200]
        job.api.WaitForSingleObject.return_value = 0
        job.terminate()
        job.api.TerminateJobObject.assert_called_once_with(42, 125)
        self.assertEqual([call.args[0] for call in job.api.WaitForSingleObject.call_args_list], [100, 200])
        self.assertEqual([call.args[0] for call in job.api.CloseHandle.call_args_list], [100, 200])

    def test_windows_stop_rejects_children_that_do_not_exit(self):
        job = guard.WindowsJob.__new__(guard.WindowsJob)
        job.handle, job.api = 42, Mock()
        job.process_ids = Mock(return_value=[10, 20])
        job.api.OpenProcess.side_effect = [100, 200]
        job.api.WaitForSingleObject.return_value = 258
        with self.assertRaisesRegex(TimeoutError, 'did not exit'):
            job.terminate()
        self.assertEqual([call.args[0] for call in job.api.CloseHandle.call_args_list], [100, 200])

    @unittest.skipIf(os.name == 'nt', 'POSIX session ownership; Windows uses a job object.')
    def test_stop_terminates_detached_descendants_and_preserves_unrelated_process(self):
        with tempfile.TemporaryDirectory() as folder:
            script = Path(folder) / 'children.py'
            script.write_text('''import json, subprocess, sys, time
from pathlib import Path
if sys.argv[1] == 'root':
    child = subprocess.Popen([sys.executable, __file__, 'child'], start_new_session=True)
    (Path(__file__).parent / 'child.json').write_text(json.dumps(child.pid))
elif sys.argv[1] == 'child':
    child = subprocess.Popen([sys.executable, __file__, 'leaf'], start_new_session=True)
    (Path(__file__).parent / 'leaf.json').write_text(json.dumps(child.pid))
time.sleep(60)
''')
            root = subprocess.Popen([sys.executable, str(script), 'root'], start_new_session=True)
            unrelated = subprocess.Popen([sys.executable, '-c', 'import time; time.sleep(60)'],
                                         start_new_session=True)
            descendants = []
            try:
                deadline = time.monotonic() + 10
                while not (Path(folder) / 'leaf.json').exists():
                    self.assertLess(time.monotonic(), deadline, 'Detached grandchild did not start')
                    time.sleep(.02)
                descendants = [json.loads((Path(folder) / (name + '.json')).read_text())
                               for name in ('child', 'leaf')]
                guard.stop(root)
                self.assertEqual(root.returncode, -signal.SIGKILL)
                deadline = time.monotonic() + 5
                while True:
                    rows = subprocess.check_output(['ps', '-axo', 'pid=,stat='], text=True)
                    alive = {int(pid) for pid, state in (line.split() for line in rows.splitlines())
                             if int(pid) in descendants and not state.startswith('Z')}
                    if not alive:
                        break
                    self.assertLess(time.monotonic(), deadline, f'Detached descendants survived: {alive}')
                    time.sleep(.02)
                self.assertIsNone(unrelated.poll(), 'Cleanup must retain unrelated sessions')
            finally:
                for pid in descendants:
                    try:
                        os.kill(pid, signal.SIGKILL)
                    except ProcessLookupError:
                        pass
                if root.poll() is None:
                    guard.stop(root)
                unrelated.kill()
                unrelated.wait(timeout=10)

    def test_reserve_includes_percentage_and_absolute_headroom(self):
        self.assertEqual(guard.reserve(1000 * GiB), 250 * GiB)
        self.assertEqual(guard.reserve(50 * GiB), 15 * GiB)

    def run_guard(self, free, process=None, clock=None, separate_scratch=False):
        usage = Mock(total=100 * GiB, free=free * GiB)
        with tempfile.TemporaryDirectory() as folder:
            output = Path(folder) / 'run'
            args = ['guard', '--output', str(output), '--cwd', folder, '--timeout', '10']
            if separate_scratch:
                args += ['--scratch', str(Path(folder) / 'short')]
            args += ['--', 'child']
            with patch.object(sys, 'argv', args), patch.object(guard.shutil, 'disk_usage', return_value=usage), \
                 patch.object(guard.subprocess, 'Popen', return_value=process) as launch, \
                 patch.object(guard, 'WindowsJob'), patch.object(guard, 'stop') as stop, patch.object(guard.time, 'sleep'), \
                 patch.object(guard.time, 'monotonic', side_effect=clock or [0] * 20), patch('builtins.print'):
                result = guard.main()
                return result, json.loads((output / 'summary.json').read_text()), launch, stop

    def test_separate_scratch_is_used_and_monitored(self):
        process = Mock(pid=123)
        process.poll.return_value = 0
        process.wait.return_value = 0
        result, report, launch, _ = self.run_guard(80, process, separate_scratch=True)
        self.assertEqual(result, 0)
        scratch = str(Path(report['cwd']) / 'short')
        self.assertIn(scratch, report['paths'])
        self.assertIn(str(Path(report['cwd']) / 'run'), report['paths'])
        for variable in ('TEMP', 'TMP', 'TMPDIR'):
            self.assertEqual(launch.call_args.kwargs['env'][variable], scratch)

    def test_insufficient_reserve_prevents_launch(self):
        result, report, launch, _ = self.run_guard(24)
        self.assertEqual(result, 125)
        launch.assert_not_called()
        self.assertFalse(report['complete'])
        self.assertEqual(report['paths'][report['cwd']]['minimumFree'], 24 * GiB)

    def test_child_failure_is_preserved(self):
        process = Mock(pid=123)
        process.poll.return_value = 7
        process.wait.return_value = 7
        result, report, _, stop = self.run_guard(80, process)
        self.assertEqual(result, 7)
        self.assertTrue(report['complete'])
        stop.assert_not_called()

    def test_timeout_stops_the_command(self):
        process = Mock(pid=123)
        process.poll.side_effect = [None, -9]
        process.wait.return_value = -9
        result, report, _, stop = self.run_guard(80, process, [0, 11, 12, 13])
        self.assertEqual(result, 125)
        self.assertIn('timeout', report['stopReason'])
        stop.assert_called_once_with(process)

    def test_low_space_during_execution_stops_the_command(self):
        usage = Mock(total=100 * GiB, free=80 * GiB)
        process = Mock(pid=123)
        process.poll.side_effect = [None, -9]
        process.wait.return_value = -9
        with tempfile.TemporaryDirectory() as folder:
            output = Path(folder) / 'run'
            args = ['guard', '--output', str(output), '--cwd', folder, '--', 'child']
            def launch(*args, **kwargs):
                usage.free = 24 * GiB
                return process
            with patch.object(sys, 'argv', args), patch.object(guard.shutil, 'disk_usage', return_value=usage), \
                 patch.object(guard.subprocess, 'Popen', side_effect=launch), patch.object(guard, 'WindowsJob'), patch.object(guard, 'stop') as stop, \
                 patch('builtins.print'):
                self.assertEqual(guard.main(), 125)
                stop.assert_called_once_with(process)
            report = json.loads((output / 'summary.json').read_text())
            self.assertIn('disk reserve reached', report['stopReason'])
            self.assertEqual(report['paths'][report['cwd']]['minimumFree'], 24 * GiB)


if __name__ == '__main__':
    unittest.main()
