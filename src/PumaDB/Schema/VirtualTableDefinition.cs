using PumaDB.Sql;
using PumaDB.Vm;
using PumaDB.Core;
using System.Text;

namespace PumaDB.Schema;

internal sealed record VirtualTableDefinition(string Name,string Sql,string Module,string[] Arguments)
{
    internal static VirtualTableDefinition Parse(string sql, string? schemaObject = null)
    {
        var parsed=SqlParser.ParseForExecution(sql);var p=new CommandTokens(parsed.Tokens);
        p.Expect("CREATE");p.Expect("VIRTUAL");p.Expect("TABLE");
        if(p.Take("IF")) {p.Expect("NOT");p.Expect("EXISTS");}
        string name=p.Name().Name;p.Expect("USING");string module=p.Identifier();var args=new List<string>();
        if(p.Take("("))
        {
            int start=p.Position,depth=0;
            while(!p.End)
            {
                if(depth==0 && (p.Is(",") || p.Is(")")))
                {
                    if(p.Position>start)args.Add(SqlText.SliceUtf8(sql,p.Tokens[start].Start,p.Tokens[p.Position-1].End-p.Tokens[start].Start));
                    if(p.Take(")")) break;p.Position++;start=p.Position;continue;
                }
                if(p.Is("(")) depth++;if(p.Is(")")) depth--;p.Position++;
            }
        }
        if(schemaObject is not null)
        {
            byte[] utf8=SqlUtf8.GetBytes(sql);
            if(parsed.TailOffset<utf8.Length && utf8[parsed.TailOffset]!=0)
                throw new EngineException(ResultCode.Corrupt,"malformed database schema ("+schemaObject+")");
        }
        return new(name,sql,module,args.ToArray());
    }
}
