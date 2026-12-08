using System.Text;
using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using PumaDB.Values;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("M19Reconciliation")]
internal sealed class M19JniFtsTests
{
    private static IEnumerable<TestCaseData> Cases()
    {
        using var doc=JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,"tests/PumaDB.SqliteParityTests/UpstreamM19/jni-fts.json")));
        foreach(var schedule in doc.RootElement.GetProperty("schedules").EnumerateArray())
            foreach(var mode in new[]{Durability.Normal,Durability.Full})
                yield return new TestCaseData(schedule.Clone(),mode).SetName($"M19JniFts[{schedule.GetProperty("method").GetString()},{mode}]");
    }

    [TestCaseSource(nameof(Cases))]
    public void EveryOriginalAuxiliaryQueryRetainsItsGolden(JsonElement schedule, Durability mode)
    {
        string folder=M19HostDatabase.DirectoryFor("jni-fts-api");
        try
        {
            using var db=Database.Open(Path.Combine(folder,"source.db"),new(){Storage=new(){Durability=mode}});
            Register(db);
            foreach(var item in schedule.GetProperty("cases").EnumerateArray())
            {
                string sql=item.GetProperty("sql").GetString()!;
                if(item.GetProperty("error").GetBoolean())
                {
                    var error=Assert.Throws<EngineException>(()=>db.Query(sql),sql);
                    Assert.That(error!.Message,Does.Contain("column index out of range"));
                }
                else if(item.GetProperty("expected").ValueKind==JsonValueKind.Null) db.Execute(sql);
                else
                {
                    var rows=db.Query(sql);
                    string actual="["+string.Join(", ",rows.SelectMany(row=>row).Select(value=>
                        value.Type==StorageClass.Null?"null":value.Cast(Affinity.Text).GetText()))+"]";
                    Assert.That(actual,Is.EqualTo(item.GetProperty("expected").GetString()),sql);
                }
            }
        }
        finally{Directory.Delete(folder,true);}
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void OriginalAuxiliaryUserDataAndDestructorHaveOwnedLifetimes(Durability mode)
    {
        string folder=M19HostDatabase.DirectoryFor("jni-fts-lifetime");
        try
        {
            int calls=0,destroyed=0;
            using(var db=Database.Open(Path.Combine(folder,"source.db"),new(){Storage=new(){Durability=mode}}))
            {
                db.Execute("CREATE VIRTUAL TABLE ft USING fts5(a,b);INSERT INTO ft(rowid,a,b) VALUES(1,'X Y','Y Z'),(2,'A Z','Y Y')");
                db.RegisterFtsFunction("myaux",(context,args)=>
                {
                    Assert.That(context.ColumnCount,Is.EqualTo(2));
                    Assert.That(args.Length,Is.EqualTo(2));
                    Assert.That(context.UserData,Is.EqualTo("This is pUserData"));
                    for(int i=0;i<2;i++)
                    {
                        Assert.That(context.ColumnValue(i).GetText(),Is.EqualTo(args[i].GetText()));
                        Assert.That(args[i].Bytes.Length,Is.EqualTo(3));
                        Assert.That(context.ColumnSize(i),Is.EqualTo(2));
                        Assert.That(context.ColumnTotalSize(i),Is.EqualTo(4));
                    }
                    calls++;return SqlValue.Null;
                },"This is pUserData",_=>destroyed++);
                db.Query("select myaux(ft,a,b) from ft");
                Assert.That(calls,Is.EqualTo(2));Assert.That(destroyed,Is.Zero);
            }
            Assert.That(destroyed,Is.EqualTo(1));
        }
        finally{Directory.Delete(folder,true);}
    }

    private static void Register(Database db)
    {
        db.RegisterFtsFunction("fts5_rowid",(c,_)=>SqlValue.FromInteger(c.RowId));
        db.RegisterFtsFunction("fts5_columncount",(c,_)=>SqlValue.FromInteger(c.ColumnCount));
        db.RegisterFtsFunction("fts5_rowcount",(c,_)=>SqlValue.FromInteger(c.RowCount));
        foreach(string name in new[]{"fts5_columnsize","fts5_columntext","fts5_columntotalsize"})
            db.RegisterFtsFunction(name,(c,args)=>
            {
                int column=(int)args[0].ToInteger();
                try
                {
                    return name switch
                    {
                        "fts5_columnsize"=>SqlValue.FromInteger(c.ColumnSize(column)),
                        "fts5_columntotalsize"=>SqlValue.FromInteger(c.ColumnTotalSize(column)),
                        _=>c.ColumnValue(column).Cast(Affinity.Text)
                    };
                }
                catch(Exception error) when(error is ArgumentOutOfRangeException or IndexOutOfRangeException)
                { throw new EngineException(ResultCode.Error,"column index out of range",error); }
            });
        foreach(string name in new[]{"fts5_aux1","fts5_aux2"})
            db.RegisterFtsFunction(name,(c,args)=>
            {
                string? previous=c.GetAuxData<string>(args.Length==1);
                if(args.Length==1)
                {
                    string value=args[0].Cast(Affinity.Text).GetText();
                    if(value.Length>0)c.SetAuxData(value);
                }
                return previous is null?SqlValue.Null:SqlValue.FromText(previous);
            });
        db.RegisterFtsFunction("fts5_inst",(c,_)=>SqlValue.FromText(string.Join(" ",c.Instances.Select(i=>$"{{{i.Phrase} {i.Column} {i.TokenOffset}}}"))));
        db.RegisterFtsFunction("fts5_pinst",(c,_)=>SqlValue.FromText(string.Join(" ",c.Instances.OrderBy(i=>i.Phrase).ThenBy(i=>i.Column).ThenBy(i=>i.TokenOffset).Select(i=>$"{{{i.Phrase} {i.Column} {i.TokenOffset}}}"))));
        db.RegisterFtsFunction("fts5_pcolinst",(c,_)=>SqlValue.FromText(string.Join(" ",Enumerable.Range(0,c.PhraseCount).SelectMany(p=>c.PhraseColumns(p).Select(column=>$"{{{p} {column}}}")))));
        db.RegisterFtsFunction("fts5_phrasesize",(c,args)=>SqlValue.FromInteger(c.PhraseSize((int)args[0].ToInteger())));
        db.RegisterFtsFunction("fts5_phrasehits",(c,args)=>SqlValue.FromInteger(c.QueryPhrase((int)args[0].ToInteger()).Sum(row=>row.Instances.Count)));
        db.RegisterFtsFunction("fts5_tokenize",(c,args)=>
        {
            List<string> tokens=[];
            c.Tokenize(args[0].Cast(Affinity.Text).Bytes,(token,_,_,_)=>tokens.Add(Encoding.UTF8.GetString(token)));
            return SqlValue.FromText(string.Join("+",tokens));
        });
    }
}
