#!/usr/bin/env python3
"""Read host/volume metadata without WMI, CIM or administrative privileges."""
import ctypes as c
from ctypes import wintypes as w
import json
import os
from pathlib import Path
import platform
import sys
import winreg

kernel = c.WinDLL("kernel32", use_last_error=True)


class MemoryStatus(c.Structure):
    _fields_ = [("length", w.DWORD), ("load", w.DWORD)] + [
        (name, c.c_ulonglong) for name in ("totalPhysical", "availablePhysical", "totalPageFile", "availablePageFile", "totalVirtual", "availableVirtual", "availableExtendedVirtual")]


def registry(path, names):
    with winreg.OpenKey(winreg.HKEY_LOCAL_MACHINE, path) as key:
        return {name: winreg.QueryValueEx(key, name)[0] for name in names}


memory = MemoryStatus(length=c.sizeof(MemoryStatus))
kernel.GlobalMemoryStatusEx.argtypes = [c.POINTER(MemoryStatus)]
if not kernel.GlobalMemoryStatusEx(c.byref(memory)):
    raise c.WinError(c.get_last_error())
root = str(Path(__file__).resolve().parents[2])
mount = c.create_unicode_buffer(1024)
kernel.GetVolumePathNameW.argtypes = [w.LPCWSTR, w.LPWSTR, w.DWORD]
if not kernel.GetVolumePathNameW(root, mount, len(mount)):
    raise c.WinError(c.get_last_error())
filesystem = c.create_unicode_buffer(256)
flags = w.DWORD()
kernel.GetVolumeInformationW.argtypes = [w.LPCWSTR, w.LPWSTR, w.DWORD, c.POINTER(w.DWORD), c.POINTER(w.DWORD), c.POINTER(w.DWORD), w.LPWSTR, w.DWORD]
if not kernel.GetVolumeInformationW(mount.value, None, 0, None, None, c.byref(flags), filesystem, len(filesystem)):
    raise c.WinError(c.get_last_error())
free, total, available = c.c_ulonglong(), c.c_ulonglong(), c.c_ulonglong()
kernel.GetDiskFreeSpaceExW.argtypes = [w.LPCWSTR, c.POINTER(c.c_ulonglong), c.POINTER(c.c_ulonglong), c.POINTER(c.c_ulonglong)]
if not kernel.GetDiskFreeSpaceExW(mount.value, c.byref(available), c.byref(total), c.byref(free)):
    raise c.WinError(c.get_last_error())
version = sys.getwindowsversion()
print(json.dumps(dict(platform=platform.platform(), kernel=dict(major=version.major, minor=version.minor, build=version.build),
    windows=registry(r"SOFTWARE\Microsoft\Windows NT\CurrentVersion", ("ProductName", "DisplayVersion", "UBR")),
    cpu=registry(r"HARDWARE\DESCRIPTION\System\CentralProcessor\0", ("ProcessorNameString", "Identifier")),
    logicalProcessors=os.cpu_count(), physicalMemoryBytes=memory.totalPhysical,
    workspace=root, volume=dict(mount=mount.value, filesystem=filesystem.value, flags=flags.value,
                               totalBytes=total.value, availableBytes=available.value)), indent=2))
