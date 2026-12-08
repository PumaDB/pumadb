using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Extensions;
using PumaDB.Sql;
using PumaDB.Values;

namespace PumaDB.SqliteParity;

internal sealed partial class TclWorker
{
    private void RegisterFtsRank(string name)
    {
        // test_func.c/rankfunc consumes the actual native-endian matchinfo
        // returned by the managed module, including malformed-blob errors.
        _callbacks[(name,"rank",-1)]=_databases[name].RegisterScalar("rank",-1,(context,args)=>
        {
            if(args.Length==0)throw FtsConfig.Error("wrong number of arguments to function rank()");
            var bytes=args[0].Cast(Affinity.Blob).Bytes;
            int count=bytes.Length/4,phrases=count>=2?BitConverter.ToInt32(bytes):0,columns=count>=2?BitConverter.ToInt32(bytes[4..]):0;
            if(count!=2+3L*columns*phrases || columns<0 || phrases<0)
                throw FtsConfig.Error("invalid matchinfo blob passed to function rank()");
            if(args.Length!=1L+columns)throw FtsConfig.Error("wrong number of arguments to function rank()");
            double score=0;
            for(int phrase=0;phrase<phrases;phrase++)for(int column=0;column<columns;column++)
            {
                int offset=(2+3*(phrase*columns+column))*4;
                int hits=BitConverter.ToInt32(bytes[offset..]),global=BitConverter.ToInt32(bytes[(offset+4)..]);
                if(hits>0)score+=(double)hits/global*args[column+1].ToReal();
            }
            context.SetResult(SqlValue.FromReal(score));
        });
        Send(new{kind="result",code=0});
    }

    private void RegisterFtsCountedString(string name)
    {
        _callbacks[(name,"str",1)]=_databases[name].RegisterScalar("str",1,(context,args)=>
        {
            if(args[0].Type==StorageClass.Null)return;
            var bytes=args[0].Cast(Affinity.Text).Bytes;int nul=bytes.IndexOf((byte)0);
            // f5tStrFunc returns a counted, unterminated copy. Supplying a span
            // of precisely that size exercises the same managed API boundary.
            context.SetResult(SqlValue.FromText(nul>=0?bytes[..nul]:bytes));
        });
        Send(new{kind="result",code=0});
    }

    private sealed class Fts4TermModule : VirtualTableModule
    {
        public override VirtualTable Connect(VirtualTableContext context,IReadOnlyList<string> arguments)
        {
            if(arguments.Count is not (1 or 2))throw FtsConfig.Error("wrong number of arguments to fts4term constructor");
            return new Fts4TermTable(context.Database,context.Schema,SqlText.UnquoteString(arguments[0]),
                arguments.Count==2?(int)SqlValue.FromText(arguments[1]).ToInteger():0);
        }
    }
    private sealed class Fts4TermTable(Database db,string schema,string name,int index) : VirtualTable
    {
        public override string Declaration=>"CREATE TABLE x(term,docid,col,pos)";
        public override void BestIndex(VirtualIndexInfo info)
            =>info.OrderByConsumed=info.OrderBy.Select((term,i)=>term.Column==i && !term.Descending).All(v=>v);
        public override VirtualTableCursor Open()=>new Fts4TermCursor(db,schema,name,index);
    }
    private sealed class Fts4TermCursor(Database db,string schema,string name,int index) : VirtualTableCursor
    {
        private readonly List<SqlValue[]> _rows=[];
        private int _at;
        public override bool Eof=>_at>=_rows.Count;
        public override long RowId=>_at+1;
        public override SqlValue Column(int ordinal)=>_rows[_at][ordinal];
        public override void Next()=>_at++;
        public override void Filter(int number,string? plan,IReadOnlyList<VirtualTableArgument> arguments)
        {
            _rows.Clear();_at=0;
            var table=db.ResolveTable(new(schema,name)).Virtual?.Table as FtsTable??throw FtsConfig.Error("no such fts4 table");
            // The original test module reads on-disk posting lists, not
            // retokenized content or a native bookkeeping connection.
            using var sql=new ShadowStore(db);
            var postings=Fts4Index.Load(sql,suffix=>ShadowStore.Name(schema,name+"_"+suffix),table.Config.Prefix.Length+1,table.Config.Descending);
            foreach(var term in postings.Terms.Where(t=>t.Key.Language==0 && t.Key.Index==index).OrderBy(t=>t.Key.Term,StringComparer.Ordinal))
            foreach(var row in term.Value)
            foreach(var position in row.Value.OrderBy(p=>p.Column).ThenBy(p=>p.Position))
                _rows.Add([SqlValue.FromText(FtsIndex.Bytes(term.Key.Term)),SqlValue.FromInteger(row.Key),SqlValue.FromInteger(position.Column),SqlValue.FromInteger(position.Position)]);
        }
        public override void Dispose()=>_rows.Clear();
    }
}
