using PumaDB.Api;
using PumaDB.Sql;
using PumaDB.Storage;
using PumaDB.Values;

namespace PumaDB.Vm;

internal static partial class ExpressionRuntime
{
    internal static Affinity InComparisonAffinity(Affinity? a,Affinity? b)
        =>a is Affinity.Integer or Affinity.Numeric or Affinity.Real || b is Affinity.Integer or Affinity.Numeric or Affinity.Real?Affinity.Numeric:
            a==Affinity.Text && b is null || b==Affinity.Text && a is null?Affinity.Text:Affinity.Blob;
    internal interface IInSet:IDisposable
    {
        bool? Contains(SqlValue[] row);
    }
    internal sealed class InSet:IInSet
    {
        private readonly Database _db;
        private readonly EphemeralKeySet _keys;
        private readonly EphemeralRowStore _rows;
        private readonly Affinity[] _affinity;
        private readonly BuiltinCollation[] _collations;
        private bool _hasNull;
        internal InSet(Database db,Affinity[] affinity,BuiltinCollation[] collations)
        {_db=db;_affinity=affinity;_collations=collations;_keys=new(collations,db.QueryMemoryBytes,db.Options.Vfs,db.QuerySpillReporter);_rows=new(db.QueryMemoryBytes,db.Options.Vfs);}
        private SqlValue[] Normalize(SqlValue[] row)
        {
            if(row.Length!=_affinity.Length)throw Error("row value misused");
            var key=new SqlValue[row.Length];for(int i=0;i<key.Length;i++)key[i]=row[i].ApplyAffinity(_affinity[i]);return key;
        }
        internal void Add(SqlValue[] row)
        {
            var key=Normalize(row);if(!_keys.Add(key))return;
            _hasNull|=key.Any(v=>v.Type==StorageClass.Null);_rows.Add(key);
        }
        public bool? Contains(SqlValue[] row)
        {
            if(_rows.Count==0)return false;
            var key=Normalize(row);bool nullLeft=key.Any(v=>v.Type==StorageClass.Null);
            if(!nullLeft && _keys.Contains(key))return true;
            if(!nullLeft && !_hasNull)return false;
            // expr.c's final NULL probe compares all non-NULL vector fields.
            // A partial NULL row need not make an otherwise unequal row unknown.
            foreach(var rhs in _rows)
            {
                bool possible=true;
                for(int i=0;i<key.Length;i++)
                    if(key[i].Type!=StorageClass.Null && rhs[i].Type!=StorageClass.Null && SqlValue.Compare(key[i],rhs[i],_collations[i])!=0){possible=false;break;}
                if(possible)return null;
            }
            return false;
        }
        public void Dispose(){try{_keys.Dispose();}finally{_db.Count(StatementStatus.SpillBytes,_rows.SpillBytes);_rows.Dispose();}}
    }
    private static SqlValue QueryIn(Database db,InExpression included,SelectPlan plan,SqlRow? row,SqlValue[] bindings,IReadOnlyList<SqlRow>? group)
    {
        var left=Vector(db,included.Operand,row,bindings,group);bool reusable=plan.CorrelationDepth==0 && db.QueryContext is not null;
        if(plan.Columns.Length!=left.Length)throw Error("row value misused");
        IInSet? set=null;
        if(reusable)db.QueryContext!.InSets.TryGetValue(included,out set);
        bool owned=false;
        try
        {
            if(set is null)
            {
                var affinities=new Affinity[left.Length];var collations=new BuiltinCollation[left.Length];
                for(int i=0;i<left.Length;i++)
                {
                    var lhs=included.Operand is SubqueryExpression query && left.Length>1?QueryField(query,i):VectorField(included.Operand,i,left.Length);
                    var rhs=QueryField(included.Query!,i);var a=AffinityOf(lhs,row);var b=AffinityOf(rhs,row);
                    affinities[i]=InComparisonAffinity(a,b);
                    collations[i]=ComparisonCollation(lhs,rhs,row);
                }
                set=left.Length==1?db.TryIndexedInSet(plan,affinities[0],collations[0]):null;
                if(set is null)
                {
                    var materialized=new InSet(db,affinities,collations);set=materialized;owned=true;
                    foreach(var values in db.InSourceRows(included.Query!,plan,bindings,row))materialized.Add(values);
                }
                else owned=true;
                if(reusable){db.QueryContext!.InSets.Add(included,set);owned=false;}
            }
            bool? result=set.Contains(left.ToArray());return Boolean(included.Negated?Negate(result):result);
        }
        finally{if(owned)set?.Dispose();}
    }
}
