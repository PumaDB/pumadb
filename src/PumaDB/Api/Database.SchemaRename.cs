using PumaDB.Schema;
using PumaDB.Sql;
using PumaDB.Vm;

namespace PumaDB.Api;

public sealed partial class Database
{
    private DatabaseSchema? RewriteTempTableReferences(DatabaseSchema schema,TableDefinition table,string newName)
    {
        if(schema.Name=="temp")return null;
        // alter.c prepares a write to sqlite_temp_schema even when it has no
        // objects. Opening it is observable through PRAGMA database_list.
        var temp=SchemaForCreate("temp",true,pragma:true);
        ValidateAlterSchema(temp,"");
        bool changed=false;
        // alter.c rewrites TEMP views and triggers as well as the owning
        // schema. Resolve before invalidation so same-named attached/TEMP
        // tables keep their identity, and enlist TEMP in statement rollback.
        foreach(var entry in temp.Catalog.Entries)
        {
            if(entry.Sql is null || entry.Type is not ("view" or "trigger"))continue;
            bool owner=entry.Type=="trigger" && SchemaNames.Equal(entry.TableName,table.Name) &&
                SchemaNames.Equal(temp.Catalog.Triggers[entry.Name].TableSchema??"temp",schema.Name);
            Dictionary<int,bool> sources=[];
            try{_=ResolveRenameColumns(temp,entry,table,sources);}
            catch(Exception error) when(WritableSchema && !Defensive && error is PumaDB.Core.EngineException or SqlParseException){continue;}
            if(!owner && !sources.Values.Any(v=>v))continue;
            string rewritten=RewriteTableReferences(entry.Sql,table.Name,newName,false,sources);
            if(owner || rewritten!=entry.Sql)
            {
                EnlistWrite(temp);StoreSchemaEntry(temp,entry with {TableName=owner?newName:entry.TableName,Sql=rewritten});changed=true;
            }
        }
        return changed?temp:null;
    }

    private Dictionary<int,bool> ResolveRenameColumns(DatabaseSchema schema,SchemaEntry entry,TableDefinition target,Dictionary<int,bool>? tableSources=null)
    {
        var parsed=SqlParser.ParseForExecution(entry.Sql!,Limits);
        var tokens=parsed.Tokens;
        var names=new List<(NameExpression Name,SqlToken Token)>();
        var uneditedJoinNames=new HashSet<NameExpression>(ReferenceEqualityComparer.Instance);
        var uneditedJoinSubqueries=new List<(int Start,int End)>();
        var previousObserver=ExpressionParser.NameObserver;
        var previousSourceObserver=SqlCompiler.SourceObserver;
        Dictionary<SelectSource,SqlToken>? sourceNames=tableSources is null?null:new(ReferenceEqualityComparer.Instance);
        bool previousValidation=SchemaNameValidation;
        string? previousSchema=TriggerSchema;
        var previousBinding=TriggerBinding;
        SchemaNameValidation=true;TriggerSchema=schema.Name=="temp"?null:schema.Name;
        ExpressionParser.NameObserver=(name,token)=>names.Add((name,token));
        if(sourceNames is not null)SqlCompiler.SourceObserver=(source,token,original)=>
        {
            if(original is null)sourceNames[source]=token;
            else if(sourceNames.TryGetValue(original,out var saved))sourceNames[source]=saved;
        };
        void Compile(int start,int end,bool when=false)
        {
            var body=tokens.Skip(start).Take(end-start).ToList();
            if(when)body.Insert(0,new(SqlTokenKind.SELECT,"SELECT",tokens[start].Start,0));
            // Retain original UTF-8 token offsets through nested SELECT/CTE
            // binding, just as SQLite's rename token map retains identities.
            var program=SqlCompiler.Compile(this,new(parsed.Sql,body,null,tokens[end-1].End,0,parsed.Parameters));
            // renameResolveTrigger validates a copy of UPDATE FROM joins;
            // renameWalkTrigger edits its source subqueries but not ON trees.
            // Preserve this distinction so post-rename validation rejects a
            // dangling ON reference and rolls back, as native ALTER does.
            if(program.Command is UpdateCommand update)
                foreach(var source in update.From)if(source.On is { } on)Unedited(on);
        }
        void Unedited(SqlExpression expression)
        {
            if(expression is NameExpression name)uneditedJoinNames.Add(name);
            if(expression is SubqueryExpression {Tokens.Count:>0} subquery)
                uneditedJoinSubqueries.Add((subquery.Tokens[0].Start,subquery.Tokens[^1].End));
            if(expression is ExistsExpression exists)Unedited(exists.Query);
            if(expression is InExpression {Query:{ } query})Unedited(query);
            foreach(var child in SqlSemanticValidator.Children(expression))Unedited(child);
        }
        try
        {
            if(entry.Type=="view")
            {
                int start=0;while(!tokens[start].Is("AS"))start++;
                Compile(start+1,tokens.Count);
            }
            else
            {
                var trigger=schema.Catalog.Triggers[entry.Name];
                var owner=ResolveTable(new(trigger.TableSchema??schema.Name,trigger.TableName));
                TriggerBinding=(owner.Table,trigger.Event);TriggerDepth++;
                try
                {
                    int begin=0;while(!tokens[begin].Is("BEGIN"))begin++;
                    for(int i=0;i<begin;i++)
                        if(tokens[i].Is("WHEN")){Compile(i+1,begin,true);break;}
                    int start=begin+1;
                    for(int i=start;i<tokens.Count;i++)
                        if(tokens[i].Is(";")){Compile(start,i);start=i+1;}
                }
                finally{TriggerDepth--;}
            }
            var result=new Dictionary<int,bool>();
            foreach(var (name,token) in names)
            {
                result[token.Start]=ReferenceEquals(name.BoundColumn?.Definition,target) && !uneditedJoinNames.Contains(name) &&
                    !uneditedJoinSubqueries.Any(span=>token.Start>=span.Start && token.End<=span.End);
                if(tableSources is not null && name.Parts.Count>1 && !result[token.Start])
                    for(int i=2;i<tokens.Count;i++)if(tokens[i].Start==token.Start && tokens[i-1].Text==".")
                    {tableSources[tokens[i-2].Start]=false;break;}
            }
            if(sourceNames is not null)foreach(var (source,token) in sourceNames)
                tableSources![token.Start]=tableSources.GetValueOrDefault(token.Start) || ReferenceEquals(source.Resolved?.Table,target);
            return result;
        }
        finally
        {
            ExpressionParser.NameObserver=previousObserver;
            SqlCompiler.SourceObserver=previousSourceObserver;
            SchemaNameValidation=previousValidation;TriggerSchema=previousSchema;TriggerBinding=previousBinding;
        }
    }
}
