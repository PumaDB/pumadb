using PumaDB.Core;
using PumaDB.Sql;
namespace PumaDB.Extensions;
internal sealed class FtsConfig
{
    internal readonly bool Five;
    internal string[] Columns=[],TokenizerArguments=[];
    internal bool[] Indexed=[];
    internal string Tokenizer,ContentRowId="rowid",Detail="full";
    internal string? Content,Language,Compress,Uncompress;
    internal bool Descending,Docsize=true,ContentlessDelete,ContentlessUnindexed,Locale,TokenData;
    internal bool InferColumns;
    internal string[] Unindexed=[];
    internal int[] Prefix=[];
    internal FtsConfig(bool five,IReadOnlyList<string> arguments,bool expressionFixture=false)
    {
        Five=five;Tokenizer=five?"unicode61":"simple";List<string> columns=[],unindexed=[];
        bool tokenizerSeen=false,contentRowIdSeen=false;
        foreach(string argument in arguments)
        {
            // The native configuration parser receives NUL-terminated strings,
            // including arguments supplied by the expression test interface.
            int nul=five?argument.IndexOf('\0'):-1;string raw=nul>=0?argument[..nul]:argument;
            var tokens=five?Tokens5(raw):SqlTokenizer.Tokenize(raw).Where(t=>t.Text.Length>0).Select(t=>t.Text).ToArray();if(tokens.Length==0)throw Error(five?"parse error in \"\"":"empty fts argument");
            if(five && tokens.Length>=2 && tokens[1]=="=")tokens[0]=Option5(tokens[0]);
            if(tokens[0].Equals("tokenize",StringComparison.OrdinalIgnoreCase) &&
                (five?tokens.Length>=2 && tokens[1]=="=":!tokenizerSeen && raw.Length>8))
            {
                if(five && tokenizerSeen)throw Error("multiple tokenize=... directives");
                tokenizerSeen=true;
                string spec=five?raw[(raw.IndexOf('=')+1)..].Trim():raw[8..].TrimStart('=',' ','\t','\r','\n');
                if(five){if(tokens.Length>3)throw Error("parse error in \""+raw.Trim()+"\"");spec=Dequote5(spec);}
                string[] parts;
                try{parts=five?Words5(spec):Words4(spec);}catch(EngineException)when(five){throw Error("parse error in tokenize directive");}
                if(parts.Length==0)throw Error(five?"error in tokenizer constructor":"unknown tokenizer: ");Tokenizer=parts[0];TokenizerArguments=parts[1..];continue;
            }
            if(tokens.Length>=2 && tokens[1]=="=")
            {
                string key=SqlText.UnquoteIdentifier(tokens[0]).ToLowerInvariant(),value=five?Dequote5(raw[(raw.IndexOf('=')+1)..].Trim()):SqlText.UnquoteString(raw[(raw.IndexOf('=')+1)..].Trim());
                if(five && (tokens[0][0] is '\'' or '"' or '`' or '[' || tokens.Length>3))throw Error("parse error in \""+raw.Trim()+"\"");
                switch(key)
                {
                    case "content":if(five && Content is not null)throw Error("multiple content=... directives");Content=value;break;
                    case "prefix":
                        if(five)ParsePrefix5(value);
                        else ParsePrefix4(value);
                        break;
                    case "languageid" when !five:Language=value;break;
                    case "order" when !five:if(!value.Equals("asc",StringComparison.OrdinalIgnoreCase) && !value.Equals("desc",StringComparison.OrdinalIgnoreCase))throw Error("unrecognized order: "+value);Descending=value.Equals("desc",StringComparison.OrdinalIgnoreCase);break;
                    case "notindexed" when !five:unindexed.Add(value);break;
                    case "matchinfo" when !five:if(value!="fts3")throw Error("unrecognized matchinfo: "+value);Docsize=false;break;
                    case "compress" when !five:Compress=value;break;
                    case "uncompress" when !five:Uncompress=value;break;
                    case "content_rowid" when five:if(contentRowIdSeen)throw Error("multiple content_rowid=... directives");contentRowIdSeen=true;ContentRowId=value;break;
                    case "detail" when five:
                        // fts5ConfigSetEnum accepts an unambiguous, case-insensitive prefix.
                        if(value.Length==0)throw Error("malformed detail=... directive");
                        Detail="columns".StartsWith(value,StringComparison.OrdinalIgnoreCase)?"column":
                            "full".StartsWith(value,StringComparison.OrdinalIgnoreCase)?"full":
                            "none".StartsWith(value,StringComparison.OrdinalIgnoreCase)?"none":throw Error("malformed detail=... directive");break;
                    case "columnsize" when five:Docsize=Boolean(key,value);break;
                    case "contentless_delete" when five:ContentlessDelete=Boolean(key,value);break;
                    case "contentless_unindexed" when five:ContentlessUnindexed=Boolean(key,value);break;
                    case "locale" when five:Locale=Boolean(key,value);break;
                    case "tokendata" when five:TokenData=Boolean(key,value);break;
                    default:throw Error(five?"unrecognized option: \""+key+"\"":"unrecognized parameter: "+raw.Trim());
                }
            }
            else
            {
                string name=five?Dequote5(tokens[0]):SqlText.UnquoteIdentifier(tokens[0]);columns.Add(name);
                if(five && tokens.Length>1){if(tokens.Length!=2 || !tokens[1].Equals("unindexed",StringComparison.OrdinalIgnoreCase))throw Error("unrecognized column option: "+tokens[1]);unindexed.Add(name);}
            }
        }
        if(columns.Count==0 && !expressionFixture){if(five)throw Error("vtable constructor failed: no columns");InferColumns=Content is not null;columns.Add("content");}
        if(columns.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=columns.Count)throw Error("duplicate column name");
        if((Compress is null)!=(Uncompress is null))throw Error("missing "+(Compress is null?"compress":"uncompress")+" parameter in fts4 constructor");if(Content is not null){Compress=null;Uncompress=null;}
        if((ContentlessDelete || ContentlessUnindexed) && Content!="")throw Error((ContentlessDelete?"contentless_delete":"contentless_unindexed")+"=1 requires a contentless table");
        if(ContentlessDelete && !Docsize)throw Error("contentless_delete=1 is incompatible with columnsize=0");
        foreach(string name in unindexed)if(!InferColumns && !columns.Contains(name,StringComparer.OrdinalIgnoreCase))throw Error("no such column: "+name);Unindexed=unindexed.ToArray();
        Columns=columns.ToArray();Indexed=Columns.Select(c=>!unindexed.Contains(c,StringComparer.OrdinalIgnoreCase)).ToArray();
        if(ContentlessUnindexed && Indexed.All(i=>i))ContentlessUnindexed=false;
    }
    internal static bool Bareword5(char c)=>c>=128 || char.IsAsciiLetterOrDigit(c) || c is '_' or '\u001a';
    private void ParsePrefix4(string value)
    {
        List<int> lengths=[];int at=0;
        int count=value.Length==0?0:1+value.Count(c=>c==',');
        for(int i=0;i<count;i++)
        {
            if(at>=value.Length || value[at] is <'0' or >'9')throw Error("error parsing prefix parameter: "+value);
            long length=0;
            while(at<value.Length && value[at] is >='0' and <='9')
            {
                length=length*10+value[at++]-'0';
                // fts3ReadInt leaves zero on overflow. fts3GobbleInt then
                // revisits that same field for each remaining index slot.
                if(length>int.MaxValue){Prefix=lengths.ToArray();return;}
            }
            if(length is >0 and <=10000000)lengths.Add((int)length);
            at++;
        }
        Prefix=lengths.ToArray();
    }
    private static string Dequote5(string text)
    {
        if(text.Length==0 || text[0] is not ('\'' or '"' or '`' or '['))return text;
        char end=text[0]=='['?']':text[0];
        // fts5Dequote also accepts an unterminated argument supplied directly
        // by the expression API; ordinary SQL still validates its own quotes.
        var value=text.AsSpan(1);if(!value.IsEmpty && value[^1]==end)value=value[..^1];
        return value.ToString().Replace(new string(end,2),end.ToString(),StringComparison.Ordinal);
    }
    private static int WordEnd5(string text,int start,bool tokenizer)
    {
        int at=start;char quote=text[at];
        if(quote=='\'' || !tokenizer && quote is '"' or '`' or '[')
        {
            char end=quote=='['?']':quote;at++;
            while(at<text.Length)
            {
                if(text[at++]!=end)continue;
                if(at<text.Length && text[at]==end){at++;continue;}
                return at;
            }
            if(!tokenizer)return at;
            throw Error("unterminated FTS5 argument");
        }
        while(at<text.Length && Bareword5(text[at]))at++;
        if(at==start)throw Error("invalid FTS5 argument");
        return at;
    }
    private static string[] Tokens5(string raw)
    {
        // fts5ConfigGobbleWord accepts only ASCII space between words; SQL's
        // general lexer would incorrectly accept form-feed and punctuation.
        string text=raw.Trim(' ');List<string> words=[];int at=0;
        try
        {
            if(text.Length==0)throw Error("empty FTS5 argument");
            int end=WordEnd5(text,at,false);words.Add(text[at..end]);at=end;
            while(at<text.Length && text[at]==' ')at++;
            if(at<text.Length && text[at]=='='){words.Add("=");at++;while(at<text.Length && text[at]==' ')at++;}
            if(at<text.Length){end=WordEnd5(text,at,false);words.Add(text[at..end]);at=end;}
            if(at!=text.Length)throw Error("trailing FTS5 argument");
            return words.ToArray();
        }
        catch(EngineException){throw Error("parse error in \""+raw+"\"");}
    }
    private static string[] Words5(string text)
    {
        List<string> words=[];int at=0;
        while(at<text.Length)
        {
            while(at<text.Length && text[at]==' ')at++;if(at==text.Length)break;
            int end=WordEnd5(text,at,true);words.Add(SqlText.UnquoteString(text[at..end]));at=end;
        }
        return words.ToArray();
    }
    private static string Option5(string key)
    {
        // Native special directives match the first prefix in this order.
        foreach(string option in (ReadOnlySpan<string>)["prefix","tokenize","content","contentless_delete","contentless_unindexed","content_rowid","columnsize","detail","tokendata","locale"])
            if(option.StartsWith(key,StringComparison.OrdinalIgnoreCase))return option;
        return key;
    }
    private void ParsePrefix5(string value)
    {
        // fts5ConfigParseSpecial accepts spaces and an optional comma between
        // positive lengths, but a trailing comma must introduce another length.
        List<int> lengths=[..Prefix];int at=0;bool first=true;
        while(true)
        {
            while(at<value.Length && value[at]==' ')at++;
            if(!first && at<value.Length && value[at]==',')
            {at++;while(at<value.Length && value[at]==' ')at++;}
            else if(at==value.Length)break;
            if(at==value.Length || value[at] is <'0' or >'9')throw Error("malformed prefix=... directive");
            if(lengths.Count==31)throw Error("too many prefix indexes (max 31)");
            int length=0;
            while(at<value.Length && value[at] is >='0' and <='9' && length<1000)length=length*10+value[at++]-'0';
            if(length is <=0 or >=1000)throw Error("prefix length out of range (max 999)");
            lengths.Add(length);first=false;
        }
        Prefix=lengths.ToArray();
    }
    private static string[] Words4(string text)
    {
        List<string> result=[];int at=0;
        static bool Identifier(char c)=>c>=128 || char.IsAsciiLetterOrDigit(c) || c is '_' or '$';
        while(at<text.Length)
        {
            while(at<text.Length && !Identifier(text[at]) && text[at] is not ('\'' or '"' or '`' or '['))at++;
            if(at==text.Length)break;
            int start=at;char quote=text[at];
            if(quote is '\'' or '"' or '`' or '[')
            {char end=quote=='['?']':quote;at++;var b=new System.Text.StringBuilder();while(at<text.Length){char c=text[at++];if(c==end){if(quote!='[' && at<text.Length && text[at]==end){at++;b.Append(c);}else break;}else b.Append(c);}result.Add(b.ToString());}
            else{while(at<text.Length && Identifier(text[at]))at++;result.Add(text[start..at]);}
            // sqlite3Fts3InitTokenizer overwrites the token's following byte
            // with NUL and starts the next search one byte beyond it.
            at++;
        }
        return result.ToArray();
    }
    private static bool Boolean(string key,string value)=>value switch{"0"=>false,"1"=>true,_=>throw Error("malformed "+key+"=... directive")};
    internal static EngineException Error(string message)=>new(ResultCode.Error,message);
}
