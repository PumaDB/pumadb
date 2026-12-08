"""Port test2.c's raw 5000 MiB marker fixture to Windows sparse files.

This helper never executes SQL. The original source reopens the resulting
image through the selected engine and retains every over-4-GiB assertion.
"""
import hashlib
import json
import os
from pathlib import Path
import stat
import sys

MARKER = b'Hello, World!\x00'
OFFSET = 5000 * 1024 * 1024


def allocated_bytes(path):
    if os.name != 'nt':
        return path.stat().st_blocks * 512
    import ctypes
    from ctypes import wintypes
    kernel = ctypes.WinDLL('kernel32', use_last_error=True)
    kernel.GetCompressedFileSizeW.argtypes = [wintypes.LPCWSTR, ctypes.POINTER(wintypes.DWORD)]
    kernel.GetCompressedFileSizeW.restype = wintypes.DWORD
    high = wintypes.DWORD()
    low = kernel.GetCompressedFileSizeW(str(path), ctypes.byref(high))
    if low == 0xffffffff and ctypes.get_last_error():
        raise ctypes.WinError(ctypes.get_last_error())
    return high.value * 2**32 + low


def _open_sparse(path):
    if os.name != 'nt':
        return path.open('r+b', buffering=0)
    import ctypes
    from ctypes import wintypes
    import msvcrt
    kernel = ctypes.WinDLL('kernel32', use_last_error=True)
    kernel.CreateFileW.argtypes = [wintypes.LPCWSTR, wintypes.DWORD, wintypes.DWORD,
        ctypes.c_void_p, wintypes.DWORD, wintypes.DWORD, wintypes.HANDLE]
    kernel.CreateFileW.restype = wintypes.HANDLE
    kernel.CloseHandle.argtypes = [wintypes.HANDLE]
    kernel.DeviceIoControl.argtypes = [wintypes.HANDLE, wintypes.DWORD, ctypes.c_void_p,
        wintypes.DWORD, ctypes.c_void_p, wintypes.DWORD, ctypes.POINTER(wintypes.DWORD), ctypes.c_void_p]
    kernel.DeviceIoControl.restype = wintypes.BOOL
    handle = kernel.CreateFileW(str(path), 0xC0000000, 0, None, 3, 0x80, None)
    if handle == ctypes.c_void_p(-1).value:
        raise ctypes.WinError(ctypes.get_last_error())
    try:
        # FSCTL_SET_SPARSE: FILE_DEVICE_FILE_SYSTEM, function 49, METHOD_BUFFERED.
        # https://learn.microsoft.com/windows/win32/api/winioctl/ni-winioctl-fsctl_set_sparse
        returned = wintypes.DWORD()
        if not kernel.DeviceIoControl(handle, 0x000900C4, None, 0, None, 0, ctypes.byref(returned), None):
            raise ctypes.WinError(ctypes.get_last_error())
        descriptor = msvcrt.open_osfhandle(handle, os.O_RDWR | os.O_BINARY)
    except BaseException:
        kernel.CloseHandle(handle)
        raise
    return os.fdopen(descriptor, 'r+b', buffering=0)


def create(path, mebibytes):
    path = Path(path).absolute()
    if mebibytes != 5000 or path.name != 'test.db' or path.is_symlink():
        raise ValueError('Outside the original walbig sparse fixture')
    info = path.stat()
    if not stat.S_ISREG(info.st_mode) or info.st_nlink != 1 or not 16 <= info.st_size <= 2 * 1024 * 1024:
        raise ValueError('Expected the closed, small walbig seed image')
    with _open_sparse(path) as stream:
        before = stream.read()
        if not before.startswith(b'SQLite format 3\x00') or len(before) != info.st_size:
            raise ValueError('Not the original SQLite seed image')
        stream.seek(OFFSET)
        if stream.write(MARKER) != len(MARKER):
            raise OSError('Incomplete original sparse marker write')
        stream.flush()
        os.fsync(stream.fileno())
        assert os.fstat(stream.fileno()).st_size == OFFSET + len(MARKER)
        stream.seek(0)
        assert stream.read(len(before)) == before
        stream.seek(OFFSET - 4096)
        assert stream.read(4096) == bytes(4096)
        assert stream.read() == MARKER
    allocated = allocated_bytes(path)
    assert allocated <= len(before) + 2 * 1024 * 1024, 'Sparse hole consumed physical disk space'
    return dict(offset=OFFSET, bytes=OFFSET + len(MARKER), allocatedBytes=allocated, markerHex=MARKER.hex(),
                originalBytes=len(before), originalSha256=hashlib.sha256(before).hexdigest(),
                method='FSCTL_SET_SPARSE' if os.name == 'nt' else 'sparse-seek')


if __name__ == '__main__':
    if len(sys.argv) != 3:
        raise SystemExit('usage: sparse_fixture.py 5000 test.db')
    print(json.dumps(create(sys.argv[2], int(sys.argv[1])), separators=(',', ':')))
