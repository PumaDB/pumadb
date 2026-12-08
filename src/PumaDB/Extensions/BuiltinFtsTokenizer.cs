using System.Buffers;
using System.Text;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Values;
namespace PumaDB.Extensions;
internal sealed class BuiltinFtsTokenizer:FtsTokenizer
{
    private readonly bool _fts5;
    private readonly string _name;
    private int _remove=1;
    private bool _caseSensitive;
    private bool _simpleDelimiters;
    private readonly HashSet<int> _include=[],_exclude=[];
    private readonly bool[] _categories=new bool[32];
    private bool[]? _asciiWords;
    private readonly FtsTokenizer? _wrapped;
    internal bool SupportsPattern(bool glob)=>_name=="trigram" && _remove==0 && (glob || !_caseSensitive);
    internal static FtsTokenizer Create(string name,IReadOnlyList<string> options,bool fts5,Database db)
        {
        try
        {
            var tokenizer=new BuiltinFtsTokenizer(name.ToLowerInvariant(),options,fts5,db);
            if(tokenizer._name!="trigram" && tokenizer._wrapped is null)
            {
                tokenizer._asciiWords=new bool[tokenizer._name=="unicode61"?128:256];
                for(int i=0;i<tokenizer._asciiWords.Length;i++)tokenizer._asciiWords[i]=tokenizer.Word(i);
            }
            return tokenizer;
        }
        catch(EngineException error) when(error.Code==ResultCode.Error && fts5 && name is "trigram" or "ascii" or "unicode61" or "porter")
        {throw Error("error in tokenizer constructor");}
        catch(EngineException error) when(error.Code==ResultCode.Error && !fts5 && name is "simple" or "unicode61" or "porter")
        {throw Error("unknown tokenizer");}
    }
    private BuiltinFtsTokenizer(string name,IReadOnlyList<string> options,bool fts5,Database db)
    {
        _fts5=fts5;_name=name;SetCategories("L* N* Co");
        if(name=="porter" && fts5)
        {
            // fts5PorterCreate collapses repeated porter names. Recursively
            // wrapping/copying this tail makes the original large directive
            // quadratic and eventually exhausts the heap or stack.
            int at=0;while(at<options.Count && options[at].Equals("porter",StringComparison.OrdinalIgnoreCase))at++;
            _wrapped=db.OpenTokenizer(at==options.Count?"unicode61":options[at],at==options.Count?[]:options.Skip(at+1).ToArray(),true);return;
        }
        if(name is not ("simple" or "unicode61" or "porter" or "ascii" or "trigram") || !fts5 && name is "ascii" or "trigram" || fts5 && name=="simple")throw Error((fts5?"no such tokenizer: ":"unknown tokenizer: ")+name);
        if(name=="trigram")_remove=0;
        // The legacy simple tokenizer reads argv[1] only when argc>1.
        if(name=="simple"){if(options.Count>1){_simpleDelimiters=true;foreach(byte c in Encoding.UTF8.GetBytes(options[1])){if(c>=128)throw Error("delimiters must be ASCII");_exclude.Add(c);}}return;}
        if(name=="porter")return;
        if(fts5 && options.Count%2!=0)throw Error("tokenizer option needs a value");
        for(int i=0;i<options.Count;i++)
        {
            string key,value;int equals=options[i].IndexOf('=');
            if(!fts5 && equals<0)throw Error("unknown tokenizer option: "+options[i]);
            if(!fts5 && equals>=0){key=options[i][..equals];value=options[i][(equals+1)..];}
            else{key=options[i];if(++i>=options.Count)throw Error("tokenizer option needs a value");value=options[i];}
            if(fts5)key=key.ToLowerInvariant();
            switch(key)
            {
                case "remove_diacritics":if(!int.TryParse(value,out _remove) || _remove<0 || _remove>2 || name is not ("unicode61" or "trigram"))throw Error("invalid remove_diacritics");if(name=="trigram" && _remove>0)_remove=2;break;
                case "tokenchars" when name is "unicode61" or "ascii":AddExceptions(value,true);break;
                case "separators" when name is "unicode61" or "ascii":AddExceptions(value,false);break;
                case "categories" when fts5 && name=="unicode61":Array.Clear(_categories);SetCategories(value);break;
                case "case_sensitive" when name=="trigram":if(value is not ("0" or "1"))throw Error("invalid case_sensitive");_caseSensitive=value=="1";break;
                default:throw Error("unknown tokenizer option: "+key);
            }
        }
        if(_caseSensitive && _remove!=0)throw Error("case_sensitive and remove_diacritics are incompatible");
    }
    private void AddExceptions(string value,bool word)
    {
        foreach(var rune in value.EnumerateRunes())
        {
            int code=rune.Value;
            if(_name=="ascii" && code>=128)continue;
            // Unicode exceptions invert the original classification. FTS5
            // uses that rule only beyond ASCII; its ASCII table is replaced
            // directly. FTS4 applies the inversion rule to every codepoint.
            if(_name=="unicode61" && (!_fts5 || code>=128) &&
                ((_fts5?_categories[FtsUnicode.Category(code)]:FtsUnicode.IsAlnum(code))==word ||
                 FtsUnicode.IsDiacritic(code)))continue;
            if(word){_include.Add(code);_exclude.Remove(code);}
            else{_exclude.Add(code);_include.Remove(code);}
        }
    }
    private static EngineException Error(string text)=>new(ResultCode.Error,text);
    private void SetCategories(string value)
    {
        string[] categories=["","Cc","Cf","Cn","Cs","Ll","Lm","Lo","Lt","Lu","Mc","Me","Mn","Nd","Nl","No","Pc","Pd","Pe","Pf","Pi","Po","Ps","Sc","Sk","Sm","So","Zl","Zp","Zs","LC","Co"];
        _categories[0]=true;
        foreach(var name in value.Split([' ','\t'],StringSplitOptions.RemoveEmptyEntries))
        {bool found=false;for(int i=1;i<categories.Length;i++)if(name==categories[i] || name.Length==2 && name[1]=='*' && name[0]==categories[i][0]){_categories[i]=true;found=true;}if(!found)throw Error("invalid unicode category");}
    }
    private bool Word(int cp)
    {
        if(cp==0 && _fts5 && _name=="unicode61")return false; // sqlite3Fts5UnicodeAscii
        // unicode61 never promotes combining diacritics to token starts via
        // exceptions. They may still extend a token in the inner loop.
        if(_include.Contains(cp) && !(_name=="unicode61" && FtsUnicode.IsDiacritic(cp)))return true;if(_exclude.Contains(cp))return false;
        if(_name=="unicode61")return _fts5?_categories[FtsUnicode.Category(cp)]:FtsUnicode.IsAlnum(cp);
        if(_name=="simple" && (_simpleDelimiters || cp==0))return true;
        if(_name=="porter" && cp==95)return true;
        return cp>=128 || cp is >=48 and <=57 or >=65 and <=90 or >=97 and <=122;
    }
    public override void Tokenize(ReadOnlySpan<byte> text,FtsTokenizeContext context,FtsTokenCallback emit)
    {
        if(_wrapped is not null){_wrapped.Tokenize(text,context,(token,start,end,flags)=>emit(PorterStemmer.Stem(token,false),start,end,flags));return;}
        if(_name=="trigram"){Trigrams(text,emit);return;}
        if(_name is "simple" or "porter" or "ascii")
        {
            ArrayBufferWriter<byte>? buffer=null;int p=0;
            while(p<text.Length)
            {
                while(p<text.Length && !_asciiWords![text[p]])p++;int start=p;bool fold=false;
                while(p<text.Length && _asciiWords![text[p]]){fold|=text[p] is >=65 and <=90;p++;}
                if(p==start)break;var token=text[start..p];
                if(fold)
                {
                    buffer??=new();buffer.Clear();var target=buffer.GetSpan(token.Length);
                    for(int i=0;i<token.Length;i++){byte c=token[i];target[i]=c is >=65 and <=90?(byte)(c+32):c;}
                    buffer.Advance(token.Length);token=buffer.WrittenSpan;
                }
                if(_name=="porter")emit(PorterStemmer.Stem(token,true),start,p,FtsTokenFlags.None);else emit(token,start,p,FtsTokenFlags.None);
            }
            return;
        }
        ArrayBufferWriter<byte>? output=null;int at=0;
        while(at<text.Length)
        {
            // fts5UnicodeTokenize uses its configured ASCII character table
            // before Unicode folding. Borrow already-folded input; only an
            // uppercase or non-ASCII token needs invocation-local scratch.
            if(text[at]<128)
            {
                if(!_asciiWords![text[at]]){at++;continue;}
                int from=at;bool fold=false;
                while(at<text.Length && text[at]<128 && _asciiWords![text[at]])
                {fold|=text[at] is >=65 and <=90;at++;}
                if(at==text.Length || text[at]<128)
                {
                    var ascii=text[from..at];
                    if(fold)
                    {
                        output??=new();output.Clear();var target=output.GetSpan(ascii.Length);
                        Ascii.ToLower(ascii,target,out int written);output.Advance(written);ascii=output.WrittenSpan;
                    }
                    emit(ascii,from,at,FtsTokenFlags.None);continue;
                }
                // A non-ASCII continuation may be a letter or a combining
                // mark. The ordinary decoder decides the complete boundary.
                at=from;
            }
            int start=at;int cp=(int)SqliteText.ReadUtf8(text,ref at);if(!Word(cp))continue;
            output??=new();output.Clear();int end=at;
            while(true)
            {
                int folded=_name=="unicode61"?cp<0?cp:FtsUnicode.Fold(cp,_remove):cp is >=65 and <=90?cp+32:cp;
                if(folded!=0)Append(output,folded);end=at;
                if(at>=text.Length)break;int next=at;cp=(int)SqliteText.ReadUtf8(text,ref next);
                if(!Word(cp) && !(_name=="unicode61" && FtsUnicode.IsDiacritic(cp)))break;at=next;
            }
            var token=output.WrittenSpan;
            if(_name=="porter")emit(PorterStemmer.Stem(token,true),start,end,FtsTokenFlags.None);else emit(token,start,end,FtsTokenFlags.None);
        }
    }
    // Only the basic FTS4 parser consumes one token. Keep the ordinary
    // document/FTS5 tokenizer loop unchanged, including its tiered hot path.
    internal void TokenizeFirst(ReadOnlySpan<byte> text,FtsTokenizeContext context,FtsTokenCallback emit)
    {
        if(_name is "simple" or "porter")
        {
            int at=0;
            while(at<text.Length && !_asciiWords![text[at]])at++;
            if(at==text.Length)return;
            while(at<text.Length && _asciiWords![text[at]])at++;
            Tokenize(text[..at],context,emit);return;
        }
        int end=0;bool started=false;
        while(end<text.Length)
        {
            int next=end;int cp=(int)SqliteText.ReadUtf8(text,ref next);
            bool word=cp<128?_asciiWords![cp]:Word(cp);
            if(!word && !(started && FtsUnicode.IsDiacritic(cp)))
            {if(started)break;}
            else started=true;
            end=next;
        }
        if(started)Tokenize(text[..end],context,emit);
    }
    private void Trigrams(ReadOnlySpan<byte> text,FtsTokenCallback emit)
    {
        var units=new List<(int Code,int Start)>();int at=0;
        while(at<text.Length){int start=at,cp=(int)SqliteText.ReadUtf8(text,ref at);cp=_caseSensitive?cp:FtsUnicode.Fold(cp,_remove);if(cp!=0)units.Add((cp,start));}
        // fts5TriTokenize includes folded-away combining marks through the
        // start of the next retained character in each token's byte range.
        var output=new ArrayBufferWriter<byte>(12);for(int i=0;i+2<units.Count;i++){output.Clear();for(int j=0;j<3;j++)Append(output,units[i+j].Code);emit(output.WrittenSpan,units[i].Start,i+3<units.Count?units[i+3].Start:text.Length,FtsTokenFlags.None);}
    }
    private static void Append(ArrayBufferWriter<byte> writer,int code)
    {
        // SQLite's WRITE_UTF8 accepts the permissive READ_UTF8 result, even
        // above Unicode's scalar limit. Rune would reject or replace it.
        uint cp=unchecked((uint)code);var bytes=writer.GetSpan(4);int length;
        if(cp<0x80){bytes[0]=(byte)cp;length=1;}
        else if(cp<0x800){bytes[0]=(byte)(0xc0+((cp>>6)&31));bytes[1]=(byte)(0x80+(cp&63));length=2;}
        else if(cp<0x10000){bytes[0]=(byte)(0xe0+((cp>>12)&15));bytes[1]=(byte)(0x80+((cp>>6)&63));bytes[2]=(byte)(0x80+(cp&63));length=3;}
        else{bytes[0]=(byte)(0xf0+((cp>>18)&7));bytes[1]=(byte)(0x80+((cp>>12)&63));bytes[2]=(byte)(0x80+((cp>>6)&63));bytes[3]=(byte)(0x80+(cp&63));length=4;}
        writer.Advance(length);
    }
    public override void Dispose()=>_wrapped?.Dispose();
}
