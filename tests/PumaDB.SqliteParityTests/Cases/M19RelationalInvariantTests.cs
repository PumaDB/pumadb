extern alias Native;

using System.Text.Json;
using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using PumaDB.Values;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("M19")]
internal sealed class M19RelationalInvariantTests
{
    private static IEnumerable<TestCaseData> JoinCases() => Cases("test/where6.test");
    private static IEnumerable<TestCaseData> ChangesCases() => Cases("test/changes.test");

    private static IEnumerable<TestCaseData> Cases(string path)
    {
        using var ledger=JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        var file=ledger.RootElement.GetProperty("files").EnumerateArray().Single(f=>f.GetProperty("path").GetString()==path);
        foreach(var item in file.GetProperty("cases").EnumerateArray())
        foreach(var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(item.GetProperty("id").GetString()!,Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(JoinCases)), Category("SqliteFast")]
    public void OriginalLeftJoinTermsPreserveRowsAndCommutedPlans(string id,Durability durability)
    {
        using var pair=new Pair(durability);
        if(id=="where6-3.1")
        {
            pair.Execute("CREATE TABLE t4(x UNIQUE);INSERT INTO t4 VALUES('abc');INSERT INTO t4 VALUES('def');INSERT INTO t4 VALUES('ghi');"+
                "CREATE TABLE t5(a,b,c,PRIMARY KEY(a,b));INSERT INTO t5 VALUES('abc','def',123);INSERT INTO t5 VALUES('def','ghi',456);");
            const string sql="SELECT t4a.x,t4b.x,t5.c,t6.v FROM t4 AS t4a INNER JOIN t4 AS t4b "+
                "LEFT JOIN t5 ON t5.a=t4a.x AND t5.b=t4b.x LEFT JOIN (SELECT 1 AS v) AS t6 ON t4a.x=t4b.x ORDER BY 1,2,3";
            var expected=new List<Cell[]>();
            foreach(string a in new[]{"abc","def","ghi"})
            foreach(string b in new[]{"abc","def","ghi"})
                expected.Add([Cell.From(a),Cell.From(b),Cell.From((a,b) switch {("abc","def")=>123L,("def","ghi")=>456L,_=>(long?)null}),Cell.From(a==b?1L:null)]);
            pair.Check(sql,expected.ToArray());return;
        }
        pair.Execute("CREATE TABLE t1(a INTEGER PRIMARY KEY,b,c);INSERT INTO t1 VALUES(1,3,1);INSERT INTO t1 VALUES(2,4,2);"+
            "CREATE TABLE t2(x INTEGER PRIMARY KEY);INSERT INTO t2 VALUES(3);");
        bool indexed=id.StartsWith("where6-2.",StringComparison.Ordinal);
        if(indexed)pair.Execute("CREATE INDEX i1 ON t1(c)");
        int number=int.Parse(id[(id.LastIndexOf('.')+1)..]);
        bool filter=number is 6 or >=11;
        string predicate=number switch
        {
            1=>"b=x AND c=1",2=>"x=b AND c=1",3 or 5=>"x=b AND 1=c",4=>"b=x AND 1=c",
            6=>"x=b WHERE 1=c",11=>"b=x WHERE c=1",12=>"x=b WHERE c=1",13 or 14=>"b=x WHERE 1=c",
            _=>throw new InvalidDataException("Unknown original where6 assertion")
        };
        string query="SELECT * FROM t1 LEFT JOIN t2 ON "+predicate;
        if(number is 5 or 6)
        {
            string original="SELECT * FROM t1 LEFT JOIN t2 ON b=x"+(filter?" WHERE c=1":" AND c=1");
            // Original explain_no_trace compares the flattened opcode stream
            // after its first seven cells. Compare within each architecture;
            // native and managed opcode vocabularies are intentionally distinct.
            foreach(bool native in new[]{true,false})
                Assert.That(pair.Query("EXPLAIN "+query,native).SelectMany(r=>r).Skip(7),
                    Is.EqualTo(pair.Query("EXPLAIN "+original,native).SelectMany(r=>r).Skip(7)),id);
        }
        Cell[] first=[Cell.From(1L),Cell.From(3L),Cell.From(1L),Cell.From(3L)];
        pair.Check(query,filter?[first]:[first,[Cell.From(2L),Cell.From(4L),Cell.From(2L),Cell.From(null)]]);
        using var statement=pair.Managed.Prepare(query).Statement!;
        while(statement.Step()==ResultCode.Row) { }
        Assert.That(statement.GetStatus(StatementStatus.FullScanSteps),
            indexed&&filter?Is.Zero:Is.EqualTo(2),"ON may not remove preserved left rows; WHERE may seek the index");
        Assert.That(statement.GetStatus(StatementStatus.Sorts),Is.Zero);
    }

    private readonly Dictionary<(int Rows,bool WithoutRowid,Durability Mode),Lazy<Cell[][][]>> _changes=[];

    [TestCaseSource(nameof(ChangesCases)), Category("SqliteSlow")]
    public void OriginalChangeCountersRetainEveryRowCountAndStorageVariant(string id,Durability durability)
    {
        string[] parts=id.Split('.');int variant=int.Parse(parts[1]);string suffix=parts[2];
        int rows=variant switch {1 or 2=>50,3 or 4=>5000,5 or 6=>50000,_=>throw new InvalidDataException(id)};
        var key=(rows,variant%2==0,durability);
        if(!_changes.TryGetValue(key,out var run))
            _changes.Add(key,run=new(()=>RunChanges(key.rows,key.Item2,durability)));
        int index=Array.IndexOf(new[]{"0","1","2","3","4","5","6","7a","7","8","9"},suffix);
        Assert.That(index,Is.GreaterThanOrEqualTo(0));
        var actual=run.Value[index];
        long? expected=suffix switch {"2" or "3"=>rows,"5"=>1,"6" or "7a" or "8"=>rows+1,"9"=>2*(rows+1),_=>(long?)null};
        Compare.Rows(suffix=="0"?[[Cell.From("wal")]]:expected is { } value?[[Cell.From(value)]]:[],actual,"ordered");
    }

    private static Cell[][][] RunChanges(int rows,bool withoutRowid,Durability durability)
    {
        using var pair=new Pair(durability);
        string create="CREATE TABLE t1(x INTEGER PRIMARY KEY)"+(withoutRowid?" WITHOUT ROWID":"");
        // OFF is incidental acceleration in changes.test. Verify its original
        // native golden, then run the complete 50/5000/50000-row schedule under
        // WAL on both engines; never reduce the fixture or claim journal parity.
        Compare.Rows([[Cell.From("off")]],pair.Query("PRAGMA journal_mode=off",true),"ordered");
        pair.Execute(create);
        Compare.Rows([[Cell.From("wal")]],pair.Query("PRAGMA journal_mode=wal",true),"ordered");
        pair.Execute("PRAGMA synchronous="+(durability==Durability.Full?"FULL":"NORMAL"));
        var result=new List<Cell[][]>{pair.Check("PRAGMA journal_mode",[[Cell.From("wal")]])};
        foreach(string sql in new[]{
            $"WITH s(i) AS (SELECT 1 UNION ALL SELECT i+1 FROM s WHERE i<{rows}) INSERT INTO t1 SELECT i FROM s",
            "SELECT changes()","SELECT total_changes()","INSERT INTO t1 VALUES(-1)","SELECT changes()","SELECT total_changes()",
            "SELECT count(*) FROM t1","DELETE FROM t1","SELECT changes()","SELECT total_changes()"})
            result.Add(pair.Check(sql));
        return result.ToArray();
    }

    private sealed class Pair : IDisposable
    {
        private readonly string _folder=Path.Combine(Path.GetTempPath(),"pumadb-m19-manual-"+Guid.NewGuid().ToString("N"));
        internal Database Managed {get;}
        private readonly NativeConnection _native;
        internal Pair(Durability mode)
        {
            Directory.CreateDirectory(_folder);
            Managed=Database.Open(Path.Combine(_folder,"puma.db"),new(){Storage=new(){Durability=mode}});
            _native=new("Data Source="+Path.Combine(_folder,"native.db")+";Pooling=False");_native.Open();
            Query("PRAGMA journal_mode=wal",true);Query("PRAGMA synchronous="+(mode==Durability.Full?"FULL":"NORMAL"),true);
        }
        internal void Execute(string sql){Managed.Execute(sql);using var command=_native.CreateCommand();command.CommandText=sql;command.ExecuteNonQuery();}
        internal Cell[][] Query(string sql,bool native)
        {
            if(!native)return Managed.Query(sql).Select(r=>r.Select(CellValue).ToArray()).ToArray();
            using var command=_native.CreateCommand();command.CommandText=sql;using var reader=command.ExecuteReader();
            var rows=new List<Cell[]>();while(reader.Read())rows.Add(Enumerable.Range(0,reader.FieldCount).Select(i=>Cell.From(reader.GetValue(i))).ToArray());return rows.ToArray();
        }
        internal Cell[][] Check(string sql,Cell[][]? golden=null)
        {
            var native=Query(sql,true);var managed=Query(sql,false);Compare.Rows(native,managed,"ordered");
            if(golden is not null)Compare.Rows(golden,native,"ordered");
            const string counters="SELECT changes(),total_changes(),last_insert_rowid()";
            Compare.Rows(Query(counters,true),Query(counters,false),"ordered");return managed;
        }
        public void Dispose(){Managed.Dispose();_native.Dispose();Directory.Delete(_folder,true);}
    }
    private static Cell CellValue(SqlValue value)=>value.Type switch
    {StorageClass.Null=>Cell.From(null),StorageClass.Integer=>Cell.From(value.Integer),StorageClass.Real=>Cell.From(value.Real),StorageClass.Blob=>Cell.From(value.Bytes.ToArray()),_=>Cell.From(value.GetText())};
}
