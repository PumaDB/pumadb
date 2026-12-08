#!/usr/bin/env python3
"""Expand fuzzcheck's actual DB/SQL matrix; preserve raw (not decoded TEXT) identity."""
import gzip
import hashlib
import json
from pathlib import Path
import sqlite3

ROOT = Path(__file__).resolve().parents[2]
SUITE = ROOT / 'tests/PumaDB.SqliteParityTests'


def is_combined(data):
    if len(data) > 4 and data.startswith(b'\n--\n'): return True
    digits = bytearray()
    for byte in data.lstrip(b' \t\n\r\v\f'):
        if byte in b'0123456789abcdefABCDEF': digits.append(byte)
        if len(digits) == 8: break
    return digits == b'53514c69'


def decode(data):
    """fuzzcheck.c decodeDatabase: hexadecimal offsets, 4096-byte rounded images."""
    if len(data) < 4: return None
    image = bytearray(4096)
    i = k = maximum = high = 0
    while i < len(data):
        c = data[i]
        if c in b'0123456789abcdefABCDEF':
            k = (k + 1) & 0xffffffff
            if k & 1: high = int(chr(c), 16) * 16
            else:
                j = (k // 2 - 1) & 0xffffffff
                if j >= 10_000_000: return None
                if j >= len(image): image.extend(bytes(min(10_000_000, max(len(image)*2, (j+4096)&~4095))-len(image)))
                maximum = max(maximum, min(10_000_000, (j+4095)&~4095))
                image[j] = high + int(chr(c), 16)
        elif c == 91 and i < len(data)-3:
            end = data.find(b']', i+1)
            if end >= 0 and all(x in b'0123456789abcdefABCDEF' for x in data[i+1:end]):
                k = (2 * int(data[i+1:end] or b'0', 16)) & 0xffffffff
                i = end
        elif c == 10 and i < len(data)-4 and data[i:i+4] == b'\n--\n':
            i += 4; break
        i += 1
    return bytes(image[:maximum]), data[i:], i


def sha(data): return hashlib.sha256(data).hexdigest()


def inventory():
    files = []
    for number in range(1, 9):
        path = f'test/fuzzdata{number}.db'
        source = ROOT / 'vendor/sqlite/source' / path
        connection = sqlite3.connect(source.as_uri() + '?mode=ro', uri=True); connection.text_factory = bytes
        sqls = connection.execute('SELECT sqlid,CAST(sqltext AS BLOB) FROM xsql ORDER BY sqlid').fetchall()
        databases = connection.execute('SELECT dbid,dbcontent FROM db ORDER BY dbid').fetchall()
        try: config = {k.decode(): v for k, v in connection.execute('SELECT name,value FROM config')}
        except sqlite3.Error: config = {}
        cases = []
        for sqlid, sql in sqls:
            if is_combined(sql):
                decoded = decode(sql)
                cases.append(dict(id=f'sql-{sqlid}/combined', sqlid=sqlid, dbid=None, driver='combined', payloadSha256=sha(sql),
                                  decodedSha256=sha(decoded[0]) if decoded else None, sqlSha256=sha(decoded[1]) if decoded else None,
                                  sqlOffset=decoded[2] if decoded else -1,
                                  flags=int.from_bytes(decoded[0][72:76], "big") if decoded else 0,
                                  optimizations=int.from_bytes(decoded[0][76:80], "big") if decoded else 0))
            else:
                for dbid, image in databases or [(1, b'')]:
                    cases.append(dict(id=f'sql-{sqlid}/db-{dbid}', sqlid=sqlid, dbid=dbid if databases else None,
                                      driver='oss-fuzz' if config.get('oss-fuzz') else 'runSql', payloadSha256=sha(sql), databaseSha256=sha(image)))
        files.append(dict(path=path, sha256=sha(source.read_bytes()), disposition='execute', config=config,
                          sqlRows=len(sqls), databaseRows=len(databases), cases=cases))
        connection.close()
    return dict(schemaVersion=1, root='vendor/sqlite/source', driver='test/fuzzcheck.c',
                driverSha256=sha((ROOT/'vendor/sqlite/source/test/fuzzcheck.c').read_bytes()), files=files)


if __name__ == '__main__':
    result = inventory()
    target = SUITE / 'UpstreamM19/fuzz-corpus.json.gz'
    target.write_bytes(gzip.compress((json.dumps(result, separators=(',', ':'))+'\n').encode(), mtime=0))
    print(json.dumps({f['path']: len(f['cases']) for f in result['files']}))
