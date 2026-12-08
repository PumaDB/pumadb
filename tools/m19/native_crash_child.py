#!/usr/bin/env python3
"""Preserve an owned native child's real status across Tcl's Win32 exit mapping.

Tcl 8.6 calls exit(-1) an unknown signal on Windows. Record the actual DWORD
before translating only that expected test6.c termination to POSIX status 255.
Access violations and all other unexpected exits must remain harness failures.
"""
import json
import os
from pathlib import Path
import subprocess
import sys


def creation_time(child):
    """Read the owned Windows process handle, even after the child has exited."""
    import ctypes
    kernel = ctypes.WinDLL('kernel32', use_last_error=True)
    get_times = kernel.GetProcessTimes
    get_times.argtypes = [ctypes.c_void_p] + [ctypes.POINTER(ctypes.c_uint64)] * 4
    get_times.restype = ctypes.c_int
    times = [ctypes.c_uint64() for _ in range(4)]
    if not get_times(int(child._handle), *(ctypes.byref(value) for value in times)):
        raise ctypes.WinError(ctypes.get_last_error())
    return times[0].value


def admit_instance(seen, pid, started):
    # Windows can recycle a PID after its previous process has exited.
    # The OS creation time keeps that distinct from a replayed receipt.
    assert pid > 0 and started > 0, 'Missing actual process identity'
    identity = (pid, started)
    assert identity not in seen, 'Reused process instance'
    seen.add(identity)


def run(receipt, command):
    # Reserve the receipt before launch; a retry cannot reuse earlier evidence.
    with receipt.open('x', encoding='utf-8') as stream:
        child = subprocess.Popen(command)
        status = child.wait()
        expected = 0xffffffff if os.name == 'nt' else 255
        normalized = 0 if status == 0 else 255 if status == expected else 127
        record = dict(host=sys.platform, pid=child.pid, exitCode=status,
                      normalizedExitCode=normalized)
        if os.name == 'nt':
            record['creationTime100ns'] = creation_time(child)
        json.dump(record, stream)
        stream.write('\n')
    return normalized


if __name__ == '__main__':
    if len(sys.argv) < 4:
        raise SystemExit('usage: native_crash_child.py RECEIPT EXECUTABLE SCRIPT')
    raise SystemExit(run(Path(sys.argv[1]), sys.argv[2:]))
