using System.Text;
using PumaDB.Api;

namespace PumaDB.Extensions;

internal sealed partial class FtsQuery
{
    private FtsQuery(FtsConfig config,FtsTokenizer tokenizer)
    {
        _config=config;_tokenizer=tokenizer;_context=new(FtsTokenizeFlags.Query,null,0);
    }

    // fts3_exprtest exposes the unbalanced tree, whereas ordinary MATCH
    // balances before execution. Both paths use the actual basic parser.
    internal static string TestBasicExpression(string text,FtsConfig config,FtsTokenizer tokenizer,bool rebalance=false)
    {
        var query=new FtsQuery(config,tokenizer);
        int zero=text.IndexOf('\0');if(zero>=0)text=text[..zero];
        try
        {
            query.Lex(text);
            query._root=text.Contains('-')?query.ParseBasic(false):query._tokens.Count==0?null:query.Parse(0);
            if(query._at!=query._tokens.Count)throw query.Error();
            if(rebalance && query._root is not null)query._root=query.Balance(query._root,0);
        }
        catch(PumaDB.Core.EngineException e) when(e.PrimaryCode==PumaDB.Core.ResultCode.Error)
        {throw FtsConfig.Error("Error parsing expression");}
        string Format(Node? node,int depth)
        {
            if(node is null)return "";
            if(depth>12)throw FtsConfig.Error("Expression nested too deep");
            if(node is PhraseNode p)
                return "PHRASE "+(p.Phrase.Columns?.Single()??config.Columns.Length)+" 0"+
                    string.Concat(p.Phrase.Terms.Select((term,i)=>" "+Encoding.UTF8.GetString(FtsIndex.Bytes(term[0]))+
                        (p.Phrase.PrefixTerms.Contains(i)?"+":"")));
            if(node is Binary b)return b.Operator+" {"+Format(b.Left,depth+1)+"} {"+Format(b.Right,depth+1)+"}";
            var near=(Near)node;
            return "NEAR/"+near.Distance+" {"+Format(near.Phrases[0],depth+1)+"} {"+Format(near.Phrases[1],depth+1)+"}";
        }
        return Format(query._root,0);
    }

    // Mirrors the SQLITE_TEST expression formatters. The original Tcl model
    // consumes this tree; paired traces independently compare it with SQLite's
    // tree before admitting any MATCH assertion built from that model.
    internal string TestExpressionFormat(bool tcl,string nearset)
    {
        bool Empty(Node? node)=>node is null or PhraseNode {Phrase.Terms.Count:0} ||
            node is PhraseNode {Phrase.Columns.Count:0};
        string Term(string term)
        {
            string text=Encoding.UTF8.GetString(FtsIndex.Bytes(term));
            int zero=text.IndexOf('\0');return zero<0?text:text[..zero];
        }
        IEnumerable<Node> Children(Node node,string op)
        {
            if(op!="NOT" && node is Binary b && b.Operator==op)
            {foreach(var child in Children(b.Left,op))yield return child;foreach(var child in Children(b.Right,op))yield return child;}
            else yield return node;
        }
        string Format(Node node)
        {
            if(Empty(node))return tcl?"{}":"\"\"";
            if(node is Binary binary)
            {
                var children=Children(binary.Left,binary.Operator).Concat(Children(binary.Right,binary.Operator));
                return tcl?binary.Operator+string.Concat(children.Select(child=>" ["+Format(child)+"]")):
                    string.Join(" "+binary.Operator+" ",children.Select(child=>child is Binary?"("+Format(child)+")":Format(child)));
            }
            var phrases=node is Near near?near.Phrases.Cast<PhraseNode>().Select(p=>p.Phrase).ToArray():[((PhraseNode)node).Phrase];
            var text=new StringBuilder(tcl?nearset+" ":"");
            var columns=phrases[0].Columns;
            if(columns is not null)
            {
                var sorted=columns.Order().ToArray();
                string names=string.Join(' ',sorted.Select(col=>tcl?col.ToString(System.Globalization.CultureInfo.InvariantCulture):_config.Columns[col]));
                text.Append(tcl?"-col ":"").Append(sorted.Length==1?names:"{"+names+"}").Append(tcl?" ":" : ");
            }
            if(tcl)
            {
                if(phrases.Length>1)text.Append("-near ").Append(((Near)node).Distance).Append(' ');
                text.Append("--");
                foreach(var phrase in phrases)
                    text.Append(" {").Append(string.Join(' ',phrase.Terms.Select((term,index)=>Term(term[0])+(phrase.PrefixTerms.Contains(index)?"*":"")))).Append('}');
            }
            else
            {
                if(phrases.Length>1)text.Append("NEAR(");
                text.Append(string.Join(' ',phrases.Select(phrase=>string.Join(" + ",phrase.Terms.Select((term,index)=>
                    string.Join('|',term.Take(1).Concat(term.Skip(1).Reverse()).Select(t=>"\""+Term(t).Replace("\"","\"\"",StringComparison.Ordinal)+"\""))+(phrase.PrefixTerms.Contains(index)?" *":""))))));
                if(phrases.Length>1)text.Append(", ").Append(((Near)node).Distance).Append(')');
            }
            return text.ToString();
        }
        return Empty(_root)?"":Format(_root!);
    }
}
