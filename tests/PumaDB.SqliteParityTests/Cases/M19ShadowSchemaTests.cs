extern alias Native;

using System.Text.Json;
using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using PumaDB.Values;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19ShadowSchemaTests
{
    private static JsonElement Source(string path="test/altertab.test")
    {
        using var ledger=JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,"tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        return ledger.RootElement.GetProperty("files").EnumerateArray().Single(f=>f.GetProperty("path").GetString()==path).Clone();
    }
    private static IEnumerable<TestCaseData> Cases()
    {
        foreach(var item in Source().GetProperty("cases").EnumerateArray())
        foreach(var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(parameter.GetProperty("through").GetInt32(),Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(Cases))]
    public void RetainedFts4ShadowSchemaPreservesOriginalDefensiveAndRenameContracts(int through,Durability durability)
    {
        string folder=Path.Combine(Path.GetTempPath(),"pumadb-m19-shadow-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);
        try
        {
            using var db=Database.Open(Path.Combine(folder,"managed.db"),new(){Storage=new(){Durability=durability,PageSize=1024}});
            using var native=Open("retained");using var original=Open("original");
            var source=Source();
            foreach(var setup in source.GetProperty("setupSql").EnumerateArray())
            {string sql=setup.GetString()!;Query(original,sql);Compare.Rows(Query(native,sql),Query(db,sql),"ordered");}
            var cases=source.GetProperty("cases").EnumerateArray().ToArray();
            for(int i=0;i<=through;i++)
            {
                var item=cases[i];bool defensive=item.GetProperty("defensive").GetBoolean();db.Defensive=defensive;
                Assert.That(SQLitePCL.raw.sqlite3_db_config(native.Handle!,1010,defensive?1:0,out _),Is.Zero);
                Assert.That(SQLitePCL.raw.sqlite3_db_config(original.Handle!,1010,defensive?1:0,out _),Is.Zero);
                string sql=item.GetProperty("sql").GetString()!;
                string retained=i==0?sql.Replace("USING fts3","USING fts4",StringComparison.Ordinal):sql;
                string? expected=item.GetProperty("error").GetString();
                CheckNative(original,sql,expected);Cell[][] expectedRows=CheckNative(native,retained,expected);
                if(expected is null)Compare.Rows(expectedRows,Query(db,retained),"ordered");
                else Assert.That(Assert.Throws<EngineException>(()=>db.Execute(retained))!.Message,Is.EqualTo(expected));
                const string counters="SELECT changes(),total_changes(),last_insert_rowid()";
                Compare.Rows(Query(native,counters),db.Query(counters).Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
            }
            if(through>=8)
                foreach(string sql in new[]{"SELECT name FROM sqlite_schema WHERE name GLOB 'z1*' ORDER BY name","PRAGMA integrity_check"})
                    Compare.Rows(Query(native,sql),db.Query(sql).Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
            NativeConnection Open(string name)
            {
                var connection=new NativeConnection("Data Source="+Path.Combine(folder,name+".db")+";Pooling=False");connection.Open();
                Query(connection,"PRAGMA page_size=1024;PRAGMA journal_mode=WAL;PRAGMA synchronous="+(durability==Durability.Full?"FULL":"NORMAL"));return connection;
            }
        }
        finally{Directory.Delete(folder,true);}
    }
    private static IEnumerable<TestCaseData> SameNameCases()
    {
        foreach(var item in Source("test/schema4.test").GetProperty("cases").EnumerateArray())
        foreach(var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(parameter.GetProperty("through").GetInt32(),Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(SameNameCases))]
    public void DroppingFts4TablePreservesTheSameNamedTrigger(int through,Durability durability)
    {
        string folder=Path.Combine(Path.GetTempPath(),"pumadb-m19-same-name-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);
        Database? db=null;NativeConnection? native=null,original=null;
        try
        {
            Reopen();var source=Source("test/schema4.test");
            foreach(var setup in source.GetProperty("setupSql").EnumerateArray())
            {
                if(setup.GetProperty("reopenBefore").GetBoolean())Reopen();
                Check(setup,retained:false);
            }
            var cases=source.GetProperty("cases").EnumerateArray().ToArray();
            for(int i=0;i<=through;i++)Check(cases[i],retained:true);
            foreach(string sql in new[]{"SELECT type,name,tbl_name FROM sqlite_schema WHERE type='trigger' ORDER BY name","PRAGMA integrity_check"})
                Compare.Rows(Query(native!,sql),Query(db!,sql),"ordered");

            void Check(JsonElement item,bool retained)
            {
                string sql=item.GetProperty("sql").GetString()!;
                Cell[][] golden=item.GetProperty("expectLog").GetBoolean()?
                    [[Cell.From("after insert"),Cell.From(1L),Cell.From(2L)],
                     [Cell.From("after update"),Cell.From(2L),Cell.From(3L)],
                     [Cell.From("after delete"),Cell.From(2L),Cell.From(3L)]]:[];
                Compare.Rows(golden,Query(original!,sql),"ordered","Original FTS3 golden");
                string managedSql=retained?sql.Replace("USING fts3","USING fts4",StringComparison.Ordinal):sql;
                var expected=Query(native!,managedSql);
                Compare.Rows(golden,expected,"ordered","Retained FTS4 native golden");
                Compare.Rows(expected,Query(db!,managedSql),"ordered");
                const string counters="SELECT changes(),total_changes(),last_insert_rowid()";
                Compare.Rows(Query(original!,counters),Query(native!,counters),"ordered","FTS fixture replacement preserves following connection state");
                Compare.Rows(Query(native!,counters),Query(db!,counters),"ordered");
            }
            void Reopen()
            {
                db?.Dispose();native?.Dispose();original?.Dispose();
                db=Database.Open(Path.Combine(folder,"managed.db"),new(){Storage=new(){Durability=durability,PageSize=1024}});
                native=Open("retained");original=Open("original");
            }
            NativeConnection Open(string name)
            {
                var connection=new NativeConnection("Data Source="+Path.Combine(folder,name+".db")+";Pooling=False");connection.Open();
                Query(connection,"PRAGMA page_size=1024;PRAGMA journal_mode=WAL;PRAGMA synchronous="+(durability==Durability.Full?"FULL":"NORMAL"));return connection;
            }
        }
        finally{db?.Dispose();native?.Dispose();original?.Dispose();Directory.Delete(folder,true);}
    }

    private static Cell[][] CheckNative(NativeConnection db,string sql,string? error)
    {
        if(error is null){var rows=Query(db,sql);Assert.That(rows,Is.Empty,"Original native empty-result golden");return rows;}
        var failure=Assert.Throws<Native::Microsoft.Data.Sqlite.SqliteException>(()=>Query(db,sql));
        Assert.That(failure!.SqliteErrorCode,Is.EqualTo(1));
        Assert.That(SQLitePCL.raw.sqlite3_errmsg(db.Handle!).utf8_to_string(),Is.EqualTo(error));return [];
    }
    private static Cell[][] Query(NativeConnection db,string sql)
    {
        using var command=db.CreateCommand();command.CommandText=sql;using var reader=command.ExecuteReader();var rows=new List<Cell[]>();
        do{while(reader.Read())rows.Add(Enumerable.Range(0,reader.FieldCount).Select(i=>Cell.From(reader.GetValue(i))).ToArray());}while(reader.NextResult());return rows.ToArray();
    }
    private static Cell[][] Query(Database db,string sql)
    {
        byte[] bytes=System.Text.Encoding.UTF8.GetBytes(sql);var rows=new List<Cell[]>();int offset=0;
        while(offset<bytes.Length)
        {
            var prepared=db.Prepare(bytes.AsSpan(offset));using var statement=prepared.Statement;
            if(prepared.Code!=ResultCode.Ok)throw new EngineException(prepared.Code,db.LastError?.Message??"Preparation failed");
            Assert.That(prepared.ConsumedUtf8Bytes,Is.Positive);offset+=prepared.ConsumedUtf8Bytes;
            if(statement is null)continue;
            ResultCode code;while((code=statement.Step())==ResultCode.Row)
                rows.Add(Enumerable.Range(0,statement.ColumnCount).Select(i=>CellValue(statement.CopyValue(i))).ToArray());
            if(code!=ResultCode.Done)throw new EngineException(code,db.LastError?.Message??"Execution failed");
        }
        return rows.ToArray();
    }
    private static Cell CellValue(SqlValue value)=>value.Type switch
    {StorageClass.Null=>Cell.From(null),StorageClass.Integer=>Cell.From(value.Integer),StorageClass.Real=>Cell.From(value.Real),StorageClass.Blob=>Cell.From(value.Bytes.ToArray()),_=>Cell.From(value.GetText())};
}
