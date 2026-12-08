using System.Buffers.Binary;
using System.Buffers;
using System.Text;
using System.Numerics;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Values;
namespace PumaDB.Extensions;
internal sealed partial class FtsTable
{
    public override VirtualTableFunction? FindFunction(string name,int argumentCount)
    {
        if(Config.Five)return FindFunction5(name,argumentCount);
        if(!Config.Five && name is "snippet" or "offsets" or "matchinfo" or "optimize")return values=>
        {
            if(values.Count<1 || (name is "offsets" or "optimize") && values.Count!=1 || name=="matchinfo" && values.Count>2 || name=="snippet" && values.Count>6)throw FtsConfig.Error("wrong number of arguments to function "+name+"()");
            var cursor=values[0].GetObject<Cursor>()??throw FtsConfig.Error("illegal first argument to "+name);
            return name switch{"offsets"=>Offsets(cursor),"matchinfo"=>MatchInfo(cursor,values.Count>1?values[1].GetText():"pcx"),"snippet"=>Snippet4(cursor,values),"optimize"=>Optimize(),_=>SqlValue.Null};
        };
        return null;
    }
    private SqlValue Optimize()
    {
        bool ownsTransaction=Db.AutoCommit;
        Db.Execute("SAVEPOINT pumadb_fts_optimize");
        try{Db.EnlistVirtual(this);Flush4();bool optimal=Sql.Scalar("SELECT 1 FROM "+Table("segdir")+" GROUP BY level/1024 HAVING count(*)>1 LIMIT 1") is null;if(!optimal)Fts4Index.Optimize(Sql,Table,Config.Prefix.Length+1,Config.Descending,_nodeSize4);MarkVersion();Db.Execute("RELEASE pumadb_fts_optimize");return SqlValue.FromText(optimal?"Index already optimal":"Index optimized");}
        catch
        {
            // A failed RELEASE may leave the pager requiring full rollback.
            // This auxiliary runs in a read statement, whose outer scope has
            // no write undo. Restore the transaction it opened here, including
            // when persistent failures prevent reloading the rolled-back schema.
            if(ownsTransaction){if(!Db.AutoCommit)try{Db.RollbackTransaction();}catch{}}
            else if(Db.TryExecute("ROLLBACK TO pumadb_fts_optimize")==ResultCode.Ok)
                Db.TryExecute("RELEASE pumadb_fts_optimize");
            throw;
        }
    }
    internal List<(int Start,int End)> Tokens(Cursor cursor,int column)
    {
        List<(int,int)> tokens=[];int language=Config.Language is null?0:cursor.Values.Length>Count?(int)cursor.Values[^1].ToInteger():0;
        // The FTS5 auxiliary API propagates xTokenize's return code, not the
        // diagnostic from a failed lazy tokenizer constructor on reopen.
        FtsTokenizer tokenizer;
        try{tokenizer=Tokenizer;}
        catch(EngineException error)when(Config.Five && error.Code==ResultCode.Error){throw FtsConfig.Error("SQL logic error");}
        tokenizer.Tokenize(cursor.Values[column].Cast(Affinity.Text).Bytes,new(FtsTokenizeFlags.Auxiliary,Config.Five?Locale(cursor.RowId,column):null,language),(t,start,end,flags)=>{if((flags&FtsTokenFlags.Colocated)==0)tokens.Add((start,end));});return tokens;
    }
    private SqlValue Offsets(Cursor cursor)
    {
        if(cursor.Query is null)return SqlValue.FromText("");List<(int Col,int Term,int Start,int Length)> offsets=[];
        int[] numbers=new int[cursor.Query.Phrases.Count];for(int i=1;i<numbers.Length;i++)numbers[i]=numbers[i-1]+cursor.Query.Phrases[i-1].Terms.Count;
        for(int column=0;column<Count;column++)
        {
            var tokens=Tokens(cursor,column);
            foreach(var hit in cursor.Hits.Where(h=>h.Column==column))for(int i=0;i<hit.Length;i++)
            {
                // External content may be shorter than its indexed version.
                // fts3Offsets stops at tokenizer EOF in that case; only an
                // owned content/index mismatch is evidence of corruption.
                if(hit.Start+i>=tokens.Count){if(Config.Content is null)throw FtsVarint.Corrupt();continue;}
                var token=tokens[hit.Start+i];offsets.Add((column,numbers[hit.Phrase]+i,token.Start,token.End-token.Start));
            }
        }
        // A never-allocated native StrBuffer is returned as SQL NULL.
        return offsets.Count==0?SqlValue.Null:SqlValue.FromText(string.Join(' ',offsets.Distinct().OrderBy(o=>o.Col).ThenBy(o=>o.Start).ThenBy(o=>o.Term).Select(o=>$"{o.Col} {o.Term} {o.Start} {o.Length}")));
    }
    private SqlValue MatchInfo(Cursor cursor,string format)
    {
        if(cursor.Query is null)return SqlValue.FromBlob([]);var phrases=cursor.Query.Phrases;List<uint> data=[];
        foreach(char c in format)if(c is not ('p' or 'c' or 'n' or 'a' or 'l' or 'x' or 'y' or 'b' or 's') || c=='l' && !Config.Docsize)
            throw FtsConfig.Error("unrecognized matchinfo request: "+c);
        // fts3MatchinfoValues only visits metadata requested by the format.
        // Local hits must remain usable when unrelated shadow statistics are
        // corrupt, and must not pay for extra shadow-table lookups.
        long[]? totals=null,sizes=null;
        long[] Total()=>totals??=MatchInfoTotals4(format.Contains('a'));
        var globals=new Dictionary<long,List<FtsHit>>?[phrases.Count];
        Dictionary<long,List<FtsHit>> Global(int p)=>globals[p]??=cursor.Query.GlobalMatches4(phrases[p],cursor.SearchIndex,Config.Language is null?0:(int)cursor.Column(Count+2).ToInteger());
        foreach(char c in format)
        {
            switch(c)
            {
                case 'p':data.Add((uint)phrases.Count);break;
                case 'c':data.Add((uint)Count);break;
                case 'n':data.Add((uint)Total()[0]);break;
                case 'a':var all=Total();for(int col=0;col<Count;col++)data.Add((uint)(((uint)all[col+1]+all[0]/2)/all[0]));break;
                case 'l':foreach(long n in sizes??=MatchInfoSizes4(cursor.RowId))data.Add((uint)n);break;
                case 'x':case 'y':
                    for(int p=0;p<phrases.Count;p++)for(int col=0;col<Count;col++)
                    {
                        data.Add((uint)cursor.Hits.Count(h=>h.Phrase==p && h.Column==col));
                        if(c=='x')
                        {
                            if(cursor.Query.FullyDeferred4(phrases[p])){uint n=(uint)Total()[0];data.Add(n);data.Add(n);}
                            else{var global=Global(p);data.Add((uint)global.Values.Sum(hits=>hits.Count(h=>h.Column==col)));data.Add((uint)global.Values.Count(hits=>hits.Any(h=>h.Column==col)));}
                        }
                    }break;
                case 'b':for(int p=0;p<phrases.Count;p++)for(int word=0;word<(Count+31)/32;word++){uint bits=0;foreach(var h in cursor.Hits)if(h.Phrase==p && h.Column/32==word)bits|=1u<<(h.Column%32);data.Add(bits);}break;
                case 's':
                    for(int col=0;col<Count;col++)
                    {
                        int best=0;var hits=cursor.Hits.Where(h=>h.Column==col).ToHashSet();
                        foreach(var h in hits){int n=1,end=h.Start+h.Length;for(int p=h.Phrase+1;p<phrases.Count;p++){int len=phrases[p].Terms.Count;if(!hits.Contains(new(p,col,end,len)))break;n++;end+=len;}best=Math.Max(best,n);}data.Add((uint)best);
                    }break;
                default:throw FtsConfig.Error("unrecognized matchinfo request: "+c);
            }
        }
        byte[] bytes=new byte[data.Count*4];for(int i=0;i<data.Count;i++){if(BitConverter.IsLittleEndian)BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(i*4),data[i]);else BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(i*4),data[i]);}return SqlValue.FromOwnedBytes(StorageClass.Blob,bytes);
    }
    private long[] MatchInfoTotals4(bool averages)
    {
        if(_dirty){var pending=Totals();if(pending[0]<=0)throw FtsVarint.Corrupt();return pending;}
        var blob=Sql.Scalar("SELECT value FROM "+Table("stat")+" WHERE id=0")??throw FtsVarint.Corrupt();
        int at=0;var totals=new long[averages?Count+1:1];
        for(int i=0;i<totals.Length;i++)totals[i]=unchecked((long)FtsVarint.Read(blob.Bytes,ref at));
        if(totals[0]<=0)throw FtsVarint.Corrupt();return totals;
    }
    private long[] MatchInfoSizes4(long rowid)
    {
        var blob=Sql.Scalar("SELECT size FROM "+Table("docsize")+" WHERE docid=?1",I(rowid))??throw FtsVarint.Corrupt();
        int at=0;var sizes=new long[Count];
        for(int i=0;i<sizes.Length;i++)sizes[i]=unchecked((long)FtsVarint.Read(blob.Bytes,ref at));
        return sizes;
    }
    private SqlValue Snippet4(Cursor cursor,IReadOnlyList<SqlValue> args)
    {
        if(cursor.Query is null)return SqlValue.FromText("");
        ReadOnlySpan<byte> open=args.Count>1?Terminated(args[1].Cast(Affinity.Text).Bytes):"<b>"u8,close=args.Count>2?Terminated(args[2].Cast(Affinity.Text).Bytes):"</b>"u8,ellipsis=args.Count>3?Terminated(args[3].Cast(Affinity.Text).Bytes):"<b>...</b>"u8;
        // fts3SnippetFunc bounds sqlite3_value_int64 before narrowing: a
        // 32-bit wrap must not select a different column or token budget.
        long columnValue=args.Count>4?args[4].ToInteger():-1;
        int column=columnValue<0?-1:columnValue>=Count?Count:(int)columnValue;
        int n=(int)Math.Clamp(args.Count>5?args[5].ToInteger():15,-64L,64L);
        if(n==0 || column>=Count)return SqlValue.FromText("");
        // fts3SnippetDetails uses 64-bit phrase/highlight masks. A fragment
        // contains at most 64 tokens; no per-candidate hash sets are needed.
        Span<(int Col,int Start,ulong Highlights)> fragments=stackalloc (int,int,ulong)[4];
        int length=0,fragmentCount=0;ulong seen=0;var columns=new FtsHit[Count][];
        for(int col=0;col<Count;col++)
        {
            if(column>=0 && col!=column){columns[col]=[];continue;}
            var hits=columns[col]=cursor.Hits.Where(h=>h.Column==col).OrderBy(h=>h.Phrase).ThenBy(h=>h.Start).ToArray();
            foreach(var hit in hits)seen|=1UL<<(hit.Phrase%64);
        }
        var starts=new List<int>();
        for(int count=1;count<=4;count++)
        {
            ulong covered=0;fragmentCount=count;length=n<0?-n:(n+count-1)/count;
            for(int fragment=0;fragment<count;fragment++)
            {
                int bestScore=-1,bestColumn=0,bestStart=0;ulong bestCover=0,bestHighlight=0;
                for(int col=0;col<Count;col++)
                {
                    if(column>=0 && col!=column)continue;var hits=columns[col];
                    starts.Clear();starts.Add(0);foreach(var hit in hits)starts.Add(Math.Max(0,hit.Start+hit.Length-length));starts.Sort();int previous=-1;
                    foreach(int start in starts)
                    {
                        if(start==previous)continue;previous=start;int score=0;ulong cover=0,highlight=0;
                        foreach(var hit in hits)
                        {
                            int end=hit.Start+hit.Length;if(end-1<start || end-1>=start+length)continue;
                            ulong phrase=1UL<<(hit.Phrase%64);score+=((covered|cover)&phrase)!=0?1:1000;cover|=phrase;
                            int first=Math.Max(start,hit.Start);highlight|=(ulong.MaxValue>>(64-(end-first)))<<(first-start);
                        }
                        if(score>bestScore){bestScore=score;bestColumn=col;bestStart=start;bestCover=cover;bestHighlight=highlight;}
                    }
                }
                fragments[fragment]=(bestColumn,bestStart,bestHighlight);covered|=bestCover;
            }
            if(seen==covered)break;
        }
        var result=new ArrayBufferWriter<byte>();bool hasText=false;
        for(int f=0;f<fragmentCount;f++)
        {
            var (col,start,highlights)=fragments[f];var tokens=Tokens(cursor,col);var text=cursor.Values[col].Cast(Affinity.Text).Bytes;
            if(cursor.Values[col].Type==StorageClass.Null)continue;
            hasText=true;
            if(highlights!=0){int left=BitOperations.TrailingZeroCount(highlights),right=length-1-BitOperations.Log2(highlights);int shift=Math.Min((left-right)/2,tokens.Count-start-length);if(shift>0){start+=shift;highlights>>=shift;}}
            if(start>0 || f>0)FtsVarint.Put(result,ellipsis);int end=Math.Min(tokens.Count,start+length),at=start==0?0:start<tokens.Count?tokens[start].Start:text.Length;
            for(int t=start;t<end;t++){var token=tokens[t];bool highlight=(highlights&(1UL<<(t-start)))!=0;FtsVarint.Put(result,text.Slice(at,token.Start-at));if(highlight)FtsVarint.Put(result,open);FtsVarint.Put(result,text.Slice(token.Start,token.End-token.Start));if(highlight)FtsVarint.Put(result,close);at=token.End;}
            if(end>=tokens.Count)FtsVarint.Put(result,text[at..]);else if(f==fragmentCount-1)FtsVarint.Put(result,ellipsis);
        }
        // sqlite3Fts3Snippet publishes its StrBuffer with a -1 text length.
        return hasText?SqlValue.FromText(Terminated(result.WrittenSpan)):SqlValue.Null;
    }
    private static ReadOnlySpan<byte> Terminated(ReadOnlySpan<byte> text)
    {int nul=text.IndexOf((byte)0);return nul<0?text:text[..nul];}
}
