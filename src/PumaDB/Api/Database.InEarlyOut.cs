using PumaDB.Sql;
using PumaDB.Storage;
using PumaDB.Values;

namespace PumaDB.Api;

public sealed partial class Database
{
    private static IndexInEarlyOut? CreateInEarlyOut(QueryAccess path)
    {
        if(path.Index is null || path.Equality.Length<2 || path.SkipColumns!=0 || path.OrderedPrefixes)return null;
        bool suffix=false;
        for(int i=0;i<path.Equality.Length;i++)
        {
            var term=path.Equality[i];
            if(term.Query is not null || term.EnforcedTerm is InExpression {Operand:RowExpression})return null;
            // Skipping probes must not skip callback, subquery or error
            // evaluation. Other RHS forms retain their existing loop contract.
            foreach(var expression in term.Values)
                if(expression is not (LiteralExpression or ParameterExpression))return null;
            suffix|=i>0 && term.Values.Length>1;
        }
        return suffix?new(path):null;
    }

    private sealed class IndexInEarlyOut(QueryAccess path)
    {
        private BtreeDatabase.IndexReadCursor? _cursor;
        internal int SeekHit;

        internal void Begin(int prefixLength)=>SeekHit=Math.Min(SeekHit,prefixLength);

        internal bool MayMatch(SqlValue[] prefix)
        {
            // wherecode.c's SeekHit/IfNoHope checks a shorter key only after
            // a full-key miss. Matching inputs need no extra cursor or seek.
            if(SeekHit>=prefix.Length)return true;
            var tree=path.Table!.Schema.Tree;
            var cursor=_cursor??=tree.CreateIndexReadCursor(path.Index!.RootPage,path.Fields);
            if(!cursor.Seek(prefix) || BtreeRecordComparer.CompareValidatedValues(
                cursor.CurrentRecord(),prefix,path.Fields,tree.Encoding,prefixOnly:true)!=0)return false;
            SeekHit=prefix.Length;
            return true;
        }
    }
}
