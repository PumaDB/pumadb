using System.Globalization;
using System.Numerics;
using System.Text;

namespace PumaDB.Values;

public static partial class SqliteNumeric
{
    // util.c sqlite3FpDecode + printf.c floating conversions. Keep the decimal
    // reduction/rounding rules shared with the SQL numeric conversion tables.
    internal static string PrintfReal(double value,char conversion,int precision,bool alternate,bool alternate2,bool zero,char prefix,bool comma)
        =>PrintfReal(value,conversion,precision,alternate,alternate2,zero,prefix,comma,default,out _)!;
    internal static string? PrintfReal(double value,char conversion,int precision,bool alternate,bool alternate2,bool zero,char prefix,bool comma,Span<byte> destination,out int written)
    {
        written=0;
        precision=precision<0?6:Math.Min(precision,100000000);
        bool generic=conversion is 'g' or 'G',exponential=conversion is 'e' or 'E';
        if(generic && precision==0)precision=1;
        int round=generic?precision:exponential?precision+1:-precision;
        Span<char> digitBuffer=stackalloc char[24];scoped ReadOnlySpan<char> digits;int dp;
        bool negative=value<0;
        if(double.IsInfinity(value))
        {
            if(!zero)return (negative?"-":prefix=='\0'?"":prefix.ToString())+"Inf";
            digits="9";dp=1000;
        }
        else if(double.IsNaN(value))return zero?"null":"NaN";
        else if(value==0){digits="0";dp=1;}
        else
        {
            double r=Math.Abs(value);ulong v=BitConverter.DoubleToUInt64Bits(r);int e=(int)((v>>52)&0x7ff);v&=0xfffffffffffff;
            if(e==0){int n=BitOperations.LeadingZeroCount(v);v<<=n;e=-1074-n;}else{v=(v<<11)|(1UL<<63);e-=1086;}
            int count=round<=0 || round>=18?18:round+1;
            int p=count-1-Power2To10(e+63);ulong h=Multiply(v,PowerOfTen(p,out _),out _);
            if(count==18){h>>=-(e+Power10To2(p)+2);v=(h+((h<<1)&2))>>1;}else v=h>>-(e+Power10To2(p)+1);
            Span<char> buffer=digitBuffer;v.TryFormat(buffer[1..],out int nDigits,provider:CultureInfo.InvariantCulture);int start=1;dp=nDigits-p;
            if(round<=0){round=dp-round;if(round==0 && buffer[start]>='5'){round=1;buffer[--start]='0';nDigits++;dp++;}}
            int max=alternate2?20:16;
            if(round>0 && (round<nDigits || nDigits>max))
            {
                round=Math.Min(round,max);
                if(round==17)
                {
                    if(buffer[start+15]=='9' && buffer[start+14]=='9')
                    {
                        int j=14;while(j>0 && buffer[start+j-1]=='9')j--;ulong reduced=0;for(int k=0;k<j;k++)reduced=reduced*10+(uint)(buffer[start+k]-'0');reduced++;
                        if(r==DecimalToBinary(reduced,-p+nDigits-j))round=j+1;
                    }
                    else if(dp>=nDigits || buffer[start+15]=='0' && buffer[start+14]=='0' && buffer[start+13]=='0')
                    {
                        int j=13;while(j>1 && buffer[start+j-1]=='0')j--;ulong reduced=0;for(int k=0;k<j;k++)reduced=reduced*10+(uint)(buffer[start+k]-'0');
                        if(r==DecimalToBinary(reduced,-p+nDigits-j))round=j+1;
                    }
                }
                nDigits=round;if(buffer[start+round]>='5')
                {int j=round-1;while(j>=0 && buffer[start+j]=='9'){buffer[start+j]='0';j--;}if(j<0){buffer[--start]='1';nDigits++;dp++;}else buffer[start+j]++;}
            }
            while(nDigits>1 && buffer[start+nDigits-1]=='0')nDigits--;
            digits=digitBuffer.Slice(start,nDigits);
        }
        int exponent=dp-1;
        bool trim=generic?!alternate:alternate2;
        if(generic){precision--;exponential=exponent < -4 || exponent>precision;if(!exponential)precision-=exponent;}
        int e2=exponential?0:dp-1;
        // printf.c keeps the normal floating result in local StrAccum storage.
        // The digit and output buffers do not need intermediate managed strings
        // or a StringBuilder allocation on every numeric conversion.
        Span<char> output=stackalloc char[128];var text=new RealOutput(output);
        if(negative){if(!(alternate && prefix=='\0' && !exponential && !generic && dp<=-precision))text.Append('-');}
        else if(prefix!='\0')text.Append(prefix);
        int jDigit=0;
        if(e2<0)text.Append('0');else for(;e2>=0;e2--){text.Append(jDigit<digits.Length?digits[jDigit++]:'0');if(comma && e2%3==0 && e2>1)text.Append(',');}
        bool dot=precision>0 || alternate || alternate2;
        if(dot)text.Append('.');
        if(e2 < -1 && precision>0){int n=Math.Min(-1-e2,precision);text.Append('0',n);precision-=n;}
        int remaining=Math.Min(digits.Length-jDigit,precision);
        if(remaining>0){text.Append(digits.Slice(jDigit,remaining));precision-=remaining;}
        if(precision>0 && !trim)text.Append('0',precision);
        if(trim && dot){while(text[^1]=='0')text.Length--;if(text[^1]=='.'){if(alternate2)text.Append('0');else text.Length--;}}
        if(exponential)
        {
            text.Append(conversion is 'G' or 'E'?'E':'e');text.Append(exponent<0?'-':'+');
            Span<char> exponentText=stackalloc char[12];Math.Abs(exponent).TryFormat(exponentText,out int count,"D2",CultureInfo.InvariantCulture);text.Append(exponentText[..count]);
        }
        if(!destination.IsEmpty && text.Length<=destination.Length)
        {System.Text.Ascii.FromUtf16(text.Written,destination,out written);return null;}
        return text.ToString();
    }
    private ref struct RealOutput(Span<char> buffer)
    {
        private Span<char> _buffer=buffer;
        internal int Length {get;set;}
        internal readonly ReadOnlySpan<char> Written=>_buffer[..Length];
        internal char this[int index]=>_buffer[index];
        private void Ensure(int count)
        {
            if(count<=_buffer.Length-Length)return;
            var next=new char[Math.Max(checked(Length+count),checked(_buffer.Length*2))];
            _buffer[..Length].CopyTo(next);_buffer=next;
        }
        internal void Append(char value){Ensure(1);_buffer[Length++]=value;}
        internal void Append(char value,int count){Ensure(count);_buffer.Slice(Length,count).Fill(value);Length+=count;}
        internal void Append(scoped ReadOnlySpan<char> value){Ensure(value.Length);value.CopyTo(_buffer[Length..]);Length+=value.Length;}
        public override string ToString()=>new(_buffer[..Length]);
    }
}
