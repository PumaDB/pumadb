#!/usr/bin/env python3
"""Build the isolated test6.c empty-write-list repair without changing SQLite."""
import json
import shlex
import subprocess
from pathlib import Path
from admission import ROOT, sha
import hashlib
import os
import shutil
from native_crash_child import admit_instance

BUILD=ROOT/'artifacts/native/m19-testfixture'
OUTPUT=ROOT/'artifacts/native/m19-crash-helper'
SOURCE=ROOT/'vendor/sqlite/source/src/test6.c'
OLD='}else if( iDc&(SQLITE_IOCAP_SEQUENTIAL|SQLITE_IOCAP_SAFE_APPEND) ){'
NEW='}else if( g.pWriteList && (iDc&(SQLITE_IOCAP_SEQUENTIAL|SQLITE_IOCAP_SAFE_APPEND)) ){'


def modified_source(original, windows):
    assert original.count(OLD)==1
    source=original.replace(OLD,NEW)
    if windows:
        # test6.c documents this exclusion but its current writeDbFile body
        # does not implement it. Torn sectors can overlap Win32's mandatory
        # read-lock range, aborting the simulator before its intended cut.
        # Only MAIN_DB's 512 reserved bytes are omitted; WAL bytes are data.
        before='''  int iSkip = 0;
  if( (iAmt-iSkip)>0 ){'''
        after='''  int iSkip = 0;
  if( (p->flags & SQLITE_OPEN_MAIN_DB)!=0
   && iOff<PENDING_BYTE+512 && iOff+iAmt>PENDING_BYTE
  ){
    if( iOff<PENDING_BYTE ){
      rc = sqlite3OsWrite(p->pRealFile, z, (int)(PENDING_BYTE-iOff), iOff);
      if( rc!=SQLITE_OK ) return rc;
    }
    iSkip = (int)(PENDING_BYTE+512-iOff);
  }
  if( (iAmt-iSkip)>0 ){'''
        assert source.count(before)==1
        source=source.replace(before,after)
    return source


def evidence(events, harness):
    proofs=[json.loads(e['detail']) for e in events if e['kind']=='storage-device-helper']
    assert len(proofs)==1, 'Missing or repeated native crash-helper identity'
    binary=harness/'testfixture-empty-crash-list'
    receipt=json.loads((harness/'empty-crash-list-receipt.json').read_text())
    assert Path(proofs[0]['path']).resolve()==binary.resolve()
    assert hashlib.md5(binary.read_bytes()).hexdigest()==proofs[0]['md5']
    assert sha(binary)==receipt['binarySha256'] and sha(SOURCE)==receipt['sourceSha256']
    assert receipt['old']==OLD and receipt['new']==NEW
    assert hashlib.sha256(modified_source(SOURCE.read_text(),receipt.get('windowsReservedLockRepair',False)).encode()).hexdigest()==receipt['modifiedSourceSha256']
    assert sha(harness/'testfixture')==receipt['originalBinarySha256']


def host_evidence(events, harness):
    proofs = []
    processes = 0
    instances = set()
    for event in events:
        if event['kind'] == 'storage-native-host-helper':
            proofs.append(json.loads(event['detail']))
        elif event['kind'] == 'storage-native-host-process':
            child = json.loads(event['detail'])
            admit_instance(instances, child['pid'], child['creationTime100ns'])
            assert child['pid'] > 0 and child['exitCode'] in (0, 4294967295)
            assert child['normalizedExitCode'] == (0 if child['exitCode'] == 0 else 255)
            processes += 1
    assert len(proofs) == 1 and processes > 0, 'Missing actual Windows crash helper/child evidence'
    binary = harness/'testfixture-empty-crash-list'
    receipt = json.loads((harness/'empty-crash-list-receipt.json').read_text())
    assert receipt['windowsReservedLockRepair'] is True
    assert Path(proofs[0]['path']).resolve() == binary.resolve()
    assert hashlib.md5(binary.read_bytes()).hexdigest() == proofs[0]['md5']
    assert sha(binary) == sha(binary.with_suffix('.exe')) == receipt['binarySha256']
    assert sha(harness/'testfixture') == receipt['originalBinarySha256']
    assert sha(SOURCE) == receipt['sourceSha256']
    assert hashlib.sha256(modified_source(SOURCE.read_text(), True).encode()).hexdigest() == receipt['modifiedSourceSha256']


def main():
    OUTPUT.mkdir(parents=True,exist_ok=True)
    original=SOURCE.read_text()
    if os.name == 'nt':
        # NMake keeps generated headers and test objects beside its makefile.
        # Work in a separate copy, retaining the original fixture byte-for-byte.
        shutil.copytree(BUILD, OUTPUT, dirs_exist_ok=True)
    modified=OUTPUT/'test6.c';modified.write_text(modified_source(original,os.name=='nt'), encoding='utf-8', newline='\n')
    if os.name == 'nt':
        makefile = (OUTPUT/'Makefile.msc').read_text()
        marker = r'$(TOP)\src\test6.c'
        assert makefile.count(marker) == 1
        (OUTPUT/'Makefile.msc').write_text(makefile.replace(marker, '"'+str(modified)+'"'), encoding='utf-8', newline='\n')
        script = OUTPUT/'build.cmd'
        script.write_text(script.read_text()
            .replace(' sqlite3.exe sqldiff.exe', ''), encoding='utf-8', newline='\n')
        command = ['cmd.exe', '/d', '/c', str(script)]
    else:
        command=subprocess.check_output(['make','-n','-W',str(SOURCE),'testfixture'],cwd=BUILD,text=True)
        assert command.count(str(SOURCE))==1 and command.count('-o testfixture ')==1
        command=command.replace(str(SOURCE),shlex.quote(str(modified)))
        command=command.replace('-o testfixture ','-o '+shlex.quote(str(OUTPUT/'testfixture'))+' ')
        script=OUTPUT/'build.sh';script.write_text('set -eu\n'+command, encoding='utf-8', newline='\n')
        command = ['/bin/sh', str(script)]
    with (OUTPUT/'build.log').open('w') as log:
        subprocess.run(command,cwd=OUTPUT if os.name == 'nt' else BUILD,stdout=log,stderr=subprocess.STDOUT,check=True)
    if os.name == 'nt':
        (OUTPUT/'testfixture').unlink(missing_ok=True)
        os.link(OUTPUT/'testfixture.exe', OUTPUT/'testfixture')
    receipt=dict(source='vendor/sqlite/source/src/test6.c',sourceSha256=sha(SOURCE),
        modifiedSourceSha256=sha(modified),binarySha256=sha(OUTPUT/'testfixture'),
        originalBinarySha256=sha(BUILD/'testfixture'),engineAmalgamationSha256=sha(BUILD/'sqlite3.c'),
        buildScriptSha256=sha(script),old=OLD,new=NEW,
        windowsReservedLockRepair=os.name=='nt',
        scope='Retained crash3 native children on POSIX; all retained native crash children on Windows. Original native source controls and the SQLite engine are unchanged. Empty pending-write lists still execute exit(-1). Windows torn sectors omit only MAIN_DB reserved lock bytes, as writeDbFile documents, without suppressing other I/O errors or changing WAL data.')
    (OUTPUT/'receipt.json').write_text(json.dumps(receipt,indent=2)+'\n', encoding='utf-8', newline='\n')
    print(json.dumps(receipt))


if __name__=='__main__': main()
