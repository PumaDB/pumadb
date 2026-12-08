using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Sql;
using PumaDB.Values;

namespace PumaDB.SqliteParity;

internal sealed partial class TclWorker
{
    private sealed class TclSchemaModule(TclWorker worker):VirtualTableModule
    {
        public override VirtualTable Connect(VirtualTableContext context,IReadOnlyList<string> arguments)
        {
            if(arguments.Count!=1)throw new InvalidDataException("Unmapped Tcl module arguments");
            var answer=worker.Callback(new {kind="function",callback=SqlText.UnquoteIdentifier(arguments[0]),args=new[]{Cell.From("xConnect")}});
            if(answer.TryGetProperty("error",out var error))throw new EngineException(ResultCode.Error,error.GetString()!);
            return new TclSchemaTable(TclValue(System.Text.Json.JsonSerializer.Deserialize<Cell>(answer.GetProperty("value"),worker._json)!).GetText());
        }
    }
    private sealed class TclSchemaTable(string declaration):VirtualTable
    {
        public override string Declaration=>declaration;
        public override void BestIndex(VirtualIndexInfo info)=>throw new InvalidDataException("Tcl schema fixture does not map query planning");
        public override VirtualTableCursor Open()=>throw new InvalidDataException("Tcl schema fixture does not map scans");
        // test_bestindex.c has no xRename hook, so only the catalog changes.
        public override void Rename(string name){ }
    }

    // test8.c/echoDeclareVtab copies the backing table's actual declaration.
    // The reviewed schema/count fixtures use its ordinary backing-table scan
    // and non-pattern rename. Mutation, pattern and callback-log tests still
    // require their own helper mappings.
    internal sealed class SchemaEchoModule(bool indexed=false):VirtualTableModule
    {
        internal Action<int,string?,IReadOnlyList<VirtualTableArgument>>? Filtered;
        internal Action? RowRead;
        public override VirtualTable Connect(VirtualTableContext context,IReadOnlyList<string> arguments)
        {
            if(arguments.Count!=1)throw new EngineException(ResultCode.Error,"M19 echo schema fixture requires one backing table");
            string backing=SqlText.UnquoteIdentifier(arguments[0]);
            if(backing.StartsWith('*'))throw new EngineException(ResultCode.Error,"M19 echo pattern fixture requires a separate helper mapping");
            var rows=context.Database.Query("SELECT sql FROM sqlite_schema WHERE type='table' AND name=?",SqlValue.FromText(backing));
            if(rows.Count!=1)throw new EngineException(ResultCode.Error,"echo backing table is missing");
            if(indexed)return new IndexedEchoTable(context.Database,rows[0][0].GetText(),backing,this);
            return new SchemaEchoTable(context.Database,rows[0][0].GetText(),"SELECT rowid,* FROM \""+context.Schema.Replace("\"","\"\"",StringComparison.Ordinal)+"\".\""+backing.Replace("\"","\"\"",StringComparison.Ordinal)+"\"");
        }
    }
    private sealed class IndexedEchoTable:VirtualTable
    {
        private readonly Database _database;
        private readonly string _declaration,_backing;
        private readonly string[] _columns;
        private readonly HashSet<int> _indexed=[];
        private readonly SchemaEchoModule _observer;
        internal IndexedEchoTable(Database database,string declaration,string backing,SchemaEchoModule observer)
        {
            _database=database;_declaration=declaration;_backing="'"+backing.Replace("'","''",StringComparison.Ordinal)+"'";_observer=observer;
            _columns=database.Query("PRAGMA table_info("+_backing+")").Select(r=>r[1].GetText()).ToArray();
            foreach(var index in database.Query("PRAGMA index_list("+_backing+")"))
            {
                var fields=database.Query("PRAGMA index_info('"+index[1].GetText().Replace("'","''",StringComparison.Ordinal)+"')");
                if(fields.Count!=0 && fields[0][1].Integer>=0)_indexed.Add((int)fields[0][1].Integer);
            }
        }
        public override string Declaration=>_declaration;
        public override void BestIndex(VirtualIndexInfo info)
        {
            string sql="SELECT rowid";
            for(int i=0;i<_columns.Length;i++)sql+=", "+((info.ColumnsUsed&(1UL<<Math.Min(63,i)))!=0?_columns[i]:"NULL");
            sql+=" FROM "+_backing;int argument=0;
            foreach(var constraint in info.Constraints)
            {
                if(!constraint.Usable || constraint.Column>=0 && !_indexed.Contains(constraint.Column))continue;
                string? op=constraint.Operator switch
                {
                    VirtualConstraintOperator.Equal=>"=",VirtualConstraintOperator.LessThan=>"<",VirtualConstraintOperator.GreaterThan=>">",
                    VirtualConstraintOperator.LessOrEqual=>"<=",VirtualConstraintOperator.GreaterOrEqual=>">=",_=>null
                };
                if(op is null)continue;
                sql+=(argument==0?" WHERE ":" AND ")+(constraint.Column<0?"rowid":_columns[constraint.Column])+" "+op+" ?";
                constraint.ArgumentIndex=++argument;constraint.Omit=true;
            }
            if(info.OrderBy is [{ } order] && (order.Column<0 || _indexed.Contains(order.Column)))
            {
                sql+=" ORDER BY "+(order.Column<0?"rowid":_columns[order.Column])+(order.Descending?" DESC":" ASC");
                info.OrderByConsumed=true;
            }
            long rows=_database.Query("SELECT count(*) FROM "+_backing)[0][0].Integer;
            info.EstimatedCost=argument==0?rows:rows==0?info.EstimatedCost:Math.Floor(Math.Log2(rows));
            info.IndexString=sql;info.IndexNumber=EchoHash(sql);
        }
        public override VirtualTableCursor Open()=>new EchoCursor(_database,null,_observer);
        public override void Rename(string name){ }
    }
    private static int EchoHash(string sql)
    {
        uint hash=0;foreach(byte value in System.Text.Encoding.UTF8.GetBytes(sql))hash=unchecked((hash<<3)+value);
        return (int)(hash&0x7fffffff);
    }
    private sealed class SchemaEchoTable(Database database,string declaration,string scan):VirtualTable
    {
        public override string Declaration=>declaration;
        public override void BestIndex(VirtualIndexInfo info){info.IndexString=scan;}
        public override VirtualTableCursor Open()=>new EchoCursor(database,scan);
        public override void Rename(string name){ } // test8.c changes only pattern-backed table names.
    }
    private sealed class EchoCursor(Database database,string? scan,SchemaEchoModule? observer=null):VirtualTableCursor
    {
        private Statement? _statement;
        public override bool Eof=>_statement is null;
        public override long RowId=>_statement!.GetInt64(0);
        public override SqlValue Column(int ordinal)=>_statement!.CopyValue(ordinal+1);
        public override void Filter(int indexNumber,string? indexString,IReadOnlyList<VirtualTableArgument> arguments)
        {
            if(scan is not null?(arguments.Count!=0 || indexNumber!=0 || indexString!=scan):
                indexString is null || indexNumber!=EchoHash(indexString))throw new EngineException(ResultCode.Error,"Unmapped echo scan plan");
            observer?.Filtered?.Invoke(indexNumber,indexString,arguments);
            Dispose();var prepared=database.Prepare(indexString!);
            _statement=prepared.Statement??throw new EngineException(prepared.Code,database.LastError?.Message??"Echo preparation failed");
            for(int i=0;i<arguments.Count;i++)_statement.BindValue(i+1,arguments[i].Value);
            Next();
        }
        public override void Next()
        {
            if(_statement is null)return;
            var result=_statement.Step();
            if(result==ResultCode.Row){observer?.RowRead?.Invoke();return;}
            string? message=database.LastError?.Message;Dispose();
            if(result!=ResultCode.Done)throw new EngineException(result,message??"Echo scan failed");
        }
        public override void Dispose(){_statement?.Dispose();_statement=null;}
    }
}
