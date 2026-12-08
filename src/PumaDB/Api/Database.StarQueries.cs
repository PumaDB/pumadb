using System.Numerics;
using PumaDB.Schema;
using PumaDB.Sql;
using PumaDB.Vm;

namespace PumaDB.Api;

public sealed partial class Database
{
    private double[]? StarScanCosts(SelectPlan plan,SqlRow metadata)
    {
        int count=plan.Sources.Length;
        if(count<4 || plan.Where is null || !OptimizationEnabled(TestOptimizations.StarQuery) ||
            plan.Sources.Any(s=>s.Join is not ("INNER" or "COMMA") || s.ResultTable is not null ||
                s.Resolved is not {Virtual:null,View:null}))return null;
        // where.c/computeMxChoice protects a fact table with at least three
        // independently searchable dimensions. Raise only full-scan costs;
        // index probes, selectivity and execution behavior stay unchanged.
        var dimensions=new ulong[count];
        for(int dimension=0;dimension<count;dimension++)
        {
            var source=plan.Sources[dimension];var table=source.Resolved!;
            bool selfJoin=false;
            for(int i=0;i<count;i++)
                if(i!=dimension && ReferenceEquals(plan.Sources[i].Resolved!.Table,table.Table)){selfJoin=true;break;}
            if(selfJoin)continue;
            // Place this input last to reuse the normal affinity/collation
            // and availability proof for every potential dependency.
            var sources=(SelectSource[])plan.Sources.Clone();var parts=metadata.Parts.ToArray();
            for(int i=dimension;i<count-1;i++){sources[i]=sources[i+1];parts[i]=parts[i+1];}
            sources[^1]=source;parts[^1]=metadata.Parts[dimension];
            var candidate=plan with {Sources=sources,AccessPaths=null,
                BindingState=new(){MetadataSources=sources,Metadata=new(parts)}};
            foreach(var term in Constraints(candidate,count-1,plan.Where))
            {
                if(term.ChangesKeyAffinity || term.Values.Length!=1 ||
                    term.Operator is not ("=" or "==" or "IS" or ">" or ">=" or "<" or "<=") ||
                    StripCollation(term.Values[0]) is not NameExpression key)continue;
                int fact=QuerySource(key,plan);
                if(fact<0 || fact==dimension || !Searchable(term))continue;
                dimensions[fact]|=1UL<<dimension;
            }
            bool Searchable(QueryConstraint term)
            {
                if(source.IndexHint is null && !table.Table.WithoutRowid && StripCollation(term.Key) is NameExpression name)
                {
                    int column=name.ColumnIn(table.Table);
                    if(column>=0?column==table.Table.RowidAlias:name.Parts[^1].ToLowerInvariant() is "rowid" or "_rowid_" or "oid")return true;
                }
                if(source.NotIndexed && !table.Table.WithoutRowid)return false;
                IEnumerable<IndexDefinition> indexes=table.Schema.Catalog.Indexes.Values;
                if(table.Table.WithoutRowid)indexes=indexes.Append(table.Table.PlannerPrimaryIndex??=
                    SchemaCatalog.AutoIndexes(table.Table).Single(i=>i.PrimaryKey));
                foreach(var index in indexes)
                {
                    if(!SchemaNames.Equal(index.TableName,table.Table.Name) || index.WhereSql is not null ||
                        source.NotIndexed && !index.PrimaryKey || source.IndexHint is not null && !SchemaNames.Equal(source.IndexHint,index.Name))continue;
                    var layout=IndexLayout(index,table.Table);
                    if(layout.SearchTerms.Count==0 || term.Collation!=layout.Fields[0].Collation ||
                        !IndexMatches(layout.SearchTerms[0],term.Key,table,source))continue;
                    if(term.Operator is "=" or "==" or "IS" ||
                        !Statistics(table.Schema).Unordered.Contains(index.PrimaryKey && table.Table.WithoutRowid?table.Table.Name:index.Name))return true;
                }
                return false;
            }
        }
        double[]? costs=null;
        for(int fact=0;fact<count;fact++)
        {
            ulong mask=dimensions[fact];if(BitOperations.PopCount(mask)<3)continue;
            var table=plan.Sources[fact].Resolved!;
            // One native LogEst step is 2^(1/10). Our ordinary full-table
            // scan is normalized to N rows rather than native's 3*N cost.
            double minimum=Statistics(table.Schema).Tables.GetValueOrDefault(table.Table.Name,1_000_000)*1.0717734625362931;
            costs??=new double[count];
            for(int dimension=0;dimension<count;dimension++)
                if((mask&(1UL<<dimension))!=0)costs[dimension]=Math.Max(costs[dimension],minimum);
        }
        return costs;
    }
}
