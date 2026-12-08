using System.Text;
using PumaDB.Api;

namespace PumaDB.Extensions;

internal sealed partial class FtsQuery
{
    // sqlite3Fts5ExprPattern extracts literal runs of at least three Unicode
    // characters. Short runs and bracket classes cannot restrict the index.
    internal static FtsQuery? Pattern(string text,FtsConfig config,FtsTokenizer tokenizer,int column,bool glob)
    {
        int nul=text.IndexOf('\0');if(nul>=0)text=text[..nul];
        var expression=new StringBuilder();int first=0;
        for(int at=0;at<=text.Length;at++)
        {
            char ch=at==text.Length?'\0':text[at];
            if(at<text.Length && !(glob?ch is '*' or '?' or '[':ch is '%' or '_'))continue;
            var run=text.AsSpan(first,at-first);
            int characters=0;foreach(var rune in run.EnumerateRunes())characters++;
            if(characters>=3)
            {
                if(config.Detail=="full")Quoted(run);
                else
                {
                    // detail=column/none stores no positions. Native's bAnd
                    // parser uses independent tokens instead of a phrase.
                    int start=0,end=0,seen=0;
                    foreach(var rune in run.EnumerateRunes())
                    {
                        end+=rune.Utf16SequenceLength;
                        if(++seen<3)continue;
                        Quoted(run[start..end]);
                        start+=char.IsHighSurrogate(run[start]) && start+1<run.Length && char.IsLowSurrogate(run[start+1])?2:1;
                    }
                }
            }
            if(glob && ch=='[')
            {
                at+=2;if(at-1<text.Length && text[at-1]=='^')at++;
                while(at<text.Length && text[at]!=']')at++;
            }
            first=at+1;
        }
        return expression.Length==0?null:new(expression.ToString(),config,tokenizer,config.Detail=="none"?-1:column);

        void Quoted(ReadOnlySpan<char> value)
        {
            expression.Append('"');
            foreach(char c in value){expression.Append(c);if(c=='"')expression.Append('"');}
            expression.Append("\" ");
        }
    }
}
