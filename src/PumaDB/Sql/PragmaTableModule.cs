using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Values;
using PumaDB.Vm;

namespace PumaDB.Sql;

internal sealed class PragmaTableModule(RuntimeCatalog.PragmaInfo info):VirtualTableModule
{
    public override bool EponymousOnly=>true;
    internal static bool TryCreate(string name,out VirtualTableModule? module)
    {
        var info=name.StartsWith("pragma_",StringComparison.OrdinalIgnoreCase)?RuntimeCatalog.Pragma(name[7..]):null;
        module=info?.TableValued==true?new PragmaTableModule(info):null;return module is not null;
    }
    public override VirtualTable Connect(VirtualTableContext context,IReadOnlyList<string> arguments)=>new Table(context.Database,info);
    private sealed class Table(Database db,RuntimeCatalog.PragmaInfo info):VirtualTable
    {
        internal override bool UsesManagedCallbacks=>false;
        internal override bool ReuseCursor=>true;
        public override string Declaration=>"CREATE TABLE x("+string.Join(',',info.Columns.Select(c=>"\""+c+"\""))+(info.HasArgument?",arg HIDDEN":"")+(info.HasSchema?",schema HIDDEN":"")+")";
        public override bool Innocuous=>true;
        public override void BestIndex(VirtualIndexInfo index)
        {
            int hidden=info.Columns.Length,arg=0;index.EstimatedCost=1;
            for(int column=hidden;column<hidden+(info.HasArgument?1:0)+(info.HasSchema?1:0);column++)
            {
                VirtualConstraint? found=null;
                foreach(var c in index.Constraints)if(c.Column==column && c.Operator==VirtualConstraintOperator.Equal)
                {if(!c.Usable)throw new EngineException(ResultCode.Constraint,"PRAGMA constraint is not usable");found=c;}
                if(found is not null){found.ArgumentIndex=++arg;found.Omit=true;index.IndexNumber|=1<<(column-hidden);index.EstimatedCost=20;index.EstimatedRows=20;}
                else if(column==hidden){index.EstimatedCost=int.MaxValue;index.EstimatedRows=int.MaxValue;}
            }
        }
        public override VirtualTableCursor Open()=>new Cursor(db,info);
    }
    private sealed class Cursor(Database db,RuntimeCatalog.PragmaInfo info):ReusableVirtualTableCursor
    {
        private List<SqlValue[]> _rows=[];
        private readonly SqlValue[] _hidden=new SqlValue[(info.HasArgument?1:0)+(info.HasSchema?1:0)];
        private int _row;
        public override bool Eof=>_row>=_rows.Count;
        public override long RowId=>_row+1;
        internal override void FilterValues(int indexNumber,string? indexString,ReadOnlySpan<SqlValue> arguments)
        {
            Reset();int arg=0;for(int i=0;i<_hidden.Length;i++)if((indexNumber&(1<<i))!=0)_hidden[i]=arguments[arg++].Cast(Affinity.Text).OwnedCopy();
            string? schema=info.HasSchema && _hidden[^1].Type!=StorageClass.Null?_hidden[^1].GetText():null;
            SqlExpression? value=info.HasArgument && _hidden[0].Type!=StorageClass.Null?new LiteralExpression(_hidden[0]):null;
            // pragmaVtabFilter prepares an internal PRAGMA on each filter.
            // Its authorization must run even when metadata/cursors are reused.
            if(db.Authorizer is not null)
            {
                var decision=db.InvokeAuthorizer(new("PRAGMA",info.Name,value is null?null:_hidden[0].GetText(),schema??"main"));
                if(decision==AuthorizationResult.Deny)throw new EngineException(ResultCode.Authorization,"not authorized");
                if(decision==AuthorizationResult.Ignore)return;
            }
            _rows=db.ExecutePragma(new(new(schema,info.Name),value),[]);_row=0;
        }
        public override SqlValue Column(int ordinal)=>ordinal<info.Columns.Length?_rows[_row][ordinal]:_hidden[ordinal-info.Columns.Length];
        public override void Next()=>_row++;
        internal override void Reset(){_rows=[];_row=0;Array.Clear(_hidden);}
    }
}
