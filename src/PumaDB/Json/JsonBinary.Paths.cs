using System.Globalization;
using System.Text;
using System.Runtime.CompilerServices;
using PumaDB.Core;
using PumaDB.Values;

namespace PumaDB.Json;

internal sealed partial class JsonBinary
{
    internal int Count(int at)
    {if(Type(at)!=Array)return 0;int j=at+Header(at,out int size),end=j+size,count=0;while(j<end){j=End(j);count++;}if(j!=end)throw Malformed();return count;}
    private static ReadOnlySpan<byte> Key(ReadOnlySpan<byte> path,scoped ref int consumed,out bool raw)
    {
        int i=1;if(path.Length<=1)throw BadPath(Encoding.UTF8.GetString(path));
        if(path[i]=='"')
        {int start=++i;while(i<path.Length && path[i]!='"'){if(path[i]=='\\' && i+1<path.Length)i++;i++;}if(i==path.Length)throw BadPath(Encoding.UTF8.GetString(path));ReadOnlySpan<byte> key=path[start..i];consumed=i+1;raw=!key.Contains((byte)'\\');return key;}
        while(i<path.Length && path[i] is not ((byte)'.' or (byte)'['))i++;if(i==1)throw BadPath(Encoding.UTF8.GetString(path));consumed=i;raw=true;return path[1..i];
    }
    private long Index(int at,ReadOnlySpan<byte> path,out int consumed)
    {
        int i=1;long index=0;
        if(i<path.Length && path[i]=='#')
        {
            index=Count(at);i++;
            if(i+1<path.Length && path[i]=='-' && Digit(path[i+1])){i++;long back=0;while(i<path.Length && Digit(path[i])){if(back<uint.MaxValue)back=back*10+path[i]-'0';i++;}if(back>index){consumed=path.Length;return -1;}index-=back;}
        }
        else
        {int start=i;while(i<path.Length && Digit(path[i])){if(index<uint.MaxValue)index=index*10+path[i]-'0';i++;}if(i==start)throw BadPath(Encoding.UTF8.GetString(path));}
        if(i==path.Length || path[i]!=']')throw BadPath(Encoding.UTF8.GetString(path));consumed=i+1;return index;
    }
    private static bool LabelEquals(byte type,ReadOnlySpan<byte> value,ReadOnlySpan<byte> key,bool raw)
    {
        if(type is Text or TextRaw && raw)return key.SequenceEqual(value);
        ReadOnlyMemory<byte> unescapedKey=raw?default:Unescape(key),unescapedValue=type is Text or TextRaw?default:Unescape(value);
        return (raw?key:unescapedKey.Span).SequenceEqual(type is Text or TextRaw?value:unescapedValue.Span);
    }
    internal int Lookup(string path,out int label)
        =>Lookup(Encoding.UTF8.GetBytes(path),out label);
    internal int Lookup(ReadOnlySpan<byte> path,out int label)
    {
        if(path.IsEmpty || path[0]!='$')throw BadPath(Encoding.UTF8.GetString(path));
        try {return Lookup(0,path[1..],out label);}
        // json.c reports the caller's complete path, not the suffix at which
        // lookup failed. Only error construction owns/decodes that string.
        catch(EngineException error) when(error.Data.Contains("json-path"))
        {throw BadPath(Encoding.UTF8.GetString(path));}
    }
    private int Lookup(int at,ReadOnlySpan<byte> path,out int label)
    {
        label=0;int depth=0;
        while(!path.IsEmpty)
        {
            if(++depth>=1000)throw TooDeep();byte type=Type(at);int header=Header(at,out int size),j=at+header,end=j+size;
            if(path[0]=='.')
            {
                int consumed=0;ReadOnlySpan<byte> key=Key(path,ref consumed,out bool raw);if(type!=Object)return -1;if(!raw){key=Unescape(key).Span;raw=true;}bool found=false;
                while(j<end)
                {
                    byte labelType=Type(j);if(labelType<Text || labelType>TextRaw)throw Malformed();
                    int labelStart=j+Header(j,out int labelSize),val=labelStart+labelSize;
                    if(val>=end)throw Malformed();
                    if(LabelEquals(labelType,Data.Span.Slice(labelStart,labelSize),key,raw)){label=j;at=val;found=true;break;}
                    j=End(val);
                }
                if(!found){if(j!=end)throw Malformed();return -1;}path=path[consumed..];
            }
            else if(path[0]=='[')
            {
                if(type!=Array)return -1;long index=Index(at,path,out int consumed);if(index<0)return -1;
                while(j<end && index>0){j=End(j);index--;}if(j==end)return -1;if(j>end)throw Malformed();at=j;label=0;path=path[consumed..];
            }
            else throw BadPath(Encoding.UTF8.GetString(path));
        }
        Header(at,out _);if(Type(at)>Object)throw Malformed();return at;
    }
    internal JsonBinary Edit(string path,JsonBinary? value,string mode)
        =>Edit(Encoding.UTF8.GetBytes(path),value,mode);
    internal JsonBinary Edit(ReadOnlySpan<byte> path,JsonBinary? value,string mode)
    {var editor=new Editor(this);editor.Edit(path,value,mode);return editor.Document;}
    private static JsonBinary PadReplacement(int oldLength,JsonBinary value)
    {
        int difference=oldLength-value.Data.Length;
        if(difference is <1 or >8 || value.Type(0)<=False)return value;
        int header=value.Header(0,out int size),expanded=header+difference;
        if(expanded is not (2 or 3 or 5 or 9))return value;
        var bytes=new byte[oldLength];bytes[0]=(byte)(value.Type(0)|(expanded switch{2=>0xc0,3=>0xd0,5=>0xe0,_=>0xf0}));
        long length=size;for(int i=expanded-1;i>0;i--){bytes[i]=(byte)length;length>>=8;}
        value.Data.Span[header..].CopyTo(bytes.AsSpan(expanded));WorkDiagnostics.Count(WorkCounter.JsonBufferCopiedBytes,size);return new(bytes);
    }
    private readonly record struct PatchMember(ReadOnlyMemory<byte> Key, ReadOnlyMemory<byte> Value, ReadOnlyMemory<byte> Label);
    [InlineArray(8)]
    private struct PatchBuffer { private PatchMember _first; }
    private ReadOnlyMemory<byte> LabelMemory(int at)
    {
        int header=Header(at,out int size);
        var payload=Data.Slice(at+header,size);
        return Type(at) is Text or TextRaw?payload:Unescape(payload.Span);
    }
    internal static JsonBinary Patch(JsonBinary target,JsonBinary patch,int depth=0)
    {
        if(depth>1000)throw TooDeep();if(patch.Type(0)!=Object)return PadReplacement(target.Data.Length,patch);
        if(target.Type(0)!=Object)target=new(new byte[]{Object});
        // jsonMergePatch compares labels in the two binary documents. Keep
        // slices into immutable owners, rather than allocating a document and
        // a copied SQL text value for every member and every comparison.
        PatchBuffer local=default;Span<PatchMember> members=local;int count=0;
        int j=target.Header(0,out int size),end=j+size;bool resized=false;
        while(j<end)
        {
            int value=target.End(j);if(value>=end || target.Type(j)<Text || target.Type(j)>TextRaw)throw Malformed();
            if(count==members.Length){var grown=new PatchMember[count*2];members.CopyTo(grown);members=grown;}
            members[count++]=new(target.Data[j..value],target.Data[value..target.End(value)],target.LabelMemory(j));j=target.End(value);
        }
        j=patch.Header(0,out size);end=j+size;
        while(j<end)
        {
            int value=patch.End(j);if(value>=end || patch.Type(j)<Text || patch.Type(j)>TextRaw)throw Malformed();var key=patch.Data[j..value];var node=new JsonBinary(patch.Data[value..patch.End(value)]);var decoded=patch.LabelMemory(j);int found=-1;
            for(int i=0;i<count;i++)if(members[i].Label.Span.SequenceEqual(decoded.Span)){found=i;break;}
            if(node.Type(0)==Null){if(found>=0){members.Slice(found+1,count-found-1).CopyTo(members[found..]);members[--count]=default;resized=true;}}
            else if(found>=0){if(depth>=1000)throw TooDeep();var prior=members[found];var replacement=node.Type(0)==Object?Patch(new(prior.Value),node,depth+1):PadReplacement(prior.Value.Length,node);resized|=replacement.Data.Length!=prior.Value.Length;members[found]=prior with{Value=replacement.Data};}
            else
            {
                if(depth>=1000)throw TooDeep();
                if(count==members.Length){var grown=new PatchMember[count*2];members.CopyTo(grown);members=grown;}
                members[count++]=new(key,(node.Type(0)==Object?Patch(EmptyObject,node,depth+1):node).Data,decoded);resized=true;
            }
            j=patch.End(value);
        }
        members=members[..count];
        long payload=0;foreach(ref readonly var member in members)payload+=(long)member.Key.Length+member.Value.Length;
        byte[] output;int offset;
        if(resized){output=NodeBuffer(payload);offset=Builder.WriteHeader(output,Object,(int)payload);}
        else{offset=target.Header(0,out _);output=new byte[target.Data.Length];target.Data.Span[..offset].CopyTo(output);WorkDiagnostics.Count(WorkCounter.JsonBufferCopiedBytes,offset);}
        WorkDiagnostics.Count(WorkCounter.JsonBufferCopiedBytes,payload);
        foreach(ref readonly var member in members){member.Key.Span.CopyTo(output.AsSpan(offset));offset+=member.Key.Length;member.Value.Span.CopyTo(output.AsSpan(offset));offset+=member.Value.Length;}
        return new(output);
    }
    private static readonly JsonBinary EmptyObject=new(new byte[]{Object});
}
