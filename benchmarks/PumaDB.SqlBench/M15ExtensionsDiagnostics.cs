using System.Collections;
using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;

internal static class M15ExtensionsDiagnostics
{
    internal sealed record Case(string Name,string Fixture,string Sql,int Repeats=1,string? Verify=null,string Mode="NORMAL",bool Mutation=false,long Budget=16*1024*1024,int AutoCheckpoint=0,string? PostQuery=null);
    internal static void RunRtree(string root,string output)
    {
        // Separate from the original 52-case cohort so its two-warmup
        // default-runtime RTREE history remains unchanged.
        const string query="SELECT id FROM r WHERE x0<=12 AND x1>=3 ORDER BY id";
        Case[] cases=[new("underflow2_delete","underflow2","DELETE FROM r WHERE id%4!=0",Verify:"SELECT count(*),sum(id),sum(x0) FROM r",Mutation:true,PostQuery:query),
                      new("underflow5_delete","underflow5","DELETE FROM r WHERE id%4!=0",Verify:"SELECT count(*),sum(id),sum(x0) FROM r",Mutation:true,PostQuery:query)];
        RunCases(root,output,"m15-rtree-underflow-diagnostics",cases,(key,path)=>
        {
            M15Native.Check(M15Native.Open(path,out var db));
            try
            {
                int dimensions=key=="underflow2"?2:5;
                string columns=string.Join(',',Enumerable.Range(0,dimensions*2).Select(i=>"x"+i));
                string coords=string.Join(',',Enumerable.Range(0,dimensions).Select(d=>$"(x%31)*{d+1},(x%31)*{d+1}+1"));
                M15Native.Exec(db,$"PRAGMA page_size=512;PRAGMA journal_mode=WAL;PRAGMA synchronous=NORMAL;CREATE VIRTUAL TABLE r USING rtree(id,{columns});WITH RECURSIVE s(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM s WHERE x<4000) INSERT INTO r SELECT x,{coords} FROM s");
            }
            finally{M15Native.Check(M15Native.Close(db));}
        });
    }
    internal static void Run(string root,string output)
    {
        List<Case> cases=[];
        foreach(string shape in new[]{"phrase","near","and","or","not","prefix"})
        {
            string expression=shape switch{"phrase"=>"\"alpha beta\"","near"=>"NEAR(alpha beta,2)","and"=>"alpha AND beta","or"=>"alpha OR gamma","not"=>"alpha NOT gamma",_=>"pre*"};
            string query=$"SELECT rowid FROM f WHERE f MATCH '{expression}'";
            cases.Add(new(shape+"_cold_limit","fts5",query+" ORDER BY rowid LIMIT 1"));
            cases.Add(new(shape+"_cold_complete","fts5",query+" ORDER BY rowid"));
            cases.Add(new(shape+"_warm_history","fts5",query+" ORDER BY rowid LIMIT 20",20));
        }
        cases.Add(new("phrase_reverse_bound","fts5","SELECT rowid FROM f WHERE f MATCH '\"alpha beta\"' AND rowid<=31 ORDER BY rowid DESC LIMIT 10"));
        cases.Add(new("phrase_offset","fts5","SELECT rowid FROM f WHERE f MATCH '\"alpha beta\"' ORDER BY rowid LIMIT 10 OFFSET 19980"));
        foreach(string term in new[]{"token19990","token199*","\"alpha beta\"","al*"})cases.Add(new("fts4_lookup_"+term,"fts4","SELECT docid FROM f WHERE f MATCH '"+term+"' ORDER BY docid DESC LIMIT 10"));
        foreach(string writer in new[]{"native","managed","managed_no_index"})
        {
            cases.Add(new("written_"+writer+"_seek",writer,"SELECT rowid FROM f WHERE f MATCH 'alpha' AND rowid>=19990 ORDER BY rowid LIMIT 1"));
            cases.Add(new("written_"+writer+"_reverse",writer,"SELECT rowid FROM f WHERE f MATCH 'alpha' ORDER BY rowid DESC LIMIT 1"));
        }
        foreach(string module in new[]{"fts4","fts5","contentless","external","fts4_contentless","fts4_external","legacy_contentless"})foreach(string op in new[]{"insert","update","delete"})
        {
            if(module is "external" or "fts4_contentless" or "fts4_external" or "legacy_contentless" && op!="insert")continue;
            string sql=op switch
            {
                "insert"=>"WITH RECURSIVE s(x) AS(VALUES(20001) UNION ALL SELECT x+1 FROM s WHERE x<20300) INSERT INTO f(rowid,a,b) SELECT x,'alpha beta added'||x,'gamma' FROM s",
                "update"=>"UPDATE f SET a='alpha beta changed',b='gamma' WHERE rowid BETWEEN 1 AND 300",
                _=>"DELETE FROM f WHERE rowid BETWEEN 1 AND 300"
            };
            if(module=="fts4_external")sql=sql.Replace("INSERT INTO f(","INSERT INTO content(",StringComparison.Ordinal);
            string verify="SELECT count(*),coalesce(sum(rowid),0) FROM f WHERE f MATCH 'alpha'";
            cases.Add(new(module+"_large_"+op,module,sql,Verify:verify,Mutation:true));
            if(op=="update")cases.Add(new(module+"_large_update_explicit_bounds",module,
                sql.Replace("BETWEEN 1 AND 300",">=1 AND rowid<=300",StringComparison.Ordinal),Verify:verify,Mutation:true));
        }
        foreach(string shape in new[]{"clustered3","skewed5"})
        {
            cases.Add(new(shape+"_range",shape,"SELECT id FROM r WHERE x0>=17 AND x1<=25 ORDER BY id",20));
            cases.Add(new(shape+"_point",shape,"SELECT * FROM r WHERE id=19990",100));
            cases.Add(new(shape+"_changing",shape,"UPDATE r SET x0=x0+1,x1=x1+1 WHERE id<=300",Verify:"SELECT count(*),sum(x0) FROM r",Mutation:true));
        }
        RunCases(root,output,"m15-extensions-diagnostics",cases,Fixture);
    }
    private static void Fixture(string key,string path)
    {
        M15Native.Check(M15Native.Open(path,out var db));
        try
        {
            M15Native.Exec(db,"PRAGMA journal_mode=WAL;PRAGMA synchronous=NORMAL");
            if(key is "clustered3" or "skewed5")
            {
                int dimensions=key=="clustered3"?3:5;string columns=string.Join(',',Enumerable.Range(0,dimensions*2).Select(i=>"x"+i));
                string coords=string.Join(',',Enumerable.Range(0,dimensions).Select(d=>key=="clustered3"?$"(x%20)*10+{d},(x%20)*10+{d}+0.25":$"CASE WHEN x%10=0 THEN x ELSE x%20 END+{d},CASE WHEN x%10=0 THEN x ELSE x%20 END+{d}+0.25"));
                M15Native.Exec(db,$"CREATE VIRTUAL TABLE r USING rtree(id,{columns});WITH RECURSIVE s(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM s WHERE x<20000) INSERT INTO r SELECT x,{coords} FROM s");return;
            }
            if(key is "external" or "fts4_external")M15Native.Exec(db,"CREATE TABLE content(a,b)");
            string module=key.StartsWith("fts4",StringComparison.Ordinal)?"fts4":"fts5",options=key=="contentless"?",content='',contentless_delete=1":key is "external" or "fts4_external"?",content='content'":key is "fts4_contentless" or "legacy_contentless"?",content=''":"";
            M15Native.Exec(db,$"CREATE VIRTUAL TABLE f USING {module}(a,b,prefix='2'{options})");
            if(module=="fts5")M15Native.Exec(db,"INSERT INTO f(f,rank) VALUES('pgsz',512);INSERT INTO f(f,rank) VALUES('automerge',0);INSERT INTO f(f,rank) VALUES('crisismerge',1000)");
            string insert="WITH RECURSIVE s(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM s WHERE x<20000) INSERT INTO f(rowid,a,b) SELECT x,'alpha beta prefix'||(x%5)||' token'||x,CASE WHEN x%7=0 THEN 'gamma delta' ELSE 'beta delta' END FROM s";
            if(key=="fts4_external")
            {
                M15Native.Exec(db,"CREATE TRIGGER content_ai AFTER INSERT ON content BEGIN INSERT INTO f(rowid,a,b) VALUES(new.rowid,new.a,new.b);END");
                insert=insert.Replace("INSERT INTO f(","INSERT INTO content(",StringComparison.Ordinal);
            }
            if(key is "managed" or "managed_no_index")
            {
                M15Native.Check(M15Native.Close(db));db=0;
                using(var managed=Database.Open(path))managed.Execute(insert);
                M15Native.Check(M15Native.Open(path,out db));
                if(key=="managed_no_index")M15Native.Exec(db,"UPDATE f_idx SET pgno=pgno&-2;DELETE FROM f_data WHERE (id&68719476736)!=0");
            }
            else M15Native.Exec(db,insert);
            M15Native.Exec(db,"INSERT INTO f(f) VALUES('integrity-check')");
        }
        finally{if(db!=0)M15Native.Check(M15Native.Close(db));}
    }
    internal static void RunCases(string root,string output,string kind,IEnumerable<Case> cases,Action<string,string> fixture)
    {
        string directory=Path.Combine(Path.GetTempPath(),"puma-m15-diagnostic-"+Guid.NewGuid());Directory.CreateDirectory(directory);
        List<object> measurements=[];Dictionary<string,string> fixtures=[];string? only=Environment.GetEnvironmentVariable("PUMADB_M15_DIAGNOSTIC_ONLY");
        int warmups=int.TryParse(Environment.GetEnvironmentVariable("PUMADB_M15_EXTENSION_WARMUPS"),out int requested)?Math.Clamp(requested,0,100):2;
        bool jitInfo=Environment.GetEnvironmentVariable("PUMADB_M15_JIT_INFO")=="1";
        bool ioInfo=Environment.GetEnvironmentVariable("PUMADB_M17_EXTENSION_IO")=="1";
        string? sharedFixtures=Environment.GetEnvironmentVariable("PUMADB_M17_FIXTURE_CACHE");
        if(sharedFixtures is not null)Directory.CreateDirectory(sharedFixtures);
        try
        {
            foreach(var test in cases.Where(c=>only is null || only.Split(',').Contains(c.Name)))
            {
                if(!fixtures.TryGetValue(test.Fixture,out string? seed))
                {
                    seed=Path.Combine(directory,"seed"+fixtures.Count+".db");
                    string? shared=sharedFixtures is null?null:Path.Combine(sharedFixtures,test.Fixture+".db");
                    // Preserve the full family's writer/JIT/allocation history
                    // even when the reader will use an existing frozen image.
                    fixture(test.Fixture,seed);
                    if(shared is not null)
                    {
                        // Writers close/checkpoint before freezing a self-contained image.
                        if(File.Exists(seed+"-wal") && new FileInfo(seed+"-wal").Length!=0)throw new Exception("Uncheckpointed shared fixture");
                        if(File.Exists(shared))File.Copy(shared,seed,true);
                        else File.Copy(seed,shared,false);
                    }
                    fixtures.Add(test.Fixture,seed);
                }
                string? fixtureSha256=sharedFixtures is null?null:Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(seed)));
                List<object> samples=[];List<double> nt=[],mt=[],nf=[],mf=[],nops=[],mops=[],npost=[],mpost=[];List<long> allocated=[],retained=[];object? state=null,geometry=null,nativeGeometry=null,active=null;
                for(int run=-warmups;run<7;run++)
                {
                    string np=Path.Combine(directory,"n.db"),mp=Path.Combine(directory,"m.db");File.Copy(seed,np,true);File.Copy(seed,mp,true);
                    double ntime=0,mtime=0,nfirst=0,mfirst=0,pause=0,nquery=0,mquery=0;long bytes=0,live=0,npeak=0;ulong nh=0,mh=0;long nr=0,mr=0;
                    List<double> nlat=[],mlat=[];int[] collections=[];
                    object? jit=null,prepareIo=null,nativeIo=null,managedIo=null;
                    double nativePrepareMs=0,managedPrepareMs=0;long managedPrepareBytes=0;
                    long[]? nativePrepareIo=null;
                    void N()
                    {
                        M15Native.Check(M15Native.Open(np,out var native));
                        try
                        {
                            M15Native.Exec(native,$"PRAGMA synchronous={test.Mode};PRAGMA wal_autocheckpoint={test.AutoCheckpoint};PRAGMA foreign_keys=ON");
                            if(ioInfo)M15Native.Io(true);
                            long start=ioInfo?Stopwatch.GetTimestamp():0;
                            var statement=M15Native.Prepare(native,test.Sql);
                            if(ioInfo){nativePrepareMs=Stopwatch.GetElapsedTime(start).TotalMilliseconds;nativePrepareIo=M15Native.Io(true);}
                            try
                            {
                                for(int i=0;i<test.Repeats;i++){M15Native.Check(M15Native.Query(statement,out var m),native);ntime+=m.Total;nfirst+=m.First;nh+=m.Hash;nr+=m.Rows;nlat.Add(m.Total);npeak=Math.Max(npeak,m.Peak);}
                                if(ioInfo)nativeIo=M15Native.Io();
                            }
                            finally{M15Native.Check(M15Native.Finalize(statement));}
                            if(test.Verify is {} verify){var s=M15Native.Prepare(native,verify);try{M15Native.Check(M15Native.Query(s,out var result),native);nh+=result.Hash;nr+=result.Rows;}finally{M15Native.Check(M15Native.Finalize(s));}}
                            if(test.PostQuery is {} post){var s=M15Native.Prepare(native,post);try{for(int i=0;i<20;i++){M15Native.Check(M15Native.Query(s,out var result),native);nquery+=result.Total;nh+=result.Hash;nr+=result.Rows;}}finally{M15Native.Check(M15Native.Finalize(s));}}
                            if(run==6)nativeGeometry=NativeGeometry(native,test.Fixture);
                        }
                        finally{M15Native.Check(M15Native.Close(native));}
                    }
                    void M()
                    {
                        var counter=ioInfo?new M15CountingVfs(PumaDB.Platform.PlatformVfs.Default,timeIo:true):null;
                        using var db=Database.Open(mp,new(){Vfs=counter,QueryMemoryBytes=test.Budget,Storage=new(){CheckpointOnClose=false,AutoCheckpointPages=test.AutoCheckpoint,Durability=test.Mode=="FULL"?PumaDB.Storage.Durability.Full:PumaDB.Storage.Durability.Normal}});
                        db.Execute("PRAGMA foreign_keys=ON");counter?.Reset();
                        long prepareBefore=ioInfo?GC.GetAllocatedBytesForCurrentThread():0,prepareStart=ioInfo?Stopwatch.GetTimestamp():0;
                        using var s=db.Prepare(test.Sql).Statement??throw new Exception(db.LastError?.Message);
                        if(counter is not null)
                        {
                            managedPrepareMs=Stopwatch.GetElapsedTime(prepareStart).TotalMilliseconds;managedPrepareBytes=GC.GetAllocatedBytesForCurrentThread()-prepareBefore;
                            prepareIo=new{counts=(long[])counter.Counts.Clone(),ioMs=1000.0*counter.IoTicks/Stopwatch.Frequency};counter.Reset();
                        }
                        long beforeLive=GC.GetTotalMemory(true),before=GC.GetAllocatedBytesForCurrentThread();TimeSpan beforePause=GC.GetTotalPauseDuration();int[] beforeGc=[GC.CollectionCount(0),GC.CollectionCount(1),GC.CollectionCount(2)];
                        long methods=0,il=0;TimeSpan compile=default,threadCompile=default;
                        if(jitInfo){methods=System.Runtime.JitInfo.GetCompiledMethodCount();il=System.Runtime.JitInfo.GetCompiledILBytes();compile=System.Runtime.JitInfo.GetCompilationTime();threadCompile=System.Runtime.JitInfo.GetCompilationTime(true);}
                        for(int i=0;i<test.Repeats;i++){var m=M15QueryDiagnostics.ManagedRun(s);mtime+=m.Total;mfirst+=m.First;mh+=m.Hash;mr+=m.Rows;mlat.Add(m.Total);}
                        bytes=GC.GetAllocatedBytesForCurrentThread()-before;pause=(GC.GetTotalPauseDuration()-beforePause).TotalMilliseconds;collections=[GC.CollectionCount(0)-beforeGc[0],GC.CollectionCount(1)-beforeGc[1],GC.CollectionCount(2)-beforeGc[2]];
                        if(counter is not null)managedIo=new{counts=(long[])counter.Counts.Clone(),ioMs=1000.0*counter.IoTicks/Stopwatch.Frequency};
                        if(jitInfo)jit=new{methodsBefore=methods,compiledMethods=System.Runtime.JitInfo.GetCompiledMethodCount()-methods,compiledIlBytes=System.Runtime.JitInfo.GetCompiledILBytes()-il,processCompileMs=(System.Runtime.JitInfo.GetCompilationTime()-compile).TotalMilliseconds,currentThreadCompileMs=(System.Runtime.JitInfo.GetCompilationTime(true)-threadCompile).TotalMilliseconds};
                        live=GC.GetTotalMemory(true)-beforeLive;state=MemoryState(db);
                        if(test.Verify is {} verify){using var v=db.Prepare(verify).Statement!;var m=M15QueryDiagnostics.ManagedRun(v);mh+=m.Hash;mr+=m.Rows;}
                        if(test.PostQuery is {} post){using var v=db.Prepare(post).Statement!;for(int i=0;i<20;i++){var m=M15QueryDiagnostics.ManagedRun(v);mquery+=m.Total;mh+=m.Hash;mr+=m.Rows;}}
                        if(run==6)geometry=Geometry(db,test.Fixture);
                    }
                    if((run&1)==0){N();M();}else{M();N();}
                    if(nh!=mh || nr!=mr)throw new Exception($"{test.Name}: parity {nh}/{mh}; rows {nr}/{mr}");
                    if(run>=0){nt.Add(ntime);mt.Add(mtime);nf.Add(nfirst/test.Repeats);mf.Add(mfirst/test.Repeats);nops.AddRange(nlat);mops.AddRange(mlat);npost.Add(nquery);mpost.Add(mquery);allocated.Add(bytes);retained.Add(live);samples.Add(new{run,nativeMs=ntime,managedMs=mtime,nativeFirstRowMs=nfirst/test.Repeats,managedFirstRowMs=mfirst/test.Repeats,nativeOperationMs=nlat,managedOperationMs=mlat,managedAllocatedBytes=bytes,managedRetainedHeapDeltaBytes=live,gcPauseMs=pause,gcCollections=collections,managedJit=jit,io=ioInfo?new{nativePrepareMs,managedPrepareMs,managedPrepareBytes,nativePrepareIo,managedPrepareIo=prepareIo,nativeExecutionIo=nativeIo,managedExecutionIo=managedIo}:null,nativeAllocatorPeakBytes=npeak,postMutationNativeMs=test.PostQuery is null?(double?)null:nquery,postMutationManagedMs=test.PostQuery is null?(double?)null:mquery,hash=mh,rows=mr});}
                    if(run==6 && !test.Mutation)active=ActiveMemory(mp,test.Sql,test.Budget);
                    foreach(string p in new[]{np,mp})foreach(string suffix in new[]{"","-wal","-shm"})File.Delete(p+suffix);
                }
                double n=Median(nt),m=Median(mt);
                measurements.Add(new{workload=test.Name,fixture=test.Fixture,fixtureSha256,sql=test.Sql,verify=test.Verify,warmups,operationsPerRepeat=test.Repeats,durability="WAL/"+test.Mode,checkpointInclusive=test.AutoCheckpoint>0,autoCheckpointPages=test.AutoCheckpoint,managedQueryMemoryBytes=test.Budget,native=new{elapsedMs=n,samplesMs=nt,firstRowMs=Median(nf),p50Ms=Quantile(nops,.5),p95Ms=Quantile(nops,.95),p99Ms=Quantile(nops,.99)},managed=new{elapsedMs=m,samplesMs=mt,firstRowMs=Median(mf),allocatedBytes=allocated.Order().ElementAt(3),retainedHeapDeltaBytes=retained.Order().ElementAt(3),p50Ms=Quantile(mops,.5),p95Ms=Quantile(mops,.95),p99Ms=Quantile(mops,.99)},slowdown=m/n,postMutationQuery=test.PostQuery is null?null:new{sql=test.PostQuery,operationsPerRepeat=20,nativeMs=Median(npost),managedMs=Median(mpost),slowdown=Median(mpost)/Median(npost),contract="Separate timing after mutation/retained-heap sampling; preparation excluded; first query included; identical result checksums. Does not contribute to mutation elapsed/allocation."},cacheState=state,activeMemory=active,geometry=new{managed=geometry,native=nativeGeometry},samples});
                Console.WriteLine($"{test.Name}: {m/n:F3}x ({m:F4}/{n:F4} ms), {allocated.Order().ElementAt(3)} B");
            }
            Write(root,output,kind,measurements,$"{warmups} warmups/7 alternating pairs; identical WAL fixtures copied per sample. Open/configuration/prepare/fixture creation excluded. Native step and row checksum loop runs in C. Cold reads reopen per sample; repeated LIMIT histories include their first cold LIMIT query. firstRowMs averages per-operation first-row latency within repeated workloads; separate cold cases retain cold first-row cost. Mutations include autocommit, exclude close checkpoint; post-operation row checksums verified every sample. Both engines verify integrity/geometry on the final sample outside timing. Allocation and GC pauses cover managed query loops; forced-GC retained delta is sampled after execution, not peak or total cache ownership. SQLite peak allocator includes all open native state. Private cache estimates are diagnostic charges, not heap sizes; active borrowers and write view reported separately. Native-written fixtures except explicitly named managed writers; index geometry differences are reported. Optional managedJit counters surround the timed query loop: process compilation includes background threads and does not measure time executing Tier0 code; current-thread compilation is separate. Optional preparation/execution VFS instrumentation enabled: {ioInfo}. Its clocks and query timings are diagnostic only; counts are VFS calls/requested bytes, not kernel calls or physical disk work. Native prepare has no elapsed I/O counter. OS cache warm; untiered baseline unless environment says otherwise.");
        }
        finally{Directory.Delete(directory,true);}
    }
    private static bool IsRtree(string fixture)=>fixture is "clustered3" or "skewed5" or "underflow2" or "underflow5" or "m19_rtree_plain" or "m19_rtree_analyzed";
    private static object Geometry(Database db,string fixture)
    {
        if(IsRtree(fixture))
        {if(db.Query("SELECT rtreecheck('r')")[0][0].GetText()!="ok")throw new Exception("Managed RTREE integrity");}
        else if(fixture is "fts4" or "fts4_contentless" or "fts4_external" or "fts5" or "native" or "managed" or "managed_no_index" or "contentless" or "external" or "legacy_contentless")db.Execute("INSERT INTO f(f) VALUES('integrity-check')");
        if(IsRtree(fixture))return new{nodes=db.Query("SELECT count(*) FROM r_node")[0][0].Integer,bytes=db.Query("SELECT sum(length(data)) FROM r_node")[0][0].Integer,rootDepth=db.Query("SELECT hex(substr(data,1,2)) FROM r_node WHERE nodeno=1")[0][0].GetText(),integrity=db.Query("SELECT rtreecheck('r')")[0][0].GetText()};
        if(fixture.StartsWith("fts4",StringComparison.Ordinal))return new{segments=db.Query("SELECT count(*) FROM f_segdir")[0][0].Integer,indexBytes=db.Query("SELECT coalesce(sum(length(block)),0) FROM f_segments")[0][0].Integer};
        if(fixture is "fts5" or "native" or "managed" or "managed_no_index" or "contentless" or "external" or "legacy_contentless")return new{indexBytes=db.Query("SELECT sum(length(block)) FROM f_data")[0][0].Integer,leafPages=db.Query("SELECT count(*) FROM f_data WHERE id>10 AND (id&68719476736)=0")[0][0].Integer,doclistPages=db.Query("SELECT count(*) FROM f_data WHERE id>10 AND (id&68719476736)!=0 AND id<9007199254740992")[0][0].Integer,indexedTerms=db.Query("SELECT count(*) FROM f_idx WHERE (pgno&1)!=0")[0][0].Integer};
        return new{};
    }
    private static object NativeGeometry(nint db,string fixture)
    {
        if(IsRtree(fixture))
        {if(M15Native.ScalarText(db,"SELECT rtreecheck('r')")!="ok")throw new Exception("Native RTREE integrity");}
        else if(fixture is "fts4" or "fts4_contentless" or "fts4_external" or "fts5" or "native" or "managed" or "managed_no_index" or "contentless" or "external" or "legacy_contentless")M15Native.Exec(db,"INSERT INTO f(f) VALUES('integrity-check')");
        if(IsRtree(fixture))return new{nodes=M15Native.Scalar(db,"SELECT count(*) FROM r_node"),bytes=M15Native.Scalar(db,"SELECT sum(length(data)) FROM r_node"),rootDepth=M15Native.ScalarText(db,"SELECT hex(substr(data,1,2)) FROM r_node WHERE nodeno=1"),integrity=M15Native.ScalarText(db,"SELECT rtreecheck('r')")};
        if(fixture.StartsWith("fts4",StringComparison.Ordinal))return new{segments=M15Native.Scalar(db,"SELECT count(*) FROM f_segdir"),indexBytes=M15Native.Scalar(db,"SELECT coalesce(sum(length(block)),0) FROM f_segments")};
        if(fixture is "fts5" or "native" or "managed" or "managed_no_index" or "contentless" or "external" or "legacy_contentless")return new{indexBytes=M15Native.Scalar(db,"SELECT sum(length(block)) FROM f_data"),leafPages=M15Native.Scalar(db,"SELECT count(*) FROM f_data WHERE id>10 AND (id&68719476736)=0"),doclistPages=M15Native.Scalar(db,"SELECT count(*) FROM f_data WHERE id>10 AND (id&68719476736)!=0 AND id<9007199254740992"),indexedTerms=M15Native.Scalar(db,"SELECT count(*) FROM f_idx WHERE (pgno&1)!=0")};
        return new{};
    }
    private static object? Member(object? value,string name)=>value is null?null:value.GetType().GetField(name,BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic)?.GetValue(value)??value.GetType().GetProperty(name,BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic)?.GetValue(value);
    internal static object PrivateStorageState(Database db)
    {
        var pager=Member(Member(db,"Main"),"Pager");var vfs=Member(pager,"Vfs");List<object> files=[];
        if(Member(vfs,"_files") is IDictionary entries)foreach(DictionaryEntry e in entries)
            files.Add(new{path=e.Key,length=Member(e.Value,"Length"),managedCapacity=(Member(e.Value,"_storage") as byte[])?.Length,chunkCapacity=(Member(e.Value,"_chunks") as IEnumerable)?.Cast<byte[]>().Sum(b=>(long)b.Length),nativeCapacity=Member(Member(e.Value,"_mappingStorage"),"_length")});
        long heapIndexBytes=0;
        if(Member(Member(pager,"_wal"),"_index") is {} index && Member(index,"_blocks") is IDictionary blocks)
            foreach(DictionaryEntry e in blocks)heapIndexBytes+=(Member(e.Value,"_bytes") as byte[])?.LongLength??0;
        return new{files,heapIndexBytes,scope="Private file allocation capacity and active heap WAL-index rentals; not resident bytes or free pool inventory."};
    }
    private static object ActiveMemory(string path,string sql,long budget)
    {
        using var db=Database.Open(path,new(){QueryMemoryBytes=budget,Storage=new(){CheckpointOnClose=false}});using var s=db.Prepare(sql).Statement!;
        long baseline=GC.GetTotalMemory(true),peak=baseline;object? borrowers=null;int rows=0;ResultCode code;
        while((code=s.Step())==ResultCode.Row)if(rows++%2048==0){peak=Math.Max(peak,GC.GetTotalMemory(true));borrowers??=MemoryState(db);}
        if(code!=ResultCode.Done)throw new Exception(db.LastError?.Message);s.Reset();
        return new{sampledRetainedHeapIncreaseBytes=Math.Max(0,peak-baseline),sampleIntervalRows=2048,firstRowBorrowers=borrowers,afterReset=MemoryState(db),note="Untimed fresh-connection forced-GC samples at first row and each 2048 rows; lower bound on peak, not pool high-water."};
    }
    internal static object MemoryState(Database db)
    {
        List<object> tables=[];
        if(Member(db,"_virtualTables") is IDictionary resolved)foreach(DictionaryEntry entry in resolved)
        {
            var table=Member(Member(entry.Value,"Virtual"),"Table");if(table is null)continue;var reads=Member(table,"_reads5");var reader=Member(reads,"_reader");var source=Member(reader,"Source");
            tables.Add(new{module=table.GetType().Name,decodedEstimatedBytes=Member(reads,"EstimatedBytes"),decodedEntries=Member(reads,"Count"),fts4DecodedEstimatedBytes=Member(table,"_readBytes4"),fts4DecodedEntries=(Member(table,"_reads4") as ICollection)?.Count,fts4SimpleRowBytes=Member(table,"_simpleRowBytes4"),fts4SimpleRowCount=(Member(table,"_simpleRows4") as Array)?.Length,encodedBytes=Member(source,"_bytes"),reverseOffsetBytes=Member(source,"_reverseBytes"),splitEntries=(Member(source,"_splits") as ICollection)?.Count,tombstonePages=(Member(reader,"_tombstones") as ICollection)?.Count,segmentMetadataEntries=(Member(Member(reader,"_structure"),"Segments") as ICollection)?.Count,writeViewEstimatedBytes=Member(table,"_writeCacheBytes") is long charge && charge!=long.MaxValue?(long?)charge:null,writeViewUnbudgeted=Member(table,"_writeCacheBytes") is long sentinel && sentinel==long.MaxValue,writeDocuments=(Member(Member(table,"_index"),"Documents") as ICollection)?.Count,pendingEstimatedBytes=Member(table,"_pendingBytes"),undoEntries=(Member(table,"_pendingUndo") as ICollection)?.Count,pendingSavepoints=(Member(table,"_savepoints") as ICollection)?.Count,rtreeCachedNodes=(Member(table,"_readNodes") as ICollection)?.Count});
        }
        var memory=EngineInfo.GetMemoryStatus();
        return new{tables,activeBorrowingTables=(Member(db,"_virtualReaders") as ICollection)?.Count,
            trackedRentedBufferBytes=memory.TrackedBufferBytes,trackedBufferLifetimePeakSumBytes=memory.TrackedBufferPeakBytes,
            untrackedArrayPoolRetainedBytes=(long?)null,
            memoryScope="Process live ResourceBudget objects: rented buffer capacity and sum of their lifetime peaks, not simultaneous peak, all heap, or free ArrayPool inventory. Forced GC releases prior dead budgets."};
    }
    internal static void Write(string root,string output,string kind,List<object> measurements,string method)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        File.WriteAllText(output,JsonSerializer.Serialize(new{kind,measuredAtUtc=DateTimeOffset.UtcNow,sqliteSourceId=EngineInfo.SqliteSourceId,managedAssemblySha256=M15QueryDiagnostics.Hash(typeof(Database).Assembly.Location),harnessSha256=M15QueryDiagnostics.Hash(typeof(M15ExtensionsDiagnostics).Assembly.Location),nativeHelperSha256=M15QueryDiagnostics.Hash(Path.Combine(root,(OperatingSystem.IsWindows() ? "artifacts/native/m15-diagnostics/pumadb_m15_diagnostics.dll" : OperatingSystem.IsLinux() ? "artifacts/native/m15-diagnostics/libpumadb_m15_diagnostics.so" : "artifacts/native/m15-diagnostics/libpumadb_m15_diagnostics.dylib"))),tieredCompilation=Environment.GetEnvironmentVariable("DOTNET_TieredCompilation"),method,measurements},new JsonSerializerOptions{WriteIndented=true})+"\n");
    }
    internal static double Median(IEnumerable<double> values)=>M15QueryDiagnostics.Median(values);
    private static double Quantile(IEnumerable<double> values,double q){var a=values.Order().ToArray();return a[(int)Math.Ceiling(a.Length*q)-1];}
}
