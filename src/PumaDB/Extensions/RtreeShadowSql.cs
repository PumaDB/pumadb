using PumaDB.Api;
using System.Globalization;

namespace PumaDB.Extensions;

internal sealed partial class RtreeTable
{
    // rtree.c keeps an array of prepared shadow statements. ShadowStore owns
    // the prepared programs; keep direct bounded slots so each nested operation
    // need not hash its SQL again. Normal Step still reparses stale schemas.
    private enum ShadowStatement
    {
        Node, Rowid, Parent, MaximumNode, WriteNode, InsertRow, MoveRow,
        WriteParent, DeleteNode, DeleteParent, DeleteRow, Auxiliary, WriteAuxiliary, Count
    }
    private ShadowStore.ModuleQuery?[]? _shadowText;
    private ShadowStore.ModuleQuery ShadowSql(ShadowStatement statement)
    {
        if(_sqlName!=_name)_=Table("node");
        var texts=_shadowText??=new ShadowStore.ModuleQuery?[(int)ShadowStatement.Count];
        return texts[(int)statement]??=new(statement switch
        {
            ShadowStatement.Node=>"SELECT data FROM "+Table("node")+" WHERE nodeno=?1",
            ShadowStatement.Rowid=>"SELECT nodeno FROM "+Table("rowid")+" WHERE rowid=?1",
            ShadowStatement.Parent=>"SELECT parentnode FROM "+Table("parent")+" WHERE nodeno=?1",
            // nodeWrite lets INTEGER PRIMARY KEY allocation find the last key.
            // Read that key directly: a wrapped max forced a complete scan
            // and let application max/coalesce registrations affect allocation.
            ShadowStatement.MaximumNode=>"SELECT nodeno FROM "+Table("node")+" ORDER BY nodeno DESC LIMIT 1",
            ShadowStatement.WriteNode=>"INSERT OR REPLACE INTO "+Table("node")+" VALUES(?1,?2)",
            ShadowStatement.InsertRow=>"INSERT INTO "+Table("rowid")+" VALUES("+string.Join(',',Enumerable.Range(1,_columns.Length-2*_dimensions+1).Select(i=>"?"+i))+")",
            ShadowStatement.MoveRow=>"UPDATE "+Table("rowid")+" SET nodeno=?1 WHERE rowid=?2",
            ShadowStatement.WriteParent=>"INSERT OR REPLACE INTO "+Table("parent")+" VALUES(?1,?2)",
            ShadowStatement.DeleteNode=>"DELETE FROM "+Table("node")+" WHERE nodeno=?1",
            ShadowStatement.DeleteParent=>"DELETE FROM "+Table("parent")+" WHERE nodeno=?1",
            ShadowStatement.DeleteRow=>"DELETE FROM "+Table("rowid")+" WHERE rowid=?1",
            ShadowStatement.Auxiliary=>"SELECT * FROM "+Table("rowid")+" WHERE rowid=?1",
            ShadowStatement.WriteAuxiliary=>"UPDATE "+Table("rowid")+" SET "+string.Join(',',Enumerable.Range(0,_columns.Length-1-2*_dimensions).Select(i=>"a"+i+"=?"+(i+2)))+" WHERE rowid=?1",
            _=>throw new ArgumentOutOfRangeException(nameof(statement))
        });
    }

    // One immutable layout, independent of argument values and cursor owners.
    // A different plan replaces the cache; older cursors keep their own array.
    private string? _constraintPlan;
    private (int Column,VirtualConstraintOperator Op)[] _constraintLayout=[];
    private (int Column,VirtualConstraintOperator Op)[] ConstraintLayout(string? plan,int count)
    {
        if(_constraintPlan==plan)return _constraintLayout;
        var layout=string.IsNullOrEmpty(plan)?[]:new (int,VirtualConstraintOperator)[count];
        if(!string.IsNullOrEmpty(plan))
        {
            int i=0;var text=plan.AsSpan();
            foreach(var range in text.Split(','))
            {
                var part=text[range];int colon=part.IndexOf(':');
                layout[i++]=(int.Parse(part[..colon],CultureInfo.InvariantCulture),(VirtualConstraintOperator)int.Parse(part[(colon+1)..],CultureInfo.InvariantCulture));
            }
        }
        _constraintPlan=plan;return _constraintLayout=layout;
    }
}
