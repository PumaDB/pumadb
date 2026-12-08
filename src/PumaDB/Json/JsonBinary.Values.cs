using System.Buffers;
using System.Buffers.Text;
using System.Globalization;
using System.Text;
using PumaDB.Core;
using PumaDB.Values;

namespace PumaDB.Json;

internal sealed partial class JsonBinary
{
    internal static readonly string[] TypeNames=["null","true","false","integer","integer","real","real","text","text","text","text","array","object"];
    internal ReadOnlySpan<byte> Payload(int at){int n=Header(at,out int size);return Data.Span.Slice(at+n,size);}
    internal SqlValue Sql(int at,bool binary=false,bool subtype=true)
    {
        byte type=Type(at);ReadOnlySpan<byte> bytes=Payload(at);
        switch(type)
        {
            case Null:case True:case False:if(!bytes.IsEmpty)throw Malformed();return type==Null?SqlValue.Null:SqlValue.FromInteger(type==True?1:0);
            case Int:
                long integer=SqliteNumeric.ParseInteger(bytes,out bool full,out bool overflow);if(full && !overflow)return SqlValue.FromInteger(integer);
                if(SqliteNumeric.ParseReal(bytes,out double real)<=0)throw Malformed();return SqlValue.FromReal(real);
            case Int5:
                bool negative=!bytes.IsEmpty && bytes[0]=='-';ReadOnlySpan<byte> hex=bytes[(negative?1:0)..];if(hex.Length<3 || hex[0]!='0' || hex[1] is not ((byte)'x' or (byte)'X'))throw Malformed();ulong number=0;bool tooLarge=false;
                foreach(byte b in hex[2..]){int digit=Hex(b);if(digit<0)throw Malformed();if(number>>60!=0)tooLarge=true;number=unchecked(number*16+(uint)digit);}
                if(tooLarge){if(SqliteNumeric.ParseReal(bytes,out real)<=0)throw Malformed();return SqlValue.FromReal(real);}
                if(number<=long.MaxValue)return SqlValue.FromInteger(negative?-(long)number:(long)number);
                if(negative && number==1UL<<63)return SqlValue.FromInteger(long.MinValue);
                return SqlValue.FromReal(negative?-(double)number:(double)number);
            case Float:case Float5:if(SqliteNumeric.ParseReal(bytes,out real)<=0)throw Malformed();return SqlValue.FromReal(real);
            case Text:case TextRaw:return SqlValue.FromText(bytes,stripBom:false);
            case TextJ:case Text5:return SqlValue.FromOwnedMemory(StorageClass.Text,Unescape(bytes));
            case Array:case Object:return Result(at,binary,subtype);
            default:throw Malformed();
        }
    }
    internal SqlValue Result(int at,bool binary,bool subtype=true)
    {
        if(binary)return SqlValue.FromBlob(Data.Span.Slice(at,End(at)-at));
        var b=new Builder();Render(at,b,0);var result=SqlValue.FromOwnedMemory(StorageClass.Text,b.Memory);return subtype?result.WithMetadata(74):result;
    }
    // Like jsonTranslateBlobToText, return the already validated next offset.
    // The parent need not decode each child header again after rendering it.
    internal int Render(int at,Builder output,int depth,ReadOnlySpan<byte> indent=default,bool pretty=false)
    {
        if(depth>1000)throw TooDeep();byte type=Type(at);int header=Header(at,out int size);ReadOnlySpan<byte> bytes=Data.Span.Slice(at+header,size);
        switch(type)
        {
            case Null:case True:case False:if(size!=0)throw Malformed();output.Add(type==Null?"null"u8:type==True?"true"u8:"false"u8);return at+header+size;
            case Int:case Float:if(size==0)throw Malformed();output.Add(bytes);return at+header+size;
            case Int5:
                if(size==0)throw Malformed();bool negative=bytes[0]=='-';int start=bytes[0] is (byte)'-' or (byte)'+'?3:2;ulong n=0;bool overflow=false;
                for(int i=start;i<bytes.Length;i++){int digit=Hex(bytes[i]);if(digit<0)throw Malformed();if(n>>60!=0)overflow=true;else n=n*16+(uint)digit;}
                if(negative)output.Add((byte)'-');output.Add(overflow?"9.0e999"u8:Encoding.ASCII.GetBytes(n.ToString(CultureInfo.InvariantCulture)));return at+header+size;
            case Float5:
                if(size==0 || size==1 && bytes[0]=='-')throw Malformed();for(int i=0;i<bytes.Length;i++){byte c=bytes[i];if(c=='.' && (i==0 || i==1 && bytes[0]=='-'))output.Add((byte)'0');output.Add(c);if(c=='.' && (i+1==bytes.Length || !Digit(bytes[i+1])))output.Add((byte)'0');}return at+header+size;
            case Text:case TextJ:output.Add((byte)'"');output.Add(bytes);output.Add((byte)'"');return at+header+size;
            case TextRaw:output.Quoted(bytes);return at+header+size;
            case Text5:RenderText5(bytes,output);return at+header+size;
            case Array:case Object:
                bool obj=type==Object;output.Add(obj?(byte)'{':(byte)'[');int end=at+header+size,j=at+header,count=0;
                while(j<end)
                {
                    if(count++>0)output.Add((byte)',');if(pretty){output.Add((byte)'\n');for(int k=0;k<=depth;k++)output.Add(indent);}
                    if(obj){if(Type(j)<Text || Type(j)>TextRaw)throw Malformed();j=Render(j,output,depth+1);if(j>=end)throw Malformed();output.Add((byte)':');if(pretty)output.Add((byte)' ');}
                    j=Render(j,output,depth+1,indent,pretty);
                }
                if(j!=end)throw Malformed();if(count!=0 && pretty){output.Add((byte)'\n');for(int k=0;k<depth;k++)output.Add(indent);}
                output.Add(obj?(byte)'}':(byte)']');return at+header+size;
            default:throw Malformed();
        }
    }
    private static void RenderText5(ReadOnlySpan<byte> bytes,Builder output)
    {
        output.Add((byte)'"');
        for(int i=0;i<bytes.Length;i++)
        {
            byte c=bytes[i];if(c=='"'){output.Add("\\\""u8);continue;}if(c<32){output.Quoted(bytes.Slice(i,1),false);continue;}
            if(c!='\\'){output.Add(c);continue;}
            if(++i==bytes.Length)throw Malformed();c=bytes[i];
            switch(c)
            {
                case (byte)'\'':output.Add((byte)'\'');break;
                case (byte)'v':output.Add("\\u000b"u8);break;
                case (byte)'0':output.Add("\\u0000"u8);break;
                case (byte)'x':if(i+2>=bytes.Length)throw Malformed();output.Add("\\u00"u8);output.Add(bytes.Slice(i+1,2));i+=2;break;
                case 13:if(i+1<bytes.Length && bytes[i+1]==10)i++;break;
                case 10:break;
                case 0xe2:if(i+2>=bytes.Length || bytes[i+1]!=0x80 || bytes[i+2] is not (0xa8 or 0xa9))throw Malformed();i+=2;break;
                default:output.Add((byte)'\\');output.Add(c);break;
            }
        }
        output.Add((byte)'"');
    }
    internal static ReadOnlyMemory<byte> Unescape(ReadOnlySpan<byte> bytes)
    {
        var b=new Builder(bytes.Length+4);
        for(int i=0;i<bytes.Length;i++)
        {
            if(bytes[i]!='\\'){b.Add(bytes[i]);continue;}
            int consumed=UnescapeOne(bytes[i..],out uint cp);i+=consumed-1;
            if(cp==uint.MaxValue)continue;AppendUtf8(b,cp);
        }
        // jsonReturnFromBlob hands its private unescape allocation to the
        // result. Retain ours too when slack is small; heavily escaped long
        // strings still compact so retaining a result cannot pin an input-sized
        // buffer many times larger than its decoded value.
#if PUMADB_WORK_DIAGNOSTICS
        if(b.Bytes.Length-b.Count>128)WorkDiagnostics.Count(WorkCounter.JsonBufferCopiedBytes,b.Count);
#endif
        return b.Bytes.Length-b.Count>128?b.Memory.ToArray():b.Memory;
    }
    private static int UnescapeOne(ReadOnlySpan<byte> z,out uint cp)
    {
        cp=uint.MaxValue;if(z.Length<2)return z.Length;
        byte c=z[1];cp=c switch{(byte)'b'=>8,(byte)'f'=>12,(byte)'n'=>10,(byte)'r'=>13,(byte)'t'=>9,(byte)'v'=>11,(byte)'0'=>z.Length>2 && Digit(z[2])?uint.MaxValue:0,(byte)'\'' or (byte)'"' or (byte)'/' or (byte)'\\'=>c,_=>uint.MaxValue};
        if(cp!=uint.MaxValue)return 2;
        if(c is (byte)'u' or (byte)'x')
        {
            int n=c=='u'?4:2;if(z.Length<n+2)return z.Length;uint value=0;for(int k=2;k<n+2;k++){int h=Hex(z[k]);if(h<0)return n+2;value=(value<<4)|(uint)h;}cp=value;
            if(n==4 && (value&0xfc00)==0xd800 && z.Length>=12 && z[6]=='\\' && z[7]=='u')
            {uint low=0;bool valid=true;for(int k=8;k<12;k++){int h=Hex(z[k]);if(h<0){valid=false;break;}low=(low<<4)|(uint)h;}if(valid && (low&0xfc00)==0xdc00){cp=((value&1023)<<10)+(low&1023)+0x10000;return 12;}}
            return n+2;
        }
        if(c is 10 or 13 or 0xe2)
        {
            int skip=c==13 && z.Length>2 && z[2]==10?3:c==0xe2 && z.Length>=4 && z[2]==0x80 && z[3] is 0xa8 or 0xa9?4:c is 10 or 13?2:0;
            if(skip==0)return z.Length;if(skip==z.Length){cp=0;return skip;}if(z[skip]=='\\')return skip+UnescapeOne(z[skip..],out cp);int offset=skip;cp=SqliteText.ReadUtf8(z,ref offset);return offset;
        }
        return 2;
    }
    internal static void AppendUtf8(Builder b,uint cp)
    {if(cp<128)b.Add((byte)cp);else if(cp<2048){b.Add((byte)(0xc0|(cp>>6)));b.Add((byte)(0x80|(cp&63)));}else if(cp<65536){b.Add((byte)(0xe0|(cp>>12)));b.Add((byte)(0x80|((cp>>6)&63)));b.Add((byte)(0x80|(cp&63)));}else{b.Add((byte)(0xf0|((cp>>18)&7)));b.Add((byte)(0x80|((cp>>12)&63)));b.Add((byte)(0x80|((cp>>6)&63)));b.Add((byte)(0x80|(cp&63)));}}
    internal int Validate()=>Validate(0,Data.Length,1);
    private int Validate(int at,int end,int depth)
    {
        if(depth>1000 || !TryHeader(Data.Span,at,out int header,out int size) || at+header+size!=end)return at+1;
        byte type=Type(at);ReadOnlySpan<byte> z=Data.Span;int j=at+header,k=j+size;
        switch(type)
        {
            case Null:case True:case False:return header+size==1?0:at+1;
            case Int:if(size<1)return at+1;if(z[j]=='-'){j++;if(size<2)return at+1;}for(;j<k;j++)if(!Digit(z[j]))return j+1;return 0;
            case Int5:
                if(size<3)return at+1;if(z[j]=='-'){j++;if(size<4)return at+1;}if(z[j]!='0')return at+1;if(z[j+1] is not ((byte)'x' or (byte)'X'))return j+2;j+=2;for(;j<k;j++)if(Hex(z[j])<0)return j+1;return 0;
            case Float:case Float5:
                if(size<2)return at+1;int seen=0;if(z[j]=='-'){j++;if(size<3)return at+1;}
                if(z[j]=='.'){if(type==Float || !Digit(z[j+1]))return j+1;j+=2;seen=1;}else if(z[j]=='0' && type==Float){if(j+3>k || z[j+1] is not ((byte)'.' or (byte)'e' or (byte)'E'))return j+1;j++;}
                for(;j<k;j++){if(Digit(z[j]))continue;if(z[j]=='.'){if(seen>0 || type==Float && (j==k-1 || !Digit(z[j+1])))return j+1;seen=1;continue;}if(z[j] is (byte)'e' or (byte)'E'){if(seen==2 || j==k-1)return j+1;if(z[j+1] is (byte)'+' or (byte)'-'){j++;if(j==k-1)return j+1;}seen=2;continue;}return j+1;}return seen==0?at+1:0;
            case Text:for(;j<k;j++)if(z[j]<32 || z[j] is (byte)'"' or (byte)'\\')return j+1;return 0;
            case TextJ:case Text5:
                for(;j<k;j++)
                {
                    if(z[j]=='"' || z[j]<32){if(type==TextJ)return j+1;continue;}
                    if(z[j]!='\\')continue;if(j+1>=k)return j+1;
                    if("\"\\/bfnrt"u8.Contains(z[j+1])){j++;continue;}
                    if(z[j+1]=='u'){if(j+5>=k || Hex(z[j+2])<0 || Hex(z[j+3])<0 || Hex(z[j+4])<0 || Hex(z[j+5])<0)return j+1;j++;continue;}
                    if(type!=Text5)return j+1;int consumed=UnescapeOne(z[j..k],out uint cp);if(cp==uint.MaxValue)return j+1;j+=consumed-1;
                }return 0;
            case TextRaw:return 0;
            case Array:case Object:
                int count=0;while(j<k){if(!TryHeader(z,j,out int hn,out int sz) || hn+sz>k-j)return j+1;if(type==Object && (count&1)==0 && (Type(j)<Text || Type(j)>TextRaw))return j+1;int result=Validate(j,j+hn+sz,depth+1);if(result!=0)return result;count++;j+=hn+sz;}return type==Object && (count&1)!=0?j+1:0;
            default:return at+1;
        }
    }
    internal static JsonBinary FromSql(SqlValue value)
    {
        if(value.Type==StorageClass.Blob){if(!IsBinary(value))throw new PumaDB.Core.EngineException(PumaDB.Core.ResultCode.Error,"JSON cannot hold BLOB values");return new(value.ByteMemory);}
        if(value.Type==StorageClass.Text && value.Subtype==74)return Parse(value);
        if(value.Type==StorageClass.Null)return NullValue;
        if(value.Type==StorageClass.Integer){Span<byte> number=stackalloc byte[20];Utf8Formatter.TryFormat(value.Integer,number,out int length);return Scalar(Int,number[..length]);}
        return value.Type==StorageClass.Real?Scalar(Float,double.IsPositiveInfinity(value.Real)?"9e999"u8:double.IsNegativeInfinity(value.Real)?"-9e999"u8:value.Cast(Affinity.Text).Bytes):Scalar(TextRaw,value.Cast(Affinity.Text).Bytes);
    }
    private static readonly JsonBinary NullValue=new(new byte[]{Null});
    private static JsonBinary Scalar(byte type,ReadOnlySpan<byte> payload)
    {
        var bytes=NodeBuffer(payload.Length);int header=Builder.WriteHeader(bytes,type,payload.Length);payload.CopyTo(bytes.AsSpan(header));WorkDiagnostics.Count(WorkCounter.JsonBufferCopiedBytes,payload.Length);return new(bytes);
    }
    private static byte[] NodeBuffer(long payloadSize)
    {
        if(payloadSize<0 || payloadSize>Core.DatabaseConstants.MaximumAllocationSize)throw new Core.EngineException(Core.ResultCode.TooBig,"string or blob too big");
        long length=payloadSize+Builder.HeaderSize((int)payloadSize);
        if(length>Core.DatabaseConstants.MaximumAllocationSize)throw new Core.EngineException(Core.ResultCode.TooBig,"string or blob too big");return new byte[(int)length];
    }
    internal static void AppendSql(Builder b,SqlValue value)
    {
        switch(value.Type)
        {
            case StorageClass.Null:b.Add("null"u8);break;
            case StorageClass.Real:
                Span<byte> real=stackalloc byte[128];string? fallback=SqliteNumeric.PrintfReal(value.Real,'g',17,false,true,true,'\0',false,real,out int written);
                if(fallback is null)b.Add(real[..written]);else b.Add(Encoding.ASCII.GetBytes(fallback));break;
            case StorageClass.Integer:Span<byte> number=stackalloc byte[20];Utf8Formatter.TryFormat(value.Integer,number,out int length);b.Add(number[..length]);break;
            case StorageClass.Text:if(value.Subtype==74)b.Add(value.Cast(Affinity.Text).Bytes);else b.Quoted(value.Cast(Affinity.Text).Bytes);break;
            default:if(!IsBinary(value))throw new PumaDB.Core.EngineException(PumaDB.Core.ResultCode.Error,"JSON cannot hold BLOB values");new JsonBinary(value.ByteMemory).Render(0,b,0);break;
        }
    }
    internal static bool TryConstructScalars(ReadOnlySpan<SqlValue> args,bool obj,int limit,out ReadOnlyMemory<byte> result)
    {
        result=default;
        // Native constructors render text and parse it back. Plain SQL scalar
        // cells have a known canonical JSONB spelling; subtype text, reals and
        // arbitrary binary documents keep that validating conversion path.
        if(args.Length>64)return false;
        Span<int> binaryTextLengths=stackalloc int[args.Length];
        for(int i=0;i<args.Length;i++)
        {
            ref readonly var value=ref args[i];
            if(obj && (i&1)==0){if(value.Type!=StorageClass.Text)return false;}
            else if(value.Type==StorageClass.Blob)
            {if(!IsBinary(value) || !CanonicalTextLength(value.Bytes,2,out binaryTextLengths[i]))return false;}
            else if(value.Type is not (StorageClass.Null or StorageClass.Integer or StorageClass.Text) || value.Type==StorageClass.Text && value.Subtype==74)return false;
        }
        var b=new Builder();int start=b.Begin(obj?Object:Array),textLength=1;
        Span<byte> number=stackalloc byte[20];
        for(int i=0;i<args.Length;i++)
        {
            if(i!=0)textLength++;
            if(obj){textLength=checked(textLength+b.StringNode(args[i++].Cast(Affinity.Text).Bytes)+1);}
            ref readonly var value=ref args[i];
            if(value.Type==StorageClass.Null){b.Add(Null);textLength+=4;}
            else if(value.Type==StorageClass.Integer){Utf8Formatter.TryFormat(value.Integer,number,out int length);b.Node(Int,number[..length]);textLength+=length;}
            else if(value.Type==StorageClass.Blob){b.Add(value.Bytes);textLength=checked(textLength+binaryTextLengths[i]);}
            else textLength=checked(textLength+b.StringNode(value.Cast(Affinity.Text).Bytes));
            if(textLength>limit)throw new PumaDB.Core.EngineException(PumaDB.Core.ResultCode.TooBig,"string or blob too big");
        }
        b.Finish(start);result=b.Memory;return true;
    }
    private static bool CanonicalTextLength(ReadOnlySpan<byte> data,int depth,out int length)
    {
        length=0;
        if(depth>1000 || !TryHeader(data,0,out int header,out int size) || header+size!=data.Length || header!=Builder.HeaderSize(size))return false;
        byte type=(byte)(data[0]&15);var payload=data[header..];
        switch(type)
        {
            case Null:case True:case False:length=type==False?5:4;return size==0;
            case Int:
                int at=payload.Length>0 && payload[0]=='-'?1:0;
                if(at==payload.Length || payload[at]=='0' && at+1<payload.Length)return false;
                for(int i=at;i<payload.Length;i++)if(!Digit(payload[i]))return false;
                length=payload.Length;return true;
            case Text:case TextJ:
                bool escaped=false;
                for(int i=0;i<payload.Length;i++)
                {
                    byte c=payload[i];if(c<32 || c=='"')return false;
                    if(c!='\\')continue;
                    if(type==Text || ++i==payload.Length)return false;escaped=true;c=payload[i];
                    if("\"\\/bfnrt"u8.Contains(c))continue;
                    if(c!='u' || payload.Length-i<5)return false;
                    for(int k=1;k<=4;k++)if(Hex(payload[i+k])<0)return false;i+=4;
                }
                length=size+2;return type==Text || escaped;
            case Array:case Object:
                long textLength=2;int count=0,position=0;
                while(position<payload.Length)
                {
                    var child=payload[position..];
                    if(type==Object && (count&1)==0 && (child[0]&15) is not (Text or TextJ))return false;
                    if(!TryHeader(child,0,out int h,out int n) || h+n>child.Length || !CanonicalTextLength(child[..(h+n)],depth+1,out int text))return false;
                    textLength+=text+(count++==0?0:1);position+=h+n;
                }
                if(type==Object && (count&1)!=0 || textLength>PumaDB.Core.DatabaseConstants.MaximumAllocationSize)return false;
                length=(int)textLength;return true;
            default:return false;
        }
    }
}
