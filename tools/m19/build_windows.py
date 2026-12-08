#!/usr/bin/env python3
"""Build the pinned SQLite Tcl fixture with its observer on Windows x64.

Only the generated makefile gains a test observer and an initialization wrapper.
The upstream sources and SQLite implementation remain byte-identical.
"""
import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
from native_profile import record

ROOT = Path(__file__).resolve().parents[2]
BUILD = ROOT / 'artifacts/native/m19-testfixture'


def sha(path):
    with path.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--tcl', type=Path, required=True, help='Tcl 8.6 x64 development prefix (include/lib/bin).')
    args = parser.parse_args()
    if os.name != 'nt':
        parser.error('This entry point builds the actual Windows fixture.')
    tcl = args.tcl.resolve()
    for name in ('include/tcl.h', 'lib/tcl86t.lib', 'bin/tcl86t.dll', 'bin/tclsh86t.exe'):
        if not (tcl / name).is_file():
            parser.error('Missing Tcl development input: ' + str(tcl / name))
    vswhere = Path(os.environ.get('ProgramFiles(x86)', 'C:/Program Files (x86)')) / 'Microsoft Visual Studio/Installer/vswhere.exe'
    installation = subprocess.check_output([str(vswhere), '-latest', '-products', '*', '-requires',
        'Microsoft.VisualStudio.Component.VC.Tools.x86.x64', '-property', 'installationPath'], text=True).strip()
    assert installation, 'Visual Studio C++ build tools are required'
    development = Path(installation) / 'Common7/Tools/VsDevCmd.bat'
    BUILD.mkdir(parents=True, exist_ok=True)
    original = ROOT / 'vendor/sqlite/source/Makefile.msc'
    makefile = original.read_text()
    marker = '-DSQLITE_MAX_TRIGGER_DEPTH=100\n'
    assert makefile.count(marker) == 1
    makefile = makefile.replace(marker, '-DSQLITE_MAX_TRIGGER_DEPTH=1000\n')
    marker = '-DTCLSH_INIT_PROC=sqlite3TestInit'
    assert makefile.count(marker) == 1
    makefile = makefile.replace(marker, '-DTCLSH_INIT_PROC=m19TestInit')
    observer = ROOT / 'tools/m19/typed-observer.c'
    # NMake's two amalgamation branches both retain all upstream test sources.
    for suffix in ('$(TESTFIXTURE_SRC0)', '$(TESTFIXTURE_SRC1)'):
        marker = 'TESTFIXTURE_SRC = $(TESTSRC) tclsqlite-ex.c ' + suffix
        assert makefile.count(marker) == 1
        makefile = makefile.replace(marker, marker + ' "' + str(observer) + '" m19-init.c')
    (BUILD / 'Makefile.msc').write_text(makefile, encoding='utf-8', newline='\n')
    (BUILD / 'm19-init.c').write_text('''#include <tcl.h>
#ifndef TCL_THREADS
#error The threaded Tcl fixture requires active Tcl mutex macros.
#endif
extern const char *sqlite3TestInit(Tcl_Interp *);
extern int M19observer_Init(Tcl_Interp *);
const char *m19TestInit(Tcl_Interp *interp){
  const char *script = sqlite3TestInit(interp);
  if( M19observer_Init(interp)!=TCL_OK ) return "error {M19 observer initialization failed}";
  return script;
}
''', encoding='utf-8', newline='\n')
    script = BUILD / 'build.cmd'
    # tcl.h otherwise erases Tcl_MutexLock/Unlock even with tcl86t.dll.
    # test1.c's pointer-token table is shared by the original thread tests.
    options = '-DTCL_THREADS=1 -DSQLITE_ENABLE_FTS4 -DSQLITE_ENABLE_FTS5 -DSQLITE_ENABLE_RTREE -DSQLITE_ENABLE_MATH_FUNCTIONS -DSQLITE_ENABLE_PERCENTILE'
    script.write_text('@echo off\ncall "' + str(development) + '" -arch=x64 -host_arch=x64 >nul\n'
        'if errorlevel 1 exit /b %errorlevel%\n'
        'nmake /nologo /A /f Makefile.msc TOP="' + str(ROOT / 'vendor/sqlite/source') + '" '
        'TCLDIR="' + str(tcl) + '" TCLVERSION=86 TCLSUFFIX=t '
        'OPT_FEATURE_FLAGS="" OPTS="' + options + '" testfixture.exe sqlite3.exe sqldiff.exe\nexit /b %errorlevel%\n', encoding='utf-8', newline='\n')
    env = os.environ | {'TCL_LIBRARY': str(tcl / 'lib/tcl8.6'),
                         'PATH': str(tcl / 'bin') + os.pathsep + os.environ['PATH']}
    with (BUILD / 'build.log').open('w') as output:
        subprocess.run(['cmd.exe', '/d', '/c', str(script)], cwd=BUILD, env=env,
                       stdout=output, stderr=subprocess.STDOUT, check=True)
    shutil.copy2(tcl / 'bin/tcl86t.dll', BUILD / 'tcl86t.dll')
    if (tcl / 'bin/zlib1.dll').is_file():
        shutil.copy2(tcl / 'bin/zlib1.dll', BUILD / 'zlib1.dll')
    shutil.copytree(tcl / 'lib/tcl8.6', BUILD / 'tcl8.6', dirs_exist_ok=True)
    # Existing frozen harness manifests use these extensionless/observer names.
    # Both are actual copies of the PE containing the statically linked observer;
    # the runner detects its registered commands instead of loading a DLL twice.
    for name in ('testfixture', 'm19observer.dylib'):
        target = BUILD / name
        target.unlink(missing_ok=True)
        os.link(BUILD / 'testfixture.exe', target)
    for name in ('sqlite3', 'sqldiff'):
        target = BUILD / name
        target.unlink(missing_ok=True)
        os.link(BUILD / (name + '.exe'), target)
    profile = BUILD / 'profile.tcl'
    profile.write_text("sqlite3 profile :memory:\nputs [profile one {SELECT json_object('sourceId',sqlite_source_id(),'version',sqlite_version(),'options',(SELECT json_group_array(compile_options) FROM pragma_compile_options))}]\nputs [info patchlevel]\nputs [llength [info commands m19_sql_row]]\nputs $tcl_platform(threaded)\nprofile close\n", encoding='utf-8', newline='\n')
    lines = subprocess.check_output([str(BUILD / 'testfixture.exe'), str(profile)], cwd=BUILD, env=env, text=True).splitlines()
    data = json.loads(lines[0])
    assert data['sourceId'] == json.loads((ROOT / 'vendor/sqlite/upstream.json').read_text())['source_id']
    assert lines[2] == '1', 'Missing statically registered observer'
    assert lines[3] == '1', 'The native thread sources require a threaded Tcl runtime'
    data.update(tclVersion=lines[1], tclThreaded=True, binarySha256=sha(BUILD / 'testfixture.exe'),
        observerLinkage='static', observerSourceSha256=sha(observer),
        originalMakefileSha256=sha(original), generatedMakefileSha256=sha(BUILD / 'Makefile.msc'),
        wrapperSha256=sha(BUILD / 'm19-init.c'), flags=options,
        tclInputs={name: sha(tcl / name) for name in ('include/tcl.h', 'lib/tcl86t.lib', 'bin/tcl86t.dll')},
        scope='Native testfixture with original test-only helpers; observer uses this same SQLite engine.')
    record(ROOT, BUILD, data)
    (BUILD / 'metadata.json').write_text(json.dumps(data, indent=2) + '\n', encoding='utf-8', newline='\n')
    print(json.dumps(data, indent=2))


if __name__ == '__main__':
    main()
