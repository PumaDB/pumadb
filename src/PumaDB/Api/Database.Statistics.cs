using System.Runtime.CompilerServices;
using PumaDB.Core;
using PumaDB.Schema;
using PumaDB.Sql;
using PumaDB.Values;
using PumaDB.Vm;

namespace PumaDB.Api;

public sealed partial class Database
{
    internal sealed class PlannerStatistics
    {
        internal readonly Dictionary<string,double[]> Indexes=new(SchemaNames.Comparer);
        internal readonly Dictionary<string,double> Tables=new(SchemaNames.Comparer);
        internal readonly HashSet<string> Unordered=new(SchemaNames.Comparer),NoSkipScan=new(SchemaNames.Comparer);
        internal Dictionary<string,int>? TableSizes,IndexSizes;
    }
    private readonly HashSet<(DatabaseSchema,string)> _plannerUsedTables=[];
    private bool _automaticIndexes=true,_queryPlannerStability;
    private int _analysisLimit;
    public bool QueryPlannerStability
    {
        get {lock(Gate) return _queryPlannerStability;}
        set {lock(Gate) {if(_queryPlannerStability!=value) { _queryPlannerStability=value;SchemaVersion++; }}}
    }
    private PlannerStatistics Statistics(DatabaseSchema schema)
    {
        if(schema.PlannerStatistics is { } statistics) return statistics;
        statistics=new();
        if(schema.Catalog.Tables.TryGetValue("sqlite_stat1",out var table) && table.Columns.Count>=3)
        foreach(var values in table.WithoutRowid?ReadRows(new(schema,table)).Select(row=>row.Values):
            schema.Tree.ReadTable(table.RootPage).Select(row=>RecordCodec.Decode(row.Record,schema.Tree.Encoding)))
        {
            if(values.Length<3 || values[0].Type!=StorageClass.Text || values[2].Type!=StorageClass.Text) continue;
            string name=values[0].GetText(); string[] tokens=values[2].GetText().Split(' ',StringSplitOptions.RemoveEmptyEntries);
            var numbers=new List<double>(); foreach(string token in tokens) {if(!long.TryParse(token,out long n) || n<0) break;numbers.Add(Math.Max(1,n));}
            bool tableEntry=values[1].Type==StorageClass.Null;
            string index=tableEntry?name:values[1].GetText();
            foreach(string token in tokens)
            {
                // analyze.c accepts flag prefixes and ignores unrelated words.
                // Explicit sizes are uncommon; ordinary ANALYZE needs no size map.
                if(!tableEntry && token.StartsWith("unordered",StringComparison.Ordinal))statistics.Unordered.Add(index);
                else if(!tableEntry && token.StartsWith("noskipscan",StringComparison.Ordinal))statistics.NoSkipScan.Add(index);
                else if(token.StartsWith("sz=",StringComparison.Ordinal) && token.Length>3 && char.IsAsciiDigit(token[3]))
                {
                    int size=StatRowSize(token.AsSpan(3));
                    if(tableEntry)(statistics.TableSizes??=new(SchemaNames.Comparer))[name]=size;
                    else (statistics.IndexSizes??=new(SchemaNames.Comparer))[index]=size;
                }
            }
            if(numbers.Count==0) continue;
            if(tableEntry) statistics.Tables[name]=numbers[0];
            else
            {
                statistics.Indexes[index]=numbers.ToArray();
                if(schema.Catalog.Indexes.TryGetValue(index,out var definition) && definition.WhereSql is null || SchemaNames.Equal(index,name)) statistics.Tables[name]=numbers[0];
            }
        }
        // build.c/sqlite3DefaultRowEst prevents a small known table estimate
        // from hiding indexes with missing stat1 rows. Keep the default index
        // distinctness separate from real statistics (notably for skip-scan).
        foreach(var index in schema.Catalog.Indexes.Values)
            if(!statistics.Indexes.ContainsKey(index.Name) && statistics.Tables.TryGetValue(index.TableName,out double rows) && rows<1000)
                statistics.Tables[index.TableName]=1000;
        schema.PlannerStatistics=statistics;return statistics;
    }

    private static int StatRowSize(ReadOnlySpan<char> value)
    {
        // sqlite3Atoi consumes a numeric prefix and returns zero on overflow;
        // analyze.c clamps that result to two before taking its logarithm.
        long size=0;int radix=10,start=0;
        if(value.Length>2 && value[0]=='0' && value[1] is 'x' or 'X'){radix=16;start=2;}
        for(int i=start;i<value.Length;i++)
        {
            int digit=value[i] is >= '0' and <= '9'?value[i]-'0':
                radix==16 && value[i] is >= 'a' and <= 'f'?value[i]-'a'+10:
                radix==16 && value[i] is >= 'A' and <= 'F'?value[i]-'A'+10:-1;
            if(digit<0)break;
            size=size*radix+digit;if(size>int.MaxValue)return 2;
        }
        return Math.Max(2,(int)size);
    }

    private static int EstimatedColumnWidth(ColumnDefinition column)
    {
        if(column.DeclaredType.Length==0 || column.Affinity is not (Affinity.Text or Affinity.Blob))return 1;
        var type=column.DeclaredType.AsSpan();
        int start=type.LastIndexOf("CHAR",StringComparison.OrdinalIgnoreCase);
        if(start>=0)start+=4;
        else
        {
            int blob=type.IndexOf("BLOB(",StringComparison.OrdinalIgnoreCase);
            if(blob>=0 && column.Affinity==Affinity.Blob)start=blob+4;
        }
        if(start>=0)
        {
            int length=0;
            while(start<type.Length && !char.IsAsciiDigit(type[start]))start++;
            foreach(char c in type[start..])
            {
                if(!char.IsAsciiDigit(c))break;
                length=Math.Min(1020,length*10+c-'0');
            }
            return Math.Min(255,length/4+1);
        }
        return 5;
    }

    private static double StatIndexWidthCost(PlannerStatistics statistics,TableDefinition table,
        IndexDefinition index,IReadOnlyList<int> columns,out bool smaller,bool coveringScan=false)
    {
        int tableWidth=table.RowidAlias<0?1:0,indexWidth=0;
        // Both lists expose indexed access. Interface enumeration boxes their
        // enumerators on every candidate, including ordinary prepared seeks.
        var definitions=table.Columns;
        for(int i=0;i<definitions.Count;i++)tableWidth+=EstimatedColumnWidth(definitions[i]);
        for(int i=0;i<columns.Count;i++)
        {int column=columns[i];indexWidth+=column<0?1:EstimatedColumnWidth(definitions[column]);}
        tableWidth=Math.Max(2,tableWidth*4);indexWidth=Math.Max(2,indexWidth*4);
        int actualTable=statistics.TableSizes?.GetValueOrDefault(table.Name,tableWidth)??tableWidth;
        int actualIndex=statistics.IndexSizes?.GetValueOrDefault(index.Name,indexWidth)??indexWidth;
        smaller=actualIndex<actualTable;
        // where.c prices a covering full scan by relative logarithmic row
        // widths, including estimates without ANALYZE. Other access paths
        // retain the adjustment from default widths on their existing scale.
        return Math.Pow(2,1.5*(Math.Log2(actualIndex)/Math.Log2(actualTable)-
            (coveringScan?1:Math.Log2(indexWidth)/Math.Log2(tableWidth))));
    }
    private IReadOnlyList<SqlValue[]> Analyze(QualifiedName? target)
    {
        DatabaseSchema[] schemas;
        string? selectedTable=null,selectedIndex=null;
        if(target is null) schemas=Schemas.Values.Where(s=>s.Name!="temp").ToArray();
        else if(target.Value.Schema is null && Schemas.TryGetValue(target.Value.Name,out var database)) schemas=[database];
        else
        {
            var name=target.Value;
            var schema=name.Schema is null?SchemaSearch().FirstOrDefault(s=>s.Catalog.Tables.ContainsKey(name.Name) || s.Catalog.Indexes.ContainsKey(name.Name) || s.Name=="main" && name.Name is "sqlite_schema" or "sqlite_master"):Schema(name.Schema);
            if(schema is null) throw new EngineException(ResultCode.Error,"no such table: "+name.Name);
            schemas=[schema];
            if(SchemaNames.Equal(name.Name,"sqlite_schema") || SchemaNames.Equal(name.Name,"sqlite_master"))
            {selectedTable="sqlite_schema";}
            else if(schema.Catalog.Indexes.TryGetValue(name.Name,out var index)) {selectedTable=index.TableName;selectedIndex=index.Name;}
            else if(schema.Catalog.Tables.ContainsKey(name.Name)) selectedTable=name.Name;
            else throw new EngineException(ResultCode.Error,"no such table: "+name.Name);
        }
        foreach(var schema in schemas)
        {
            EnlistWrite(schema);
            if(!schema.Catalog.Tables.TryGetValue("sqlite_stat1",out var stat))
            {
                // analyze.c/openStatTable uses the existing object's root.
                // A virtual stat1 has root zero, which cannot be cleared or
                // opened as a B-tree. Never create a duplicate catalog entry.
                if(schema.Catalog.VirtualTables.ContainsKey("sqlite_stat1"))
                    throw new EngineException(ResultCode.Corrupt,"database disk image is malformed");
                uint root=schema.Tree.CreateTable();InsertSchemaEntry(schema,"table","sqlite_stat1","sqlite_stat1",root,"CREATE TABLE sqlite_stat1(tbl,idx,stat)");
                SchemaChanged(schema);stat=schema.Catalog.Tables["sqlite_stat1"];
            }
            foreach(var row in schema.Tree.ReadTable(stat.RootPage))
            {
                var cells=RecordCodec.Decode(row.Record,schema.Tree.Encoding);
                if(selectedTable is null || cells.Length>=2 && SchemaNames.Equal(cells[0].GetText(),selectedTable) && (selectedIndex is null || SchemaNames.Equal(cells[1].GetText(),selectedIndex))) schema.Tree.DeleteTable(stat.RootPage,row.RowId);
            }
            foreach(var table in schema.Catalog.Tables.Values.Where(t=>!t.Name.StartsWith("sqlite_",StringComparison.OrdinalIgnoreCase) && (selectedTable is null || SchemaNames.Equal(t.Name,selectedTable))).ToArray())
            {
                if(Authorizer is not null)
                {
                    var decision=InvokeAuthorizer(new("ANALYZE",table.Name,null,schema.Name));
                    if(decision==AuthorizationResult.Deny)throw new EngineException(ResultCode.Authorization,"not authorized");
                    if(decision==AuthorizationResult.Ignore)continue;
                }
                bool needsCount=true;
                foreach(var index in schema.Catalog.Indexes.Values.Where(i=>SchemaNames.Equal(i.TableName,table.Name) && (selectedIndex is null || SchemaNames.Equal(i.Name,selectedIndex))))
                {
                    if(index.WhereSql is null) needsCount=false;
                    AnalyzeIndex(schema,table,index,stat);
                }
                if(table.WithoutRowid && selectedIndex is null)
                {
                    var index=new IndexDefinition {Name=table.Name,TableName=table.Name,RootPage=table.RootPage,Terms=table.PrimaryKey!.Columns,Unique=true,PrimaryKey=true};
                    AnalyzeIndex(schema,table,index,stat);needsCount=false;
                }
                if(needsCount && selectedIndex is null)
                {
                    long count=schema.Tree.ReadTable(table.RootPage).Count;
                    if(count!=0) StoreStatistic(schema,stat,table.Name,null,count.ToString(System.Globalization.CultureInfo.InvariantCulture));
                }
            }
            schema.Invalidate();schema.Refresh();SchemaVersion++;
        }
        return [];
    }
    private void AnalyzeIndex(DatabaseSchema schema,TableDefinition table,IndexDefinition index,TableDefinition stat)
    {
        var encoding=schema.Tree.Encoding;
        var cursor=schema.Tree.CreateIndexReadCursor(index.RootPage,table.WithoutRowid && index.PrimaryKey?TableFields(table):IndexFields(index,table));
        if(!cursor.Seek([])) {if(index.WhereSql is not null)StoreStatistic(schema,stat,table.Name,index.Name,"0 "+string.Join(' ',Enumerable.Repeat("0",index.Terms.Count)));return;}
        long rows=0,skipped=0,estimate=cursor.EstimateRows();var distinct=new long[index.Terms.Count];SqlValue[]? previous=null;
        do
        {
            Tick();Count(StatementStatus.FullScanSteps);var values=RecordCodec.Decode(cursor.CurrentRecord(),encoding);rows++;
            bool changed=previous is null;
            for(int i=0;i<distinct.Length;i++)
            {changed|=previous is not null && SqlValue.Compare(values[i],previous[i],index.Terms[i].ResolvedCollation)!=0;if(changed) distinct[i]++;}
            previous=values;
            // analyze.c statPush stops after the limit once the leading key
            // changes, otherwise skips the rest of its current equality group.
            if(_analysisLimit!=0 && rows>(long)_analysisLimit*(skipped+1))
            {
                skipped++;
                if(distinct[0]>1 || !cursor.Seek(values.AsSpan(0,1),afterPrefix:true))break;
            }
        }while(cursor.Next());
        string text=(skipped==0?rows:estimate)+" "+string.Join(' ',distinct.Select(n=>rows*10<=n*11?1:(rows+n-1)/n));
        StoreStatistic(schema,stat,table.Name,index.Name,text);
    }
    private static void StoreStatistic(DatabaseSchema schema,TableDefinition stat,string table,string? index,string value)
    {
        long id=checked((schema.Tree.LastRowId(stat.RootPage)??0)+1);
        schema.Tree.UpsertTable(stat.RootPage,id,RecordCodec.Encode([SqlValue.FromText(table),index is null?SqlValue.Null:SqlValue.FromText(index),SqlValue.FromText(value)],schema.Tree.Encoding));
    }
    private List<SqlValue[]> Optimize(DatabaseSchema schema,SqlValue value,bool hasValue)
    {
        long mask=hasValue?value.ToInteger():0xfffe;var result=new List<SqlValue[]>();
        if((mask&2)==0) return result;
        var statistics=Statistics(schema);
        var tables=schema.Catalog.Tables.Values.Where(t=>!t.Name.StartsWith("sqlite_",StringComparison.OrdinalIgnoreCase)).ToArray();
        int trees=tables.Length+schema.Catalog.Indexes.Count;
        foreach(var table in tables)
        {
            var indexes=schema.Catalog.Indexes.Values.Where(i=>SchemaNames.Equal(i.TableName,table.Name)).ToArray();
            bool missing=indexes.Any(i=>!statistics.Indexes.ContainsKey(i.Name)) || table.WithoutRowid && !statistics.Indexes.ContainsKey(table.Name);
            bool used=(mask&0x10000)!=0 || _plannerUsedTables.Contains((schema,table.Name));
            if(!missing && !used)continue;
            long current;
            if(table.WithoutRowid){var cursor=schema.Tree.CreateIndexReadCursor(table.RootPage,TableFields(table));current=cursor.Seek([])?cursor.EstimateRows():0;}
            else {var cursor=schema.Tree.CreateReadCursor(table.RootPage);current=cursor.SeekPosition(long.MinValue)?cursor.EstimateRows():0;}
            if(missing && current==0)continue;
            double previous=statistics.Tables.GetValueOrDefault(table.Name,1_000_000);
            if(!missing && current>=previous/10 && current<=previous*10)continue;
            if((mask&1)!=0) {result.Add([SqlValue.FromText("ANALYZE "+SchemaNames.Quote(schema.Name)+"."+SchemaNames.Quote(table.Name))]);continue;}
            var scope=EnterStatement(true);int saved=_analysisLimit;
            if((mask&0x10)!=0 && (_analysisLimit==0 || _analysisLimit>2000))_analysisLimit=trees>100?Math.Max(100,200000/trees):2000;
            try {Analyze(new(schema.Name,table.Name));scope.Complete();} catch {scope.Abort();throw;}finally{_analysisLimit=saved;}
        }
        return result;
    }
}
