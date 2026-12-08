"""Load Tcl for source parsing and small audit contracts on all three hosts.

Use the built fixture's Windows runtime by default. PUMADB_TCL_LIBRARY can
select an explicitly installed runtime for source-only audits.
"""
import ctypes
import ctypes.util
import os
from pathlib import Path


def library():
    # Ubuntu's runtime package provides the versioned soname; the unversioned
    # linker name is only available with its development package.
    windows = Path(__file__).resolve().parents[2]/'artifacts/native/m19-testfixture/tcl86t.dll'
    path = (os.environ.get('PUMADB_TCL_LIBRARY') or
            (str(windows) if os.name == 'nt' and windows.is_file() else None) or ctypes.util.find_library('tcl')
            or ctypes.util.find_library('tcl8.6'))
    if not path:
        raise RuntimeError('Tcl is required; install it or set PUMADB_TCL_LIBRARY to its shared library')
    return ctypes.CDLL(path)


def evaluate(source):
    tcl = library()
    tcl.Tcl_CreateInterp.restype = ctypes.c_void_p
    tcl.Tcl_Eval.argtypes = [ctypes.c_void_p, ctypes.c_char_p]
    tcl.Tcl_Eval.restype = ctypes.c_int
    tcl.Tcl_GetStringResult.argtypes = [ctypes.c_void_p]
    tcl.Tcl_GetStringResult.restype = ctypes.c_char_p
    tcl.Tcl_DeleteInterp.argtypes = [ctypes.c_void_p]
    interp = tcl.Tcl_CreateInterp()
    if not interp:
        raise MemoryError('Cannot create Tcl interpreter')
    try:
        code = tcl.Tcl_Eval(interp, source.encode('utf-8'))
        result = tcl.Tcl_GetStringResult(interp).decode('utf-8')
        if code:
            raise RuntimeError(result)
        return result
    finally:
        tcl.Tcl_DeleteInterp(interp)
