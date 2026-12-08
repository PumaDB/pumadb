using System.Buffers;
using System.Buffers.Binary;
using System.Text;
using System.Runtime.CompilerServices;
using PumaDB.Core;
using PumaDB.Values;

namespace PumaDB.Json;

// json.c's JSONB wire format. Views retain immutable owner memory; navigation
// reads only the visited headers. Text is parsed to the same binary format.
internal sealed partial class JsonBinary(ReadOnlyMemory<byte> data,bool nonstandard=false)
{
    internal ReadOnlyMemory<byte> Data {get;}=data;
    internal bool Nonstandard {get;}=nonstandard;
    internal const byte Null=0,True=1,False=2,Int=3,Int5=4,Float=5,Float5=6,Text=7,TextJ=8,Text5=9,TextRaw=10,Array=11,Object=12;
    internal static EngineException Malformed()=>new(ResultCode.Error,"malformed JSON");
    internal static EngineException TooDeep()=>new(ResultCode.Error,"JSON nested too deep");
    internal static EngineException BadPath(string path)
    {
        var error=new EngineException(ResultCode.Error,"bad JSON path: '"+path+"'");
        error.Data["json-path"]=true;
        return error;
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal byte Type(int at)=>(byte)(Data.Span[at]&15);
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int Header(int at,out int size)
    {if(!TryHeader(Data.Span,at,out int header,out size))throw Malformed();return header;}
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int End(int at){int n=Header(at,out int size);return at+n+size;}
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool TryHeader(ReadOnlySpan<byte> bytes,int at,out int header,out int size)
    {
        header=size=0;if((uint)at>=(uint)bytes.Length)return false;int n=bytes[at]>>4;
        // jsonbPayloadSize handles the one-byte header directly. Keep that
        // common leaf case small enough to inline into traversal and rendering.
        if(n<12){header=1;size=n;return size<bytes.Length-at;}
        return TryLargeHeader(bytes,at,n,out header,out size);
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool TryLargeHeader(ReadOnlySpan<byte> bytes,int at,int n,out int header,out int size)
    {
        size=0;header=n switch{12=>2,13=>3,14=>5,_=>9};if(bytes.Length-at<header)return false;
        ulong length=header switch{2=>bytes[at+1],3=>BinaryPrimitives.ReadUInt16BigEndian(bytes[(at+1)..]),5=>BinaryPrimitives.ReadUInt32BigEndian(bytes[(at+1)..]),_=>BinaryPrimitives.ReadUInt64BigEndian(bytes[(at+1)..])};
        if(length>int.MaxValue)return false;size=(int)length;
        return size<=bytes.Length-at-header;
    }
    internal static bool IsBinary(SqlValue value)
    {
        if(value.Type!=StorageClass.Blob || !TryHeader(value.Bytes,0,out int header,out int size) || header+size!=value.ByteLength)return false;
        byte c=value.Bytes[0];if((c&15)>Object || (c&15)<=False && size!=0)return false;
        return size>7 || c is not (0x7b or 0x5b) && !Digit(c) || new JsonBinary(value.ByteMemory).Validate()==0;
    }
    internal static JsonBinary Parse(SqlValue value)
    {
        if(IsBinary(value))return new(value.ByteMemory);
        return ParseText(value.Cast(Affinity.Text).Bytes);
    }
    internal static JsonBinary ParseText(ReadOnlySpan<byte> bytes)
    {var parser=new Parser(bytes);return parser.Run();}
    internal static bool Digit(byte b)=>b is >=(byte)'0' and <=(byte)'9';
    internal static int Hex(byte b)=>Digit(b)?b-'0':(b|32) is >=(byte)'a' and <=(byte)'f'?(b|32)-'a'+10:-1;
    private static bool Alnum(byte b)=>Digit(b) || (b|32) is >=(byte)'a' and <=(byte)'z';
    internal sealed class ParseError(int position):Exception
    {internal int Position=position;}
    internal sealed class Builder(int capacity=128)
    {
        internal byte[] Bytes=new byte[Math.Min(DatabaseConstants.MaximumAllocationSize,Math.Max(16,capacity))];internal int Count;
        internal void Ensure(int extra){if((uint)extra>(uint)(Bytes.Length-Count))Grow(extra);}
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private void Grow(int extra)
        {
            long length=(long)Count+extra;
            if(length>DatabaseConstants.MaximumAllocationSize || extra<0)throw new EngineException(ResultCode.TooBig,"string or blob too big");
            WorkDiagnostics.Count(WorkCounter.JsonBufferCopiedBytes,Bytes.Length);
            System.Array.Resize(ref Bytes,(int)Math.Min(DatabaseConstants.MaximumAllocationSize,Math.Max(length,Bytes.Length*2L)));
        }
        internal void Add(byte value){Ensure(1);Bytes[Count++]=value;}
        internal void Add(ReadOnlySpan<byte> value){Ensure(value.Length);value.CopyTo(Bytes.AsSpan(Count));WorkDiagnostics.Count(WorkCounter.JsonBufferCopiedBytes,value.Length);Count+=value.Length;}
        private static readonly SearchValues<byte> QuotedEscapes=SearchValues.Create("\0\x01\x02\x03\x04\x05\x06\x07\b\t\n\x0b\f\r\x0e\x0f\x10\x11\x12\x13\x14\x15\x16\x17\x18\x19\x1a\x1b\x1c\x1d\x1e\x1f\"\\"u8);
        // jsonAppendString copies ordinary UTF-8 runs straight into JsonString.
        // The builder owns the only output buffer, including escaped bytes.
        internal void Quoted(ReadOnlySpan<byte> input,bool quotes=true)
        {
            Ensure(input.Length+2);if(quotes)Bytes[Count++]=(byte)'"';
            while(!input.IsEmpty)
            {
                int escaped=input.IndexOfAny(QuotedEscapes);
                if(escaped<0){Add(input);break;}
                Add(input[..escaped]);byte c=input[escaped];input=input[(escaped+1)..];Ensure(input.Length+7);
                Bytes[Count++]=(byte)'\\';
                byte shortCode=c switch{8=>(byte)'b',9=>(byte)'t',10=>(byte)'n',12=>(byte)'f',13=>(byte)'r',(byte)'"' or (byte)'\\'=>c,_=>0};
                if(shortCode!=0)Bytes[Count++]=shortCode;
                else{Bytes[Count++]=(byte)'u';Bytes[Count++]=(byte)'0';Bytes[Count++]=(byte)'0';Bytes[Count++]="0123456789abcdef"u8[c>>4];Bytes[Count++]="0123456789abcdef"u8[c&15];}
            }
            if(quotes)Bytes[Count++]=(byte)'"';
        }
        internal int StringNode(ReadOnlySpan<byte> input)
        {
            if(input.IndexOfAny(QuotedEscapes)<0){Node(Text,input);return input.Length+2;}
            int start=Begin(TextJ);Quoted(input,quotes:false);int textLength=Count-start-5+2;Finish(start);return textLength;
        }
        internal void Node(byte type,ReadOnlySpan<byte> payload){Ensure(payload.Length+5);int header=WriteHeader(Bytes.AsSpan(Count),type,payload.Length);Count+=header;Add(payload);}
        internal int Begin(byte type){Ensure(5);int start=Count;Bytes[Count]=type;Count+=5;return start;}
        internal void Finish(int start)
        {int size=Count-start-5;byte type=Bytes[start];int header=WriteHeader(Bytes.AsSpan(start),type,size);Bytes.AsSpan(start+5,size).CopyTo(Bytes.AsSpan(start+header));WorkDiagnostics.Count(WorkCounter.JsonBufferCopiedBytes,size);Count-=5-header;}
        internal ReadOnlyMemory<byte> Memory=>Bytes.AsMemory(0,Count);
        internal static int HeaderSize(int size)=>size<=11?1:size<=255?2:size<=65535?3:5;
        internal static int WriteHeader(Span<byte> bytes,byte type,int size)
        {if(size<=11){bytes[0]=(byte)(type|(size<<4));return 1;}if(size<=255){bytes[0]=(byte)(type|0xc0);bytes[1]=(byte)size;return 2;}if(size<=65535){bytes[0]=(byte)(type|0xd0);BinaryPrimitives.WriteUInt16BigEndian(bytes[1..],(ushort)size);return 3;}bytes[0]=(byte)(type|0xe0);BinaryPrimitives.WriteInt32BigEndian(bytes[1..],size);return 5;}
    }
    private ref struct Parser
    {
        private ReadOnlySpan<byte> text;
        private readonly Builder output;
        private int at,depth,lastError;
        private bool nonstandard;
        internal Parser(ReadOnlySpan<byte> value){text=SqlitePrintf.ZeroTerminated(value);output=new(Math.Min(value.Length+16,4096));}
        private byte At(int i)=>i<text.Length?text[i]:(byte)0;
        private void Fail(int i)=>throw new ParseError(i);
        internal JsonBinary Run()
        {Value();Skip();if(at!=text.Length)Fail(lastError);return new(output.Memory,nonstandard);}
        private void Skip()
        {
            while(at<text.Length)
            {
                byte c=text[at];if(c is 9 or 10 or 13 or 32){at++;continue;}
                if(c is 11 or 12){nonstandard=true;at++;continue;}
                if(c=='/' && At(at+1)=='*'){int end=text[(at+2)..].IndexOf("*/"u8);if(end<0)return;at+=end+4;nonstandard=true;continue;}
                if(c=='/' && At(at+1)=='/')
                {at+=2;while(at<text.Length && At(at) is not (10 or 13) && !(At(at)==0xe2 && At(at+1)==0x80 && At(at+2) is 0xa8 or 0xa9))at++;nonstandard=true;continue;}
                int ws=White(at);if(ws==0)return;at+=ws;nonstandard=true;
            }
        }
        private int White(int i)=>At(i)==0xc2 && At(i+1)==0xa0?2:At(i)==0xe1 && At(i+1)==0x9a && At(i+2)==0x80 || At(i)==0xe2 && (At(i+1)==0x80 && (At(i+2) is >=0x80 and <=0x8a or 0xa8 or 0xa9 or 0xaf) || At(i+1)==0x81 && At(i+2)==0x9f) || At(i)==0xe3 && At(i+1)==0x80 && At(i+2)==0x80 || At(i)==0xef && At(i+1)==0xbb && At(i+2)==0xbf?3:0;
        private void Value()
        {
            int begin=at;Skip();byte c=At(at);if(c==0)Fail(begin);
            if(c is (byte)'{' or (byte)'[')
            {
                bool obj=c=='{';byte end=obj?(byte)'}':(byte)']';int start=output.Begin(obj?Object:Array);at++;if(++depth>1000)Fail(at-1);Skip();
                if(At(at)==end){lastError=at;at++;output.Finish(start);depth--;return;}
                while(true)
                {
                    if(obj)
                    {
                        Skip();if(At(at) is (byte)'"' or (byte)'\'')String();
                        else
                        {
                            int key=at;lastError=at;byte type=Text;
                            if(!(Alnum(At(at)) && !Digit(At(at)) || At(at) is (byte)'_' or (byte)'$' || At(at)>=128 || At(at)=='\\' && EscapeHex(at+1)) )Fail(at);
                            if(At(at)=='\\')type=TextJ;at++;
                            while(at<text.Length && (Alnum(At(at)) || At(at) is (byte)'_' or (byte)'$' || At(at)>=128 && White(at)==0 || At(at)=='\\' && EscapeHex(at+1))){if(At(at)=='\\')type=TextJ;at++;}
                            output.Node(type,text[key..at]);nonstandard=true;
                        }
                        Skip();if(At(at)!=':')Fail(at);at++;
                    }
                    Value();Skip();if(At(at)==end){at++;break;}if(At(at)!=',')Fail(at);at++;Skip();if(At(at)==end){lastError=at;at++;nonstandard=true;break;}
                }
                output.Finish(start);depth--;return;
            }
            if(c is (byte)'"' or (byte)'\''){String();return;}
            if(c=='t' && Word("true"u8)){output.Add(True);at+=4;return;}
            if(c=='f' && Word("false"u8)){output.Add(False);at+=5;return;}
            if(c=='n' && Word("null"u8)){output.Add(Null);at+=4;return;}
            if(c is (byte)'+' or (byte)'-' or (byte)'.' || Digit(c)){Number();return;}
            foreach(string word in new[]{"inf","infinity","nan","qnan","snan"})
            {int n=word.Length;if(at+n<=text.Length && !Alnum(At(at+n)) && Encoding.ASCII.GetString(text.Slice(at,n)).Equals(word,StringComparison.OrdinalIgnoreCase)){if(word[0]=='i')output.Node(Float,"9e999"u8);else output.Add(Null);at+=n;nonstandard=true;return;}}
            Fail(at);
        }
        private bool Word(ReadOnlySpan<byte> word)=>text[at..].StartsWith(word) && !Alnum(At(at+word.Length));
        private bool EscapeHex(int i)=>At(i)=='u' && i+4<text.Length && Hex(At(i+1))>=0 && Hex(At(i+2))>=0 && Hex(At(i+3))>=0 && Hex(At(i+4))>=0;
        private void String()
        {
            byte delim=text[at++],type=Text;if(delim=='\'')nonstandard=true;int start=at;
            while(true)
            {
                byte c=At(at);if(c==delim){output.Node(type,text[start..at]);at++;return;}if(c==0)Fail(at);
                if(c=='\\')
                {
                    at++;c=At(at);
                    if(c is (byte)'"' or (byte)'\\' or (byte)'/' or (byte)'b' or (byte)'f' or (byte)'n' or (byte)'r' or (byte)'t' || EscapeHex(at)){if(type==Text)type=TextJ;}
                    else if(c is (byte)'\'' or (byte)'v' or 10 || c=='0' && !Digit(At(at+1)) || c==0xe2 && At(at+1)==0x80 && At(at+2) is 0xa8 or 0xa9 || c=='x' && at+2<text.Length && Hex(At(at+1))>=0 && Hex(At(at+2))>=0){type=Text5;nonstandard=true;}
                    else if(c==13){if(At(at+1)==10)at++;type=Text5;nonstandard=true;}else Fail(at);
                }
                else if(c<32){type=Text5;nonstandard=true;}else if(c=='"')type=Text5;
                at++;
            }
        }
        private void Number()
        {
            int start=at,j;byte type=Int;bool seenE=false;byte first=At(at);
            if(first=='+')nonstandard=true;
            if(first=='.'){if(!Digit(At(at+1)))Fail(at);nonstandard=true;type=Float5;}
            else if(first=='0')
            {if(At(at+1) is (byte)'x' or (byte)'X' && Hex(At(at+2))>=0){j=at+3;while(Hex(At(j))>=0)j++;type=Int5;nonstandard=true;FinishNumber(start,j,type);return;}if(Digit(At(at+1)))Fail(at+1);}
            else if(first is (byte)'+' or (byte)'-')
            {
                if(!Digit(At(at+1)))
                {
                    if(at+4<=text.Length && Encoding.ASCII.GetString(text.Slice(at+1,3)).Equals("inf",StringComparison.OrdinalIgnoreCase)){int n=at+9<=text.Length && Encoding.ASCII.GetString(text.Slice(at+4,5)).Equals("inity",StringComparison.OrdinalIgnoreCase)?9:4;output.Node(Float,first=='-'?"-9e999"u8:"9e999"u8);nonstandard=true;at+=n;return;}
                    if(At(at+1)=='.'){nonstandard=true;type=Int5;}else Fail(at);
                }
                if(At(at+1)=='0')
                {if(Digit(At(at+2)))Fail(at+1);if(At(at+2) is (byte)'x' or (byte)'X' && Hex(At(at+3))>=0){j=at+4;while(Hex(At(j))>=0)j++;type=Int5;nonstandard=true;FinishNumber(start,j,type);return;}}
            }
            for(j=at+1;;j++)
            {
                byte c=At(j);if(Digit(c))continue;
                if(c=='.'){if(type>=Float)Fail(j);type+=2;continue;}
                if(c is (byte)'e' or (byte)'E')
                {
                    if(At(j-1)<'0'){if(At(j-1)=='.' && j-2>=at && Digit(At(j-2))){nonstandard=true;type=Float5;}else Fail(j);}
                    if(seenE)Fail(j);seenE=true;if(type<Int+2)type+=2;
                    if(At(j+1) is (byte)'+' or (byte)'-')j++;if(!Digit(At(j+1)))Fail(j);continue;
                }
                break;
            }
            if(At(j-1)<'0'){if(At(j-1)=='.' && j-2>=at && Digit(At(j-2))){nonstandard=true;type=Float5;}else Fail(j);}
            FinishNumber(start,j,type);
        }
        private void FinishNumber(int start,int end,byte type){if(At(start)=='+')start++;output.Node(type,text[start..end]);at=end;}
    }
}
