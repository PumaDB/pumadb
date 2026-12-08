using System.Buffers;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Values;
using PumaDB.Sql;

namespace PumaDB.Vm;

internal static partial class ExpressionRuntime
{
    internal static bool CanCompileFunction(CallExpression call)=>call.Function is null && call.VirtualFunction is null && !call.IsWindow && call.Window.Count==0 &&
        call.Name.ToLowerInvariant() is "date" or "time" or "datetime" or "julianday" or "unixepoch" or "strftime" or "timediff" or "concat" or "concat_ws" or "format" or "printf" or "sign" or "subtype" or "unistr" or "unistr_quote" or
        "json" or "jsonb" or "json_array" or "jsonb_array" or "json_object" or "jsonb_object" or "json_quote" or "json_valid" or "json_error_position" or "json_extract" or "jsonb_extract" or "json_type" or "json_array_length" or "json_patch" or "jsonb_patch" or "json_set" or "jsonb_set" or "json_insert" or "jsonb_insert" or "json_replace" or "jsonb_replace" or "json_remove" or "jsonb_remove" or "json_array_insert" or "jsonb_array_insert" or "json_pretty" or "->" or "->>" or
        "ceil" or "ceiling" or "floor" or "trunc" or "ln" or "log" or "log10" or "log2" or "exp" or "pow" or "power" or "mod" or "acos" or "asin" or "atan" or "atan2" or "cos" or "sin" or "tan" or "cosh" or "sinh" or "tanh" or "acosh" or "asinh" or "atanh" or "sqrt" or "radians" or "degrees" or "pi" or
        "length" or "octet_length" or "lower" or "upper" or "substr" or "substring" or "instr" or "abs" or "round" or "min" or "max" or "nullif" or "unicode" or "char" or "quote" or "hex" or "unhex" or "trim" or "ltrim" or "rtrim" or "replace" or "typeof" && call.FunctionInfo is {Scalar:true};
    internal static BuiltinCollation FunctionCollation(CallExpression call,SqlRow? row)
    {
        foreach(var argument in call.Arguments)
        {if(ExplicitCollation(argument) is { } explicitCollation)return explicitCollation;if(IsColumn(argument))return CollationOf(argument,row);}
        return BuiltinCollation.Binary;
    }
    internal static SqlValue CompiledFunction(Database db,CallExpression call,string name,SqlValue[] args,BuiltinCollation collation,SqliteMath.Operation math=SqliteMath.Operation.None)
    {
        if(call.ConstantFunction && !db.PureFunctions && db.ExecutingScope is {} scope)
        {
            var cache=scope.ConstantFunctions??=new(ReferenceEqualityComparer.Instance);
            if(cache.TryGetValue(call,out var value))return value;
            value=CheckLength(db,math!=SqliteMath.Operation.None?SqliteMath.Invoke(math,args):CompiledImplementation(db,name,args,collation));cache.Add(call,value.OwnedCopy());return value;
        }
        return CheckLength(db,math!=SqliteMath.Operation.None?SqliteMath.Invoke(math,args):CompiledImplementation(db,name,args,collation));
    }
    internal static SqlValue CheckLength(Database db,SqlValue value)
    {
        if(value.ByteLength>db.Limits.ValueLength)throw new EngineException(ResultCode.TooBig,"string or blob too big");
        return value;
    }
    internal static SqlValue ConcatOperator(Database db,SqlValue left,SqlValue right)
    {
        if(left.Type==StorageClass.Null || right.Type==StorageClass.Null)return SqlValue.Null;
        var encoding=db.ConnectionEncoding;left=left.Cast(Affinity.Text,encoding);right=right.Cast(Affinity.Text,encoding);var result=new byte[CheckedLength(db,(long)left.ByteLength+right.ByteLength)];left.Bytes.CopyTo(result);right.Bytes.CopyTo(result.AsSpan(left.ByteLength));return SqlValue.FromOwnedBytes(StorageClass.Text,result,encoding);
    }
    private static SqlValue CompiledImplementation(Database db,string name,SqlValue[] args,BuiltinCollation collation)
    {
        SqlValue a=args.Length>0?args[0]:default;
        switch(name)
        {
            case "length":return a.Type==StorageClass.Null?SqlValue.Null:SqlValue.FromInteger(a.Type==StorageClass.Blob?a.ByteLength:SqliteText.CharacterLength(a.Cast(Affinity.Text).Bytes));
            case "octet_length":return OctetLength(db,a);
            case "typeof":return TypeNames[(int)a.Type];
            case "lower":case "upper":return AsciiCase(a,name=="upper");
            case "substr":case "substring":return a.Type==StorageClass.Null || args[1].Type==StorageClass.Null || args.Length==3 && args[2].Type==StorageClass.Null?SqlValue.Null:Substring(a,args[1].ToInteger(),args.Length==3?args[2].ToInteger():long.MaxValue);
            case "instr":return InstrBytes(a,args[1]);
            case "abs":if(a.Type==StorageClass.Null)return a;if(a.Type==StorageClass.Integer){if(a.Integer==long.MinValue)throw Error("integer overflow");return SqlValue.FromInteger(Math.Abs(a.Integer));}return SqlValue.FromReal(Math.Abs(a.ToReal()));
            case "round":return a.Type==StorageClass.Null || args.Length>1 && args[1].Type==StorageClass.Null?SqlValue.Null:SqlValue.FromReal(SqliteNumeric.Round(a.ToReal(),args.Length>1?(int)Math.Clamp(args[1].ToInteger(),0,30):0));
            case "min":case "max":
                if(a.Type==StorageClass.Null)return a;for(int i=1;i<args.Length;i++){if(args[i].Type==StorageClass.Null)return SqlValue.Null;int c=SqlValue.Compare(args[i],a,collation,db.ConnectionEncoding);if(name=="min"?c<=0:c>0)a=args[i];}return a;
            case "nullif":return SqlValue.Compare(a,args[1],collation,db.ConnectionEncoding)==0?SqlValue.Null:a;
            case "unicode":a=a.Cast(Affinity.Text);if(a.ByteLength==0 || a.Bytes[0]==0)return SqlValue.Null;int offset=0;return SqlValue.FromInteger(SqliteText.ReadUtf8(a.Bytes,ref offset));
            case "char":var b=new PumaDB.Json.JsonBinary.Builder(args.Length*4);foreach(var arg in args){long cp=arg.ToInteger();PumaDB.Json.JsonBinary.AppendUtf8(b,cp is <0 or >0x10ffff?0xfffd:(uint)cp);}return SqlValue.FromOwnedMemory(StorageClass.Text,b.Memory);
            case "quote":return QuoteValue(a,false);
            case "hex":return SqlValue.FromText(Convert.ToHexString(a.Type is StorageClass.Blob or StorageClass.Text?a.Bytes:a.Cast(Affinity.Text).Bytes));
            case "unhex":return Unhex(a,args.Length>1?args[1]:SqlValue.FromText(""));
            case "trim":case "ltrim":case "rtrim":return TrimBytes(db,name,a,args.Length>1?args[1]:SqlValue.FromText(" "));
            case "replace":return ReplaceBytes(db,a,args[1],args[2]);
            default:return ExtendedFunction(db,name,args);
        }
    }
    private static SqlValue AsciiCase(SqlValue value,bool upper)
    {
        if(value.Type==StorageClass.Null)return value;byte[] bytes=value.Cast(Affinity.Text).Bytes.ToArray();
        for(int i=0;i<bytes.Length;i++)if(upper?bytes[i] is >=97 and <=122:bytes[i] is >=65 and <=90)bytes[i]=(byte)(bytes[i]+(upper?-32:32));return SqlValue.FromOwnedBytes(StorageClass.Text,bytes);
    }
    private static SqlValue OctetLength(Database db,SqlValue value)=>value.Type switch
    {StorageClass.Null=>SqlValue.Null,StorageClass.Text or StorageClass.Blob=>SqlValue.FromInteger(value.ByteLength),_=>SqlValue.FromInteger(value.Cast(Affinity.Text).ByteLength*(db.ConnectionEncoding==PumaDB.Values.TextEncoding.Utf8?1:2))};
    private static int CheckedLength(Database db,long length) => length>db.Limits[LimitCategory.Length]?throw new EngineException(ResultCode.TooBig,"string or blob too big"):(int)length;
    private static SqlValue ExtendedFunction(Database db,string name,SqlValue[] args)
    {
        if(name.StartsWith("json",StringComparison.Ordinal) || name is "->" or "->>")return PumaDB.Json.JsonFunctions.Invoke(db,name,args);
        switch(name)
        {
            case "ceil":case "ceiling":case "floor":case "trunc":case "ln":case "log":case "log10":case "log2":
            case "exp":case "pow":case "power":case "mod":case "acos":case "asin":case "atan":case "atan2":
            case "cos":case "sin":case "tan":case "cosh":case "sinh":case "tanh":case "acosh":case "asinh":case "atanh":
            case "sqrt":case "radians":case "degrees":case "pi":return SqliteMath.Invoke(name,args);
            case "date":case "time":case "datetime":case "julianday":case "unixepoch":case "strftime":case "timediff":
                return SqliteDateTime.Function(db,name,args);
            case "concat":case "concat_ws":
                if(name=="concat_ws" && args[0].Type==StorageClass.Null)return SqlValue.Null;
                int start=name=="concat_ws"?1:0;SqlValue separator=start==1?args[0].Cast(Affinity.Text):SqlValue.Null;long length=0;int count=0;
                for(int i=start;i<args.Length;i++)if(args[i].Type!=StorageClass.Null){args[i]=args[i].Cast(Affinity.Text);length+=args[i].ByteLength;if(count++>0)length+=separator.ByteLength;}
                var bytes=new byte[CheckedLength(db,length)];int offset=0;count=0;
                for(int i=start;i<args.Length;i++)if(args[i].Type!=StorageClass.Null){if(count++>0){separator.Bytes.CopyTo(bytes.AsSpan(offset));offset+=separator.ByteLength;}args[i].Bytes.CopyTo(bytes.AsSpan(offset));offset+=args[i].ByteLength;}
                return SqlValue.FromOwnedBytes(StorageClass.Text,bytes);
            case "format":case "printf":return SqlitePrintf.Format(args,db.Limits[LimitCategory.Length],db.ConnectionEncoding);
            case "sign":var numeric=args[0].ApplyAffinity(Affinity.Numeric);return numeric.Type is StorageClass.Integer or StorageClass.Real?SqlValue.FromInteger(Math.Sign(numeric.ToReal())):SqlValue.Null;
            case "subtype":return SqlValue.FromInteger(args[0].Subtype);
            case "sqlite_source_id":return SqlValue.FromText("2026-10-09 15:46:58 be8d059e9a49089ab2dce5ed26dd87aaf598fdc5fbe0b107c0dd758464bcd5e3");
            case "sqlite_compileoption_get":long option=args[0].ToInteger();return (ulong)option<(ulong)PumaDB.Sql.RuntimeCatalog.CompileOptions.Length?SqlValue.FromText(PumaDB.Sql.RuntimeCatalog.CompileOptions[option]):SqlValue.Null;
            case "sqlite_compileoption_used":return args[0].Type==StorageClass.Null?SqlValue.Null:SqlValue.FromInteger(PumaDB.Sql.RuntimeCatalog.CompileOptionUsed(args[0].GetText())?1:0);
            case "sqlite_log":db.Options.Log?.Invoke((int)args[0].ToInteger(),args[1].GetText());return SqlValue.Null;
            case "unistr":return Unistr(args[0]);
            case "unistr_quote":return QuoteValue(args[0],true);
            case "match":throw Error("unable to use function MATCH in the requested context");
            case "snippet":case "offsets":case "matchinfo":case "optimize":
                throw Error("unable to use function "+name+" in the requested context");
            case "rtreecheck":case "rtreedepth":case "rtreenode":return PumaDB.Extensions.RtreeFunctions.Evaluate(db,name,args);
            case "fts5_locale":return db.FtsLocale(args[0],args[1]);
            case "fts5_insttoken":return args[0].WithMetadata(73);
            case "fts5_source_id":return SqlValue.FromText("fts5: "+EngineInfo.SqliteSourceId);
            default:throw Error("no such function: "+name);
        }
    }
    private static SqlValue QuoteValue(SqlValue value,bool escape)
    {
        if(value.Type==StorageClass.Text)return SqlValue.FromOwnedBytes(StorageClass.Text,SqlitePrintf.Quote(SqlitePrintf.ZeroTerminated(value.Cast(Affinity.Text).Bytes),'Q',true,escape));
        if(value.Type==StorageClass.Real)return SqlValue.FromText(SqliteNumeric.PrintfReal(value.Real,'g',17,false,true,true,'\0',false));
        return SqlValue.FromText(value.Type switch{StorageClass.Null=>"NULL",StorageClass.Blob=>"X'"+Convert.ToHexString(value.Bytes)+"'",_=>value.GetText()});
    }
    private static SqlValue Unistr(SqlValue value)
    {
        if(value.Type==StorageClass.Null)return value;ReadOnlySpan<byte> source=value.Cast(Affinity.Text).Bytes;
        var output=new ArrayBufferWriter<byte>();int i=0;
        while(i<source.Length)
        {
            // func.c uses strchr: a NUL stops searching, but the remaining bytes
            // are copied with their explicit length, including later backslashes.
            int n=SqlitePrintf.ZeroTerminated(source[i..]).IndexOf((byte)'\\');
            if(n<0){output.Write(source[i..]);break;}output.Write(source.Slice(i,n));i+=n+1;
            if(i<source.Length && source[i]=='\\'){output.Write("\\"u8);i++;continue;}
            int digits=4;if(i<source.Length && source[i] is (byte)'+' or (byte)'u' or (byte)'U'){digits=source[i]=='+'?6:source[i]=='U'?8:4;i++;}
            uint cp=0;if(source.Length-i<digits)throw Error("invalid Unicode escape");
            for(int k=0;k<digits;k++){int h=HexDigit(source[i++]);if(h<0)throw Error("invalid Unicode escape");cp=(cp<<4)|(uint)h;}
            Span<byte> target=output.GetSpan(4);int size;
            if(cp<0x80){target[0]=(byte)cp;size=1;}else if(cp<0x800){target[0]=(byte)(0xc0|(cp>>6));target[1]=(byte)(0x80|(cp&63));size=2;}else if(cp<0x10000){target[0]=(byte)(0xe0|(cp>>12));target[1]=(byte)(0x80|((cp>>6)&63));target[2]=(byte)(0x80|(cp&63));size=3;}else{target[0]=(byte)(0xf0|((cp>>18)&7));target[1]=(byte)(0x80|((cp>>12)&63));target[2]=(byte)(0x80|((cp>>6)&63));target[3]=(byte)(0x80|(cp&63));size=4;}
            output.Advance(size);
        }
        return SqlValue.FromOwnedBytes(StorageClass.Text,output.WrittenSpan.ToArray());
    }
    private static int HexDigit(byte b)=>b is >=(byte)'0' and <=(byte)'9'?b-'0':(b|32) is >=(byte)'a' and <=(byte)'f'?(b|32)-'a'+10:-1;
    private static SqlValue Unhex(SqlValue value,SqlValue pass)
    {
        if(value.Type==StorageClass.Null || pass.Type==StorageClass.Null)return SqlValue.Null;
        ReadOnlySpan<byte> source=SqlitePrintf.ZeroTerminated(value.Cast(Affinity.Text).Bytes),allowed=pass.Cast(Affinity.Text).Bytes;
        byte[] result=new byte[source.Length/2];int at=0,count=0;
        while(at<source.Length)
        {
            int high=HexDigit(source[at]);
            if(high<0){uint cp=SqliteText.ReadUtf8(source,ref at);int j=0;bool found=false;while(j<allowed.Length)if(SqliteText.ReadUtf8(allowed,ref j)==cp){found=true;break;}if(!found)return SqlValue.Null;continue;}
            if(at+1>=source.Length || HexDigit(source[at+1]) is int low && low<0)return SqlValue.Null;
            result[count++]=(byte)((high<<4)|HexDigit(source[at+1]));at+=2;
        }
        return SqlValue.FromOwnedMemory(StorageClass.Blob,result.AsMemory(0,count));
    }
    private static SqlValue ReplaceBytes(Database db,SqlValue source,SqlValue find,SqlValue replacement)
    {
        if(source.Type==StorageClass.Null || find.Type==StorageClass.Null)return SqlValue.Null;
        source=source.Cast(Affinity.Text);find=find.Cast(Affinity.Text);
        if(find.ByteLength==0 || find.Bytes[0]==0)return source;
        if(replacement.Type==StorageClass.Null)return SqlValue.Null;replacement=replacement.Cast(Affinity.Text);
        var output=new ArrayBufferWriter<byte>();ReadOnlySpan<byte> remaining=source.Bytes;
        while(true){int index=remaining.IndexOf(find.Bytes);if(index<0){if((long)output.WrittenCount+remaining.Length>db.Limits[LimitCategory.Length])throw new EngineException(ResultCode.TooBig,"string or blob too big");output.Write(remaining);break;}if((long)output.WrittenCount+index+replacement.ByteLength>db.Limits[LimitCategory.Length])throw new EngineException(ResultCode.TooBig,"string or blob too big");output.Write(remaining[..index]);output.Write(replacement.Bytes);remaining=remaining[(index+find.ByteLength)..];}
        return SqlValue.FromOwnedBytes(StorageClass.Text,output.WrittenSpan.ToArray());
    }
    private static SqlValue TrimBytes(Database db,string name,SqlValue value,SqlValue set)
    {
        if(value.Type==StorageClass.Null || set.Type==StorageClass.Null)return SqlValue.Null;
        if(db.ConnectionEncoding!=TextEncoding.Utf8)
        {
            if(value.Type==StorageClass.Blob)value=value.Cast(Affinity.Text,db.ConnectionEncoding);
            if(set.Type==StorageClass.Blob)set=set.Cast(Affinity.Text,db.ConnectionEncoding);
        }
        ReadOnlySpan<byte> input=value.Cast(Affinity.Text).Bytes,characters=SqlitePrintf.ZeroTerminated(set.Cast(Affinity.Text).Bytes);
        if(characters.Length==1)
        {if(name!="rtrim")while(!input.IsEmpty && input[0]==characters[0])input=input[1..];if(name!="ltrim")while(!input.IsEmpty && input[^1]==characters[0])input=input[..^1];}
        else
        {
            if(name!="rtrim")while(!input.IsEmpty){int match=TrimMatch(input,characters,false);if(match==0)break;input=input[match..];}
            if(name!="ltrim")while(!input.IsEmpty){int match=TrimMatch(input,characters,true);if(match==0)break;input=input[..^match];}
        }
        return SqlValue.FromText(input,stripBom:false).Reencode(db.ConnectionEncoding);
    }
    private static int TrimMatch(ReadOnlySpan<byte> input,ReadOnlySpan<byte> characters,bool end)
    {int i=0;while(i<characters.Length){int n=SqlitePrintf.CharacterEnd(characters[i..],1);if(end?input.EndsWith(characters.Slice(i,n)):input.StartsWith(characters.Slice(i,n)))return n;i+=n;}return 0;}
    private static SqlValue InstrBytes(SqlValue hay,SqlValue needle)
    {
        if(hay.Type==StorageClass.Null || needle.Type==StorageClass.Null)return SqlValue.Null;
        bool blob=hay.Type==StorageClass.Blob && needle.Type==StorageClass.Blob;
        if(!blob){hay=hay.Cast(Affinity.Text);needle=needle.Cast(Affinity.Text);}
        ReadOnlySpan<byte> source=hay.Bytes,target=needle.Bytes;int i=0;long count=1;
        while(source.Length-i>=target.Length){if(source[i..].StartsWith(target))return SqlValue.FromInteger(count);i++;if(!blob)while(i<source.Length && (source[i]&0xc0)==0x80)i++;count++;}
        return SqlValue.FromInteger(0);
    }
}
