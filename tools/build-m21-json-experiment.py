#!/usr/bin/env python3
"""Build nonshipping JSON capacity/cache experiments from a frozen candidate."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import subprocess

ROOT = Path(__file__).resolve().parents[1]
def sha(p): return hashlib.sha256(p.read_bytes()).hexdigest()


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('--variant', choices=['capacity', 'cache'], required=True)
    a = p.parse_args()
    baseline = ROOT/'artifacts/performance/m21-json-j1'
    folder = ROOT/'artifacts/performance'/('m21-json-'+a.variant)
    source = folder.with_name(folder.name+'-source')
    assert not folder.exists() and not source.exists()
    shutil.copytree(ROOT/'artifacts/performance/m21-json-j1-source',source)
    engine = source/'src/PumaDB'
    if a.variant == 'capacity':
        f=engine/'Json/JsonBinary.cs'; text=f.read_text()
        old='output=new(Math.Min(value.Length+16,4096));'
        assert old in text
        f.write_text(text.replace(old,'output=new(Math.Min(value.Length+16,65536));'))
    else:
        f=engine/'Json/JsonFunctions.cs'; text=f.read_text()
        old='if(cache.Count==4)cache.RemoveAt(0);'
        assert old in text
        text=text.replace(old,'''var owned=input.OwnedCopy();
        long added=JsonCacheExperiment.Charge(owned,parsed);
        if(added+56+40L*JsonCacheExperiment.Entries>JsonCacheExperiment.Bytes)return parsed;
        while(cache.Count>0 && (cache.Count>=JsonCacheExperiment.Entries ||
            JsonCacheExperiment.Charge(cache)+added>JsonCacheExperiment.Bytes))cache.RemoveAt(0);''')
        text=text.replace('new List<(SqlValue,JsonBinary)>(4)','new List<(SqlValue,JsonBinary)>(JsonCacheExperiment.Entries)')
        text=text.replace('cache.Add((input.OwnedCopy(),parsed))','cache.Add((owned,parsed))')
        f.write_text(text)
        (engine/'Json/JsonCacheExperiment.cs').write_text('''using System.Runtime.InteropServices;
using PumaDB.Values;
namespace PumaDB.Json;
// Nonshipping prototype: one existing scope list, with independent entry/byte caps.
internal static class JsonCacheExperiment
{
    internal static readonly int Entries=int.Parse(Environment.GetEnvironmentVariable("PUMADB_JSON_CACHE_ENTRIES")??"4");
    internal static readonly long Bytes=long.Parse(Environment.GetEnvironmentVariable("PUMADB_JSON_CACHE_MIB")??"2")<<20;
    private static long Buffer(ReadOnlyMemory<byte> memory)=>24+((MemoryMarshal.TryGetArray(memory,out var segment)?segment.Array!.LongLength:memory.Length)+7)/8*8;
    internal static long Charge(SqlValue input,JsonBinary parsed)=>32+Buffer(input.ByteMemory)+Buffer(parsed.Data);
    internal static long Charge(List<(SqlValue,JsonBinary)> cache)
    {long bytes=56+40L*cache.Capacity;foreach(var entry in cache)bytes+=Charge(entry.Item1,entry.Item2);return bytes;}
}
''')
    with (source/'build.log').open('x') as log:
        subprocess.run(['dotnet','build',str(engine/'PumaDB.csproj'),'-c','Release','--nologo',
                        '--disable-build-servers','-m:1'],cwd=ROOT,stdout=log,stderr=subprocess.STDOUT,check=True)
    shutil.copytree(baseline,folder)
    for f in folder.glob('*/PumaDB.dll'):
        for name in ['PumaDB.dll','PumaDB.pdb']:
            shutil.copy2(engine/'bin/Release/net10.0'/name,f.parent/name)
    proof=json.loads((folder/'provenance.json').read_text())
    proof.update(kind='m21-nonshipping-json-experiment',variant=a.variant,
        sourceFiles={str(f.relative_to(ROOT)):sha(f) for f in engine.rglob('*') if f.is_file() and not {'bin','obj'}.intersection(f.parts)},
        engineSha256=sha(folder/'PumaDB.SqlBench/PumaDB.dll'),builderSha256=sha(Path(__file__)))
    proof['archiveFiles']={str(f.relative_to(folder)):sha(f) for f in folder.rglob('*') if f.is_file() and f.name!='provenance.json'}
    (folder/'provenance.json').write_text(json.dumps(proof,indent=2)+'\n')
    print(a.variant,proof['engineSha256'])

if __name__=='__main__': main()
