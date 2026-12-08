using System.Buffers;
using System.Globalization;
using System.Text;
using PumaDB.Core;

namespace PumaDB.Values;

// printf.c SQLFUNC mode: arguments are SQL values, %n consumes no argument,
// and byte precision is deliberately different from character precision (!).
internal static class SqlitePrintf
{
    internal static SqlValue Format(ReadOnlySpan<SqlValue> args,int limit,TextEncoding encoding=TextEncoding.Utf8)
    {
        if(args.IsEmpty || args[0].Type==StorageClass.Null)return SqlValue.Null;
        return Format(args[0].Cast(Affinity.Text).Bytes,args[1..],limit,encoding);
    }
    internal static SqlValue Format(ReadOnlySpan<byte> format,ReadOnlySpan<SqlValue> args,int limit,TextEncoding encoding=TextEncoding.Utf8)
    {
        format=ZeroTerminated(format);
        // printf.c starts StrAccum in local storage and grows only when needed.
        Span<byte> storage=stackalloc byte[128];Span<byte> realStorage=stackalloc byte[128];var output=new FormatOutput(storage,limit);int argument=0;
        for(int at=0;at<format.Length;)
        {
            int next=format[at..].IndexOf((byte)'%');
            if(next<0){Append(ref output,format[at..],limit);break;}
            Append(ref output,format.Slice(at,next),limit);at+=next+1;
            if(at==format.Length){Append(ref output,"%"u8,limit);break;}
            bool left=false,alternate=false,alternate2=false,zero=false,comma=false;char prefix='\0';
            while(at<format.Length)
            {byte flag=format[at];if(flag=='-')left=true;else if(flag=='+')prefix='+';else if(flag==' ')prefix=' ';else if(flag=='#')alternate=true;else if(flag=='!')alternate2=true;else if(flag=='0')zero=true;else if(flag==',')comma=true;else break;at++;}
            int width=0,precision=-1;
            if(at<format.Length && format[at]=='*'){width=unchecked((int)Next(args,ref argument).ToInteger());at++;if(width<0){left=true;width=width==int.MinValue?0:-width;}}
            else while(at<format.Length && char.IsAsciiDigit((char)format[at]))width=unchecked(width*10+format[at++]-'0')&int.MaxValue;
            if(at<format.Length && format[at]=='.')
            {at++;precision=0;if(at<format.Length && format[at]=='*'){precision=unchecked((int)Next(args,ref argument).ToInteger());at++;precision=precision==int.MinValue?-1:Math.Abs(precision);}else while(at<format.Length && char.IsAsciiDigit((char)format[at]))precision=unchecked(precision*10+format[at++]-'0')&int.MaxValue;}
            while(at<format.Length && format[at]=='l')at++;
            if(at==format.Length)break;
            if(width>limit)throw TooBig();
            char type=(char)format[at++];scoped ReadOnlySpan<byte> rendered;bool numeric=false;
            if(type=='n')continue;
            if(type=='%')rendered="%"u8;
            else if(type is 'd' or 'i' or 'u' or 'o' or 'x' or 'X' or 'p' or 'r')
            {
                AppendInteger(ref output,Next(args,ref argument).ToInteger(),type,prefix,precision,width,left,zero,alternate,comma,limit);continue;
            }
            else if(type is 'f' or 'e' or 'E' or 'g' or 'G')
            {
                // printf.c caps floating precision separately. A huge %g
                // precision can still produce a tiny result after trimming.
                if(precision>limit && !(alternate2 || type is 'g' or 'G' && !alternate))throw TooBig();
                numeric=true;
                string? text=SqliteNumeric.PrintfReal(Next(args,ref argument).ToReal(),type,precision,alternate,alternate2,zero,prefix,comma,realStorage,out int written);
                rendered=text is null?realStorage[..written]:Encoding.UTF8.GetBytes(text);
            }
            else if(type is 's' or 'z' or 'q' or 'Q' or 'w' or 'c' or 'j' or 'J')
            {
                SqlValue value=Next(args,ref argument);ReadOnlySpan<byte> input=ZeroTerminated(value.Cast(Affinity.Text).Bytes);
                if(type=='c')
                {
                    int end=input.IsEmpty?0:1;if(end!=0 && input[0]>=0xc0)while(end<Math.Min(4,input.Length) && (input[end]&0xc0)==0x80)end++;
                    byte[] ch=end==0?[0]:input[..end].ToArray();int repeats=Math.Max(1,precision);if((long)repeats*ch.Length>limit)throw TooBig();var repeated=new byte[repeats*ch.Length];for(int i=0;i<repeats;i++)ch.CopyTo(repeated,i*ch.Length);rendered=repeated;alternate2=true;
                }
                else
                {
                    if(value.Type==StorageClass.Null && type is 'q' or 'Q' or 'w')input=type=='Q'?"NULL"u8:"(NULL)"u8;
                    if(precision>=0){int end=alternate2?CharacterEnd(input,precision):Math.Min(precision,input.Length);input=input[..end];}
                    if(type is 'q' or 'Q' or 'w')
                    {
                        int size=QuoteSize(input,type,value.Type!=StorageClass.Null,alternate,out bool escaped);
                        int characters=size;if(alternate2)foreach(byte c in input)if((c&0xc0)==0x80)characters--;
                        int pad=Math.Max(0,width-characters);if((long)output.WrittenCount+size+pad>limit)throw TooBig();
                        if(!left)Pad(ref output,pad,(byte)' ');WriteQuote(output.GetSpan(size)[..size],input,type,value.Type!=StorageClass.Null,escaped);output.Advance(size);if(left)Pad(ref output,pad,(byte)' ');continue;
                    }
                    rendered=type is 's' or 'z'?input.ToArray():JsonQuote(input,type=='J',value.Type==StorageClass.Null);
                }
            }
            else break;
            int length=rendered.Length;
            if(alternate2)foreach(byte b in rendered)if((b&0xc0)==0x80)length--;
            int padding=Math.Max(0,width-length);if((long)output.WrittenCount+rendered.Length+padding>limit)throw TooBig();
            if(!left && numeric && zero && !rendered.EndsWith("Inf"u8))
            {int sign=rendered.Length>0 && rendered[0] is (byte)'+' or (byte)'-' or (byte)' '?1:0;Append(ref output,rendered[..sign],limit);Pad(ref output,padding,(byte)'0');Append(ref output,rendered[sign..],limit);}
            else{if(!left)Pad(ref output,padding,(byte)' ');Append(ref output,rendered,limit);if(left)Pad(ref output,padding,(byte)' ');}
        }
        // sqlite3_result_str converts the UTF-8 result to the connection's
        // encoding. Byte precision may have cut a multi-byte sequence.
        return output.Result().Reencode(encoding);
    }
    internal static byte[] Quote(ReadOnlySpan<byte> input,char type,bool notNull,bool alternate)
    {
        int size=QuoteSize(input,type,notNull,alternate,out bool escaped);byte[] result=new byte[size];WriteQuote(result,input,type,notNull,escaped);return result;
    }
    private static int QuoteSize(ReadOnlySpan<byte> input,char type,bool notNull,bool alternate,out bool escaped)
    {
        byte quote=type=='w'?(byte)'"':(byte)'\'';escaped=alternate && type!='w' && (type=='q' || input.IndexOfAnyInRange((byte)1,(byte)31)>=0);
        long size=(long)input.Length+(type=='Q' && notNull?escaped?10:2:0);
        foreach(byte c in input)if(escaped && c<=31)size+=5;else if(c==quote || escaped && c=='\\')size++;
        if(size>DatabaseConstants.MaximumAllocationSize)throw TooBig();return (int)size;
    }
    private static void WriteQuote(Span<byte> output,ReadOnlySpan<byte> input,char type,bool notNull,bool escaped)
    {
        byte quote=type=='w'?(byte)'"':(byte)'\'';int at=0;
        if(type=='Q' && notNull){ReadOnlySpan<byte> prefix=escaped?"unistr('"u8:"'"u8;prefix.CopyTo(output);at=prefix.Length;}
        foreach(byte c in input)
        {
            if(escaped && c<=31){"\\u00"u8.CopyTo(output[at..]);at+=4;output[at++]=Hex[c>>4];output[at++]=Hex[c&15];}
            else{output[at++]=c;if(c==quote || escaped && c=='\\')output[at++]=c;}
        }
        if(type=='Q' && notNull)(escaped?"')"u8:"'"u8).CopyTo(output[at..]);
    }
    private static void AppendInteger(ref FormatOutput output,long value,char type,char prefix,int precision,int width,bool left,bool zero,bool alternate,bool comma,int limit)
    {
        bool signed=type is 'd' or 'i' or 'r';byte sign=signed?(byte)(value<0?'-':prefix):(byte)0;
        ulong magnitude=unchecked((ulong)(signed && value<0?-value:value)),n=magnitude;uint radix=type=='o'?8u:type is 'x' or 'X' or 'p'?16u:10u;
        Span<byte> buffer=stackalloc byte[66];int start=buffer.Length;
        if(type=='r'){ReadOnlySpan<byte> ordinal=magnitude/10%10==1?"th"u8:(magnitude%10) switch{1=>"st"u8,2=>"nd"u8,3=>"rd"u8,_=>"th"u8};start-=2;ordinal.CopyTo(buffer[start..]);}
        ReadOnlySpan<byte> alphabet=type is 'X' or 'p'?"0123456789ABCDEF"u8:"0123456789abcdef"u8;
        do{buffer[--start]=alphabet[(int)(n%radix)];n/=radix;}while(n!=0);
        ReadOnlySpan<byte> digits=buffer[start..];if(zero)precision=Math.Max(precision,width-(sign==0?0:1));
        int zeros=Math.Max(0,precision-digits.Length),count=zeros+digits.Length;
        bool separators=comma && type is 'd' or 'i' or 'u';int commas=separators?(count-1)/3:0;
        ReadOnlySpan<byte> leading=alternate && magnitude!=0?type=='o'?"0"u8:type=='x'?"0x"u8:type is 'X' or 'p'?"0X"u8:default:default;
        long length=(long)count+commas+leading.Length+(sign==0?0:1),total=Math.Max(width,length);
        if(output.WrittenCount+total>limit)throw TooBig();int pad=(int)(total-length),at=0;
        Span<byte> destination=output.GetSpan((int)total)[..(int)total];
        if(!left){destination[..pad].Fill((byte)' ');at+=pad;}
        leading.CopyTo(destination[at..]);at+=leading.Length;if(sign!=0)destination[at++]=sign;
        if(separators)
        {
            for(int i=0;i<count;i++){destination[at++]=i<zeros?(byte)'0':digits[i-zeros];if(i+1<count && (count-i-1)%3==0)destination[at++]=(byte)',';}
        }
        else{destination.Slice(at,zeros).Fill((byte)'0');at+=zeros;digits.CopyTo(destination[at..]);at+=digits.Length;}
        if(left)destination.Slice(at,pad).Fill((byte)' ');output.Advance((int)total);
    }
    internal static byte[] JsonQuote(ReadOnlySpan<byte> input,bool quotes,bool isNull=false)
    {
        if(isNull)return quotes?"null"u8.ToArray():[];
        var b=new ArrayBufferWriter<byte>();if(quotes)b.Write("\""u8);
        foreach(byte c in input)
        {
            if(c is (byte)'"' or (byte)'\\'){b.Write("\\"u8);b.GetSpan(1)[0]=c;b.Advance(1);}
            else if(c<32){byte shortCode=c switch{8=>(byte)'b',9=>(byte)'t',10=>(byte)'n',12=>(byte)'f',13=>(byte)'r',_=>0};b.Write("\\"u8);if(shortCode!=0){b.GetSpan(1)[0]=shortCode;b.Advance(1);}else{b.Write("u00"u8);b.GetSpan(2)[0]=Hex[c>>4];b.GetSpan(2)[1]=Hex[c&15];b.Advance(2);}}
            else{b.GetSpan(1)[0]=c;b.Advance(1);}
        }
        if(quotes)b.Write("\""u8);return b.WrittenSpan.ToArray();
    }
    private static ReadOnlySpan<byte> Hex=>"0123456789abcdef"u8;
    internal static ReadOnlySpan<byte> ZeroTerminated(ReadOnlySpan<byte> s){int n=s.IndexOf((byte)0);return n<0?s:s[..n];}
    internal static int CharacterEnd(ReadOnlySpan<byte> s,long n){int i=0;while(i<s.Length && n-->0){if(s[i++]>=0x80)while(i<s.Length && (s[i]&0xc0)==0x80)i++;}return i;}
    private static SqlValue Next(ReadOnlySpan<SqlValue> args,ref int index)=>index<args.Length?args[index++]:SqlValue.Null;
    private static void Append(ref FormatOutput b,scoped ReadOnlySpan<byte> s,int limit){s.CopyTo(b.GetSpan(s.Length));b.Advance(s.Length);}
    private static void Pad(ref FormatOutput b,int count,byte value){b.GetSpan(count)[..count].Fill(value);b.Advance(count);}
    private ref struct FormatOutput(Span<byte> storage,int limit)
    {
        private Span<byte> _buffer=storage;
        private byte[]? _owned;
        internal int WrittenCount {get;private set;}
        internal Span<byte> GetSpan(int length)
        {
            if(length>limit-WrittenCount)throw TooBig();
            if(length>_buffer.Length-WrittenCount)
            {
                var next=new byte[(int)Math.Min(limit,Math.Max((long)WrittenCount+length,_buffer.Length*2L))];
                _buffer[..WrittenCount].CopyTo(next);_owned=next;_buffer=next;
            }
            return _buffer[WrittenCount..];
        }
        internal void Advance(int count)=>WrittenCount+=count;
        internal SqlValue Result()=>_owned is null?SqlValue.FromOwnedBytes(StorageClass.Text,_buffer[..WrittenCount].ToArray()):
            SqlValue.FromOwnedMemory(StorageClass.Text,_owned.AsMemory(0,WrittenCount));
    }
    private static EngineException TooBig()=>new(ResultCode.TooBig,"string or blob too big");
}
