using System.Text.Json;
using System.Text.RegularExpressions;

namespace PumaDB.SqliteParityTests;

// malloc3 is a program that replays transactions and repeats preceding TEST
// instructions after a failure. Allocation counts differ, but no instruction,
// integrity check, conditional hook or duplicate assertion may disappear.
internal static class M19MallocProgramEvidence
{
    private static readonly int[] SqlPcs = [1,4,5,6,8,10,11,12,15,17,19,23,24,26,28,30,34,35,37,39,41,43,
        45,46,48,50,54,55,56,58,59,61,62,63,65,67,68,69,70,71,73,76,78,80];
    private static readonly Dictionary<int, (int Id, string[] Suffixes)> Tests = new()
    {
        [0]=(1,[""]),[2]=(2,[".1"]),[3]=(3,[".2"]),[7]=(4,[""]),[9]=(4,[""]),[13]=(5,[""]),
        [16]=(6,[".1",".2"]),[18]=(7,["",""]),[20]=(9,["",""]),[22]=(10,[""]),[25]=(11,[""]),
        [27]=(12,[""]),[29]=(13,[""]),[31]=(14,[".1",".2"]),[33]=(15,[]),[36]=(16,[""]),[38]=(17,[""]),
        [40]=(18,[""]),[42]=(19,[""]),[44]=(21,[""]),[47]=(22,[""]),[49]=(23,[""]),[51]=(24,[""]),
        [53]=(25,[""]),[57]=(26,[""]),[60]=(27,[""]),[64]=(28,[""]),[66]=(29,[""]),[72]=(30,[""]),
        [74]=(31,[""]),[75]=(32,[""]),[77]=(33,[""]),[79]=(34,[""])
    };
    private static Match Integrity(string name) => Regex.Match(name, @"^malloc3-\(integrity (\d+)\)\.pc=(\d+)\.iFail=(\d+)-sql$");

    internal static (string[] Blocks, int Positions) Program(IEnumerable<string> names)
    {
        List<string> pending=[], blocks=[];
        HashSet<int> single=[];
        int group=-1, lastId=0, lastPosition=0, positions=0;
        foreach (string name in names)
        {
            var match=Integrity(name);
            if (!match.Success) { pending.Add(name); continue; }
            int id=int.Parse(match.Groups[1].Value), pc=int.Parse(match.Groups[2].Value), position=int.Parse(match.Groups[3].Value), first;
            if (id!=lastId || position==1)
            {
                group++;
                Assert.That(group, Is.LessThan(88)); Assert.That(id, Is.EqualTo(group%44+1)); Assert.That(position, Is.EqualTo(1));
                if (id==1) { first=0; single.Clear(); } else first=SqlPcs[id-2]+1;
                blocks.Add($"malloc3-sql-{1-group/44}-{id}");
            }
            else
            {
                Assert.That(position, Is.EqualTo(lastPosition+1));
                first=pc-1; while (Tests.ContainsKey(first)) first--; first++;
            }
            Assert.That(pc, Is.EqualTo(SqlPcs[id-1]));
            List<string> expected=[];
            for (int testpc=first;testpc<pc;testpc++)
            {
                if (!Tests.TryGetValue(testpc,out var test)) continue;
                if (test.Id is 32 or 34 && !single.Add(test.Id)) continue;
                expected.AddRange(test.Suffixes.Select(s=>$"malloc3-(test {test.Id}).pc={testpc}.iFail={position}-test{s}"));
            }
            string hook=$"malloc3-rollback_hook_count.pc={pc}.iFail={position}-sql";
            Assert.That(pending.SequenceEqual(expected) || pending.SequenceEqual(expected.Append(hook)), Is.True,
                $"Missing original TEST/hook at SQL {id}, position {position}");
            pending.Clear(); lastId=id; lastPosition=position; positions++;
        }
        Assert.That(group, Is.EqualTo(87)); Assert.That(pending, Is.Empty);
        return (blocks.ToArray(),positions);
    }

    internal static void Check(JsonElement[] rows)
    {
        var original=Program(rows.Where(r=>r.GetProperty("kind").GetString()=="assertion-end")
            .Select(r=>r.GetProperty("id").GetString()!).Where(n=>!n.StartsWith("malloc3-sql-",StringComparison.Ordinal)));
        string? active=null; int position=0,count=0,cleanups=0; bool proof=false,integrity=false;
        int[]? state=null; List<string> seen=[];
        foreach (var row in rows)
        {
            string kind=row.GetProperty("kind").GetString()!, id=row.GetProperty("id").GetString()!;
            switch (kind)
            {
                case "fts-fault-block-start":
                    Assert.That(active,Is.Null); active=id;seen.Add(id);position=0;proof=true;break;
                case "fts-fault-start":
                    Assert.That(active,Is.Not.Null);Assert.That(proof,Is.True);position++;
                    Assert.That(row.GetProperty("detail").GetString(),Is.EqualTo($"memory 0 {position}"));
                    proof=false;integrity=false;state=null;break;
                case "storage-malloc3-position":
                    Assert.That(id,Is.EqualTo(active));Assert.That(state,Is.Null);
                    state=row.GetProperty("detail").GetString()!.Split(' ').Select(int.Parse).ToArray();
                    Assert.That(state,Has.Length.EqualTo(7));
                    Assert.That(state[0],Is.EqualTo(SqlPcs[int.Parse(active!.Split('-').Last())-1]));
                    Assert.That(state[1],Is.EqualTo(position));Assert.That(state[2],Is.AnyOf(0,1));Assert.That(state[3],Is.AnyOf(0,1));
                    Assert.That(state[4],Is.AnyOf(0,1));Assert.That(state[4]!=0,Is.EqualTo(state[5]!=0));
                    if (state[4]!=0 && state[3]!=0 && state[2]==0) Assert.That(state[6],Is.EqualTo(1));
                    break;
                case "assertion-end":
                    Assert.That(row.GetProperty("status").GetString(),Is.EqualTo("passed"));
                    var match=Integrity(id);
                    if (match.Success)
                    {
                        Assert.That(state,Is.Not.Null);Assert.That(integrity,Is.False);
                        Assert.That(int.Parse(match.Groups[2].Value),Is.EqualTo(state![0]));
                        Assert.That(int.Parse(match.Groups[3].Value),Is.EqualTo(position));integrity=true;
                    }
                    break;
                case "storage-malloc3-recovered":
                    Assert.That(id,Is.EqualTo(active));Assert.That(proof,Is.False);Assert.That(integrity,Is.True);Assert.That(state,Is.Not.Null);
                    var recovered=row.GetProperty("detail").GetString()!.Split(' ').Select(int.Parse).ToArray();
                    Assert.That(recovered,Is.EqualTo(new[]{position,state![4]!=0?state[2]:state[3]}));count++;proof=true;break;
                case "fts-fault-block-end":
                    Assert.That(id,Is.EqualTo(active));Assert.That(proof,Is.True);Assert.That(state![4],Is.Zero);active=null;break;
                case "storage-malloc3-cleanup":
                    // Tcl may serialize its numeric zero as a JSON number.
                    // Require the same zero open-owner count on every host.
                    Assert.That(active,Is.Null);Assert.That(M19JsonText.Get(row.GetProperty("detail")),Is.EqualTo("0"));cleanups++;break;
            }
        }
        Assert.That(active,Is.Null);Assert.That(seen,Is.EqualTo(original.Blocks));
        Assert.That(count,Is.EqualTo(original.Positions));Assert.That(cleanups,Is.EqualTo(1));
    }
}
