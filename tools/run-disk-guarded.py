#!/usr/bin/env python3
"""Run a validation command with a disk reserve and retained usage evidence.

The default stop threshold is 25% free, or 20% plus 5 GiB, whichever is
larger. Check every half second so a growing test database is stopped with
headroom before the required 20% floor. Never delete another run's files.
"""
import argparse
from datetime import datetime, timezone
import json
import os
from pathlib import Path
import shutil
import signal
import subprocess
import sys
import time


def reserve(total, percent=25):
    return max(total * percent / 100, total * .20 + (5 << 30))


class WindowsJob:
    """Own the child tree without depending on taskkill/WMI permissions."""
    def __init__(self, process):
        import ctypes as c
        from ctypes import wintypes as w

        class Basic(c.Structure):
            _fields_ = [('processTime', c.c_longlong), ('jobTime', c.c_longlong),
                        ('flags', w.DWORD), ('minWorkingSet', c.c_size_t),
                        ('maxWorkingSet', c.c_size_t), ('processes', w.DWORD),
                        ('affinity', c.c_size_t), ('priority', w.DWORD), ('scheduling', w.DWORD)]

        class Extended(c.Structure):
            _fields_ = [('basic', Basic), ('io', c.c_ulonglong * 6),
                        ('processMemory', c.c_size_t), ('jobMemory', c.c_size_t),
                        ('peakProcessMemory', c.c_size_t), ('peakJobMemory', c.c_size_t)]

        self.api = c.WinDLL('kernel32', use_last_error=True)
        for name, result, arguments in (
            ('CreateJobObjectW', w.HANDLE, [c.c_void_p, w.LPCWSTR]),
            ('SetInformationJobObject', w.BOOL, [w.HANDLE, c.c_int, c.c_void_p, w.DWORD]),
            ('AssignProcessToJobObject', w.BOOL, [w.HANDLE, w.HANDLE]),
            ('TerminateJobObject', w.BOOL, [w.HANDLE, w.UINT]),
            ('CloseHandle', w.BOOL, [w.HANDLE]),
        ):
            function = getattr(self.api, name)
            function.restype, function.argtypes = result, arguments
        self.handle = self.api.CreateJobObjectW(None, None)
        if not self.handle:
            raise c.WinError(c.get_last_error())
        try:
            limits = Extended()
            limits.basic.flags = 0x2000  # JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
            if not self.api.SetInformationJobObject(self.handle, 9, c.byref(limits), c.sizeof(limits)):
                raise c.WinError(c.get_last_error())
            if not self.api.AssignProcessToJobObject(self.handle, int(process._handle)):
                raise c.WinError(c.get_last_error())
        except BaseException:
            self.close()
            raise

    def process_ids(self):
        import ctypes as c
        from ctypes import wintypes as w

        query = self.api.QueryInformationJobObject
        query.argtypes = [w.HANDLE, c.c_int, c.c_void_p, w.DWORD, c.c_void_p]
        query.restype = w.BOOL
        capacity = 32
        while True:
            class Processes(c.Structure):
                _fields_ = [('assigned', w.DWORD), ('count', w.DWORD), ('ids', c.c_size_t * capacity)]

            processes = Processes()
            if query(self.handle, 3, c.byref(processes), c.sizeof(processes), None):
                return list(processes.ids[:processes.count])
            error = c.get_last_error()
            if error != 234:  # ERROR_MORE_DATA: a child was added during the query.
                raise c.WinError(error)
            capacity = max(capacity * 2, processes.assigned)

    def terminate(self):
        import ctypes as c
        from ctypes import wintypes as w

        self.api.OpenProcess.argtypes = [w.DWORD, w.BOOL, w.DWORD]
        self.api.OpenProcess.restype = w.HANDLE
        self.api.WaitForSingleObject.argtypes = [w.HANDLE, w.DWORD]
        self.api.WaitForSingleObject.restype = w.DWORD
        handles = {}
        deadline = time.monotonic() + 30
        try:
            # Job accounting can reach zero before a terminated process is
            # signaled. Retain process handles before requesting termination.
            for pid in self.process_ids():
                handle = self.api.OpenProcess(0x100000, False, pid)  # SYNCHRONIZE
                if handle:
                    handles[pid] = handle
                elif c.get_last_error() != 87:  # Already exited after the snapshot.
                    raise c.WinError(c.get_last_error())
            if not self.api.TerminateJobObject(self.handle, 125):
                raise c.WinError(c.get_last_error())
            for handle in handles.values():
                milliseconds = max(0, int((deadline - time.monotonic()) * 1000))
                result = self.api.WaitForSingleObject(handle, milliseconds)
                if result == 258:
                    raise TimeoutError('Windows job process did not exit after termination')
                if result != 0:
                    raise c.WinError(c.get_last_error())
        finally:
            for handle in handles.values():
                self.api.CloseHandle(handle)

    def close(self):
        if self.handle:
            self.api.CloseHandle(self.handle)
            self.handle = None


def stop(process):
    if os.name == 'nt':
        process.disk_guard_job.terminate()
    else:
        # Tcl and fixture supervisors create their own sessions. Killing only
        # the initial process group leaves those children writing to disk.
        # Freeze parents before enumerating descendants so the tree cannot
        # change underneath the cleanup through ordinary child creation.
        owned = {process.pid}
        frozen = set()
        try:
            os.killpg(process.pid, signal.SIGSTOP)
            while True:
                for pid in owned - frozen:
                    try:
                        os.kill(pid, signal.SIGSTOP)
                        frozen.add(pid)
                    except ProcessLookupError:
                        pass
                listing = subprocess.check_output(['ps', '-axo', 'pid=,ppid='], text=True)
                children = {int(pid) for pid, parent in (line.split() for line in listing.splitlines())
                            if int(parent) in owned}
                if children <= owned:
                    break
                owned.update(children)
        except ProcessLookupError:
            pass
        finally:
            for pid in frozen:
                try:
                    os.kill(pid, signal.SIGKILL)
                except ProcessLookupError:
                    pass
            try:
                os.killpg(process.pid, signal.SIGKILL)
            except ProcessLookupError:
                pass
    process.wait(timeout=30)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--output', required=True, type=Path, help='A new evidence directory.')
    parser.add_argument('--cwd', type=Path, default=Path.cwd())
    parser.add_argument('--path', action='append', type=Path, default=[])
    parser.add_argument('--scratch', type=Path,
                        help='A new, separately monitored temporary directory (for native path-length limits).')
    parser.add_argument('--timeout', type=float, default=14400, help='Command timeout in seconds.')
    parser.add_argument('--reserve-percent', type=float, default=25,
                        help='Stop margin above the 20%% floor (minimum 21%%); always retain at least 5 GiB headroom.')
    parser.add_argument('command', nargs=argparse.REMAINDER)
    args = parser.parse_args()
    if not 21 <= args.reserve_percent < 100:
        parser.error('--reserve-percent must be at least 21 and below 100')
    command = args.command[1:] if args.command[:1] == ['--'] else args.command
    if not command:
        parser.error('Supply a command after --')
    output = args.output.resolve()
    output.mkdir(parents=True, exist_ok=False)
    scratch = args.scratch.resolve() if args.scratch else output / 'temp'
    scratch.mkdir(parents=True, exist_ok=False)
    paths = list(dict.fromkeys(p.resolve() for p in [args.cwd, output, scratch, *args.path]))
    report = dict(command=command, cwd=str(args.cwd.resolve()), pid=None, exitCode=None,
                  startedUtc=datetime.now(timezone.utc).isoformat(), stopReason=None,
                  requiredFreePercent=20, stopFreePercent=args.reserve_percent, pollSeconds=.5, paths={}, complete=False)
    for path in paths:
        usage = shutil.disk_usage(path)
        report['paths'][str(path)] = dict(total=usage.total, startFree=usage.free,
            minimumFree=usage.free, stopFree=reserve(usage.total, args.reserve_percent))

    def sample():
        readings = []
        for path in paths:
            usage = shutil.disk_usage(path)
            state = report['paths'][str(path)]
            state['minimumFree'] = min(state['minimumFree'], usage.free)
            state['endFree'] = usage.free
            readings.append(dict(path=str(path), free=usage.free, total=usage.total))
        return readings

    def insufficient(readings):
        return any(r['free'] <= reserve(r['total'], args.reserve_percent) for r in readings)

    def save():
        (output / 'summary.json').write_text(json.dumps(report, indent=2) + '\n', encoding='utf-8')

    process = None
    job = None
    begin = time.monotonic()
    try:
        with (output / 'disk.jsonl').open('x', encoding='utf-8') as disk, (output / 'run.log').open('x', encoding='utf-8') as log:
            readings = sample()
            disk.write(json.dumps(dict(seconds=0, readings=readings)) + '\n')
            disk.flush()
            if insufficient(readings):
                report['stopReason'] = 'insufficient disk reserve before launch'
            else:
                env = dict(os.environ, TMP=str(scratch), TEMP=str(scratch), TMPDIR=str(scratch),
                           PYTHONUTF8='1', DOTNET_CLI_TELEMETRY_OPTOUT='1',
                           DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE='true')
                # The Windows shim waits for stdin before launching the real
                # command. Attach its job first, closing the child-spawn race.
                launch = [sys.executable, str(Path(__file__).resolve()), '--child'] if os.name == 'nt' else command
                process = subprocess.Popen(launch, cwd=args.cwd, env=env, stdout=log,
                    stderr=subprocess.STDOUT, start_new_session=os.name != 'nt',
                    stdin=subprocess.PIPE if os.name == 'nt' else subprocess.DEVNULL)
                if os.name == 'nt':
                    try:
                        job = WindowsJob(process)
                        process.disk_guard_job = job
                        process.stdin.write((json.dumps(command) + '\n').encode('utf-8'))
                        process.stdin.close()
                    except BaseException:
                        process.kill()
                        process.wait(timeout=30)
                        raise
                report['pid'] = process.pid
                save()
                last_log = 0.
                while process.poll() is None:
                    elapsed = time.monotonic() - begin
                    readings = sample()
                    if insufficient(readings):
                        report['stopReason'] = 'disk reserve reached; process tree stopped'
                    elif elapsed >= args.timeout:
                        report['stopReason'] = 'command timeout; process tree stopped'
                    if elapsed - last_log >= 30 or report['stopReason']:
                        disk.write(json.dumps(dict(seconds=elapsed, readings=readings)) + '\n')
                        disk.flush()
                        last_log = elapsed
                        save()
                    if report['stopReason']:
                        stop(process)
                        break
                    time.sleep(.5)
                report['exitCode'] = process.wait()
                report['complete'] = report['stopReason'] is None
            disk.write(json.dumps(dict(seconds=time.monotonic()-begin, readings=sample())) + '\n')
    finally:
        if process is not None and process.poll() is None:
            report['stopReason'] = 'guard interrupted; process tree stopped'
            stop(process)
        if job is not None:
            job.close()
        report['seconds'] = time.monotonic() - begin
        report['finishedUtc'] = datetime.now(timezone.utc).isoformat()
        save()
    # Preserve full output on disk without flooding SSH with skipped case names.
    with (output / 'run.log').open('rb') as stream:
        stream.seek(max(0, stream.seek(0, 2) - 8192))
        print('\n'.join(stream.read().decode('utf-8', errors='replace').splitlines()[-12:]), flush=True)
    print(json.dumps(report), flush=True)
    return report['exitCode'] if report['complete'] else 125


if __name__ == '__main__':
    if sys.argv[1:] == ['--child']:
        raise SystemExit(subprocess.run(json.loads(sys.stdin.readline())).returncode)
    raise SystemExit(main())
