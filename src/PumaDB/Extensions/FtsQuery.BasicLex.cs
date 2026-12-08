using System.Text;
using PumaDB.Api;

namespace PumaDB.Extensions;

internal sealed partial class FtsQuery
{
    // fts3_expr.c checks syntax at the current byte, then asks the tokenizer
    // for just one term. Punctuation before a keyword prevents that keyword
    // from becoming an operator, even if whitespace follows the punctuation.
    private void LexBasic(string text)
    {
        Encoding encoding=_byteText?Encoding.Latin1:Encoding.UTF8;
        byte[] input=encoding.GetBytes(text);
        byte[][]? names=input.AsSpan().Contains((byte)':')?
            _config.Columns.Select(Encoding.UTF8.GetBytes).ToArray():null;
        int quote=Array.IndexOf(input,(byte)'"');
        for(int at=0;at<input.Length;)
        {
            while(at<input.Length && BasicSpace(input[at]))at++;
            if(at==input.Length)break;
            int next=at,near=10;string? op=null;
            if(input.AsSpan(at).StartsWith("OR"u8)){op="OR";next+=2;}
            else if(input.AsSpan(at).StartsWith("NEAR"u8))
            {
                op="NEAR";next+=4;
                if(next+1<input.Length && input[next]=='/' && input[next+1] is >=(byte)'0' and <=(byte)'9')
                {
                    next++;near=0;
                    while(next<input.Length && input[next] is >=(byte)'0' and <=(byte)'9')
                    {near=(int)Math.Min(1000000000L,(long)near*10+input[next++]-'0');}
                }
            }
            if(op is not null && (next==input.Length || BasicSpace(input[next]) || input[next] is (byte)'"' or (byte)'(' or (byte)')'))
            {_tokens.Add(new(op=="NEAR" && near!=10?"NEAR/"+near:op));at=next;continue;}
            if(input[at]=='"')
            {
                next=Array.IndexOf(input,(byte)'"',at+1);if(next<0)throw Error();
                // Unlike FTS5, the basic grammar has no doubled-quote escape.
                _tokens.Add(new(encoding.GetString(input,at+1,next-at-1),true));at=next+1;
                quote=Array.IndexOf(input,(byte)'"',at);continue;
            }
            int column=-1;
            if(names is not null)for(int i=0;i<names.Length;i++)
            {
                var name=names[i];
                if(input.Length-at>name.Length && input[at+name.Length]==':' && BasicColumnEquals(input.AsSpan(at,name.Length),name))
                {column=i;at+=name.Length+1;break;}
            }
            next=quote<0?input.Length:quote;
            int start=-1,end=0;List<string>? alternatives=null;
            void Emit(ReadOnlySpan<byte> token,int from,int to,FtsTokenFlags flags)
            {
                if(start>=0 && (flags&FtsTokenFlags.Colocated)==0)return;
                if(start<0){start=from;end=to;}
                (alternatives??=[]).Add(FtsIndex.Key(token));
            }
            var span=input.AsSpan(at,next-at);
            if(_tokenizer is BuiltinFtsTokenizer builtin)builtin.TokenizeFirst(span,_context,Emit);
            else _tokenizer.Tokenize(span,_context,Emit);
            if(start<0){at=next;continue;}
            if(end<=0)throw Error();
            bool prefix=at+end<input.Length && input[at+end]=='*',initial=false,exclude=false;
            for(int before=at+start-1;before>=at;before--)
            {
                if(input[before]=='-')exclude=true;
                else if(input[before]=='^')initial=true;
                else break;
            }
            if(exclude)_tokens.Add(new("-"));
            _tokens.Add(new TokenizedTerm(alternatives!.ToArray(),prefix,initial,column));
            at+=end+(prefix?1:0);
        }
    }

    private static bool BasicSpace(byte c)=>c is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n' or (byte)'\f' or (byte)'\v';

    private static bool BasicColumnEquals(ReadOnlySpan<byte> left,ReadOnlySpan<byte> right)
    {
        for(int i=0;i<left.Length;i++)
        {
            byte a=left[i],b=right[i];
            if(a is >=(byte)'A' and <=(byte)'Z')a+=32;
            if(b is >=(byte)'A' and <=(byte)'Z')b+=32;
            if(a!=b)return false;
        }
        return true;
    }
}
