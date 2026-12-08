using System.Globalization;
using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Sql;
using PumaDB.Values;

namespace PumaDB.SqliteParity;

internal sealed partial class TclWorker
{
    private SqlValue EchoControl(params string[] arguments)
    {
        var answer = Callback(new {kind="function",callback="m19_echo_control",args=arguments.Select(Cell.From).ToArray()});
        TclQueryModule.Check(answer);
        return TclValue(JsonSerializer.Deserialize<Cell>(answer.GetProperty("value"),_json)!);
    }

    // test8.c's writable echo helper, independent of the smaller older
    // schema/count fixture. All callbacks and backing statements are real;
    // Tcl retains the original error injection and event-log ownership.
    private sealed class EchoFixtureModule(TclWorker worker, string module) : VirtualTableModule
    {
        public override VirtualTable Create(VirtualTableContext context, IReadOnlyList<string> arguments) => Construct(context, arguments, true);
        public override VirtualTable Connect(VirtualTableContext context, IReadOnlyList<string> arguments) => Construct(context, arguments, false);
        private VirtualTable Construct(VirtualTableContext context, IReadOnlyList<string> arguments, bool create)
        {
            worker.EchoControl(new[] {"log",create?"xCreate":"xConnect",module,context.Schema,context.Name}.Concat(arguments).ToArray());
            if (arguments.Count == 0) throw new EngineException(ResultCode.Error,"vtable constructor did not declare schema: "+context.Name);
            string backing = SqlText.UnquoteIdentifier(arguments[0]);
            bool pattern = backing.StartsWith('*');
            if(pattern)backing=context.Name+backing[1..];
            var rows=context.Database.Query("SELECT sql FROM sqlite_schema WHERE type='table' AND name=?",SqlValue.FromText(backing));
            if(rows.Count!=1)throw new EngineException(ResultCode.Error,"vtable constructor failed: "+context.Name);
            string declaration = rows[0][0].GetText();
            // test8.c declares the backing schema before looking up columns.
            // A failed declaration returns ERROR without a custom zErr string;
            // vtabCallConstructor then supplies this generic diagnostic.
            try { _ = PumaDB.Schema.TableDefinition.Parse(declaration); }
            catch (Exception error) when (error is SqlParseException or EngineException { Code: ResultCode.Error or ResultCode.Corrupt })
            { throw new EngineException(ResultCode.Error, "vtable constructor failed: " + context.Name, error); }
            string? log=create && arguments.Count==2?SqlText.UnquoteIdentifier(arguments[1]):null;
            if(log is not null)context.Database.Execute("CREATE TABLE "+Quote(log)+"(logmsg)");
            return new EchoFixtureTable(worker,context.Database,context.Name,backing,declaration,pattern,log);
        }
    }
    private static string Quote(string name)=>"'"+name.Replace("'","''",StringComparison.Ordinal)+"'";

    private sealed class EchoFixtureTable : VirtualTable
    {
        private readonly TclWorker _worker;
        internal readonly Database Database;
        private readonly string _declaration;
        private string _name;
        internal string Backing;
        private readonly bool _pattern;
        private readonly string? _log;
        private readonly string[] _columns;
        private readonly HashSet<int> _indexed=[];
        private bool _destroyed,_disposed;
        internal EchoFixtureTable(TclWorker worker,Database database,string name,string backing,string declaration,bool pattern,string? log)
        {
            _worker=worker;Database=database;_name=name;Backing=backing;_declaration=declaration;_pattern=pattern;_log=log;
            _columns=database.Query("PRAGMA table_info("+Quote(backing)+")").Select(r=>r[1].GetText()).ToArray();
            foreach(var index in database.Query("PRAGMA index_list("+Quote(backing)+")"))
            {
                var fields=database.Query("PRAGMA index_info("+Quote(index[1].GetText())+")");
                if(fields.Count!=0 && fields[0][1].Integer>=0)_indexed.Add((int)fields[0][1].Integer);
            }
        }
        public override string Declaration=>_declaration;
        public override bool ReadOnly=>false;
        internal void Check(string method)=>_worker.EchoControl("check",method,Backing);
        internal void Log(params string[] values)=>_worker.EchoControl(new[]{"log"}.Concat(values).ToArray());
        public override void BestIndex(VirtualIndexInfo info)
        {
            Check("xBestIndex");
            bool ignoreUsable=_worker.EchoControl("exists","echo_module_ignore_usable").ToInteger()!=0;
            bool useCost=_worker.EchoControl("exists","echo_module_cost").ToInteger()!=0;
            double cost=useCost?_worker.EchoControl("get","echo_module_cost").ToReal():0;
            long rows=useCost?0:Database.Query("SELECT count(*) FROM "+Quote(Backing))[0][0].Integer;
            string sql="SELECT rowid";
            for(int i=0;i<_columns.Length;i++)sql+=", "+((info.ColumnsUsed&(1UL<<Math.Min(63,i)))!=0?_columns[i]:"NULL");
            sql+=" FROM "+Quote(Backing);
            int argument=0;bool usesIndex=false;
            foreach(var c in info.Constraints)
            {
                if(!ignoreUsable && !c.Usable || c.Column>=0 && !_indexed.Contains(c.Column))continue;
                usesIndex=true;
                string? op=c.Operator switch
                {
                    VirtualConstraintOperator.Equal=>"=",VirtualConstraintOperator.LessThan=>"<",VirtualConstraintOperator.GreaterThan=>">",
                    VirtualConstraintOperator.LessOrEqual=>"<=",VirtualConstraintOperator.GreaterOrEqual=>">=",VirtualConstraintOperator.Like=>"like",
                    VirtualConstraintOperator.Glob=>"glob",VirtualConstraintOperator.Regexp=>"regexp",VirtualConstraintOperator.Match=>"LIKE",_=>null
                };
                if(op is null)continue;
                sql+=(argument==0?" WHERE ":" AND ")+(c.Column<0?"rowid":_columns[c.Column])+" "+op+
                    (c.Operator==VirtualConstraintOperator.Match?" (SELECT '%'||?||'%')":" ?");
                c.ArgumentIndex=++argument;c.Omit=true;
            }
            if(info.OrderBy is [{ } order] && (order.Column<0 || _indexed.Contains(order.Column)))
            {
                sql+=" ORDER BY "+(order.Column<0?"rowid":_columns[order.Column])+(order.Descending?" DESC":" ASC");
                info.OrderByConsumed=true;
            }
            Log("xBestIndex",sql);
            info.EstimatedCost=useCost?cost:!usesIndex?rows:rows==0?info.EstimatedCost:Math.Floor(Math.Log2(rows));
            info.IndexString=sql;info.IndexNumber=EchoHash(sql);
        }
        public override VirtualTableCursor Open(){Check("xOpen");return new EchoFixtureCursor(this);}
        public override long Update(VirtualTableUpdate update)
        {
            Check("xUpdate");
            var values=update.Values;
            string sql;
            List<SqlValue> parameters=[];
            if(update.Delete)
            {
                sql="DELETE FROM "+Quote(Backing)+" WHERE rowid=?";
                parameters.Add(SqlValue.FromInteger(update.OldRowId!.Value));
            }
            else if(update.OldRowId is long old)
            {
                sql="UPDATE "+Quote(Backing)+" SET rowid=?";
                parameters.Add(SqlValue.FromInteger(update.NewRowId??old));
                for(int i=0;i<values!.Count;i++)
                {
                    if(update.Unchanged?[i]==true)continue;
                    sql+=", "+Quote(_columns[i])+"=?";parameters.Add(values[i]);
                }
                sql+=" WHERE rowid=?";parameters.Add(SqlValue.FromInteger(old));
            }
            else
            {
                sql="INSERT INTO "+Quote(Backing)+"(rowid,"+string.Join(',',_columns.Select(Quote))+") VALUES("+
                    string.Join(',',Enumerable.Repeat("?",values!.Count+1))+")";
                parameters.Add(update.NewRowId is long rowid?SqlValue.FromInteger(rowid):SqlValue.Null);
                parameters.AddRange(values);
            }
            try { _ = Database.Query(sql,parameters.ToArray()); }
            // test8.c finalizes the backing statement with extended result
            // codes disabled, so its xUpdate returns the primary code.
            catch(EngineException e){throw new EngineException((ResultCode)((int)e.Code&255),"echo-vtab-error: "+e.Message);}
            return Database.LastInsertRowId;
        }
        private void Transaction(string method)
        {
            if(method!="xRollback")Check(method);
            Log(method,"echo("+Backing+")");
            if(method is "xBegin" or "xSync")_worker.EchoControl("transaction",method,Backing);
        }
        public override void Begin()=>Transaction("xBegin");
        public override void Sync()=>Transaction("xSync");
        public override void Commit()=>Transaction("xCommit");
        public override void Rollback()=>Transaction("xRollback");
        public override VirtualTableFunction? FindFunction(string name,int argumentCount)
        {
            if(name!="glob" || _worker.EchoControl("command","::echo_glob_overload").ToInteger()==0)return null;
            return values=>
            {
                var answer=_worker.Callback(new {kind="function",callback="::echo_glob_overload",args=values.Select(v=>Cell.From(v.GetText())).ToArray()});
                TclQueryModule.Check(answer);
                return SqlValue.FromText(TclValue(JsonSerializer.Deserialize<Cell>(answer.GetProperty("value"),_worker._json)!).GetText());
            };
        }
        public override void Rename(string name)
        {
            Check("xRename");
            if(_pattern)
            {
                string next=name+Backing[_name.Length..];
                // The C helper returns sqlite3_exec's code without copying
                // the backing statement's diagnostic into zErrMsg.
                try { Database.Execute("ALTER TABLE "+Quote(Backing)+" RENAME TO "+Quote(next)); }
                catch(EngineException e) { throw new EngineException(e.Code,"SQL logic error"); }
                Backing=next;_name=name;
            }
        }
        public override void Destroy()
        {
            Log("xDestroy");
            if(_log is not null)Database.Execute("DROP TABLE "+Quote(_log));
            _destroyed=true;
        }
        public override void Dispose(){if(!_disposed && !_destroyed)Log("xDisconnect");_disposed=true;}
    }
    private sealed class EchoFixtureCursor(EchoFixtureTable table):VirtualTableCursor
    {
        private Statement? _statement;
        public override bool Eof=>_statement is null;
        public override long RowId {get{table.Check("xRowid");return _statement!.GetInt64(0);}}
        public override SqlValue Column(int ordinal){table.Check("xColumn");return _statement?.CopyValue(ordinal+1)??SqlValue.Null;}
        public override void Filter(int indexNumber,string? indexString,IReadOnlyList<VirtualTableArgument> arguments)
        {
            table.Check("xFilter");
            if(indexString is null || indexNumber!=EchoHash(indexString))throw new InvalidDataException("Echo plan hash mismatch");
            table.Log(new[]{"xFilter",indexString}.Concat(arguments.Select(a=>a.Value.GetText().Split('\0')[0])).ToArray());
            Dispose();
            var prepared=table.Database.Prepare(indexString);
            _statement=prepared.Statement??throw new EngineException(prepared.Code,table.Database.LastError?.Message??"Echo prepare failed");
            for(int i=0;i<arguments.Count;i++)_statement.BindValue(i+1,arguments[i].Value);
            Next();
        }
        public override void Next()
        {
            table.Check("xNext");
            if(_statement is null)return;
            var code=_statement.Step();
            if(code==ResultCode.Row)return;
            string? error=table.Database.LastError?.Message;
            Dispose();
            if(code!=ResultCode.Done)throw new EngineException(code,error??"Echo step failed");
        }
        public override void Dispose(){_statement?.Dispose();_statement=null;}
    }
}
