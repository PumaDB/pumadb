using PumaDB.Api;
using PumaDB.Schema;
using PumaDB.Sql;
using PumaDB.Values;

namespace PumaDB.Vm;

internal static partial class SqlSemanticValidator
{
    private static void AddSource(Database db,SqlNameScope scope,SelectSource source)
    {
        if(source.NestedColumns is { } columns)scope.AddRange(columns);
        else if(source.DisplayAlias is null)AddTable(db,scope,source.ResultTable is null?source.Resolved??db.ResolveTable(source.Name):new(source.Resolved?.Schema??db.Schema("main"),source.ResultTable),source.Alias);
        else
        {
            var original=new SqlNameScope();AddTable(db,original,source.ResultTable is null?source.Resolved??db.ResolveTable(source.Name):new(source.Resolved?.Schema??db.Schema("main"),source.ResultTable),source.DisplayAlias);
            foreach(var column in original.Columns)scope.Add(column with {Binding=new NameExpression([source.Alias,column.Name])});
        }
    }
    private static SelectPlan BindNestedFrom(Database db,SelectPlan plan,SqlNameScope scope,SqlNameScope? parent)
    {
        // select.c inserts each merged USING value before the left operand's
        // original columns. The originals remain addressable by table name,
        // but only the separate merged value expands in an unqualified star.
        var expressions=new List<SqlExpression>();var names=new List<string>();var symbols=new List<SqlColumnSymbol>();
        SqlExpression Add(SqlExpression expression)
        {int ordinal=expressions.Count;expressions.Add(expression);names.Add("column"+ordinal);return new LiteralExpression(SqlValue.FromInteger(ordinal));}
        var usingNames=new HashSet<string>(SchemaNames.Comparer);
        for(int i=0;i<plan.Sources.Length;i++)
        {
            var source=plan.Sources[i];
            string[] nextUsing=i+1<plan.Sources.Length?plan.Sources[i+1].Using:[];
            foreach(string name in nextUsing)
            {
                var joined=scope.SemanticState!.JoinColumns![name];
                symbols.Add(joined.Origin with
                {
                    Alias="(using)",Name=name,QualifiedOnly=!usingNames.Add(name),
                    Binding=Add(joined.Expression),UnqualifiedBinding=null,
                    Labels=SqlColumnLabels.Create(null,name)
                });
            }
            foreach(var column in scope.Columns)
            {
                string alias=column.Binding is NameExpression bound?bound.Parts[^2]:column.Alias??column.Table;
                if(!SchemaNames.Equal(alias,source.Alias))continue;
                SqlExpression raw=column.Binding??new NameExpression([column.Alias??column.Table,column.Name]);
                bool hidden=column.QualifiedOnly || source.Using.Contains(column.Name,SchemaNames.Comparer) || nextUsing.Contains(column.Name,SchemaNames.Comparer);
                var binding=Add(raw);
                symbols.Add(column with {Binding=binding,UnqualifiedBinding=column.Hidden && column.Ordinal<0?binding:null,QualifiedOnly=hidden});
            }
        }
        return BindSelect(db,plan with {Columns=expressions.ToArray(),Names=names.ToArray(),NestedColumns=symbols.ToArray()},scope,parent);
    }
}
