using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Extensions;
using PumaDB.Sql;
using PumaDB.Values;

namespace PumaDB.SqliteParity;

internal sealed partial class TclWorker
{
    // src/test_fs.c's read-only file-content table. The source owns the files
    // and backing rows; the fixture reads those bytes through the managed API.
    private sealed class FtsContentFileModule : VirtualTableModule
    {
        public override VirtualTable Connect(VirtualTableContext context,IReadOnlyList<string> arguments)
        {
            if(arguments.Count!=1)throw FtsConfig.Error("wrong number of arguments");
            return new FtsContentFileTable(context.Database,ShadowStore.Name(context.Schema,SqlText.UnquoteIdentifier(arguments[0])));
        }
    }
    private sealed class FtsContentFileTable(Database db,string backing) : VirtualTable
    {
        public override string Declaration=>"CREATE TABLE x(path TEXT,data TEXT)";
        public override void BestIndex(VirtualIndexInfo info)
        {
            foreach(var constraint in info.Constraints)
            {
                if(!constraint.Usable || constraint.Column!=-1 || constraint.Operator!=VirtualConstraintOperator.Equal)continue;
                constraint.ArgumentIndex=1;info.IndexNumber=1;info.EstimatedCost=1;break;
            }
        }
        public override VirtualTableCursor Open()=>new FtsContentFileCursor(db,backing);
    }
    private sealed class FtsContentFileCursor(Database db,string backing) : VirtualTableCursor
    {
        private IReadOnlyList<SqlValue[]> _rows=[];
        private int _at;
        public override bool Eof=>_at==_rows.Count;
        public override long RowId=>_rows[_at][0].ToInteger();
        public override void Next()=>_at++;
        public override void Filter(int number,string? plan,IReadOnlyList<VirtualTableArgument> arguments)
        {
            if(number is not (0 or 1) || arguments.Count!=number)throw new InvalidDataException("Invalid file-content plan");
            _at=0;
            _rows=number==0?db.Query("SELECT * FROM "+backing):db.Query("SELECT * FROM "+backing+" WHERE rowid=?",arguments[0].Value);
        }
        public override SqlValue Column(int ordinal)
        {
            if(ordinal==0)return _rows[_at][0];
            string path=_rows[_at][1].GetText();
            try
            {
                byte[] bytes=File.ReadAllBytes(path);int nul=Array.IndexOf(bytes,(byte)0);
                return SqlValue.FromText(nul<0?bytes:bytes.AsSpan(0,nul));
            }
            catch(IOException){throw new EngineException(ResultCode.IoError,"disk I/O error");}
        }
        public override void Dispose()=>_rows=[];
    }
}
