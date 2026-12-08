#!/usr/bin/env python3
"""Generate exact Unicode 6.1 tables from the pinned FTS sources, not the host UCD."""
import ast,re,argparse
from pathlib import Path
root=Path(__file__).resolve().parents[2]
a=(root/'vendor/sqlite/source/ext/fts3/fts3_unicode2.c').read_text()
b=(root/'vendor/sqlite/source/ext/fts5/fts5_unicode2.c').read_text()
def data(s,name):
    return re.search(r'\b'+name+r'\s*\[[^\]]*\]\s*=\s*\{(.*?)\};',s,re.S)[1]
def numbers(s):return [int(x,0) for x in re.findall(r'0x[0-9A-Fa-f]+|\d+',s)]
arrays=[('uint','Alnum',numbers(data(a,'aEntry'))),('ushort','Diacritics',numbers(data(a,'aDia'))),
        ('byte','DiacriticChars',[ord(ast.literal_eval(x.strip().split('|')[0]))+(128 if 'HIBIT' in x else 0) for x in data(a,'aChar').split(',') if x.strip()]),
        ('ushort','FoldRules',numbers(data(a[a.index('int sqlite3FtsUnicodeFold'):],'aEntry'))),('ushort','FoldOffsets',numbers(data(a,'aiOff'))),
        *[('ushort',name,numbers(data(b,'aFts5Unicode'+name))) for name in ['Block','Map','Data']]]
text=['// Generated from the pinned SQLite FTS Unicode tables; do not edit.', '// May you do good and not evil. May you find forgiveness for yourself and', '// forgive others. May you share freely, never taking more than you give.', 'namespace PumaDB.Extensions;', 'internal static partial class FtsUnicode','{']
for kind,name,values in arrays:
    text.append(f'    private static readonly {kind}[] {name} = [')
    for i in range(0,len(values),16):text.append('        '+','.join(map(str,values[i:i+16]))+',')
    text.append('    ];')
text.append('}')
output='\n'.join(text)+'\n';path=root/'src/PumaDB/Extensions/FtsUnicode.Generated.cs'
parser=argparse.ArgumentParser();parser.add_argument('--check',action='store_true');args=parser.parse_args()
if args.check:assert path.read_text()==output
else:path.write_text(output)
print('FTS Unicode tables:',sum(len(v) for _,_,v in arrays),'entries')
