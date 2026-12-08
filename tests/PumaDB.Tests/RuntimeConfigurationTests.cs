using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Sql;
using PumaDB.Storage;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

public class RuntimeConfigurationTests
{
    private const string Schema="CREATE TABLE p(a TEXT COLLATE nocase,b INT,PRIMARY KEY(a,b)) WITHOUT ROWID;CREATE TABLE t(id INTEGER PRIMARY KEY,a TEXT NOT NULL DEFAULT 'd',b INT CHECK(b>=0),g TEXT GENERATED ALWAYS AS(upper(a)) VIRTUAL,s INT GENERATED ALWAYS AS(b+1) STORED,FOREIGN KEY(a,b) REFERENCES p(a,b) ON UPDATE CASCADE ON DELETE SET NULL);CREATE UNIQUE INDEX ix ON t(lower(a) COLLATE nocase DESC,b) WHERE b>0;CREATE VIEW v AS SELECT a,b FROM t;";
    private static IEnumerable<string> MetadataCases()
    {
        foreach(string name in new[]{"table_info","table_xinfo","index_list","foreign_key_list"})
        foreach(string table in new[]{"t","p","v","missing","sqlite_schema"})yield return $"SELECT * FROM pragma_{name}('{table}')";
        foreach(string name in new[]{"index_info","index_xinfo"})foreach(string index in new[]{"ix","p","sqlite_autoindex_p_1","missing"})yield return $"SELECT * FROM pragma_{name}('{index}')";
        yield return "SELECT * FROM pragma_table_list ORDER BY schema,name";
        yield return "SELECT * FROM pragma_collation_list ORDER BY name";
        yield return "SELECT * FROM pragma_foreign_key_check";
        yield return "SELECT m.name,p.name,p.type,p.hidden FROM sqlite_schema m,pragma_table_xinfo(m.name) p WHERE m.type='table' ORDER BY m.name,p.cid";
        yield return "SELECT * FROM pragma_table_info WHERE arg='t' AND schema='main'";
    }
    [TestCaseSource(nameof(MetadataCases))]
    public void MetadataAndCorrelatedPragmasMatchNative(string sql)
    {using var n=new NativeDatabase();using var m=Database.Open(":memory:");n.Execute(Schema);m.Execute(Schema);var expected=n.Query(sql);Assert.That(expected.ResultCode,Is.Zero,sql);BuiltinFunctionTests.AssertRows(expected.Rows,m.Query(sql));}
    [TestCase("automatic_index"),TestCase("foreign_keys"),TestCase("recursive_triggers"),TestCase("trusted_schema"),TestCase("query_only"),TestCase("ignore_check_constraints"),TestCase("defer_foreign_keys"),TestCase("reverse_unordered_selects"),TestCase("cell_size_check"),TestCase("fullfsync"),TestCase("checkpoint_fullfsync"),TestCase("writable_schema")]
    public void BooleanSettingsAndDefaults(string name)
    {
        using var n=new NativeDatabase();using var m=Database.Open(":memory:");
        foreach(string? value in new string?[]{null,"on","off","true","false","yes","no","1","0"})
        {string sql="PRAGMA "+name+(value is null?"":"="+value);BuiltinFunctionTests.AssertRows(n.Query(sql).Rows,m.Query(sql));BuiltinFunctionTests.AssertRows(n.Query("PRAGMA "+name).Rows,m.Query("PRAGMA "+name));}
    }
    [TestCase("cache_size","-64"),TestCase("cache_size","20"),TestCase("cache_spill","off"),TestCase("cache_spill","1000"),TestCase("cache_spill","-1024"),TestCase("default_cache_size","50"),TestCase("busy_timeout","123"),TestCase("busy_timeout","-5"),TestCase("analysis_limit","30"),TestCase("threads","99"),TestCase("temp_store","memory"),TestCase("max_page_count","20"),TestCase("secure_delete","fast"),TestCase("user_version","4294967295"),TestCase("application_id","42")]
    public void NumericSettings(string name,string value)
    {
        using var n=new NativeDatabase();using var m=Database.Open(":memory:");
        foreach(string sql in new[]{"PRAGMA "+name,"PRAGMA "+name+"="+value,"PRAGMA "+name})BuiltinFunctionTests.AssertRows(n.Query(sql).Rows,m.Query(sql));
    }
    [Test]
    public void PageSizeAndCacheBudgetBeforeSchemaCreation()
    {
        using var n=new NativeDatabase();using var m=Database.Open(":memory:");
        foreach(string sql in new[]{"PRAGMA page_size=1024","PRAGMA page_size","PRAGMA cache_spill","CREATE TABLE t(x)","INSERT INTO t VALUES(1)","PRAGMA integrity_check"})BuiltinFunctionTests.AssertRows(n.Query(sql).Rows,m.Query(sql));
        Assert.That(m.Main.Pager.PageSize,Is.EqualTo(1024));
    }
    [Test]
    public void QueryOnlyChecksDeferredKeysAndPreparedStatements()
    {
        using var m=Database.Open(":memory:");m.Execute("CREATE TABLE p(x PRIMARY KEY);CREATE TABLE c(x REFERENCES p);CREATE TABLE t(x CHECK(x>0));PRAGMA foreign_keys=ON;");
        using var insert=m.Prepare("INSERT INTO t VALUES(?)").Statement!;insert.Bind(1,-1L);
        m.Execute("PRAGMA ignore_check_constraints=ON");Assert.That(insert.Step(),Is.EqualTo(ResultCode.Done));insert.Reset();
        m.Execute("PRAGMA ignore_check_constraints=OFF");Assert.That(insert.Step(),Is.EqualTo(ResultCode.ConstraintCheck));insert.Reset();
        m.Execute("PRAGMA query_only=ON");Assert.That(insert.Step(),Is.EqualTo(ResultCode.ReadOnly));insert.Reset();m.Execute("PRAGMA query_only=OFF");
        m.Execute("BEGIN;PRAGMA defer_foreign_keys=ON;INSERT INTO c VALUES(1);");Assert.That(Assert.Throws<EngineException>(()=>m.Execute("COMMIT"))!.Code,Is.EqualTo(ResultCode.ConstraintForeignKey));
        m.Execute("INSERT INTO p VALUES(1);COMMIT;");Assert.That(m.Query("PRAGMA defer_foreign_keys")[0][0].Integer,Is.Zero);
        m.Execute("BEGIN;PRAGMA defer_foreign_keys=ON;ROLLBACK;");Assert.That(m.Query("PRAGMA defer_foreign_keys")[0][0].Integer,Is.Zero);
    }
    [Test]
    public void RuntimeRegistrationsMatchDefaultAndRequestedOptionalFunctions()
    {
        using var n=new NativeDatabase();using var m=Database.Open(":memory:");
        string sql="SELECT name,builtin,type,enc,narg,flags FROM pragma_function_list WHERE name NOT IN('load_extension','fts3_tokenizer','bm25','fts3_tokenizer','fts5','fts5_get_locale','fts5_insttoken','fts5_locale','fts5_source_id','highlight','matchinfo','offsets','optimize','rtreecheck','rtreedepth','rtreenode','snippet') ORDER BY name,narg,enc";
        BuiltinFunctionTests.AssertRows(n.Query(sql).Rows,m.Query(sql));
        Assert.That(m.Prepare("SELECT load_extension('x')").Code,Is.EqualTo(ResultCode.Error));
        foreach(string retained in new[]{"sin(1)","percentile(1,50)"})BuiltinFunctionTests.AssertRows(n.Query("SELECT "+retained).Rows,m.Query("SELECT "+retained));
        foreach(string module in new[]{"dbstat","sqlite_dbpage","sqlite_stmt","bytecode","carray"})Assert.That(m.Prepare("SELECT * FROM "+module).Code,Is.EqualTo(ResultCode.Error));
        foreach(var pragma in RuntimeCatalog.Pragmas)
        {
            if(pragma.Name is "incremental_vacuum" or "wal_checkpoint" or "optimize" or "foreign_key_check")continue;
            var result=m.Prepare("PRAGMA "+pragma.Name);Assert.That(result.Code,Is.EqualTo(ResultCode.Ok),pragma.Name);using var statement=result.Statement!;Assert.That(statement.Step(),Is.AnyOf(ResultCode.Row,ResultCode.Done),pragma.Name);
        }
    }
    [Test]
    public void PragmaAndLazyModuleRegistrationsMatchRetainedNativeSurface()
    {
        using var n=new NativeDatabase();using var m=Database.Open(":memory:");
        // data_store_directory is Windows-only, deprecated process-global path
        // configuration, excluded along with temp_store_directory on all hosts.
        const string pragmas="SELECT name FROM pragma_pragma_list WHERE name NOT IN('case_sensitive_like','count_changes','data_store_directory','empty_result_callbacks','full_column_names','legacy_alter_table','lock_proxy_file','read_uncommitted','short_column_names','temp_store_directory') ORDER BY name";
        BuiltinFunctionTests.AssertRows(n.Query(pragmas).Rows,m.Query(pragmas));
        foreach(string name in new[]{"json_each","json_tree","jsonb_each","jsonb_tree"})
        {string sql=$"SELECT count(*) FROM {name}('[1]')";BuiltinFunctionTests.AssertRows(n.Query(sql).Rows,m.Query(sql));}
        const string modules="SELECT name FROM pragma_module_list WHERE name NOT IN('fts3','fts4','fts5','fts3tokenize','fts4aux','fts5vocab','rtree','rtree_i32') ORDER BY name";
        BuiltinFunctionTests.AssertRows(n.Query(modules).Rows,m.Query(modules));
    }
    [Test]
    public void CompileOptionsLoggingAndDefensiveSchemaWrites()
    {
        var messages=new List<(int,string)>();using var m=Database.Open(":memory:",new(){Log=(code,text)=>messages.Add((code,text))});
        Assert.That(m.Query("SELECT sqlite_log(3,'hello')")[0][0].Type,Is.EqualTo(StorageClass.Null));Assert.That(messages,Is.EqualTo(new[]{(3,"hello")}));
        foreach(var row in m.Query("PRAGMA compile_options"))Assert.That(m.Query("SELECT sqlite_compileoption_used(?)",row[0])[0][0].Integer,Is.EqualTo(1));
        Assert.That(m.Query("SELECT sqlite_compileoption_get(-1),sqlite_compileoption_get(999)")[0].All(v=>v.Type==StorageClass.Null),Is.True);
        m.Execute("CREATE TABLE t(x);PRAGMA schema_version=42;");m.Defensive=true;m.Execute("PRAGMA schema_version=99;PRAGMA writable_schema=ON;");
        Assert.That(m.Query("PRAGMA schema_version")[0][0].Integer,Is.EqualTo(42));Assert.Throws<EngineException>(()=>m.Execute("DELETE FROM sqlite_schema"));
    }
    [Test]
    public void UriModesAndStorageSettingsTakeEffect()
    {
        string path=Path.Combine(Path.GetTempPath(),"pumadb-m9-"+Guid.NewGuid().ToString("N")+".db");
        try
        {
            using(var m=Database.Open("file:"+path+"?mode=rwc",new(){Uri=true}))
            {
                m.Execute("PRAGMA wal_autocheckpoint=0;PRAGMA synchronous=NORMAL;PRAGMA fullfsync=ON;PRAGMA checkpoint_fullfsync=ON;PRAGMA mmap_size=65536;PRAGMA cache_size=4;PRAGMA journal_size_limit=128;CREATE TABLE t(x);INSERT INTO t VALUES(1);");
                var options=m.Main.Pager.Options;Assert.Multiple(()=>{Assert.That(options.AutoCheckpointPages,Is.Zero);Assert.That(options.Durability,Is.EqualTo(Durability.Normal));Assert.That(options.FullFileSync,Is.True);Assert.That(options.CheckpointFullFileSync,Is.True);Assert.That(options.CachePages,Is.EqualTo(4));Assert.That(options.DatabaseMmapBytes,Is.EqualTo(65536));Assert.That(options.JournalSizeLimit,Is.EqualTo(128));});
            }
            using(var ro=Database.Open("file:"+path+"?mode=ro",new(){Uri=true})){Assert.That(ro.Query("SELECT x FROM t")[0][0].Integer,Is.EqualTo(1));Assert.That(Assert.Throws<EngineException>(()=>ro.Execute("INSERT INTO t VALUES(2)"))!.PrimaryCode,Is.EqualTo(ResultCode.ReadOnly));}
            using var memory=Database.Open("file:named?mode=memory&cache=private",new(){Uri=true});Assert.That(memory.Main.Pager.Ephemeral,Is.True);
            Assert.That(Database.TryOpen("file:"+path+"?cache=shared",new(){Uri=true}).Code,Is.EqualTo(ResultCode.Error));
            Assert.That(Database.TryOpen("file:"+path+"-absent?mode=rw",new(){Uri=true}).Code,Is.Not.EqualTo(ResultCode.Ok));
        }
        finally{foreach(string suffix in new[]{"","-wal","-shm"})File.Delete(path+suffix);}
    }
}
