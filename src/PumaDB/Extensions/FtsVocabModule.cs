using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Sql;
using PumaDB.Values;
namespace PumaDB.Extensions;
internal sealed class FtsVocabModule:VirtualTableModule
{
    public override VirtualTable Connect(VirtualTableContext context,IReadOnlyList<string> arguments)
    {
        if(arguments.Count!=2 && (arguments.Count!=3 || !context.Schema.Equals("temp",StringComparison.OrdinalIgnoreCase)))throw FtsConfig.Error("wrong number of vtable arguments");var args=arguments.Select(SqlText.UnquoteString).ToArray();string kind=args[^1].ToLowerInvariant();if(kind is not ("row" or "col" or "instance"))throw FtsConfig.Error("fts5vocab: unknown table type: '"+args[^1]+"'");
        return new VocabTable(context.Database,args.Length==2?context.Schema:args[0],args[^2],kind);
    }
    private sealed class VocabTable(Database db,string schema,string name,string kind):VirtualTable
    {
        public override string Declaration=>kind switch{"row"=>"CREATE TABLE x(term,doc,cnt)","col"=>"CREATE TABLE x(term,col,doc,cnt)",_=>"CREATE TABLE x(term,doc,col,offset)"};
        public override void BestIndex(VirtualIndexInfo info)
        {
            List<string> ops=[];foreach(var c in info.Constraints)if(c.Usable && c.Column==0 && c.Collation.Equals("BINARY",StringComparison.OrdinalIgnoreCase) && c.Operator is VirtualConstraintOperator.Equal or VirtualConstraintOperator.GreaterOrEqual or VirtualConstraintOperator.GreaterThan or VirtualConstraintOperator.LessOrEqual or VirtualConstraintOperator.LessThan){c.ArgumentIndex=ops.Count+1;c.Omit=true;ops.Add(((int)c.Operator).ToString());}info.IndexString=string.Join(',',ops);info.EstimatedCost=ops.Count==0?1000:10;
            info.OrderByConsumed=info.OrderBy.Count==1 && info.OrderBy[0].Column==0 && !info.OrderBy[0].Descending;
        }
        public override VirtualTableCursor Open()=>new VocabCursor(db,schema,name,kind);
    }
    private sealed class VocabCursor(Database db,string schema,string name,string kind):VirtualTableCursor
    {
        private readonly List<SqlValue[]> _rows=[];private int _at;
        private FtsTable? _table;private ulong _revision;
        public override bool Eof=>_at>=_rows.Count;
        public override long RowId=>_at+1;
        public override SqlValue Column(int ordinal)=>_rows[_at][ordinal];
        public override void Next()
        {
            // sqlite3Fts5StructureTest watches the published structure.
            // Pending writes alone do not invalidate an existing scan.
            if(_table?.VocabularyRevision5!=_revision)throw new EngineException(ResultCode.Abort,"query aborted");
            _at++;
        }
        private static SqlValue I(long value)=>SqlValue.FromInteger(value);
        public override void Filter(int indexNumber,string? indexString,IReadOnlyList<VirtualTableArgument> args)
        {
            _rows.Clear();_at=0;FtsTable? table;
            try
            {
                var target=db.ResolveTable(new(schema,name)).Virtual?.Table;
                if(target is VocabTable)throw FtsConfig.Error("SQL logic error");
                table=target as FtsTable;
            }
            catch(EngineException error)when(error.Code==ResultCode.Error && error.Message.StartsWith("no such table: ",StringComparison.Ordinal))
            {throw FtsConfig.Error("no such fts5 table: "+schema+"."+name);}
            if(table is null || !table.Config.Five)throw FtsConfig.Error("no such fts5 table: "+schema+"."+name);
            _table=table;_revision=table.VocabularyRevision5;
            var ops=string.IsNullOrEmpty(indexString)?[]:indexString.Split(',').Select(s=>(VirtualConstraintOperator)int.Parse(s)).ToArray();
            foreach(var entry in table.VocabularyIndex(kind=="row").Terms.Where(p=>p.Key.Index==0 && p.Value.Count>0).OrderBy(p=>p.Key.Term,StringComparer.Ordinal))
            {
                var term=SqlValue.FromText(FtsIndex.Bytes(entry.Key.Term));bool pass=true;
                for(int i=0;i<ops.Length;i++){var value=args[i].Value;if(value.Type==StorageClass.Null){pass=false;break;}int cmp=SqlValue.Compare(term,value);pass&=ops[i] switch{VirtualConstraintOperator.Equal=>cmp==0,VirtualConstraintOperator.GreaterThan=>cmp>0,VirtualConstraintOperator.GreaterOrEqual=>cmp>=0,VirtualConstraintOperator.LessThan=>cmp<0,VirtualConstraintOperator.LessOrEqual=>cmp<=0,_=>true};}if(!pass)continue;
                bool none=table.Config.Detail=="none",full=table.Config.Detail=="full";var docs=entry.Value;
                if(kind=="row")_rows.Add([term,I(docs.Count),full?I(docs.Values.Sum(p=>p.Count)):SqlValue.Null]);
                else if(kind=="col")
                {
                    if(none)_rows.Add([term,SqlValue.Null,I(docs.Count),SqlValue.Null]);
                    else for(int col=0;col<table.Count;col++){int count=docs.Values.Count(p=>p.Any(p=>p.Column==col));if(count>0)_rows.Add([term,SqlValue.FromText(table.Config.Columns[col]),I(count),full?I(docs.Values.Sum(p=>p.Count(p=>p.Column==col))):SqlValue.Null]);}
                }
                else foreach(var (id,positions) in docs)foreach(var pos in positions.OrderBy(p=>p.Column).ThenBy(p=>p.Position))_rows.Add([term,I(id),none?SqlValue.Null:SqlValue.FromText(table.Config.Columns[pos.Column]),full?I(pos.Position):SqlValue.Null]);
            }
        }
        public override void Dispose(){_rows.Clear();_table=null;}
    }
}
