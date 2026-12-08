using System.Diagnostics;
using System.Text.Json;
using NUnit.Framework;
using PumaDB.Platform;
using PumaDB.Storage;
using PumaDB.Values;
using PumaDB.Vm;

namespace PumaDB.Tests;

// Experimental attribution only: no Bloom branch is added to production.
[TestFixture,NonParallelizable]
public sealed class M16BloomExperiment
{
    [Test,Explicit("Serial performance experiment; not a correctness-suite timer")]
    public void MeasureResidentAndSpilledMissesIncludingBuildCost()
    {
        string output=Environment.GetEnvironmentVariable("PUMADB_M16_BLOOM_OUTPUT")??throw new InvalidOperationException("Set an output path");
        Assert.That(File.Exists(output),Is.False);var measurements=new List<object>();
        foreach(bool spill in new[]{false,true})foreach(int probes in new[]{40,300,10000})foreach(int missPercent in new[]{0,90})
        {
            const int count=1024,filterBytes=8192;const long budget=1048576;
            var keys=Enumerable.Range(0,count).Select(i=>new[]{SqlValue.FromInteger(i)}).ToArray();
            var payload=SqlValue.FromBlob(new byte[spill?2048:0]);var compare=new QueryKeyComparer([BuiltinCollation.Binary]);
            for(int repeat=0;repeat<4;repeat++)foreach(bool bloom in repeat%2==0?new[]{false,true}:new[]{true,false})
            {
                long allocated=GC.GetAllocatedBytesForCurrentThread(),start=Stopwatch.GetTimestamp();
                ulong[]? filter=bloom?new ulong[filterBytes/8]:null;
                // Reserve the same space in both cases; the filter's 8 KiB is
                // charged within, never added on top of, the 1 MiB budget.
                using var lookup=new EphemeralLookup([BuiltinCollation.Binary],budget-filterBytes,PlatformVfs.Default);
                foreach(var key in keys)
                {
                    lookup.Add(key,[payload]);
                    if(filter is not null){uint h=unchecked((uint)compare.GetHashCode(key));filter[(h>>6)%(uint)filter.Length]|=1UL<<(int)(h&63);}
                }
                double build=Stopwatch.GetElapsedTime(start).TotalMilliseconds;long probeStart=Stopwatch.GetTimestamp(),found=0,falsePositives=0,avoided=0,misses=0;
                var probe=new SqlValue[1];
                for(int i=0;i<probes;i++)
                {
                    bool miss=i%100<missPercent;if(miss)misses++;probe[0]=SqlValue.FromInteger(miss?count+i:i%count);
                    if(filter is not null)
                    {uint h=unchecked((uint)compare.GetHashCode(probe));if((filter[(h>>6)%(uint)filter.Length]&(1UL<<(int)(h&63)))==0){avoided++;continue;}}
                    bool hit=false;foreach(var row in lookup.Find(probe)){found++;hit=true;Assert.That(row.Length,Is.EqualTo(1));}
                    if(miss && !hit && filter is not null)falsePositives++;
                }
                double probeMs=Stopwatch.GetElapsedTime(probeStart).TotalMilliseconds,total=Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                Assert.That(found,Is.EqualTo(probes-misses));Assert.That(lookup.SpillBytes>0,Is.EqualTo(spill));
                if(repeat>0)measurements.Add(new{spill,probes,missPercent,repeat,bloom,buildMs=build,probeMs,totalMs=total,allocatedBytes=GC.GetAllocatedBytesForCurrentThread()-allocated,misses,avoided,falsePositives,filterBytes=bloom?filterBytes:0});
            }
        }
        File.WriteAllText(output,JsonSerializer.Serialize(new{kind="m16-bloom-prototype",method="Same exact EphemeralLookup; 1 MiB total budget; 1024 keys; one-hash 8 KiB filter; one warmup then three reversed pairs. Build, probing and false positives explicit. Internal managed prototype, not native/API acceptance.",measurements},new JsonSerializerOptions{WriteIndented=true})+"\n");
    }
}
