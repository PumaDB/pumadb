using System.Runtime.CompilerServices;
using PumaDB.Core;
using PumaDB.Schema;
using PumaDB.Values;

namespace PumaDB.Api;

public sealed partial class Database
{
    // vdbeaux.c/sqlite3VdbeFindIndexKey: only after an exact key misses,
    // ignore computed fields while preserving the complete stable row key.
    // Ordinary successful mutations never allocate this recovery cursor.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void DeleteStaleIndexKey(ResolvedTable table,IndexDefinition index,ReadOnlySpan<SqlValue> key,KeyField[] fields)
    {
        var record=FindStaleIndexKey(table,index,key,fields,integrity:false);
        if(record is not null && table.Schema.Tree.DeleteIndex(index.RootPage,record,fields))return;
        if(!WritableSchema)throw new EngineException(ResultCode.CorruptIndex,"database disk image is malformed");
    }

    private static ulong ComputedIndexMask(IndexDefinition index,TableDefinition table)
    {
        var layout=IndexLayout(index,table);ulong mask=0;
        for(int i=0;i<Math.Min(64,layout.Columns.Length);i++)
            if(layout.Columns[i]<0 || table.Columns[layout.Columns[i]] is {GeneratedSql:not null,Stored:false})mask|=1UL<<i;
        return mask;
    }

    private byte[]? FindStaleIndexKey(ResolvedTable table,IndexDefinition index,ReadOnlySpan<SqlValue> key,KeyField[] fields,bool integrity)
    {
        ulong mask=ComputedIndexMask(index,table.Table);
        if(mask==0)return null;
        var tree=table.Schema.Tree;var encoding=tree.Encoding;
        var cursor=tree.CreateIndexReadCursor(index.RootPage,fields);
        if(!cursor.Seek(key) && !cursor.SeekReverse([]))return null;
        int steps=20;
        for(int i=0;i<10;i++)
            if(!cursor.Previous()){if(!cursor.Seek([]))return null;steps=-1;break;}
        for(int pass=0;pass<2;pass++)
        {
            for(int at=0;steps<0 || at<steps;at++)
            {
                Tick();
                // A collation callback can cause pager I/O. Own the candidate
                // before comparing it, even with a single-page cache.
                byte[] record=cursor.CurrentRecord().ToArray();
                if(StaleIndexKeyMatches(key,RecordCodec.Decode(record,encoding),fields,mask,encoding,integrity))return record;
                if(!cursor.Next())break;
            }
            if(steps<0 || integrity || !cursor.Seek([]))break;
            steps=-1;
        }
        return null;
    }

    private static bool StaleIndexKeyMatches(ReadOnlySpan<SqlValue> expected,ReadOnlySpan<SqlValue> actual,
        KeyField[] fields,ulong mask,TextEncoding encoding,bool integrity)
    {
        if(actual.Length!=expected.Length)throw new EngineException(ResultCode.CorruptIndex,"database disk image is malformed");
        for(int i=0;i<expected.Length;i++)
        {
            if(i<64 && (mask&(1UL<<i))!=0)
            {
                if(!integrity)continue;
                if(expected[i].Type==StorageClass.Real && actual[i].Type==StorageClass.Real)
                {
                    ulong a=BitConverter.DoubleToUInt64Bits(expected[i].Real),b=BitConverter.DoubleToUInt64Bits(actual[i].Real);
                    if((a<b?b-a:a-b)<=2)continue;
                }
            }
            if(SqlValue.Compare(expected[i],actual[i],fields[i].Collation,encoding)!=0)return false;
        }
        return true;
    }
}
