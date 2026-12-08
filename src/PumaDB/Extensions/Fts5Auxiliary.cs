using System.Text;
using System.Buffers;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Sql;
using PumaDB.Values;
namespace PumaDB.Extensions;
internal sealed partial class FtsTable
{
    internal SqlValue Rank(Cursor cursor)
    {
        // A second rank MATCH remains an unusable scalar predicate. Managed
        // rows are fetched before residual predicates, so reject that operand
        // before invoking a rank function which SQLite would never call.
        if(cursor.ExtraRankMatch)throw FtsConfig.Error("unable to use function MATCH in the requested context");
        if(cursor.RankFunction is null)
        {
            string spec=cursor.RankSpec??Sql.One("SELECT v FROM "+Table("config")+" WHERE k='rank'")?[0].GetText()??"bm25()";
            cursor.RankFunction=ParseRank(spec);
        }
        var (name,args)=cursor.RankFunction.Value;
        if(Db.FindFtsFunction(name) is { } custom)return Db.InvokeFtsFunction(custom,cursor,args);
        if(name.Equals("bm25",StringComparison.OrdinalIgnoreCase))return SqlValue.FromReal(Bm25(cursor,args));
        var function=FindFunction5(name,args.Length+1)??throw FtsConfig.Error("no such function: "+name);return function([SqlValue.FromObject(cursor),..args]);
    }
    private static (string,SqlValue[]) ParseRank(string specification,bool configuration=false)
    {
        try
        {
            var tokens=SqlTokenizer.Tokenize(specification);
            // fts5ConfigSkipLiteral accepts decimal literals with digits
            // after a dot. Its rank grammar does not accept SQL exponents,
            // digit separators or hexadecimal integer spellings.
            foreach(var token in tokens)if(token.Kind is SqlTokenKind.FLOAT or SqlTokenKind.INTEGER or SqlTokenKind.QNUMBER &&
                (token.Text.EndsWith('.') || token.Text.Contains('e',StringComparison.OrdinalIgnoreCase) || token.Text.Contains('x',StringComparison.OrdinalIgnoreCase) || token.Text.Contains('_')))
                throw FtsConfig.Error("invalid rank literal");
            int at=0;var expr=ExpressionParser.Parse(tokens,ref at);if(expr is not CallExpression call || at!=tokens.Count)throw FtsConfig.Error("parse error in rank function");
            SqlValue Literal(SqlExpression value)=>value switch{LiteralExpression l=>l.Value,UnaryExpression {Operator:"+",Operand:LiteralExpression l}=>l.Value,UnaryExpression {Operator:"-",Operand:LiteralExpression l}=>l.Value.Type==StorageClass.Integer?SqlValue.FromInteger(-l.Value.ToInteger()):SqlValue.FromReal(-l.Value.ToReal()),_=>throw FtsConfig.Error("rank arguments must be literals")};
            return(call.Name,call.Arguments.Select(Literal).ToArray());
        }
        catch(Exception error)when(error is SqlParseException or PumaDB.Core.EngineException {Code:PumaDB.Core.ResultCode.Error})
        {throw FtsConfig.Error(configuration?"SQL logic error":"parse error in rank function: "+specification);}
    }
    private VirtualTableFunction? FindFunction5(string name,int count)
    {
        if(Db.FindFtsFunction(name) is { } custom)return args=>Db.InvokeFtsFunction(custom,args[0].GetObject<Cursor>()??throw FtsConfig.Error("no such cursor: "+args[0].ToInteger()),args.Skip(1).ToArray());
        if(name is not ("bm25" or "highlight" or "snippet" or "fts5_get_locale"))return null;
        return args=>
        {
            if(name=="fts5_get_locale" && args.Count!=2)throw FtsConfig.Error("wrong number of arguments to function fts5_get_locale()");
            if(args.Count<1 || name=="highlight" && args.Count!=4 || name=="snippet" && args.Count!=6)throw FtsConfig.Error("wrong number of arguments");
            var cursor=args[0].GetObject<Cursor>()??throw FtsConfig.Error("no such cursor: "+args[0].ToInteger());
            if(name=="bm25")return SqlValue.FromReal(Bm25(cursor,args.Skip(1).ToArray()));
            // fts5ValueClampedInt preserves the sign of out-of-range 64-bit
            // column arguments instead of wrapping them onto a valid column.
            int col=(int)Math.Clamp(args[1].ToInteger(),int.MinValue,int.MaxValue);
            if(name=="fts5_get_locale"){if(args[1].WithNumericType().Type!=StorageClass.Integer)throw FtsConfig.Error("non-integer argument passed to function fts5_get_locale()");return Locale(cursor.RowId,col) is { } locale?SqlValue.FromText(locale):SqlValue.Null;}
            if(name=="highlight"){if(args.Count!=4)throw FtsConfig.Error("wrong number of arguments");if((uint)col>=(uint)Count)return SqlValue.FromText("");return Render5(cursor,col,0,int.MaxValue,args[2].Cast(Affinity.Text).Bytes,args[3].Cast(Affinity.Text).Bytes,[]);}
            if(args.Count!=6)throw FtsConfig.Error("wrong number of arguments");return Snippet5(cursor,col,args[2].Cast(Affinity.Text).Bytes,args[3].Cast(Affinity.Text).Bytes,args[4].Cast(Affinity.Text).Bytes,(int)Math.Clamp(args[5].ToInteger(),0,64));
        };
    }
    private SqlValue Render5(Cursor cursor,int column,int start,int count,ReadOnlySpan<byte> open,ReadOnlySpan<byte> close,ReadOnlySpan<byte> ellipsis)
    {
        if(cursor.Values[column].Type==StorageClass.Null)return SqlValue.Null;
        var tokens=Tokens(cursor,column);var text=cursor.Values[column].Cast(Affinity.Text).Bytes;int end=count==0?tokens.Count:(int)Math.Min(tokens.Count,(long)start+count);
        if(tokens.Count==0)return SqlValue.FromText(CString5(text));if(start>=tokens.Count)return SqlValue.FromText("");
        int from=start==0?0:tokens[start].Start,to=end>=tokens.Count?text.Length:end>start?tokens[end-1].End:tokens[start].Start;
        List<(int Start,int End)> ranges=[];
        foreach(var hit in cursor.Hits.Where(h=>h.Column==column && h.Start<end && h.Start+h.Length>start).OrderBy(h=>h.Start))
        {
            if(hit.Start+hit.Length>tokens.Count)throw FtsVarint.Corrupt();int a=tokens[Math.Max(start,hit.Start)].Start,b=tokens[Math.Min(end,hit.Start+hit.Length)-1].End;
            if(ranges.Count>0 && ranges[^1].End>=a)ranges[^1]=(ranges[^1].Start,Math.Max(ranges[^1].End,b));else ranges.Add((a,b));
        }
        var result=new ArrayBufferWriter<byte>();if(start>0)FtsVarint.Put(result,CString5(ellipsis));int at=from;
        // fts5HighlightCb uses a negative range-end for zero-token snippets.
        // It copies matches, then snippet() appends only the ellipsis.
        if(count==0)to=ranges.Count==0?from:ranges[^1].End;
        foreach(var (a,b) in ranges){FtsVarint.Put(result,CString5(text[at..a]));FtsVarint.Put(result,CString5(open));FtsVarint.Put(result,CString5(text[a..b]));FtsVarint.Put(result,CString5(close));at=b;}
        FtsVarint.Put(result,CString5(text[at..to]));if(count==0 || end<tokens.Count)FtsVarint.Put(result,CString5(ellipsis));return SqlValue.FromText(result.WrittenSpan);
    }
    // fts5HighlightAppend uses sqlite3_mprintf("%z%.*s"): each appended
    // source/marker slice stops at NUL, while later slices still contribute.
    private static ReadOnlySpan<byte> CString5(ReadOnlySpan<byte> bytes)
    {int end=bytes.IndexOf((byte)0);return end<0?bytes:bytes[..end];}
    private SqlValue Snippet5(Cursor cursor,int requested,ReadOnlySpan<byte> open,ReadOnlySpan<byte> close,ReadOnlySpan<byte> ellipsis,int count)
    {
        if(requested>=Count)throw new PumaDB.Core.EngineException(PumaDB.Core.ResultCode.Range,"column index out of range");int bestCol=Math.Max(requested,0),bestStart=0,bestScore=0;
        for(int col=0;col<Count;col++)
        {
            if(requested>=0 && col!=requested)continue;var tokens=Tokens(cursor,col);var bytes=cursor.Values[col].Cast(Affinity.Text).Bytes;List<int> sentences=[];
            for(int p=0;p<tokens.Count;p++){int at=tokens[p].Start-1,last=at;while(at>=0 && bytes[at] is 32 or 9 or 10 or 13)at--;if(p==0 || at!=last && at>=0 && bytes[at] is (byte)'.' or (byte)':')sentences.Add(p);}
            var hits=cursor.Hits.Where(h=>h.Column==col).OrderBy(h=>h.Start).ThenBy(h=>h.Phrase).ToArray();
            (int Score,int Start) Score(int start,bool adjust)
            {HashSet<int> seen=[];int score=0,first=-1,last=0;foreach(var h in hits)if(h.Start>=start && h.Start<(long)start+count){score+=seen.Add(h.Phrase)?1000:1;if(first<0)first=h.Start;last=h.Start+h.Length;}return(score,adjust?Math.Max(0,Math.Min(tokens.Count-count,first-(count-(last-first))/2)):start);}
            foreach(var hit in hits)
            {
                var candidate=Score(hit.Start,true);if(candidate.Score>bestScore){bestScore=candidate.Score;bestCol=col;bestStart=candidate.Start;}
                int sentence=sentences.LastOrDefault(s=>s<=hit.Start);if(sentence<hit.Start && tokens.Count>count){candidate=Score(sentence,false);candidate.Score+=sentence==0?120:100;if(candidate.Score>bestScore){bestScore=candidate.Score;bestCol=col;bestStart=candidate.Start;}}
            }
        }
        return Render5(cursor,bestCol,bestStart,count,open,close,ellipsis);
    }
    internal string? Locale(long id,int column)
    {
        if((uint)column>=(uint)Count)throw new EngineException(ResultCode.Range,"column index out of range");if(!Config.Locale || !Config.Indexed[column] || Config.Content=="" && !Config.ContentlessUnindexed)return null;
        if(!OwnContent){var content=ReadContentRow("SELECT "+ReadColumn(column)+" FROM "+ContentTable+" WHERE "+IdColumn+"=?1",I(id));return content is not null && Db.DecodeFtsLocale(content[0],out _,out string? locale)?locale:null;}
        var row=Sql.One("SELECT l"+column+" FROM "+Table("content")+" WHERE id=?1",I(id));return row is not null && row[0].Type!=StorageClass.Null?row[0].GetText():null;
    }
}
