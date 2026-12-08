using System.Text;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Values;

namespace PumaDB.Json;

internal static class JsonFunctions
{
    internal static SqlValue Invoke(Database db,string name,ReadOnlySpan<SqlValue> args)
    {
        try{return Execute(db,name,args);}
        catch(JsonBinary.ParseError){throw JsonBinary.Malformed();}
    }
    internal static ReadOnlySpan<byte> PathBytes(SqlValue value)=>SqlitePrintf.ZeroTerminated(value.Cast(Affinity.Text).Bytes);
    internal static string PathText(SqlValue value)=>Encoding.UTF8.GetString(PathBytes(value));
    private static SqlValue Execute(Database db,string name,ReadOnlySpan<SqlValue> args)
    {
        bool binary=name.StartsWith("jsonb",StringComparison.Ordinal);ReadOnlySpan<char> op=name.StartsWith("json",StringComparison.Ordinal)?name.AsSpan(binary?5:4).TrimStart('_'):name;
        if(op is "array" or "object" or "quote")
        {
            if(op is "object" && (args.Length&1)!=0)throw Error("json_object() requires an even number of arguments");
            if(binary && op is "array" or "object" && JsonBinary.TryConstructScalars(args,op is "object",db.Limits.ValueLength,out var constructed))
                return SqlValue.FromOwnedMemory(StorageClass.Blob,constructed).WithMetadata(74);
            var b=new JsonBinary.Builder();if(op is not "quote")b.Add(op is "array"?(byte)'[':(byte)'{');
            for(int i=0;i<args.Length;i++)
            {if(i>0)b.Add((byte)',');if(op is "object"){if(args[i].Type!=StorageClass.Text)throw Error("json_object() labels must be TEXT");b.Quoted(args[i++].Cast(Affinity.Text).Bytes);b.Add((byte)':');}JsonBinary.AppendSql(b,args[i]);CheckLength(db,b.Count);}
            if(op is not "quote")b.Add(op is "array"?(byte)']':(byte)'}');
            return binary?SqlValue.FromOwnedMemory(StorageClass.Blob,JsonBinary.ParseText(b.Memory.Span).Data).WithMetadata(74):SqlValue.FromOwnedMemory(StorageClass.Text,b.Memory).WithMetadata(74);
        }
        if(op is "valid")
        {
            long flags=args.Length==2?args[1].ToInteger():1;if(flags is <1 or >15)throw Error("FLAGS parameter to json_valid() must be between 1 and 15");if(args[0].Type==StorageClass.Null)return SqlValue.Null;
            if(JsonBinary.IsBinary(args[0]))return Integer((flags&4)!=0 || (flags&8)!=0 && new JsonBinary(args[0].ByteMemory).Validate()==0);
            if((flags&3)==0)return Integer(false);try{var parsed=Parse(db,args[0]);return Integer((flags&2)!=0 || !parsed.Nonstandard);}catch(JsonBinary.ParseError){return Integer(false);}
        }
        if(op is "error_position")
        {
            if(args[0].Type==StorageClass.Null)return SqlValue.Null;if(JsonBinary.IsBinary(args[0]))return SqlValue.FromInteger(new JsonBinary(args[0].ByteMemory).Validate());
            try{Parse(db,args[0]);return SqlValue.FromInteger(0);}catch(JsonBinary.ParseError error){ReadOnlySpan<byte> text=args[0].Cast(Affinity.Text).Bytes;int count=1;for(int i=0;i<Math.Min(error.Position,text.Length) && text[i]!=0;i++)if((text[i]&0xc0)!=0x80)count++;return SqlValue.FromInteger(count);}
        }
        if(args.IsEmpty || args[0].Type==StorageClass.Null || op is "extract" && args.Length<2)return SqlValue.Null;
        JsonBinary doc=Parse(db,args[0]);
        if(op is "extract" or "->" or "->>")
        {
            var b=args.Length>2?new JsonBinary.Builder():null;if(b is not null)b.Add((byte)'[');
            for(int i=1;i<args.Length;i++)
            {
                if(args[i].Type==StorageClass.Null)return SqlValue.Null;ReadOnlySpan<byte> path=PathBytes(args[i]);
                if(op is "->" or "->>" && (path.IsEmpty || path[0]!='$'))
                {
                    ReadOnlySpan<byte> prefix=args[i].Type==StorageClass.Integer?(args[i].Integer<0?"$[#"u8:"$["u8):path.Length>=3 && path[0]=='[' && path[^1]==']'?"$"u8:"$.\""u8;
                    int suffix=prefix.Length==1?0:1;byte[] expanded=new byte[prefix.Length+path.Length+suffix];prefix.CopyTo(expanded);path.CopyTo(expanded.AsSpan(prefix.Length));
                    if(suffix!=0)expanded[^1]=args[i].Type==StorageClass.Integer?(byte)']':(byte)'"';path=expanded;
                }
                int at=doc.Lookup(path,out _);
                if(b is null)return at<0?SqlValue.Null:op is "->"?doc.Result(at,false):doc.Sql(at,binary,op is not "->>");
                if(i>1)b.Add((byte)',');if(at<0)b.Add("null"u8);else doc.Render(at,b,0);
            }
            if(b is null)return SqlValue.Null;b.Add((byte)']');CheckLength(db,b.Count);return binary?SqlValue.FromOwnedMemory(StorageClass.Blob,JsonBinary.ParseText(b.Memory.Span).Data):SqlValue.FromOwnedMemory(StorageClass.Text,b.Memory).WithMetadata(74);
        }
        if(op is "type" or "array_length")
        {if(args.Length>1 && args[1].Type==StorageClass.Null)return SqlValue.Null;int at=args.Length>1?doc.Lookup(PathBytes(args[1]),out _):0;if(at<0)return SqlValue.Null;return op is "type"?SqlValue.FromText(JsonBinary.TypeNames[doc.Type(at)]):SqlValue.FromInteger(doc.Count(at));}
        if(op is "patch"){if(args[1].Type==StorageClass.Null)return SqlValue.Null;doc=JsonBinary.Patch(doc,Parse(db,args[1]));}
        else if(op is "set" or "insert" or "replace" or "array_insert")
        {
            if((args.Length&1)==0)throw Error("json_"+op.ToString()+"() needs an odd number of arguments");
            string mode=op switch{"set"=>"set","insert"=>"insert","replace"=>"replace",_=>"array_insert"};
            return Modify(db,doc,args,mode,binary);
        }
        else if(op is "remove")return Modify(db,doc,args,"remove",binary);
        else if(op is "pretty")
        {var b=new JsonBinary.Builder();doc.Render(0,b,0,args.Length<2 || args[1].Type==StorageClass.Null?"    "u8:PathBytes(args[1]),pretty:true);CheckLength(db,b.Count);return SqlValue.FromOwnedMemory(StorageClass.Text,b.Memory);}
        var result=doc.Result(0,binary);CheckLength(db,result.ByteLength);return result;
    }
    private static SqlValue Modify(Database db,JsonBinary doc,ReadOnlySpan<SqlValue> args,string mode,bool binary)
    {
        // Keep mutable edit state out of the shared function frame. Read-only
        // JSON calls should not initialize the editor's GC-tracked locals.
        var editor=new JsonBinary.Editor(doc);
        if(mode=="remove")
        {
            for(int i=1;i<args.Length;i++)
            {
                if(args[i].Type==StorageClass.Null)return SqlValue.Null;
                ReadOnlySpan<byte> path=PathBytes(args[i]);
                if(path.SequenceEqual("$"u8))return SqlValue.Null;
                editor.Edit(path,null,mode);
            }
        }
        else
        {
            for(int i=1;i<args.Length;i+=2)
            {
                if(args[i].Type==StorageClass.Null)continue;
                ReadOnlySpan<byte> path=PathBytes(args[i]);
                if(path.IsEmpty || path[0]!='$')throw JsonBinary.BadPath(Encoding.UTF8.GetString(path));
                editor.Edit(path,JsonBinary.FromSql(args[i+1]),mode);
                CheckLength(db,editor.Document.Data.Length);
            }
        }
        var result=editor.Finish(binary);CheckLength(db,result.ByteLength);return result;
    }
    internal static JsonBinary Parse(Database db,SqlValue input)
    {
        // json.c has a four-entry, statement-local text parse cache. Retain
        // immutable input ownership; byte comparison is required for reused cells.
        if(JsonBinary.IsBinary(input))return new(input.ByteMemory);
        input=input.Cast(Affinity.Text);var scope=db.ExecutingScope;
        if(scope is null)return JsonBinary.Parse(input);
        var cache=scope.JsonCache??=new List<(SqlValue,JsonBinary)>(4);
        for(int i=cache.Count-1;i>=0;i--)if(cache[i].Item1.ByteMemory.Equals(input.ByteMemory) || cache[i].Item1.Bytes.SequenceEqual(input.Bytes))
        {
            // jsonCacheSearch promotes a hit to most recently used. A
            // constant patch must not be evicted by changing target rows.
            var hit=cache[i];if(i!=cache.Count-1){cache.RemoveAt(i);cache.Add(hit);}
            WorkDiagnostics.Count(WorkCounter.JsonCacheHits);return hit.Item2;
        }
        WorkDiagnostics.Count(WorkCounter.JsonParsedBytes,input.ByteLength);
        var parsed=JsonBinary.Parse(input);if(cache.Count==4)cache.RemoveAt(0);cache.Add((input.OwnedCopy(),parsed));return parsed;
    }
    internal static void CheckLength(Database db,int length){if(length>db.Limits[LimitCategory.Length])throw new EngineException(ResultCode.TooBig,"string or blob too big");}
    private static SqlValue Integer(bool value)=>SqlValue.FromInteger(value?1:0);
    private static EngineException Error(string message)=>new(ResultCode.Error,message);
}
