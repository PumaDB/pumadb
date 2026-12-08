"""Host services shared by the original-source Tcl supervisors.

Windows children enter an owning Job before launching Tcl or .NET, so even a
launcher exit or watchdog exception cannot orphan the database workers.
"""
import importlib.util
import json
import os
from pathlib import Path
import shutil
import signal
import subprocess
import sys

_JOBS = {}


def fixture(folder, name='testfixture'):
    return folder / (name + '.exe' if os.name == 'nt' else name)


def environment(folder):
    result = dict(os.environ, PYTHONUTF8='1', M19_PYTHON=sys.executable)
    if os.name == 'nt':
        library = folder / 'tcl8.6'
        if not library.is_dir():
            raise FileNotFoundError('Missing frozen Tcl runtime: ' + str(library))
        result['TCL_LIBRARY'] = library.as_posix()
    return result


def freeze_runtime(source, destination):
    """Copy native executable aliases and Tcl's runtime into a frozen harness."""
    if os.name != 'nt':
        return
    for path in destination.iterdir():
        if path.is_file() and not path.suffix and (path.name.startswith('testfixture') or path.name in ('sqlite3', 'sqldiff')):
            shutil.copy2(path, path.with_suffix('.exe'))
    for name in ('tcl86t.dll', 'zlib1.dll'):
        if (source / name).is_file():
            shutil.copy2(source / name, destination / name)
    shutil.copytree(source / 'tcl8.6', destination / 'tcl8.6', dirs_exist_ok=True)


def native_library(root):
    name = 'sqlite3.dll' if os.name == 'nt' else 'libsqlite3.dylib' if sys.platform == 'darwin' else 'libsqlite3.so'
    return root / 'artifacts/native/enabled' / name


def compile_c(root, source, output, flags=()):
    """Link a test-only C companion to the same pinned enabled reference."""
    native = native_library(root)
    command = ['clang' if os.name == 'nt' or sys.platform == 'darwin' else 'cc', '-O2',
               '-I' + str(root / 'vendor/sqlite/amalgamation'), *flags,
               str(source), str(native), '-o', str(output)]
    subprocess.run(command, check=True, cwd=output.parent)
    if os.name == 'nt':
        shutil.copy2(native, output.parent / native.name)
    return command


def freeze_supervisor(destination):
    here = Path(__file__).resolve().parent
    shutil.copy2(here / 'host.py', destination / 'host.py')
    shutil.copy2(here / 'native_crash_child.py', destination / 'native_crash_child.py')
    shutil.copy2(here / 'sparse_fixture.py', destination / 'sparse_fixture.py')
    shutil.copy2(here.parent / 'run-disk-guarded.py', destination / 'disk_guard.py')


def _job_type():
    here = Path(__file__).resolve().parent
    path = here / 'disk_guard.py'
    if not path.is_file():
        path = here.parent / 'run-disk-guarded.py'
    spec = importlib.util.spec_from_file_location('_m19_disk_guard', path)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module.WindowsJob


def start(command, **kwargs):
    kwargs.pop('start_new_session', None)
    if os.name != 'nt':
        return subprocess.Popen(command, start_new_session=True, **kwargs)
    if kwargs.get('stdin') not in (None, subprocess.DEVNULL):
        raise ValueError('The supervised worker protocol uses files, not inherited stdin')
    kwargs['stdin'] = subprocess.PIPE
    process = subprocess.Popen([sys.executable, str(Path(__file__).resolve()), '--child'], **kwargs)
    job = None
    try:
        job = _job_type()(process)
        _JOBS[process.pid] = job
        process.stdin.write((json.dumps([str(part) for part in command]) + '\n').encode('utf-8'))
        process.stdin.close()
        return process
    except BaseException:
        if job is not None:
            job.close()
        _JOBS.pop(process.pid, None)
        process.kill()
        process.wait(timeout=30)
        raise


def resident_bytes(pid):
    if os.name != 'nt':
        rows = subprocess.check_output(['ps', '-axo', 'pgid=,rss='], text=True)
        return sum(int(rss) * 1024 for group, rss in (line.split() for line in rows.splitlines()) if int(group) == pid)
    import ctypes as c
    from ctypes import wintypes as w
    job = _JOBS[pid]
    api = job.api
    class Memory(c.Structure):
        _fields_ = [('size', w.DWORD), ('pageFaults', w.DWORD),
                    ('peakWorkingSet', c.c_size_t), ('workingSet', c.c_size_t),
                    ('peakPagedPool', c.c_size_t), ('pagedPool', c.c_size_t),
                    ('peakNonPagedPool', c.c_size_t), ('nonPagedPool', c.c_size_t),
                    ('pagefile', c.c_size_t), ('peakPagefile', c.c_size_t)]
    api.OpenProcess.argtypes = [w.DWORD, w.BOOL, w.DWORD]
    api.OpenProcess.restype = w.HANDLE
    api.K32GetProcessMemoryInfo.argtypes = [w.HANDLE, c.c_void_p, w.DWORD]
    api.K32GetProcessMemoryInfo.restype = w.BOOL
    total = 0
    for child in job.process_ids():
        handle = api.OpenProcess(0x1000, False, child)  # PROCESS_QUERY_LIMITED_INFORMATION
        if not handle:
            if c.get_last_error() == 87:  # The process exited after the snapshot.
                continue
            raise c.WinError(c.get_last_error())
        try:
            memory = Memory(size=c.sizeof(Memory))
            if api.K32GetProcessMemoryInfo(handle, c.byref(memory), memory.size):
                total += memory.workingSet
            elif c.get_last_error() not in (6, 87, 299):
                raise c.WinError(c.get_last_error())
        finally:
            api.CloseHandle(handle)
    return total


def stop(process, descendants=False):
    if os.name == 'nt':
        job = _JOBS.pop(process.pid)
        try:
            job.terminate()
            process.wait(timeout=30)
        finally:
            job.close()
        return
    if descendants:
        pairs = [tuple(map(int, line.split())) for line in subprocess.check_output(
            ['ps', '-axo', 'pid=,ppid='], text=True).splitlines()]
        owned = {process.pid}
        while True:
            more = {child for child, parent in pairs if parent in owned}
            if more.issubset(owned):
                break
            owned.update(more)
        for child in sorted(owned - {process.pid}, reverse=True):
            try:
                os.kill(child, signal.SIGKILL)
            except ProcessLookupError:
                pass
    try:
        os.killpg(process.pid, signal.SIGKILL)
    except ProcessLookupError:
        pass
    process.wait(timeout=30)


if __name__ == '__main__':
    if sys.argv[1:] != ['--child'] or os.name != 'nt':
        raise SystemExit('This entry point is only the Windows job launch handshake.')
    raise SystemExit(subprocess.run(json.loads(sys.stdin.readline()), stdin=subprocess.DEVNULL).returncode)
