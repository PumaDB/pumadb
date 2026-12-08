using System.Text.Json;
using PumaDB.SqliteParity;

namespace PumaDB.SqliteParityTests;

// Reviewed differences in API presentation, never alternate SQL execution.
internal static class PortAdaptations
{
    private sealed record GoldenRebase(string Case,int Step,string Reason,Original Original,Original Current);
    private static readonly GoldenRebase[] Goldens=Read<GoldenRebase>("GoldenRebases.json");
    private sealed record RowOrder(string Case,int Step,string Reason);
    private sealed record Labels(string Case,int Step,string Reason,string[][] Native,string[][] PumaDB);
    private static readonly Labels[] ColumnLabels=Read<Labels>("ColumnNameExpectations.json");
    private sealed record InternalResult(string Case,int Step,string[][] Columns);
    private static T[] Read<T>(string file)=>JsonSerializer.Deserialize<T[]>(File.ReadAllText(
        Path.Combine(TestContext.CurrentContext.TestDirectory,file)))!;
    private static readonly RowOrder[] Orders=Read<RowOrder>("RowOrderExpectations.json");
    private static readonly InternalResult[] InternalResults=Read<InternalResult>("InternalResultExpectations.json");

    internal static PortCase Prepare(PortCase port)
    {
        foreach(var rebase in Goldens.Where(g=>g.Case==port.Scenario.Id))
        {
            var expected=port.Expected.ToArray();
            int index=Array.FindIndex(expected,e=>e.Step==rebase.Step);
            if(index<0 || JsonSerializer.Serialize(expected[index])!=JsonSerializer.Serialize(rebase.Original))
                throw new InvalidDataException("Golden rebase no longer matches its source: "+rebase.Case);
            expected[index]=rebase.Current;port=port with {Expected=expected};
        }
        var changes=Orders.Where(o=>o.Case==port.Scenario.Id).ToArray();
        if(changes.Length==0)return port;
        var steps=port.Scenario.Steps.ToArray();
        foreach(var change in changes)steps[change.Step]=steps[change.Step] with {Order="multiset"};
        return port with {Scenario=port.Scenario with {Steps=steps}};
    }

    internal static RunResult NativePresentation(PortCase port,RunResult result)
    {
        var changes=InternalResults.Where(o=>o.Case==port.Scenario.Id).ToArray();
        var labels=ColumnLabels.Where(o=>o.Case==port.Scenario.Id).ToArray();
        if(changes.Length==0 && labels.Length==0)return result;
        var observations=result.Observations.ToArray();
        foreach(var change in changes)
        {
            var observation=observations[change.Step];
            Assert.That(observation.Results.Select(r=>r.Columns),Is.EqualTo(change.Columns),"Native internal ALTER validation metadata");
            Assert.That(observation.Results.All(r=>r.Rows.Length==0),Is.True,"An internal validation result must not contain data");
            observations[change.Step]=observation with {Results=[]};
        }
        foreach(var label in labels)
        {
            var observation=observations[label.Step];
            Assert.That(observation.Results.Select(r=>r.Columns),Is.EqualTo(label.Native),"Reviewed unaliased native column labels");
            observations[label.Step]=observation with {Results=observation.Results.Select((r,i)=>r with {Columns=label.PumaDB[i]}).ToArray()};
        }
        return result with {Observations=observations};
    }
}
