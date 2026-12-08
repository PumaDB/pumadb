using PumaDB.Schema;
using PumaDB.Sql;

namespace PumaDB.Api;

public sealed partial class Database
{
    private static bool IndexAffectedByUpdate(IndexDefinition index,TableDefinition table,string[] assigned)
    {
        if(table.WithoutRowid)return true;
        // update.c uses syntactic SET membership, not old/new value equality:
        // assigning a key to itself still evaluates its deterministic function.
        var dependencies=IndexReferencedColumns(index,IndexLayout(index,table));
        foreach(string name in assigned)
        {
            if(IsRowid(table,name))return true;
            int column=table.FindColumn(name);
            if(column<0 || dependencies[column])return true;
        }
        return false;
    }

    internal static bool[] IndexReferencedColumns(IndexDefinition index, IndexStorageLayout layout)
    {
        if(layout.ReferencedColumns is { } cached)return cached;
        var table=layout.Table;
        var columns=new bool[table.Columns.Count+1];
        // The storage layout is tied to this exact schema/table generation.
        // Cache syntax dependencies only, never function registrations or
        // expression results. Generated columns include their input closure.
        void Column(int ordinal)
        {
            if(ordinal<0 || ordinal>=columns.Length){Array.Fill(columns,true);return;}
            if(columns[ordinal])return;
            columns[ordinal]=true;
            if(ordinal<table.Columns.Count && table.Columns[ordinal].GeneratedSql is { } generated)Visit(Parse(generated));
        }
        void Visit(SqlExpression expression)
        {
            if(expression is NameExpression name)
            {
                int ordinal=name.ColumnIn(table);
                if(ordinal<0 && IsRowid(table,name.Parts[^1]))ordinal=table.Columns.Count;
                Column(ordinal);
            }
            foreach(var child in QueryChildren(expression))Visit(child);
        }
        foreach(var term in index.Terms)
        {
            if(term.ColumnName is { } name)Column(table.FindColumn(name));
            else Visit(Parse(term.ExpressionSql));
        }
        if(index.WhereSql is { } predicate)Visit(Parse(predicate));
        foreach(int ordinal in layout.RecordColumns)if(ordinal>=0)Column(ordinal);
        if(!table.WithoutRowid)Column(table.RowidAlias>=0?table.RowidAlias:table.Columns.Count);
        return layout.ReferencedColumns=columns;

        static SqlExpression Parse(string sql)
        {var parsed=SqlParser.ParseForExecution("SELECT "+sql);int at=1;return ExpressionParser.Parse(parsed.Tokens,ref at);}
    }
}
