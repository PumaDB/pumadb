using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Extensions;
using PumaDB.Values;
using System.Text;
using System.Text.Json;

namespace PumaDB.SqliteParity;

internal sealed partial class TclWorker
{
    private void RegisterFts4TestTokenizer(string name)
    {
        _callbacks[(name,"fts4-test-tokenizer",-1)] = _databases[name].RegisterFtsTokenizer("testtokenizer", _ => new LanguageTestTokenizer());
        Send(new {kind="result",code=0});
    }

    private sealed class LanguageTestTokenizer : FtsTokenizer
    {
        public override void Tokenize(ReadOnlySpan<byte> text,FtsTokenizeContext context,FtsTokenCallback emit)
        {
            // ext/fts3/fts3_test.c: ASCII letters, odd-language case
            // preservation, even-language lowercase and xLanguage failure.
            if(context.LanguageId>=100)throw new EngineException(ResultCode.Error,"SQL logic error");
            static bool Letter(byte c)=>c is >=(byte)'a' and <=(byte)'z' or >=(byte)'A' and <=(byte)'Z';
            for(int at=0;at<text.Length;)
            {
                if(!Letter(text[at])){at++;continue;}
                int start=at++;while(at<text.Length && Letter(text[at]))at++;
                byte[] token=text[start..at].ToArray();
                if((context.LanguageId&1)==0)for(int i=0;i<token.Length;i++)
                    if(token[i] is >=(byte)'A' and <=(byte)'Z')token[i]+=32;
                emit(token,start,at,FtsTokenFlags.None);
            }
        }
    }

    private void DropCorruptFtsTable(string name,JsonElement request)
    {
        var db=_databases[name];string schema=request.GetProperty("schema").GetString()!,table=request.GetProperty("table").GetString()!;
        string Data(string suffix)=>ShadowStore.Name(schema,table+suffix);
        bool defensive=db.Defensive;
        try
        {
            db.Defensive=false;
            db.Execute("DELETE FROM "+Data("_data")+";DELETE FROM "+Data("_config")+";"+
                "INSERT INTO "+Data("_data")+" VALUES(10,X'0000000000');"+
                "INSERT INTO "+Data("_config")+" VALUES('version',4);DROP TABLE "+Data(""));
        }
        finally{db.Defensive=defensive;}
        Send(new{kind="result",code=0});
    }

    private void FtsVarintFixture(JsonElement request)
    {
        ulong value=unchecked((ulong)request.GetProperty("value").GetInt64());
        var encoded=new System.Buffers.ArrayBufferWriter<byte>();
        FtsVarint.Write(encoded,value);
        int at=0;
        if(FtsVarint.Read(encoded.WrittenSpan,ref at)!=value || at!=encoded.WrittenCount)
            throw new InvalidDataException("FTS varint round-trip mismatch");
        if(value<=int.MaxValue)
        {
            at=0;
            if(FtsVarint.Int(encoded.WrittenSpan,ref at)!=(int)value || at!=encoded.WrittenCount)
                throw new InvalidDataException("FTS 32-bit varint round-trip mismatch");
        }
        Send(new {kind="result",code=0});
    }

    private void FtsTokenizeFixture(string name,JsonElement request)
    {
        var arguments=request.GetProperty("arguments").EnumerateArray().Select(a=>a.GetString()!).ToArray();
        if(arguments.Length==0)throw new EngineException(ResultCode.Error,"no such tokenizer: ");
        FtsTokenizer tokenizer;
        try{tokenizer=_databases[name].CreateFtsTokenizer(arguments[0],arguments.Skip(1).ToArray());}
        catch(EngineException error)
        {
            throw new EngineException(ResultCode.Error,error.Message.StartsWith("no such tokenizer:",StringComparison.Ordinal)
                ?"no such tokenizer: "+arguments[0]:"error in tokenizer.xCreate()");
        }
        using(tokenizer)
        {
            byte[] input=Convert.FromHexString(request.GetProperty("hex").GetString()!);
            var tokens=new List<object>();
            try
            {
                tokenizer.Tokenize(input,new(FtsTokenizeFlags.Document),(token,start,end,flags)=>
                    tokens.Add(new {hex=Convert.ToHexString(token),start,end,original=Convert.ToHexString(input.AsSpan(start,end-start)),flags=(int)flags}));
            }
            catch(EngineException){throw new EngineException(ResultCode.Error,"error in tokenizer.xTokenize()");}
            Send(new {kind="result",code=0,tokens});
        }
    }

    private void RegisterFtsDebug(string name)
    {
        _databases[name].RegisterModule("fts5_structure", new FtsStructureModule());
        foreach (string function in new[] { "fts5_expr", "fts5_expr_tcl" })
        {
            bool tcl = function == "fts5_expr_tcl";
            _callbacks[(name, function, -1)] = _databases[name].RegisterScalar(function, -1, (context, args) =>
            {
                if (args.Length == 0) throw new EngineException(ResultCode.Error, "wrong number of arguments to function " + function);
                int firstColumn = tcl && args.Length > 1 ? 2 : 1;
                string[] options = args[firstColumn..].ToArray().Select(a => a.GetText()).ToArray();
                var config = new FtsConfig(true, options, expressionFixture: true);
                using var tokenizer = _databases[name].CreateFtsTokenizer(config.Tokenizer, config.TokenizerArguments);
                var query = new FtsQuery(args[0].GetText(), config, tokenizer);
                context.SetResult(SqlValue.FromText(query.TestExpressionFormat(tcl, tcl && args.Length > 1 ? args[1].GetText() : "nearset")));
            });
        }
        foreach (string function in new[] { "fts5_fold", "fts5_isalnum" })
            _callbacks[(name, function, -1)] = _databases[name].RegisterScalar(function, -1, (context, args) =>
            {
                if (args.Length != 1 && !(function == "fts5_fold" && args.Length == 2))
                    throw new EngineException(ResultCode.Error, "wrong number of arguments to function " + function);
                int code = unchecked((int)args[0].ToInteger());
                int result = function == "fts5_fold" ? FtsUnicode.Fold(code, args.Length == 2 ? unchecked((int)args[1].ToInteger()) : 0)
                    : FtsUnicode.Category(code) is 0 or >= 5 and <= 9 or >= 13 and <= 15 or 31 ? 1 : 0;
                context.SetResult(SqlValue.FromInteger(result));
            });
        foreach (string function in new[] { "fts5_decode", "fts5_decode_none" })
            _callbacks[(name, function, 2)] = _databases[name].RegisterScalar(function, 2,
                (context, args) => context.SetResult(SqlValue.FromText(DecodeFtsPage(args[0].ToInteger(), args[1].Bytes, function == "fts5_decode_none"))));
        _callbacks[(name, "fts5_rowid", -1)] = _databases[name].RegisterScalar("fts5_rowid", -1, (context, args) =>
        {
            if (args.Length == 0) throw FtsConfig.Error("should be: fts5_rowid(subject, ....)");
            if (!args[0].GetText().Equals("segment", StringComparison.OrdinalIgnoreCase))
                throw FtsConfig.Error("first arg to fts5_rowid() must be 'segment'");
            if (args.Length != 3) throw FtsConfig.Error("should be: fts5_rowid('segment', segid, pgno))");
            context.SetResult(SqlValue.FromInteger(unchecked(((long)(int)args[1].ToInteger() << 37) + (int)args[2].ToInteger())));
        });
        Send(new { kind = "result", code = 0 });
    }

    private void RegisterFts4Expression(string name)
    {
        foreach(string function in new[]{"fts3_exprtest","fts3_exprtest_rebalance"})
        _callbacks[(name,function,-1)]=_databases[name].RegisterScalar(function,-1,(context,args)=>
        {
            if(args.Length<3)throw FtsConfig.Error("Usage: fts3_exprtest(tokenizer, expr, col1, ...");
            var config=new FtsConfig(false,["tokenize="+args[0].GetText()],expressionFixture:true)
            {Columns=args[2..].ToArray().Select(a=>a.GetText()).ToArray()};
            FtsTokenizer tokenizer;
            FtsTokenizer? firstTokenPath = null;
            var previousCreation = _ftsExpressionTokenizerCreated;
            _ftsExpressionTokenizerCreated = (database, tokenizerName, created) =>
            {
                // The public API returns an ownership lease. Capture only
                // our exact requested factory's inactive built-in instance;
                // keep the lease alive and dispose it normally below.
                if (ReferenceEquals(database, _databases[name]) &&
                    tokenizerName.Equals(config.Tokenizer, StringComparison.OrdinalIgnoreCase) &&
                    !ReferenceEquals(created.ExpressionTokenizer, created))
                    firstTokenPath = created.ExpressionTokenizer;
            };
            try{tokenizer=_databases[name].CreateFtsTokenizer(config.Tokenizer,config.TokenizerArguments,fts5:false);}
            catch(EngineException e)when(e.Message.StartsWith("no such tokenizer:",StringComparison.Ordinal))
            {throw FtsConfig.Error("unknown tokenizer: "+config.Tokenizer);}
            finally { _ftsExpressionTokenizerCreated = previousCreation; }
            using(tokenizer)context.SetResult(SqlValue.FromText(FtsQuery.TestBasicExpression(args[1].GetText(),config,
                firstTokenPath ?? tokenizer,
                rebalance:function=="fts3_exprtest_rebalance")));
        });
        Send(new{kind="result",code=0});
    }

    private static string DecodeFtsMetadata(long id, ReadOnlySpan<byte> bytes)
    {
        // fts5_index.c's debug formatter is fixture code. It consumes the
        // actual managed shadow bytes, without querying a native connection.
        var text = new StringBuilder();
        int at = 0;
        if (id == 1)
        {
            text.Append("{averages} ");
            while (at < bytes.Length)
            {
                if (at != 0) text.Append(' ');
                text.Append(unchecked((int)FtsVarint.Read(bytes, ref at, true)));
            }
            return text.ToString();
        }
        int logicalLength = bytes.Length;
        byte[] padded = new byte[logicalLength + 16];
        bytes.CopyTo(padded); bytes = padded;
        at = 4;
        bool origins = bytes[4..].StartsWith((ReadOnlySpan<byte>)[255, 0, 0, 1]);
        if (origins) at += 4;
        int levels = FtsVarint.Int(bytes, ref at, true), count = FtsVarint.Int(bytes, ref at, true);
        _ = FtsVarint.Read(bytes, ref at, true);
        if (levels > 2000 || count > 2000) throw FtsVarint.Corrupt();
        text.Append("{structure}");
        int previousMerge = 0;
        for (int level = 0; level < levels; level++)
        {
            if (at >= logicalLength) throw FtsVarint.Corrupt();
            int merge = FtsVarint.Int(bytes, ref at, true), segments = FtsVarint.Int(bytes, ref at, true);
            if (segments < merge || segments > count || previousMerge != 0 && segments == 0 || level == levels - 1 && merge != 0) throw FtsVarint.Corrupt();
            previousMerge = merge;
            count -= segments;
            text.Append($" {{lvl={level} nMerge={merge} nSeg={segments}");
            for (int s = 0; s < segments; s++)
            {
                if (at >= logicalLength) throw FtsVarint.Corrupt();
                int segment = FtsVarint.Int(bytes, ref at, true), first = FtsVarint.Int(bytes, ref at, true), last = FtsVarint.Int(bytes, ref at, true);
                if (last < first) throw FtsVarint.Corrupt();
                text.Append($" {{id={segment} leaves={first}..{last}");
                if (origins)
                {
                    ulong start = FtsVarint.Read(bytes, ref at, true), end = FtsVarint.Read(bytes, ref at, true);
                    for (int i = 0; i < 3; i++) _ = FtsVarint.Read(bytes, ref at, true);
                    if (start != 0) text.Append($" origin={start}..{end}");
                }
                text.Append('}');
            }
            text.Append('}');
        }
        if (count != 0) throw FtsVarint.Corrupt();
        return text.ToString();
    }

    private void RegisterFtsOriginText(string name)
    {
        var db = _databases[name];
        db.RegisterFtsTokenizer("origintext", arguments => arguments.Count == 0
            ? throw new EngineException(ResultCode.Error, "SQL logic error")
            : new OriginTextTokenizer(db.CreateFtsTokenizer(arguments[0], arguments.Skip(1).ToArray())));
        Send(new { kind = "result", code = 0 });
    }

    // ext/fts5/fts5_tcl.c xOriginToken appends the original UTF-8 spelling
    // only when normalization changed the token. This is a real tokenizer
    // callback, including colocated flags and byte offsets, not an SQL oracle.
    private sealed class OriginTextTokenizer(FtsTokenizer inner) : FtsTokenizer
    {
        public override void Tokenize(ReadOnlySpan<byte> text, FtsTokenizeContext context, FtsTokenCallback emit)
        {
            byte[] input = text.ToArray();
            inner.Tokenize(text, context, (token, start, end, flags) =>
            {
                var original = input.AsSpan(start, end - start);
                if (token.SequenceEqual(original)) emit(token, start, end, flags);
                else
                {
                    byte[] annotated = new byte[token.Length + 1 + original.Length];
                    token.CopyTo(annotated);
                    original.CopyTo(annotated.AsSpan(token.Length + 1));
                    emit(annotated, start, end, flags);
                }
            });
        }

        public override void Dispose() => inner.Dispose();
    }
}
