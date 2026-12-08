using System.Runtime.CompilerServices;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Schema;
using PumaDB.Sql;
using PumaDB.Values;

namespace PumaDB.Vm;

/// <summary>Prepare-time binding and authorization. Resolved subqueries retain their lexical scope.</summary>
internal static partial class SqlSemanticValidator
{
    internal sealed class ScopeState
    {
        internal CommonScope? Common;
        internal Dictionary<string,IReadOnlyList<SqlToken>>? Windows;
        internal Dictionary<string,JoinColumn>? JoinColumns;
        internal JoinScopeLimit? JoinLimit;
        internal ProjectionAliases? Aliases;
        internal Dictionary<SqlExpression,SqlExpression>? CompoundFoldOrigins;
        internal HashSet<(string Schema,string Alias)>? AuthorizationReads;
        internal bool DeferRaiseValidation, HasDeferredRaise, HasNullTest;
    }
    // resolve.c consults the result expression list only after source-column
    // resolution fails. Most SELECTs never need a projection-alias lookup.
    internal sealed class ProjectionAliases(string[] names, SqlExpression[] expressions)
    {
        private Dictionary<string, SqlExpression>? _wide;
        internal bool TryGetValue(string name, out SqlExpression expression)
        {
            if (names.Length > 16)
            {
                if (_wide is null)
                {
                    _wide = new(SchemaNames.Comparer);
                    for (int i = 0; i < names.Length; i++) _wide.TryAdd(names[i], expressions[i]);
                }
                return _wide.TryGetValue(name, out expression!);
            }
            for (int i = 0; i < names.Length; i++)
                if (SchemaNames.Equal(name, names[i])) { expression = expressions[i]; return true; }
            expression = null!; return false;
        }
        internal int FindOrdinal(string name)
        {
            for (int i = 0; i < names.Length; i++) if (SchemaNames.Equal(name, names[i])) return i;
            return -1;
        }
    }
    internal static bool TryGetQuery(SubqueryExpression query,out SelectPlan? plan)
    {plan=query.PreparedQuery;return plan is not null;}
    internal static SqlCommand Validate(Database db,SqlCommand command,CommonTable[]? tables=null)
    {
        CommonScope? common=tables is {Length:>0}?new(tables,null):null;
        var result = command switch
        {
            SelectCommand select=>ValidateSelect(db,select),
            InsertCommand insert=>Insert(db,insert,common),UpdateCommand update=>Update(db,update,common),DeleteCommand delete=>Delete(db,delete,common),
            ControlCommand control=>Control(db,control),_=>command
        };
        if (result is PragmaCommand pragma)
        {
            if(db.Authorizer is not null)
            {
                string? value=pragma.Value switch
                {null=>null,NameExpression name=>name.Parts[^1],_=>ExpressionRuntime.Evaluate(db,pragma.Value,null,[]).GetText()};
                if(Authorize(db,"PRAGMA",pragma.Name.Name,value,pragma.Name.Schema??"")==AuthorizationResult.Ignore)
                    return new ControlCommand("IGNORE","",[]){AuthorizationIgnored=true};
            }
            db.ValidateIntegrityCollations(pragma);
        }
        if (db.HasUnresolvedCollations) db.ValidateRequiredCollations(result);
        return result;
    }
    private static SelectCommand ValidateSelect(Database db, SelectCommand command)
    {
        PreparationDiagnostics.Mark("name-resolution");
        db.ValidateViewExpansion(command.Plan);
        SelectPlan plan = Select(db, command.Plan, null);
        PreparationDiagnostics.Mark("loop-planning");
        plan = db.OptimizeQuery(plan);
        return ReferenceEquals(plan, command.Plan) ? command : new SelectCommand(plan);
    }
    private static SqlCommand Insert(Database db,InsertCommand insert,CommonScope? common=null)
    {
        ResolvedTable table=db.ResolveTable(insert.Table); bool foreignMultiWrite=db.ValidateInsertForeignKeySchema(table,insert); ViewMutation(db,table,TriggerEvent.Insert);
        if(Authorize(db,"INSERT",table.Table.Name,null,table.Schema.Name)==AuthorizationResult.Ignore)
            return new ControlCommand("IGNORE","",[]){AuthorizationIgnored=true};
        if(table.Table.AutoIncrement && !db.SchemaNameValidation)db.RequireSequenceTable(table);
        var empty=new SqlNameScope(); var scope=TableScope(db,table,insert.Alias??table.Table.Name);
        if(common is not null){(empty.SemanticState??=new()).Common=common;(scope.SemanticState??=new()).Common=common;}
        if(insert.Columns is not null)
        {
            var used=new HashSet<string>(SchemaNames.Comparer);
            foreach(string name in insert.Columns) { if(!used.Add(name)) continue; _=RequireInsertColumn(table.Table,name); }
        }
        int expected=insert.Columns?.Length??table.Table.Columns.Count(c=>!c.Hidden);
        void ValidateWidth(int actual)
        {
            if(db.SchemaNameValidation)return;
            if(actual!=expected)throw new EngineException(ResultCode.Error,insert.Columns is null
                ?$"table {table.Table.Name} has {expected} columns but {actual} values were supplied"
                :$"{actual} values for {expected} columns");
        }
        if(insert.Rows is not null)
            foreach(var values in insert.Rows)ValidateWidth(values.Length);
        AuthorizeDefaults(db,table,scope,insert.DefaultValues ? Array.Empty<string>() : insert.Columns ?? table.Table.Columns.Where(c=>!c.Hidden).Select(c=>c.Name).ToArray(),
            insert.OverrideConflict ? insert.Conflict : null);
        if(table.Virtual is not null)insert=ExpandVirtualReturning(insert,table.Table);
        foreach(var expression in insert.Returning)if(expression is NameExpression {Parts.Count:>1} n && n.Parts[^1]=="*")throw new EngineException(ResultCode.Error,"RETURNING may not use \"TABLE.*\" wildcards");
        var result=insert with
        {
            Rows=insert.Rows?.Select(values=>values.Select(e=>Expression(db,e,empty)).ToArray()).ToList(),
            Select=insert.Select is null?null:Select(db,insert.Select,null,common),
            Returning=BindReturning(db,table,TriggerEvent.Insert,insert.Returning,scope)
        };
        if(!db.SchemaNameValidation)
        {
            if(empty.RequiresRowValidation && result.Rows is { } rows)
                foreach(var values in rows)foreach(var expression in values)ValidateRowValue(expression);
            if(scope.RequiresRowValidation)foreach(var expression in result.Returning)ValidateRowValue(expression);
        }
        if(insert.Upsert is not null)
        {
            if(table.Virtual is not null)throw new EngineException(ResultCode.Error,"UPSERT not implemented for virtual table \""+table.Table.Name+"\"");
            if(table.View is not null)throw new EngineException(ResultCode.Error,"cannot UPSERT a view");
            var excluded=TableScope(db,table,insert.UpsertAlias);
            if(!SchemaNames.Equal(insert.UpsertAlias,"excluded"))foreach(var column in scope.Columns) excluded.Add(column with {Alias="excluded",QualifiedOnly=true});
            result=result with {Upsert=Upsert(db,table,insert.Upsert,excluded)};
            result.NeedsQueryContext = excluded.HasSubqueries;
        }
        ResolveColumnNames(db, scope, result.Returning, result.ReturnNames, result.ColumnNameOrdinals);
        var transfer=common is null?db.BindGeneratedTransfer(insert,result,table):null;
        // insert.c checks ordinary SELECT width even with an empty input.
        // Its earlier xferOptimization may copy compatible generated-column
        // records; those proven transfers include their generated columns.
        if(result.Select is { } query && transfer is null)ValidateWidth(query.Columns.Length);
        result=result with { Binding = db.BindInsert(result, table), Transfer=transfer };
        result.NeedsQueryContext |= empty.HasSubqueries || scope.HasSubqueries || result.Select is not null;
        BindForeignKeyAuthorization(db,result,table,TriggerEvent.Insert,null,foreignMultiWrite);
        return result;
    }
    private static SqlCommand Update(Database db,UpdateCommand update,CommonScope? common=null)
    {
        ResolvedTable table=db.ResolveTable(update.Table);db.ValidateUpdateForeignKeySchema(table,update.Assignments,update.OverrideConflict?update.Conflict:null);ViewMutation(db,table,TriggerEvent.Update);var scope=TableScope(db,table,update.Alias??table.Table.Name);
        ValidateMutationHint(db,table,update.TargetAccess);
        if(table.Virtual is not null && update.Returning.Length!=0)throw new EngineException(ResultCode.Error,"UPDATE RETURNING is not available on virtual tables");
        if(common is not null)(scope.SemanticState??=new()).Common=common;
        SelectPlan? fromPlan=null;
        if(update.From.Length!=0)
        {
            foreach(var source in update.From)
                if(!db.SchemaNameValidation && source.Query is null && SchemaNames.Equal(source.Alias,update.Alias??table.Table.Name)
                    && ReferenceEquals(db.ResolveTable(source.Name).Table,table.Table))
                    throw new EngineException(ResultCode.Error,"target object/alias may not appear in FROM clause: "+source.Alias);
            fromPlan=Select(db,new([new NameExpression(["*"])],["*"],update.From,null,[],null,null,false,[],null),null,common);
            foreach(var source in fromPlan.Sources)AddSource(db,scope,source);
            if(fromPlan.Sources.Any(s=>s.Using.Length!=0))
            {
                // The execution input already owns its bound join predicates.
                // Import only USING visibility/coalescing into the mutation
                // scope; rebuilding raw columns loses RIGHT/FULL join keys.
                var names=fromPlan.Sources.Select(s=>s with {On=null,TableArguments=null,Natural=false}).ToArray();
                _=BindJoins(db,fromPlan with {Sources=names},scope);
            }
        }
        Dictionary<string,SqlExpression>? permitted=null;
        foreach(var pair in update.Assignments)
        {
            if(!db.SchemaNameValidation)_=RequireUpdateColumn(table.Table,pair.Key);
            string column=pair.Key;
            if(db.Authorizer is not null && Database.IsRowid(table.Table,column))
                column=table.Table.RowidAlias>=0?table.Table.Columns[table.Table.RowidAlias].Name:"ROWID";
            if(Authorize(db,"UPDATE",table.Table.Name,column,table.Schema.Name)==AuthorizationResult.Ignore)
                (permitted??=new(update.Assignments,SchemaNames.Comparer)).Remove(pair.Key);
        }
        if(permitted is {Count:0})return new ControlCommand("IGNORE","",[]){AuthorizationIgnored=true};
        if(permitted is not null)update=update with {Assignments=permitted};
        var assignments=Assignments(db,update.Assignments,scope);
        AuthorizeDefaults(db,table,scope,null,update.OverrideConflict ? update.Conflict : null,update.Assignments);
        var returnScope=TableScope(db,table,table.Table.Name);
        foreach(var expression in update.Returning)if(expression is NameExpression {Parts.Count:>1} n && n.Parts[^1]=="*")throw new EngineException(ResultCode.Error,"RETURNING may not use \"TABLE.*\" wildcards");
        var result=update with {From=fromPlan?.Sources??update.From,FromPlan=fromPlan,Assignments=assignments,Where=update.Where is null?null:Expression(db,update.Where,scope),Returning=BindReturning(db,table,TriggerEvent.Update,update.Returning,returnScope,update.Assignments.Keys)};
        if(!db.SchemaNameValidation)
        {
            if(scope.RequiresRowValidation)
            {
                foreach(var expression in assignments.Values)ValidateRowValue(expression);
                if(result.Where is not null)result=result with {Where=ValidatePredicateRowValue(result.Where)};
            }
            if(returnScope.RequiresRowValidation)foreach(var expression in result.Returning)ValidateRowValue(expression);
        }
        ResolveColumnNames(db, returnScope, result.Returning, result.ReturnNames, result.ColumnNameOrdinals);
        if(!db.SchemaNameValidation && fromPlan is not null &&
            (scope.OwnedAggregates is {Count:>0} || assignments.Values.Any(e=>Database.IsAggregate(e) || ContainsWindowAlias(e))))
        {
            // update.c's updateFromSelect resolves SET expressions as SELECT
            // results. An aggregate inside a correlated RHS may belong to the
            // joined update input, not to that scalar subquery.
            var target=update.TargetAccess??new SelectSource(update.Table,update.Alias??table.Table.Name,"",null);
            target.Resolved=table;
            bool windows=assignments.Values.Any(ContainsWindowAlias);
            SqlExpression[] identity=windows && table.View is null && !table.Table.WithoutRowid?[new MutationRowidExpression(table.Table,target.Alias)]:[];
            SqlExpression[] columns=[..table.Table.Columns.Select(c=>(SqlExpression)new NameExpression([target.Alias,c.Name])),..identity,..assignments.Values];
            var aggregate=FinishSelect(db,new(columns,[],[target,..fromPlan.Sources],result.Where,[],null,null,false,[],null),scope);
            result=result with {FromPlan=ValidateQueryFunctions(db,aggregate)};
        }
        if(result.TargetAccess is { } access)_=db.PlanMutationAccess(table,access,result.Where,result.From);
        // ALTER resolves names inside trigger bodies without compiling their
        // mutation program. Missing SET targets are checked when the trigger runs.
        result=db.SchemaNameValidation ? result : result with { Binding = db.BindUpdate(result, table) };
        result.NeedsQueryContext = scope.HasSubqueries || returnScope.HasSubqueries || result.FromPlan is not null;
        BindForeignKeyAuthorization(db,result,table,TriggerEvent.Update,update.Assignments.Keys);
        return result;
    }
    private static UpsertPlan Upsert(Database db,ResolvedTable table,UpsertPlan plan,SqlNameScope scope)
    {
        if(!plan.Nothing)db.ValidateUpdateForeignKeySchema(table,plan.Assignments,ConflictAction.Abort);
        if(plan.Target.Length!=0)
        {
            var targetScope=TableScope(db,table,table.Table.Name);
            foreach(var target in plan.Target) _=Expression(db,target.Expression,targetScope);
            if(plan.TargetWhere is not null) _=Expression(db,plan.TargetWhere,targetScope);
            bool rowid=plan.Target.Length==1 && !table.Table.WithoutRowid && plan.Target[0].ColumnName is string name &&
                (table.Table.RowidAlias>=0 && SchemaNames.Equal(name,table.Table.Columns[table.Table.RowidAlias].Name) || table.Table.FindColumn(name)<0 && (SchemaNames.Equal(name,"rowid") || SchemaNames.Equal(name,"_rowid_") || SchemaNames.Equal(name,"oid")));
            bool matches=rowid || table.Schema.Catalog.Indexes.Values.Concat(SchemaCatalog.AutoIndexes(table.Table)).Any(index=>index.Unique && SchemaNames.Equal(index.TableName,table.Table.Name) && MatchesTarget(plan,index,table.Table));
            if(!matches && !db.SchemaNameValidation) throw new EngineException(ResultCode.Error,"ON CONFLICT clause does not match any PRIMARY KEY or UNIQUE constraint");
        }
        foreach(var pair in plan.Assignments)
        { if(!db.SchemaNameValidation)_=RequireUpdateColumn(table.Table,pair.Key); Authorize(db,"UPDATE",table.Table.Name,pair.Key,table.Schema.Name); }
        var result=plan with
        {
            Assignments=Assignments(db,plan.Assignments,scope),Where=plan.Where is null?null:Expression(db,plan.Where,scope),
            Next=plan.Next is null?null:Upsert(db,table,plan.Next,scope)
        };
        if(!db.SchemaNameValidation && scope.RequiresRowValidation)
        {
            foreach(var expression in result.Assignments.Values)ValidateRowValue(expression);
            if(result.Where is not null)result=result with {Where=ValidatePredicateRowValue(result.Where)};
        }
        return result;
    }
    internal static bool MatchesTarget(UpsertPlan plan,IndexDefinition index,TableDefinition table)
    {
        if(plan.Target.Length==0) return true;
        if(plan.Target.Length!=index.Terms.Count) return false;
        if(index.WhereSql is not null && (plan.TargetWhereSql is null || Signature(ParseExpression(plan.TargetWhereSql),true)!=Signature(ParseExpression(index.WhereSql),true))) return false;
        var used=new bool[index.Terms.Count];
        foreach(var target in plan.Target)
        {
            bool found=false;
            for(int i=0;i<index.Terms.Count;i++)
            {
                if(used[i]) continue;var term=index.Terms[i];
                if(target.Collation is not null && !SchemaNames.Equal(target.Collation,term.Collation)) continue;
                // Index columns retain their parsed identity even when their
                // declaration uses a single-quoted identifier. Reparsing the
                // declaration as a scalar expression would turn it into TEXT.
                if(term.ColumnName is { } column)
                {if(target.ColumnName is not { } targetColumn || !SchemaNames.Equal(targetColumn,column))continue;}
                else if(Signature(target.Expression)!=Signature(ParseExpression(term.ExpressionSql))) continue;
                used[i]=true;found=true;break;
            }
            if(!found) return false;
        }
        return true;
    }
    internal static string Signature(SqlExpression e,bool preserveCollation=false)=>e switch
    {
        CollateExpression c=>preserveCollation?"COLLATE:"+Fold(c.Collation)+"("+Signature(c.Operand,true)+")":Signature(c.Operand),NameExpression n=>"N:"+Fold(n.Parts[^1]),
        LiteralExpression l=>"L:"+l.Value.Type+":"+(l.Value.Type==StorageClass.Blob?Convert.ToHexString(l.Value.Bytes):l.Value.GetText()),
        UnaryExpression u=>"U:"+u.Operator+"("+Signature(u.Operand,preserveCollation)+")",BinaryExpression b=>"B:"+b.Operator+"("+Signature(b.Left,preserveCollation)+","+Signature(b.Right,preserveCollation)+")",
        CallExpression c=>"F:"+Fold(c.Name)+"("+string.Join(',',c.Arguments.Select(a=>Signature(a,preserveCollation)))+")",
        CastExpression c=>"C:"+Fold(c.TypeName)+"("+Signature(c.Operand,preserveCollation)+")",
        _=>e.ToString()??""
    };
    private static string Fold(string text)=>string.Create(text.Length,text,(span,s)=>{for(int i=0;i<s.Length;i++) span[i]=s[i] is >= 'A' and <= 'Z'?(char)(s[i]+32):s[i];});
    // expr.c sqlite3ExprCompare compares operators/operands directly. The
    // planner already proves source locality and checks index collations;
    // retain Signature's qualifier/collation rules without formatting a whole
    // SQL expression (and every literal) for each rejected index candidate.
    internal static bool SignatureEquals(SqlExpression left,SqlExpression right)
    {
        while(left is CollateExpression lc)left=lc.Operand;
        while(right is CollateExpression rc)right=rc.Operand;
        if(ReferenceEquals(left,right))return true;
        return (left,right) switch
        {
            (NameExpression a,NameExpression b)=>SchemaNames.Equal(a.Parts[^1],b.Parts[^1]),
            (LiteralExpression a,LiteralExpression b)=>SameLiteral(a.Value,b.Value),
            (UnaryExpression a,UnaryExpression b)=>a.Operator==b.Operator && SignatureEquals(a.Operand,b.Operand),
            (BinaryExpression a,BinaryExpression b)=>a.Operator==b.Operator && SignatureEquals(a.Left,b.Left) && SignatureEquals(a.Right,b.Right),
            (CastExpression a,CastExpression b)=>SchemaNames.Equal(a.TypeName,b.TypeName) && SignatureEquals(a.Operand,b.Operand),
            (CallExpression a,CallExpression b)=>SameCall(a,b),
            (NameExpression or LiteralExpression or UnaryExpression or BinaryExpression or CastExpression or CallExpression,_)=>false,
            _=>Signature(left)==Signature(right)
        };
        static bool SameCall(CallExpression a,CallExpression b)
        {
            if(!SchemaNames.Equal(a.Name,b.Name) || a.Arguments.Count!=b.Arguments.Count)return false;
            for(int i=0;i<a.Arguments.Count;i++)if(!SignatureEquals(a.Arguments[i],b.Arguments[i]))return false;
            return true;
        }
        static bool SameLiteral(in SqlValue a,in SqlValue b)
        {
            if(a.Type!=b.Type)return false;
            return a.Type switch
            {
                StorageClass.Null=>true,StorageClass.Integer=>a.Integer==b.Integer,
                StorageClass.Blob=>a.Bytes.SequenceEqual(b.Bytes),
                // Preserve formatted-real and normalized-text compatibility.
                // Equal byte images/numeric bits need no temporary strings.
                StorageClass.Real=>a.NumericBits==b.NumericBits || a.GetText()==b.GetText(),
                _=>a.Encoding==b.Encoding && a.Bytes.SequenceEqual(b.Bytes) || a.GetText()==b.GetText()
            };
        }
    }
    private static Dictionary<string,SqlExpression> Assignments(Database db,IReadOnlyDictionary<string,SqlExpression> assignments,SqlNameScope scope)
    {
        var result=new Dictionary<string,SqlExpression>(SchemaNames.Comparer);
        var operands=new Dictionary<SqlExpression,SqlExpression>(ReferenceEqualityComparer.Instance);
        foreach(var pair in assignments)
        {
            if(pair.Value is RowValueElementExpression element)
            {
                if(!operands.TryGetValue(element.Operand,out var operand)) {operand=Expression(db,element.Operand,scope);operands.Add(element.Operand,operand);}
                if(!db.SchemaNameValidation && operand is SubqueryExpression subquery && TryGetQuery(subquery,out var plan) && plan!.Columns.Length!=element.Count)
                    throw new EngineException(ResultCode.Error,$"{element.Count} columns assigned {plan.Columns.Length} values");
                result.Add(pair.Key,element with {Operand=operand});
            }
            else result.Add(pair.Key,Expression(db,pair.Value,scope));
        }
        return result;
    }
    private static DeleteCommand Delete(Database db,DeleteCommand delete,CommonScope? common=null)
    {
        ResolvedTable table=db.ResolveTable(delete.Table);db.ValidateForeignKeySchema(table,true,TriggerEvent.Delete);ViewMutation(db,table,TriggerEvent.Delete);
        bool disableTruncate=Authorize(db,"DELETE",table.Table.Name,null,table.Schema.Name)==AuthorizationResult.Ignore;
        var scope=TableScope(db,table,delete.Alias??table.Table.Name);
        ValidateMutationHint(db,table,delete.TargetAccess);
        if(common is not null)(scope.SemanticState??=new()).Common=common;
        if(table.Virtual is not null && delete.Returning.Length!=0)throw new EngineException(ResultCode.Error,"DELETE RETURNING is not available on virtual tables");
        var result = delete with {DisableTruncate=disableTruncate,Where=delete.Where is null?null:Expression(db,delete.Where,scope),Returning=BindReturning(db,table,TriggerEvent.Delete,delete.Returning,scope)};
        if(!db.SchemaNameValidation && scope.RequiresRowValidation)
        {
            if(result.Where is not null)result=result with {Where=ValidatePredicateRowValue(result.Where)};
            foreach(var expression in result.Returning)ValidateRowValue(expression);
        }
        ResolveColumnNames(db, scope, result.Returning, result.ReturnNames, result.ColumnNameOrdinals);
        if(result.TargetAccess is { } access)_=db.PlanMutationAccess(table,access,result.Where);
        result.NeedsQueryContext = scope.HasSubqueries;
        BindForeignKeyAuthorization(db,result,table,TriggerEvent.Delete,null);
        return result;
    }
    private static SqlExpression[] BindReturning(Database db,ResolvedTable table,TriggerEvent kind,
        SqlExpression[] expressions,SqlNameScope scope,IEnumerable<string>? columns=null)
    {
        if(expressions.Length==0)return expressions;
        if(table.Table.RootPage==1)
        {
            // resolve.c/isValidSchemaTableName accepts the catalog's legacy
            // and preferred names. Bind them to the canonical runtime frame,
            // without changing cached schema metadata or per-row lookup.
            var catalogScope=new SqlNameScope(scope.Parent);
            string legacy=table.Schema.Name=="temp"?"sqlite_temp_master":"sqlite_master";
            string preferred=table.Schema.Name=="temp"?"sqlite_temp_schema":"sqlite_schema";
            foreach(var column in scope.Columns)
                catalogScope.Add(column with {Alias=legacy,Labels=new(preferred,null),
                    Binding=new NameExpression([table.Table.Name,column.Name]) {BoundColumn=column}});
            scope=catalogScope;
        }
        try
        {
            var bound=new SqlExpression[expressions.Length];
            for(int i=0;i<bound.Length;i++)bound[i]=Expression(db,expressions[i],scope,true);
            if(scope.HasSubqueries)db.BindReturningSubqueries(bound,table.Table);
            return bound;
        }
        catch(Exception error) when(table.View is not null && !db.SchemaNameValidation && error is SqlParseException or EngineException)
        {
            // insert/update/delete.c compile INSTEAD OF programs before
            // trigger.c/codeReturningTrigger resolves its result columns.
            // When RETURNING is invalid, preserve that earlier diagnostic.
            // Successful preparations keep the existing Step-time trigger
            // authorization/limit contract and cached subprogram lifetime.
            db.PrepareDmlTriggers(table,kind,columns?.ToArray());
            throw;
        }
    }
    private static InsertCommand ExpandVirtualReturning(InsertCommand insert,TableDefinition table)
    {
        if(!insert.Returning.Any(e=>e is NameExpression {SingleName:"*"}))return insert;
        // trigger.c/sqlite3ExpandReturning excludes virtual hidden columns.
        // Ordinary (including generated-column) RETURNING keeps its existing
        // projection path; expansion is owned by this prepared virtual INSERT.
        List<SqlExpression> expressions=[];List<string> names=[];List<int>? ordinals=null;
        for(int i=0;i<insert.Returning.Length;i++)
        {
            if(insert.Returning[i] is NameExpression {SingleName:"*"})
            {
                foreach(var column in table.Columns)
                    if(!column.VirtualHidden){expressions.Add(NameExpression.FromSingle(column.Name));names.Add(column.Name);}
            }
            else
            {
                if(insert.ColumnNameOrdinals is { } columns && Array.IndexOf(columns,i)>=0)(ordinals??=[]).Add(expressions.Count);
                expressions.Add(insert.Returning[i]);names.Add(insert.ReturnNames[i]);
            }
        }
        return insert with {Returning=expressions.ToArray(),ReturnNames=names.ToArray(),ColumnNameOrdinals=ordinals?.ToArray()};
    }
    private static void ValidateMutationHint(Database db,ResolvedTable table,SelectSource? access)
    {
        if(access is null)return;
        if(db.TriggerDepth>0)throw new EngineException(ResultCode.Error,"the "+(access.NotIndexed?"NOT INDEXED":"INDEXED BY")+" clause is not allowed on UPDATE or DELETE statements within triggers");
        if(access.IndexHint is { } hint && !table.Schema.Catalog.Indexes.Values.Any(i=>SchemaNames.Equal(i.Name,hint) && SchemaNames.Equal(i.TableName,table.Table.Name)))
            throw new EngineException(ResultCode.Error,"no such index: "+hint);
    }
    private static ControlCommand Control(Database db,ControlCommand control)
    {
        if(db.Authorizer is not null && control.Kind is "BEGIN" or "COMMIT" or "END" or "ROLLBACK" or "SAVEPOINT" or "RELEASE")
        {
            var syntax=new CommandTokens(control.Tokens);syntax.Take(control.Kind);
            bool savepoint=control.Kind is "SAVEPOINT" or "RELEASE";
            if(control.Kind=="ROLLBACK"){syntax.Take("TRANSACTION");savepoint=syntax.Take("TO");}
            string action=control.Kind is "BEGIN" or "SAVEPOINT"?"BEGIN":control.Kind=="END"?"COMMIT":control.Kind;
            string? name=null;
            if(savepoint){if(control.Kind!="SAVEPOINT")syntax.Take("SAVEPOINT");name=syntax.Identifier();}
            if(Authorize(db,savepoint?"SAVEPOINT":"TRANSACTION",action,name,"")==AuthorizationResult.Ignore)
                return control with {AuthorizationIgnored=true};
        }
        if(db.Authorizer is not null && !db.SchemaNameValidation && control.Kind is "CREATE" or "DROP")
        {
            control=db.AuthorizeSchemaCommand(control);
            if(control.AuthorizationIgnored)return control;
        }
        if(control.Kind is "ATTACH" or "DETACH")return BindAttachment(db,control);
        if(db.Authorizer is not null && control.Kind=="ALTER")
        {
            var alter=new CommandTokens(control.Tokens);alter.Expect("ALTER");alter.Expect("TABLE");
            var table=db.ResolveTable(alter.Name());
            string column="";
            if(alter.Take("DROP") && !alter.Is("CONSTRAINT")) {alter.Take("COLUMN");column=alter.Identifier();}
            else if(alter.Take("ALTER")) {alter.Take("COLUMN");column=alter.Identifier();}
            if(Authorize(db,"ALTER_TABLE",table.Schema.Name,table.Table.Name,column)==AuthorizationResult.Ignore)
                return control with {AuthorizationIgnored=true};
        }
        if(control.Kind=="DROP"){db.ValidateDropSchemaObject(control);return control;}
        if(control.Kind.Equals("REINDEX",StringComparison.OrdinalIgnoreCase))
        { db.ValidateReindex(control);return control; }
        if(!control.Kind.Equals("CREATE",StringComparison.OrdinalIgnoreCase)) return control;
        db.ValidateCreateViewOrTriggerName(control);
        var tokens=new CommandTokens(control.Tokens);tokens.Expect("CREATE");bool temporaryObject=tokens.Take("TEMP") || tokens.Take("TEMPORARY");tokens.Take("UNIQUE");
        if(tokens.Take("TABLE"))
        {
            if(tokens.Take("IF")) {tokens.Expect("NOT");tokens.Expect("EXISTS");} var name=tokens.Name();
            if(tokens.Is("AS")) return control;
            // build.c checks each declaration before WITHOUT ROWID folding
            // or end-of-table validation (including a missing primary key).
            var table=SchemaParser.ParseTable(control.Sql,columnLimit:db.Limits[LimitCategory.Column]);
            db.BindCollations(table);
            foreach(var column in table.Columns)
            {
                if(column.DefaultExpressionSql is string defaultSql)
                {
                    var e=ParseExpression(defaultSql);
                    if(!ConstantDefault(db,e))throw new EngineException(ResultCode.Error,$"default value of column [{column.Name}] is not constant");
                    if(db.Authorizer is not null && !db.SchemaNameValidation)AuthorizeDefaultFunctions(db,e);
                }
            }
            ValidateTableExpressions(db,table,temporaryObject?"temp":name.Schema??"main");
        }
        else if(tokens.Take("VIEW"))
        {
            if(control.Tokens.Any(t=>t.Kind==SqlTokenKind.VARIABLE))
                throw new EngineException(ResultCode.Error,"parameters are not allowed in views");
            _=ViewDefinition.Parse(control.Sql);
        }
        else if(tokens.Take("TRIGGER"))
        {
            var trigger=TriggerDefinition.Parse(control.Sql);
            if(trigger.Statements.Count>db.Limits[LimitCategory.TriggerSteps])
                throw new EngineException(ResultCode.Error,$"trigger \"{trigger.Name}\" contains too many steps");
            foreach(string body in trigger.Statements)
                SqlCompiler.Compile(db,SqlParser.ParseForExecution(body,db.Limits),syntaxOnly:true);
            if(tokens.Take("IF")){tokens.Expect("NOT");tokens.Expect("EXISTS");}
            var name=tokens.Name();
            if(temporaryObject || name.Schema is { } schema && SchemaNames.Equal(schema,"temp"))
            {
                // trigger.c binds the target from the initialized schema. Its
                // CREATE program writes only TEMP and does not verify a main
                // cookie; an externally dropped target can become an orphan.
                bool exists=db.Schemas.TryGetValue("temp",out var temp) && temp.Catalog.Triggers.ContainsKey(trigger.Name);
                if(!exists)control=control with {TemporaryTriggerTarget=db.ResolveTable(new(trigger.TableSchema,trigger.TableName))};
            }
        }
        else if(tokens.Take("INDEX"))
        {
            var index=IndexDefinition.Parse(control.Sql);
            bool temp=index.SchemaName is { } indexSchema && SchemaNames.Equal(indexSchema,"temp");
            // Stored index SQL omits its schema qualifier. ALTER reparses
            // it in the owning schema, as SQLite's init.iDb binding does.
            string? owner=index.SchemaName;
            if(owner is null)
            {
                // sqlite3CreateIndex first recognizes an unqualified TEMP
                // table, then fixes the target to that schema or to main.
                owner=db.Schemas.TryGetValue("temp",out var temporary) &&
                    (temporary.Catalog.Tables.ContainsKey(index.TableName) || temporary.Catalog.Views.ContainsKey(index.TableName) ||
                     temporary.Catalog.VirtualTables.ContainsKey(index.TableName))?"temp":
                    db.SchemaNameValidation ? db.TriggerSchema ?? "main" : "main";
            }
            var table=db.ResolveTable(new(temp?null:owner,index.TableName));
            if(table.Table.Name.StartsWith("sqlite_",StringComparison.OrdinalIgnoreCase))
                throw new EngineException(ResultCode.Error,"table "+(table.Table.RootPage==1?
                    table.Schema.Name=="temp"?"sqlite_temp_master":"sqlite_master":table.Table.Name)+" may not be indexed");
            if(table.View is not null)throw new EngineException(ResultCode.Error,"views may not be indexed");
            if(table.Virtual is not null)throw new EngineException(ResultCode.Error,"virtual tables may not be indexed");
            if(table.Schema.Catalog.Tables.ContainsKey(index.Name) || table.Schema.Catalog.Views.ContainsKey(index.Name) ||
                table.Schema.Catalog.VirtualTables.ContainsKey(index.Name))
                throw new EngineException(ResultCode.Error,"there is already a table named "+index.Name);
            if(temp && table.Schema.Name!="temp")throw new EngineException(ResultCode.Error,"cannot create a TEMP index on non-TEMP table "+SchemaNames.Quote(index.TableName));
            var scope=TableScope(db,table,table.Table.Name);
            if(index.Terms.Count>db.Limits[LimitCategory.Column]) throw new EngineException(ResultCode.Error,"too many columns in index");
            var indexedScope=new SqlNameScope();foreach(var column in scope.Columns.Where(c=>!c.Hidden)) indexedScope.Add(column);
            foreach(var term in index.Terms)
            {
                var e=term.ColumnName is { } column
                    ? term.ExpressionSql.TrimStart().StartsWith('"') ? NameExpression.FromQuoted(column,true) : new NameExpression([column])
                    : ParseExpression(term.ExpressionSql);
                Restrict(db,e,"index expressions",true,table.Schema.Name=="temp");
                var bound=Expression(db,e,indexedScope);
                if(!db.SchemaNameValidation)
                {
                    if(term.ExplicitCollation)_=db.ResolveCollation(term.Collation);
                    else db.RequireCollation(ExpressionRuntime.CollationOf(bound,null));
                }
            }
            if(index.WhereSql is string where) {var e=ParseExpression(where);Restrict(db,e,"partial index WHERE clauses",true,table.Schema.Name=="temp");_=Expression(db,SelfReferenceExpression(e,where),scope);}
            // build.c/refillIndex obtains KeyInfo for the complete index key,
            // including the WITHOUT ROWID primary key appended to its fields.
            // Even a constant index expression requires these collations.
            if(!db.SchemaNameValidation && table.Table.WithoutRowid && table.Table.PrimaryKey is { } primary)
                foreach(var term in primary.Columns)db.RequireCollation(term.ResolvedCollation);
        }
        return control;
    }
    private static ControlCommand BindAttachment(Database db,ControlCommand command)
    {
        // attach.c/resolveAttachExpr treats only a bare identifier as a string.
        // Resolve all other arguments before execution, retaining bound child
        // SELECTs and callbacks on this rare command instead of reparsing them.
        var tokens=new CommandTokens(command.Tokens);tokens.Expect(command.Kind);tokens.Take("DATABASE");
        var scope=new SqlNameScope {AllowsOuterAggregate=false,SemanticState=new(){DeferRaiseValidation=true}};
        SqlExpression Bind(SqlExpression expression)
        {
            if(expression is NameExpression {Parts.Count:1} name)return new LiteralExpression(SqlValue.FromText(name.Parts[0]));
            var bound=Expression(db,expression,scope);
            ValidateRowValue(bound);ValidateScalar(bound);return bound;
        }
        static void ValidateScalar(SqlExpression expression)
        {
            if(expression is CallExpression call && (call.IsWindow || call.FunctionInfo is {Scalar:false}))
                throw new EngineException(ResultCode.Error,"misuse of "+(call.IsWindow?"window":"aggregate")+" function "+call.Name+"()");
            foreach(var child in Children(expression))ValidateScalar(child);
        }
        var originalFirst=tokens.Expression();
        var first=Bind(originalFirst);SqlExpression[] arguments;
        if(db.Authorizer is not null)
        {
            string? name=originalFirst is LiteralExpression or NameExpression && first is LiteralExpression literal?literal.Value.GetText():null;
            if(Authorize(db,command.Kind,name,null,"")==AuthorizationResult.Ignore)
                return command with {AuthorizationIgnored=true};
        }
        if(command.Kind=="ATTACH")
        {
            tokens.Expect("AS");var schema=Bind(tokens.Expression());
            arguments=tokens.Take("KEY")?[first,schema,Bind(tokens.Expression())]:[first,schema];
        }
        else arguments=[first];
        if(scope.SemanticState.HasDeferredRaise)
            throw new EngineException(ResultCode.Error,"RAISE() may only be used within a trigger-program");
        return new AttachmentCommand(command.Kind,command.Sql,command.Tokens,arguments);
    }
    internal static void ValidateTableExpressions(Database db,TableDefinition table,string schema)
    {
        var scope=new SqlNameScope();
        foreach(var column in table.Columns)
            scope.Add(new(schema,table.Name,null,column.Name,scope.Columns.Count,column.Affinity,column.ResolvedCollation){Definition=table});
        bool generated=false;
        foreach(var column in table.Columns)
            if(column.GeneratedSql is { } sql)
            {generated=true;var expression=ParseExpression(sql);Restrict(db,expression,"generated columns",true,schema=="temp");_=Expression(db,expression,scope);}
        // resolve.c allows rowid in CHECK constraints on rowid tables, but
        // not in generated columns. Declared columns still shadow aliases.
        if(!table.WithoutRowid && table.Checks.Count!=0)
            foreach(string alias in new[]{"rowid","_rowid_","oid"})
                if(table.FindColumn(alias)<0)scope.Add(new(schema,table.Name,null,alias,-1,Affinity.Integer,BuiltinCollation.Binary,true){Definition=table});
        foreach(var check in table.Checks)
        {var expression=ParseExpression(check.ExpressionSql);Restrict(db,expression,"CHECK constraints",false,schema=="temp");_=Expression(db,SelfReferenceExpression(expression,check.ExpressionSql),scope);}
        if(generated)_=RowConstraints.GeneratedOrder(table);
    }
    internal static void RecoverGeneratedExpressions(Database db, TableDefinition table, string schema)
    {
        SqlNameScope? scope = null;
        bool failed = false;
        foreach (var column in table.Columns)
        {
            if (column.GeneratedSql is not string sql) continue;
            if (failed)
            {
                // SQLite retains the parse error while resolving later
                // generated columns, so these also receive NULL expressions.
                column.GeneratedSql = "NULL";
                continue;
            }
            if (scope is null)
            {
                scope = new();
                foreach (var item in table.Columns)
                    scope.Add(new(schema, table.Name, null, item.Name, scope.Columns.Count,
                        item.Affinity, item.ResolvedCollation) { Definition = table });
            }
            try
            {
                var expression = ParseExpression(sql);
                Restrict(db, expression, "generated columns", true, schema=="temp");
                _ = Expression(db, expression, scope);
            }
            catch (Exception error) when (error is EngineException { Code: ResultCode.Error } or SqlParseException)
            {
                // build.c/sqlite3EndTable replaces an invalid generated
                // expression with NULL before writable_schema can use it.
                // Change only loaded metadata; preserve sqlite_schema SQL.
                column.GeneratedSql = "NULL";
                table.GeneratedEvaluationOrder = null;
                failed = true;
            }
        }
    }
    private static SqlExpression SelfReferenceExpression(SqlExpression expression, string sql)
    {
        // resolve.c/NC_IsCheck and NC_PartIdx ignore only zDb. Retain the
        // table/column identity and the original stored SQL/error text.
        return !sql.Contains('.') ? expression : Database.MapExpression(expression,
            static name => name.Parts.Count == 3 ? new NameExpression([name.Parts[1], name.Parts[2]]) : name);
    }
    private static void Restrict(Database db,SqlExpression expression,string context,bool deterministic,bool temporary=false)
    {
        if(expression is InExpression {Values.Count:0,Query:null} empty && !ContainsSyntaxFunction(empty.Operand))return;
        if(expression is ParameterExpression) throw new EngineException(ResultCode.Error,"parameters prohibited in "+context);
        if(expression is SubqueryExpression or ExistsExpression || expression is InExpression {Query:not null}) throw new EngineException(ResultCode.Error,"subqueries prohibited in "+context);
        if(expression is RaiseExpression) throw new EngineException(ResultCode.Error,"RAISE() may only be used within a trigger-program");
        if(expression is CallExpression call && !db.SchemaNameValidation)
        {
            var function=db.FunctionInfo(call.Name,call.Arguments.Count);
            if(!temporary && db.FindFunction(call.Name,call.Arguments.Count) is { } registered && ((registered.Flags & FunctionFlags.DirectOnly)!=0 || !db.TrustedSchema && (registered.Flags & FunctionFlags.Innocuous)==0))throw new EngineException(ResultCode.Error,"unsafe use of "+call.Name+"()");
            if(call.IsWindow || call.Window.Count!=0)throw new EngineException(ResultCode.Error,"misuse of window function "+call.Name+"()");
            if(function is {Scalar:false}) throw new EngineException(ResultCode.Error,"misuse of aggregate or window function "+call.Name+"()");
            if(deterministic && function is {Deterministic:false}) throw new EngineException(ResultCode.Error,"non-deterministic functions prohibited in "+context);
        }
        foreach(var child in Children(expression)) Restrict(db,child,context,deterministic,temporary);
    }
    internal static SemanticChildren Children(SqlExpression expression)=>new(expression);
    // EP_HasFunc propagates within expressions, not into scalar subqueries.
    // A syntactic call must survive constant folding until aggregate binding.
    private static bool ContainsSyntaxFunction(SqlExpression expression)=>expression is CallExpression || Children(expression).Any(ContainsSyntaxFunction);
    private static SelectPlan BindSelectSources(Database db,SelectPlan plan,SqlNameScope? parent,CommonScope? common)
    {
        SelectSource[] sources = plan.Sources;
        if(sources.Length>1 || parent?.SemanticState?.Aliases is not null)sources=NormalizeSourceAliases(sources,parent);
        for (int i = 0; i < sources.Length; i++)
        {
            SelectSource source = BindSource(db, sources[i], parent, common);
            if(db.SchemaNameValidation)plan.Sources[i].Resolved=source.Resolved;
            if (!ReferenceEquals(source, sources[i]))
            { if (ReferenceEquals(sources, plan.Sources)) sources = (SelectSource[])sources.Clone(); sources[i] = source; }
        }
        return ReferenceEquals(sources,plan.Sources)?plan:plan with {Sources=sources};
    }
    private static SelectPlan SelectCore(Database db,SelectPlan plan,SqlNameScope? parent,CommonScope? common,bool deferRaise=false,bool sourcesBound=false,Dictionary<SqlExpression,SqlExpression>? foldOrigins=null)
    {
        if(Authorize(db,"SELECT",null,null,"")==AuthorizationResult.Ignore)
            return new([],[],[],new LiteralExpression(SqlValue.FromInteger(0)),[],null,null,false,[],null);
        if(plan.Columns.Length>db.Limits[LimitCategory.Column]) throw new EngineException(ResultCode.Error,"too many columns in result set");
        var scope=new SqlNameScope(parent){SelectExpanded=true};
        if(foldOrigins is not null)(scope.SemanticState??=new()).CompoundFoldOrigins=foldOrigins;
        if(deferRaise)(scope.SemanticState??=new()).DeferRaiseValidation=true;
        if (common is not null) (scope.SemanticState??=new()).Common=common;
        if (plan.NamedWindows is not null) (scope.SemanticState??=new()).Windows=plan.NamedWindows;
        if(!sourcesBound)plan=BindSelectSources(db,plan,parent,common);
        if(db.Authorizer is not null && plan.Sources.Any(s=>s.RecursiveReference))Authorize(db,"RECURSIVE",null,null,"");
        foreach(var source in plan.Sources)AddSource(db,scope,source);
        plan = BindJoins(db, plan, scope);
        if(db.SchemaNameValidation && plan.NamedWindows is { } windows)
            foreach(var window in windows.Values)BindSchemaWindow(db,window,scope,null,0);
        if(plan.NestedFrom)return FinishSelect(db,BindNestedFrom(db,plan,scope,parent),scope);
        bool hasStar = false;
        foreach (var expression in plan.Columns)
            if (expression is NameExpression n && n.Parts[^1] == "*") { hasStar = true; break; }
        if (!hasStar)
        {
            var bound=BindSelect(db,plan,scope,parent);
            return FinishSelect(db,bound,scope);
        }
        return ExpandSelect(db,plan,scope,parent);
    }
    private static SelectPlan FinishSelect(Database db,SelectPlan bound,SqlNameScope scope)
    {
        if(db.Authorizer is not null)
            foreach(var source in bound.Sources)
                if(source.Resolved is { } table && scope.SemanticState?.AuthorizationReads?.Contains((table.Schema.Name,source.Alias))!=true)
                {
                    // select.c authorizes a table used only for its row count
                    // with an empty column and no database-name argument.
                    if(db.InvokeAuthorizer(new("READ",table.Table.Name,"",""))==AuthorizationResult.Deny)
                        throw new EngineException(ResultCode.Authorization,"not authorized");
                }
        // select.c sets Select flags while resolving the owning tree. This
        // fact does not require a second complete plan record for every call.
        bound.ContainsFunctions=scope.HasFunctions;
        // Resolution already visits every expression. Preserve cheap negative
        // proofs instead of repeating full row-value/function walks for plain
        // scalar SELECTs. Unvalidated/manually constructed plans default false.
        bound.OnlyScalarFunctions=!scope.HasNonScalarFunctions && scope.OwnedAggregates is not {Count:>0};
        bound.OnlyScalarValues=!scope.RequiresRowValidation;
        bound.BindingSensitive|=scope.BindingSensitive;
        bound.HasDeferredRaise=scope.SemanticState?.HasDeferredRaise==true;
        bound.CorrelationDepth=Math.Max(bound.CorrelationDepth,scope.CorrelationDepth);
        if(scope.OwnedAggregates is {Count:>0} aggregates)bound.OuterAggregates=aggregates.ToArray();
        foreach(var source in bound.Sources)bound.CorrelationDepth=Math.Max(bound.CorrelationDepth,source.Query?.CorrelationDepth??source.CommonTable?.Query.CorrelationDepth??0);
        // A nested ON scope may retain its lexical parent. The temporary
        // compound comparison map must not escape into an executable plan.
        if(scope.SemanticState is { } state)state.CompoundFoldOrigins=null;
        return scope.SemanticState?.HasNullTest==true?db.SimplifyNullConstraints(bound):bound;
    }
    private static SelectSource[] NormalizeSourceAliases(SelectSource[] sources,SqlNameScope? parent)
    {
        HashSet<string>? duplicates=null;
        for(int i=1;i<sources.Length;i++)for(int j=0;j<i;j++)
            if(SchemaNames.Equal(sources[i].Alias,sources[j].Alias))(duplicates??=new(SchemaNames.Comparer)).Add(sources[i].Alias);
        // SF_NestedFrom also exports its original table qualifiers. Give
        // an outer input a private alias when one of those origins collides,
        // just as for two directly repeated FROM inputs.
        foreach(var nested in sources)
            if(nested.Query is {NestedFrom:true} query)
                foreach(var source in sources)
                    if(!ReferenceEquals(source,nested) && NestedQualifier(query,source.Alias))
                        (duplicates??=new(SchemaNames.Comparer)).Add(source.Alias);
        int depth=0;
        for(var outer=parent;outer is not null;outer=outer.Parent)
        {
            depth++;
            if(parent?.SemanticState?.Aliases is null)continue;
            foreach(var source in sources)
                if(outer.Columns.Any(c=>SchemaNames.Equal(source.Alias,c.Alias??c.Table)))
                    (duplicates??=new(SchemaNames.Comparer)).Add(source.Alias);
        }
        if(duplicates is null)return sources;
        return sources.Select((source,i)=>duplicates.Contains(source.Alias)?source with {DisplayAlias=source.DisplayAlias??source.Alias,Alias="(join-scope-"+depth+"-source-"+i+")"}:source).ToArray();

        static bool NestedQualifier(SelectPlan query,string alias)
        {
            foreach(var source in query.Sources)
                if(SchemaNames.Equal(source.DisplayAlias??source.Alias,alias) ||
                    source.Query is {NestedFrom:true} nested && NestedQualifier(nested,alias))return true;
            return false;
        }
    }
    private static SelectPlan ExpandSelect(Database db,SelectPlan plan,SqlNameScope scope,SqlNameScope? parent)
    {
        var columns=new List<SqlExpression>();var names=new List<string>();
        int columnLimit=db.Limits[LimitCategory.Column];
        List<int>? schemaOrdinals=null;
        List<int>? aliasOrdinals=null;
        for(int i=0;i<plan.Columns.Length;i++)
        {
            var expression=plan.Columns[i];
            if(expression is NameExpression n && n.Parts[^1]=="*")
            {
                var expanded=scope.Columns.Where(c=>!c.Hidden && (n.Parts.Count==1 ? !c.QualifiedOnly : SchemaNames.Equal(c.Alias??c.Table,n.Parts[^2]))).ToArray();
                if(expanded.Length==0) throw new EngineException(ResultCode.Error,n.Parts.Count==1?"no tables specified":"no such table: "+n.Parts[^2]);
                // select.c checks the expanded projection, including nested
                // views. Reject before building an unbounded result array.
                if(expanded.Length>columnLimit-columns.Count)throw new EngineException(ResultCode.Error,"too many columns in result set");
                // ALTER still owns the original table.* token after expansion
                // replaces it with columns. Retain that source identity for
                // qualifier rewriting, including non-target aliases/views.
                if(db.SchemaNameValidation && n.Parts.Count>1 && expanded.All(c=>ReferenceEquals(c.Definition,expanded[0].Definition)))
                    n.BoundColumn=expanded[0];
                foreach(var column in expanded)
                {
                    SqlExpression value = n.Parts.Count == 1 && TryJoinColumn(scope, column, out var joined)
                        ? joined : n.Parts.Count==1 && column.UnqualifiedBinding is not null?column.UnqualifiedBinding:ExpandedColumnReference(column,plan);
                    columns.Add(Expression(db,value,scope));names.Add(column.OutputName??column.Name);
                }
            }
            else
            {
                if(columns.Count>=columnLimit)throw new EngineException(ResultCode.Error,"too many columns in result set");
                SqlExpression bound = Expression(db,expression,scope); columns.Add(bound);
                if(plan.SchemaColumnNameOrdinals is { } ordinals && Array.IndexOf(ordinals,i)>=0)(schemaOrdinals??=[]).Add(columns.Count-1);
                if(plan.SyntaxMetadata?.CompoundAliasOrdinals is { } explicitAliases && Array.IndexOf(explicitAliases,i)>=0)(aliasOrdinals??=[]).Add(columns.Count-1);
                names.Add(plan.ColumnNameOrdinals is not null && Array.IndexOf(plan.ColumnNameOrdinals, i) >= 0
                    ? DeclaredColumnName(db, scope, bound, plan.Names[i]) : plan.Names[i]);
            }
        }
        // SQLite accepts projection aliases in WHERE/GROUP/HAVING/ORDER; actual source columns win.
        SqlExpression[] boundColumns = columns.ToArray(); string[] boundNames = names.ToArray();
        scope.AllowsOuterAggregate=plan.GroupBy.Length!=0 || scope.HasNonScalarFunctions && boundColumns.Any(Database.IsAggregate) || scope.OwnedAggregates is {Count:>0};
        var aliases = new ProjectionAliases(boundNames, boundColumns);
        SqlExpression Resolve(SqlExpression e)=>Expression(db,e,scope,false,aliases);
        var limitScope=new SqlNameScope(parent){SelectExpanded=true};
        var expandedPlan = plan with
        {
            ContainsFunctions=scope.HasFunctions,Columns=boundColumns,Names=boundNames,
            SyntaxMetadata=plan.SyntaxMetadata is null?null:plan.SyntaxMetadata with
            {SchemaNameOrdinals=schemaOrdinals?.ToArray(),CompoundAliasOrdinals=plan.SyntaxMetadata.CompoundAliasOrdinals is null?null:aliasOrdinals?.ToArray()??[]},
            Sources=plan.Sources.Select(s=>s with {On=s.On is null?null:BindOn(db,s,scope,aliases)}).ToArray(),
            Where=plan.Where is null?null:BindRestricted(db,plan.Where,scope,aliases),Order=plan.Order.Select((o,i)=>BindOrder(db,o,boundColumns,scope,aliases,plan,i+1)).ToArray(),
            GroupBy=plan.GroupBy.Select((e,i)=>BindGroup(db,e,boundColumns,scope,aliases,i+1)).ToArray(),Having=plan.Having is null?null:Resolve(plan.Having),
            Limit=plan.Limit is null?null:Expression(db,plan.Limit,limitScope),Offset=plan.Offset is null?null:Expression(db,plan.Offset,limitScope)
        };
        scope.CorrelationDepth=Math.Max(scope.CorrelationDepth,limitScope.CorrelationDepth);
        return FinishSelect(db,expandedPlan,scope);
    }
    private static SqlExpression ExpandedColumnReference(SqlColumnSymbol column,SelectPlan plan)
    {
        // select.c qualifies generated star columns with their database when
        // expanding a join. Keep USING bindings and derived-input aliases
        // unchanged; only a real catalog source supplies this schema identity.
        string alias=column.Alias??column.Table;
        if(plan.Sources.Length>1)
            foreach(var source in plan.Sources)
                if(source.Resolved is { } resolved && SchemaNames.Equal(alias,source.DisplayAlias??source.Alias) &&
                    ReferenceEquals(column.Definition,source.ResultTable??resolved.Table))
                    return new NameExpression([resolved.Schema.Name,alias,column.Name]);
        return column.Binding??new NameExpression([alias,column.Name]);
    }
    private static SqlExpression BindOn(Database db,SelectSource source,SqlNameScope scope,ProjectionAliases? aliases)
    {
        var onScope=source.OnScope??scope;
        onScope.SelectExpanded=scope.SelectExpanded;
        if(scope.SemanticState?.DeferRaiseValidation==true)(onScope.SemanticState??=new()).DeferRaiseValidation=true;
        var result=source.TableArgumentConditions is {Length:>0} inputs?BindTerms(source.On!):BindRestricted(db,source.On!,onScope,aliases);
        if(onScope.SemanticState?.HasDeferredRaise==true)(scope.SemanticState??=new()).HasDeferredRaise=true;
        scope.HasNonScalarFunctions|=onScope.HasNonScalarFunctions;scope.RequiresRowValidation|=onScope.RequiresRowValidation;
        scope.HasFunctions|=onScope.HasFunctions;scope.BindingSensitive|=onScope.BindingSensitive;
        scope.CorrelationDepth=Math.Max(scope.CorrelationDepth,onScope.CorrelationDepth);return result;

        SqlExpression BindTerms(SqlExpression term)
        {
            // The arguments already passed their own outer-join scope check.
            // Do not apply an explicit ON clause's narrower limit to them.
            if(Array.Exists(source.TableArgumentConditions!,input=>ReferenceEquals(input,term)))
                return BindRestricted(db,term,scope,aliases);
            if(term is BinaryExpression {Operator:"AND"} and)
            {
                var left=BindTerms(and.Left);var right=BindTerms(and.Right);
                return ReferenceEquals(left,and.Left) && ReferenceEquals(right,and.Right)?term:and with {Left=left,Right=right};
            }
            return BindRestricted(db,term,onScope,aliases);
        }
    }
    private static SelectPlan BindSelect(Database db, SelectPlan plan, SqlNameScope scope, SqlNameScope? parent)
    {
        // Resolution/authorization visits every expression. Retain owned arrays
        // and plan nodes when no alias or authorizer substitution rewrites them.
        var columns = (SqlExpression[])Expressions(db, plan.Columns, scope, null, 0);
        scope.AllowsOuterAggregate=plan.GroupBy.Length!=0 || scope.HasNonScalarFunctions && columns.Any(Database.IsAggregate) || scope.OwnedAggregates is {Count:>0};
        ResolveColumnNames(db, scope, columns, plan.Names, plan.ColumnNameOrdinals);
        ProjectionAliases? aliases = null;
        bool clauses = plan.Where is not null || plan.Order.Length != 0 || plan.GroupBy.Length != 0 || plan.Having is not null;
        foreach (var source in plan.Sources) clauses |= source.On is not null;
        if (clauses)
        {
            aliases = new(plan.Names, columns);
        }
        SelectSource[] sources = plan.Sources;
        for (int i = 0; i < sources.Length; i++)
        {
            SelectSource source = sources[i];
            if (source.On is null) continue;
            SqlExpression on = BindOn(db,source,scope,aliases);
            if (!ReferenceEquals(on, source.On))
            { if (ReferenceEquals(sources, plan.Sources)) sources = (SelectSource[])sources.Clone(); sources[i] = source with { On = on }; }
        }
        SqlExpression? where = plan.Where is null ? null : BindRestricted(db, plan.Where, scope,aliases);
        OrderTerm[] order = plan.Order;
        for (int i = 0; i < order.Length; i++)
        {
            OrderTerm term = BindOrder(db, order[i], columns, scope, aliases!, plan, i+1);
            if (!ReferenceEquals(term, order[i]))
            { if (ReferenceEquals(order, plan.Order)) order = (OrderTerm[])order.Clone(); order[i] = term; }
        }
        SqlExpression[] group = plan.GroupBy;
        for (int i = 0; i < group.Length; i++)
        {
            SqlExpression expression = BindGroup(db, group[i], columns, scope, aliases!, i+1);
            if (!ReferenceEquals(expression, group[i]))
            { if (ReferenceEquals(group, plan.GroupBy)) group = (SqlExpression[])group.Clone(); group[i] = expression; }
        }
        SqlExpression? having = plan.Having is null ? null : Expression(db, plan.Having, scope, aliases: aliases);
        SqlExpression? limit = plan.Limit, offset = plan.Offset;
        if (limit is not null || offset is not null)
        {
            var limitScope = new SqlNameScope(parent){SelectExpanded=true};
            if (limit is not null) limit = Expression(db, limit, limitScope);
            if (offset is not null) offset = Expression(db, offset, limitScope);
            scope.CorrelationDepth=Math.Max(scope.CorrelationDepth,limitScope.CorrelationDepth);
        }
        return ReferenceEquals(columns, plan.Columns) && ReferenceEquals(sources, plan.Sources) && ReferenceEquals(where, plan.Where) &&
            ReferenceEquals(order, plan.Order) && ReferenceEquals(group, plan.GroupBy) && ReferenceEquals(having, plan.Having) &&
            ReferenceEquals(limit, plan.Limit) && ReferenceEquals(offset, plan.Offset) ? plan : plan with
            { Columns = columns, Sources = sources, Where = where, Order = order, GroupBy = group, Having = having, Limit = limit, Offset = offset };
    }
    private static SqlNameScope TableScope(Database db,ResolvedTable table,string alias,SqlNameScope? parent=null)
    {var scope=new SqlNameScope(parent);AddTable(db,scope,table,alias);return scope;}
    private static void ResolveColumnNames(Database db, SqlNameScope scope, SqlExpression[] columns, string[] names, int[]? ordinals)
    {
        if (ordinals is not null)
            foreach (int ordinal in ordinals) names[ordinal] = DeclaredColumnName(db, scope, columns[ordinal], names[ordinal]);
    }
    private static string DeclaredColumnName(Database db, SqlNameScope scope, SqlExpression expression, string fallback)
    {
        // select.c's default short-column names use the resolved declaration;
        // explicit aliases and non-column expression spans keep their spelling.
        if (expression is not NameExpression name) return fallback;
        // resolve.c has already attached the column declaration to this
        // expression. Naming the result must not resolve that name again.
        // Rewritten/unbound expressions retain the lexical fallback.
        SqlColumnSymbol? column = name.BoundColumn;
        if (column is null)
        {
            if (!scope.TryResolve(name, out var resolved)) return fallback;
            column = resolved.Column;
        }
        if (column.Ordinal >= 0) return column.OutputName??column.Name;
        TableDefinition table = db.ResolveTable(new(column.Schema, column.Table)).Table;
        // expr.c/sqlite3RowidAlias chooses an unshadowed name for the
        // implicit rowid exported by a parenthesized FROM item.
        if(column.UnqualifiedBinding is not null)
            return table.FindColumn("_rowid_")<0?"_ROWID_":table.FindColumn("rowid")<0?"ROWID":"OID";
        return table.RowidAlias >= 0 ? table.Columns[table.RowidAlias].Name : "rowid";
    }
    private static void AddTable(Database db,SqlNameScope scope,ResolvedTable table,string alias)
    {
        // ALTER only resolves names. Do not demand application collations or
        // publish placeholder collations into reusable execution symbols.
        if(db.SchemaNameValidation){AddTableSymbols(scope,table,alias,namesOnly:true);return;}
        // Table/column metadata belongs to the loaded schema, as in resolve.c.
        // Share immutable symbols for the ordinary table-name alias; query-local
        // scopes still own their lists and distinct aliases keep distinct symbols.
        if (alias == table.Table.Name)
        {
            if (table.Symbols is null)
            {
                var symbols = new SqlNameScope();
                AddTableSymbols(symbols, table, alias);
                table.Symbols = symbols.Columns.ToArray();
            }
            scope.AddRange(table.Symbols); return;
        }
        // One recent alias, at most 64 declared columns and 64 UTF-16 units.
        // Immutable symbols contain only schema facts, never parameters or
        // callback state. Catalog/module invalidation replaces ResolvedTable.
        if(table.Table.Columns.Count<=64 && alias.Length<=64)
        {
            if(table.AliasSymbols is not {Length:>0} symbols || symbols[0].Alias!=alias)
            {
                var temporary=new SqlNameScope();AddTableSymbols(temporary,table,alias);
                table.AliasSymbols=symbols=temporary.Columns.ToArray();
            }
            scope.AddRange(symbols);return;
        }
        AddTableSymbols(scope, table, alias);
    }
    private static void AddTableSymbols(SqlNameScope scope,ResolvedTable table,string alias,bool namesOnly=false)
    {
        for(int i=0;i<table.Table.Columns.Count;i++)
        {var column=table.Table.Columns[i];scope.Add(new(table.Schema.Name,table.Table.Name,alias,column.Name,i,column.Affinity,namesOnly?BuiltinCollation.Binary:column.ResolvedCollation,column.VirtualHidden){Definition=table.Table,NoExpressionAffinity=column.NoExpressionAffinity});}
        if(!table.Table.WithoutRowid)
            foreach(string name in new[]{"rowid","_rowid_","oid"})
                if(table.Table.FindColumn(name)<0) scope.Add(new(table.Schema.Name,table.Table.Name,alias,name,-1,Affinity.Integer,BuiltinCollation.Binary,true){Definition=table.Table});
    }
    private static void ViewMutation(Database db,ResolvedTable table,TriggerEvent kind)
    {
        // writable_schema can retain ambiguous implicit roots for inspection.
        // btree.c rejects writes through such overlapping cursors. Check the
        // catalog proof once during preparation, before any row can change.
        if (table.Table.HasConflictingIndexRoots)
            throw new EngineException(ResultCode.Corrupt, "database disk image is malformed");
        db.CheckShadowWrite(table);
        db.CheckVirtualAccess(table);
        if(table.Virtual is {Table.ReadOnly:true}) throw new EngineException(ResultCode.Error,"table "+table.Table.Name+" may not be modified");
        if(table.View is null) return;
        var schemas=db.Schemas.Values.Where(s=>s.Name==table.Schema.Name || s.Name=="temp");
        bool writable=schemas.Any(schema=>schema.Catalog.Triggers.Values.Any(trigger=>trigger.Timing==TriggerTiming.InsteadOf && trigger.Event==kind &&
            SchemaNames.Equal(trigger.TableName,table.Table.Name) && SchemaNames.Equal(trigger.TableSchema??schema.Name,table.Schema.Name)));
        if(!writable) throw new EngineException(ResultCode.Error,"cannot modify "+table.Table.Name+" because it is a view");
    }
    private static int RequireInsertColumn(TableDefinition table,string name)=>table.FindColumn(name)>=0?table.RequireColumn(name):!table.WithoutRowid && (SchemaNames.Equal(name,"rowid") || SchemaNames.Equal(name,"_rowid_") || SchemaNames.Equal(name,"oid"))?-1:table.RequireColumn(name);
    private static int RequireUpdateColumn(TableDefinition table,string name)
    {
        int column=table.FindColumn(name);
        if(column>=0)return column;
        if(Database.IsRowid(table,name))return -1;
        throw new EngineException(ResultCode.Error,"no such column: "+name);
    }
    private static void AuthorizeDefaults(Database db,ResolvedTable table,SqlNameScope scope,string[]? inserted,
        ConflictAction? conflict=null,IReadOnlyDictionary<string,SqlExpression>? updated=null)
    {
        bool generatedColumns=false;
        foreach(var column in table.Table.Columns)
        {
            if(column.GeneratedSql is string generated) {generatedColumns=true;var e=ParseExpression(generated);Restrict(db,e,"generated columns",true,table.Schema.Name=="temp");_=Expression(db,e,scope);}
            if(column.DefaultExpressionSql is string sql &&
                (inserted is not null && !inserted.Contains(column.Name,SchemaNames.Comparer) ||
                 column.NotNull && (conflict??column.NotNullConflict)==ConflictAction.Replace &&
                 (updated is null || updated.ContainsKey(column.Name))))
            {
                bool previous=db.AuthorizingDefault;db.AuthorizingDefault=true;
                try{_=Expression(db,DefaultForUse(db,ParseExpression(sql),table.Schema.Name=="temp"),new SqlNameScope());}
                finally{db.AuthorizingDefault=previous;}
            }
        }
        if(generatedColumns && !db.SchemaNameValidation)_=RowConstraints.GeneratedOrder(table.Table);
    }
    private static void AuthorizeDefaultFunctions(Database db,SqlExpression expression)
    {
        // build.c/sqlite3FuncAuth walks DEFAULT syntax without resolving the
        // function registry. Even an unknown application function may be stored.
        if(expression is CallExpression call && db.InvokeAuthorizer(new("FUNCTION",null,call.Name,""))!=AuthorizationResult.Allow)
            throw new EngineException(ResultCode.Error,"not authorized to use function: "+call.Name);
        foreach(var child in Children(expression))AuthorizeDefaultFunctions(db,child);
    }
    private static SqlExpression ParseExpression(string sql)
    {var parsed=SqlParser.ParseForExecution("SELECT "+sql);int index=1;return ExpressionParser.Parse(parsed.Tokens,ref index);}
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static SqlExpression Expression(Database db,SqlExpression expression,SqlNameScope scope,bool star=false,ProjectionAliases? aliases=null,int depth=0)
    {
        PreparationDiagnostics.Count("semantic-expression-visits");
        int limit = db.Limits[LimitCategory.ExpressionDepth];
        if (limit > 0 && depth >= limit) ThrowExpressionDepth(limit);
        // These immutable leaves need the depth check but no binding frame.
        if (expression is LiteralExpression or ParameterExpression) return expression;
        // Avoid the large general binding frame for long binary chains.
        // SQLite allows 1000 expression levels, including on small worker
        // stacks; preserve that limit without changing folding or callbacks.
        if (expression is BinaryExpression binary) return BindBinaryExpression(db,binary,scope,star,aliases,depth);
        if (expression is CollateExpression collate) return BindCollateExpression(db,collate,scope,aliases,depth);
        if (expression is UnaryExpression unary) return BindUnaryExpression(db,unary,scope,aliases,depth);
        if (expression is LikeExpression like) return BindLikeExpression(db,like,scope,aliases,depth);
        return BindExpression(db, expression, scope, star, aliases, depth);
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ThrowExpressionDepth(int limit) =>
        throw new EngineException(ResultCode.Error, $"Expression tree is too large (maximum depth {limit})");

    private static SqlExpression BindCollateExpression(Database db, CollateExpression collate,
        SqlNameScope scope, ProjectionAliases? aliases, int depth)
    {
        // Repeated postfix COLLATE terms also reach SQLite's 1000-level
        // expression limit. Keep them out of the large general binding frame
        // so the limit remains enforceable on a 1 MiB Windows thread stack.
        var collation = db.SchemaNameValidation ? BuiltinCollation.Binary : db.ResolveCollation(collate.Collation);
        var operand = Expression(db, collate.Operand, scope, false, aliases, depth + 1);
        return ReferenceEquals(operand, collate.Operand) && (int)collation < 3 && collate.BoundCollation is null
            ? collate : collate with { Operand = operand, BoundCollation = collation };
    }

    internal static SelectPlan RuntimeQuery(Database db, SelectPlan plan, SqlRow? row)
    {
        SqlNameScope? Scope(SqlRow? current)
        {
            if(current is null)return null;
            var scope = new SqlNameScope(Scope(current.Outer));
            foreach(var part in current.Parts)
            {
                foreach(var column in part.Table.Columns)
                    scope.Add(new("main",part.Table.Name,part.Alias,column.Name,scope.Columns.Count,column.Affinity,column.ResolvedCollation,column.Hidden){NoExpressionAffinity=column.NoExpressionAffinity});
                if(!part.Table.WithoutRowid)
                    foreach(string name in new[]{"rowid","_rowid_","oid"})
                        if(part.Table.FindColumn(name)<0)scope.Add(new("main",part.Table.Name,part.Alias,name,-1,Affinity.Integer));
            }
            return scope;
        }
        return db.OptimizeQuery(Select(db,plan,Scope(row)));
    }
    private static SqlExpression BindBinaryExpression(Database db, BinaryExpression binary, SqlNameScope scope,
        bool star, ProjectionAliases? aliases, int depth)
    {
        if(db.Authorizer is not null && binary is JoinEqualityExpression && !db.AuthorizingImplicitJoin)
        {
            // select.c constructs already-resolved USING terms. The
            // public source-column reads are authorized separately;
            // generated equalities must not add duplicate callbacks.
            db.AuthorizingImplicitJoin=true;
            try{return Expression(db,binary,scope,star,aliases,depth);}
            finally{db.AuthorizingImplicitJoin=false;}
        }
        // parse.y lowers JSON arrows to overridable two-argument
        // functions. Resolve a registration before constant folding.
        if(binary.Operator is "->" or "->>" && db.FindFunction(binary.Operator,2) is not null)
            return Expression(db,new CallExpression(binary.Operator,[binary.Left,binary.Right]),scope,false,aliases,depth+1);
        if(binary.Operator is "IS" or "IS NOT" && (binary.Left is LiteralExpression {Value.Type:StorageClass.Null} ||
            binary.Right is LiteralExpression {Value.Type:StorageClass.Null}))(scope.SemanticState??=new()).HasNullTest=true;
        if(!db.SchemaNameValidation && binary.Operator=="AND" && (binary.Left is LiteralExpression l && ExpressionRuntime.Truth(l.Value)==false || binary.Right is LiteralExpression r && ExpressionRuntime.Truth(r.Value)==false) && !ContainsSyntaxFunction(binary))
            return new LiteralExpression(SqlValue.FromInteger(0));
        var left=Expression(db,binary.Left,scope,false,aliases,depth+1);
        var right=Expression(db,binary.Right,scope,false,aliases,depth+1);
        return FoldBinaryExpression(db,binary,left,right,scope);
    }

    private static SqlExpression FoldBinaryExpression(Database db, BinaryExpression binary,
        SqlExpression left, SqlExpression right, SqlNameScope scope)
    {
        var result=ReferenceEquals(left,binary.Left)&&ReferenceEquals(right,binary.Right)?binary:binary with {Left=left,Right=right};
        if(left is LiteralExpression && right is LiteralExpression)
        {
            try
            {
                var folded=new LiteralExpression(ExpressionRuntime.Evaluate(db,result,null,[]));
                scope.SemanticState?.CompoundFoldOrigins?.Add(folded,result);
                return folded;
            }
            catch(EngineException){}
        }
        return result;
    }

    private static SqlExpression BindUnaryExpression(Database db, UnaryExpression unary,
        SqlNameScope scope, ProjectionAliases? aliases, int depth)
    {
        SqlExpression Recur(SqlExpression child) => Expression(db,child,scope,false,aliases,depth+1);
        if(unary.Operator is "ISNULL" or "NOTNULL")(scope.SemanticState??=new()).HasNullTest=true;
        var operand=Recur(unary.Operand);
        return ReferenceEquals(operand,unary.Operand)?unary:unary with {Operand=operand};
    }

    private static SqlExpression BindLikeExpression(Database db, LikeExpression like,
        SqlNameScope scope, ProjectionAliases? aliases, int depth)
    {
        SqlExpression Recur(SqlExpression child) => Expression(db,child,scope,false,aliases,depth+1);
        var operand=Recur(like.Operand);var pattern=Recur(like.Pattern);var escape=like.Escape is null?null:Recur(like.Escape);
        var overload=db.FindVirtualFunction(like.Operator,escape is null?2:3,operand,scope);
        if(overload is not null)
        {scope.BindingSensitive|=pattern is ParameterExpression;return like with {Operand=operand,Pattern=pattern,Escape=escape,VirtualFunction=overload};}
        if(db.FindFunction(like.Operator,escape is null?2:3) is not null)
        {
            var call=Recur(new CallExpression(like.Operator,escape is null?[like.Pattern,like.Operand]:[like.Pattern,like.Operand,like.Escape!]));
            return like.Negated?new UnaryExpression("NOT",call):call;
        }
        if(like.Operator=="REGEXP" && !db.SchemaNameValidation)throw new EngineException(ResultCode.Error,"no such function: REGEXP");
        scope.BindingSensitive|=pattern is ParameterExpression;
        return ReferenceEquals(operand,like.Operand)&&ReferenceEquals(pattern,like.Pattern)&&ReferenceEquals(escape,like.Escape)
            ?like:like with {Operand=operand,Pattern=pattern,Escape=escape};
    }

    private static SqlExpression BindExpression(Database db, SqlExpression expression, SqlNameScope scope,
        bool star, ProjectionAliases? aliases, int depth)
    {
        SqlExpression Recur(SqlExpression e)=>Expression(db,e,scope,false,aliases,depth+1);
        switch(expression)
        {
            case NameExpression name:
                name.BoundColumn=null;
                if(star && name.Parts[^1]=="*") return expression;
                if(db.TriggerDepth>0 && name.Parts.Count==2 && (SchemaNames.Equal(name.Parts[0],"old") || SchemaNames.Equal(name.Parts[0],"new")))
                {
                    // resolve.c validates the pseudo-table's event and column
                    // during trigger compilation, including zero-row DML.
                    if(db.TriggerBinding is { } trigger &&
                        (SchemaNames.Equal(name.Parts[0],"old") && trigger.Event==TriggerEvent.Insert ||
                         SchemaNames.Equal(name.Parts[0],"new") && trigger.Event==TriggerEvent.Delete ||
                         trigger.Table.FindColumn(name.Parts[1])<0 && !Database.IsRowid(trigger.Table,name.Parts[1])))
                        throw new SqlParseException("no such column: "+string.Join('.',name.Parts),-1);
                    // resolve.c binds TK_TRIGGER in the current name context.
                    // OLD/NEW are constant for one trigger invocation, unlike
                    // a reference to an enclosing SELECT's current row.
                    if(db.TriggerBinding is { } binding)
                    {
                        // resolve.c's TK_TRIGGER retains its source column type.
                        // A derived SELECT must carry that metadata even though
                        // OLD/NEW values are supplied by the trigger frame.
                        int ordinal=binding.Table.FindColumn(name.Parts[1]);
                        if(db.Authorizer is not null)
                        {
                            string readName=ordinal<0?binding.Table.RowidAlias>=0?binding.Table.Columns[binding.Table.RowidAlias].Name:"ROWID":binding.Table.Columns[ordinal].Name;
                            if(Authorize(db,"READ",binding.Table.Name,readName,db.TriggerAuthorizationSchema??db.TriggerSchema??"main")==AuthorizationResult.Ignore)
                                return new LiteralExpression(SqlValue.Null);
                        }
                        var triggerColumn=ordinal<0?null:binding.Table.Columns[ordinal];
                        name.BoundColumn=new("",binding.Table.Name,name.Parts[0],name.Parts[1],ordinal,
                            triggerColumn?.Affinity??Affinity.Integer,triggerColumn is null || db.SchemaNameValidation?BuiltinCollation.Binary:db.ResolveCollation(triggerColumn.Collation))
                            {Definition=binding.Table};
                    }
                    return expression;
                }
                if (!scope.TryResolve(name, out var resolved))
                {
                    if (name.Parts.Count == 1)
                    {
                        if(aliases is not null && aliases.TryGetValue(name.Parts[0],out var alias))
                        {
                            if(scope.AliasWindowRestricted && ContainsWindowAlias(alias))
                                throw new EngineException(ResultCode.Error,"misuse of aliased window function "+name.Parts[0]);
                            if(scope.AliasAggregateRestricted && Database.IsAggregate(alias))
                                throw new EngineException(ResultCode.Error,"misuse of aliased aggregate "+name.Parts[0]);
                            if(scope.SemanticState?.JoinLimit is not null)
                            {
                                void CheckAlias(SqlExpression value)
                                {
                                    if(value is NameExpression n && scope.TryResolve(n,out var r))CheckJoinName(scope,r);
                                    foreach(var child in Children(value))CheckAlias(child);
                                }
                                CheckAlias(alias);
                            }
                            return alias;
                        }
                        for(var parentScope=scope.Parent;parentScope is not null;parentScope=parentScope.Parent)
                        {
                            if(parentScope.SemanticState?.Aliases?.TryGetValue(name.Parts[0],out var outerAlias)!=true)continue;
                            if(ContainsWindowAlias(outerAlias))
                                throw new EngineException(ResultCode.Error,"misuse of aliased window function "+name.Parts[0]);
                            int distance=0;for(var ancestor=scope;ancestor!=parentScope;ancestor=ancestor.Parent!)distance++;
                            int aliasDepth=distance;
                            for(var ancestor=scope;ancestor!=parentScope;ancestor=ancestor.Parent!)
                                ancestor.CorrelationDepth=Math.Max(ancestor.CorrelationDepth,distance--);
                            var expandedAlias=Database.MapExpression(outerAlias,n=>
                            {
                                if(!parentScope.TryResolve(n,out var binding))return n;
                                CheckJoinName(parentScope,binding);
                                var c=binding.Column;
                                return c.Binding??new NameExpression([c.Alias??c.Table,c.Name]) {BoundColumn=c};
                            });
                            RebaseAggregateAlias(expandedAlias,parentScope,aliasDepth);
                            return expandedAlias;
                        }
                        if(!name.IsQuoted && (SchemaNames.Equal(name.Parts[0],"true") || SchemaNames.Equal(name.Parts[0],"false"))) return expression;
                    }
                    throw new SqlParseException(name.MissingColumnMessage,-1);
                }
                CheckJoinName(scope,resolved);
                if(db.SchemaNameValidation)name.BoundColumn=resolved.Column;
                if(resolved.CorrelationDepth>0)
                {
                    var correlated=scope;
                    for(int remaining=resolved.CorrelationDepth;remaining>0;remaining--)
                    {correlated.CorrelationDepth=Math.Max(correlated.CorrelationDepth,remaining);correlated=correlated.Parent!;}
                }
                var column=resolved.Column;
                if(column.Binding is CallExpression {JoinCoalesce:true} mergedColumn)
                    return Expression(db,mergedColumn,scope,depth:depth+1);
                if (name.Parts.Count == 1)
                {
                    SqlNameScope? joinedScope = scope;
                    for (int i = 0; i < resolved.CorrelationDepth; i++) joinedScope = joinedScope!.Parent;
                    if (TryJoinColumn(joinedScope!, name.Parts[0], out var joined)) return Expression(db, joined, scope, depth: depth + 1);
                }
                if(db.Authorizer is not null && !db.AuthorizingImplicitJoin)
                {
                    var owner=scope;
                    for(int i=0;i<resolved.CorrelationDepth;i++)owner=owner.Parent!;
                    ((owner.SemanticState??=new()).AuthorizationReads??=new()).Add((column.Schema,column.Alias??column.Table));
                    string readName=column.Ordinal<0 && column.Definition is { } table?
                        table.RowidAlias>=0?table.Columns[table.RowidAlias].Name:"ROWID":column.Name;
                    if(Authorize(db,"READ",column.Table,readName,column.Schema)==AuthorizationResult.Ignore)return new LiteralExpression(SqlValue.Null);
                }
                // SF_NestedFrom exposes both the original qualified column
                // and the merged USING value. A synthetic reference to the
                // latter must not be rebound to the nullable original column.
                bool mergedReference=column.UnqualifiedBinding is NameExpression mergedName && name.Parts.Count>=2 &&
                    name.Parts.Count==mergedName.Parts.Count && name.Parts.Zip(mergedName.Parts).All(p=>SchemaNames.Equal(p.First,p.Second));
                bool nestedAlias=name.Parts.Count>=2 && column.AlternativeQualifier is { } qualifier && SchemaNames.Equal(name.Parts[^2],qualifier);
                var boundName=(name.Parts.Count==1 || mergedReference || nestedAlias) && column.UnqualifiedBinding is not null?column.UnqualifiedBinding:column.Binding??expression;
                if(resolved.CorrelationDepth==0 && ReferenceEquals(boundName,expression))name.BoundColumn=column;
                return resolved.CorrelationDepth>0 && boundName is NameExpression correlatedName?correlatedName with {BoundColumn=column}:boundName;
            case CastExpression cast:
            {
                var operand=Recur(cast.Operand);
                return ReferenceEquals(operand,cast.Operand)?cast:cast with {Operand=operand};
            }
            case BetweenExpression between:
            {
                var operand=Recur(between.Operand);var lower=Recur(between.Lower);var upper=Recur(between.Upper);
                return ReferenceEquals(operand,between.Operand)&&ReferenceEquals(lower,between.Lower)&&ReferenceEquals(upper,between.Upper)
                    ?between:between with {Operand=operand,Lower=lower,Upper=upper};
            }
            case InExpression included:
            {
                if(included.Values.Count==0 && included.Query is null && !ContainsSyntaxFunction(included.Operand))
                {
                    if(db.SchemaNameValidation)ValidateDiscardedSchemaNames(db,included.Operand,scope);
                    return new LiteralExpression(SqlValue.FromInteger(included.Negated?1:0));
                }
                var operand=Recur(included.Operand);
                var values=Expressions(db,included.Values,scope,aliases,depth+1);
                var query=included.Query is null?null:(SubqueryExpression)Recur(included.Query);
                return ReferenceEquals(operand,included.Operand)&&ReferenceEquals(values,included.Values)&&ReferenceEquals(query,included.Query)
                    ?included:included with {Operand=operand,Values=values,Query=query};
            }
            case CaseExpression choice:
            {
                var operand=choice.Operand is null?null:Recur(choice.Operand);
                CaseArm[]? arms=null;
                for(int i=0;i<choice.Arms.Count;i++)
                {
                    var arm=choice.Arms[i];var when=Recur(arm.When);var then=Recur(arm.Then);
                    if(!ReferenceEquals(when,arm.When)||!ReferenceEquals(then,arm.Then))
                    { arms??=choice.Arms.ToArray();arms[i]=new(when,then); }
                }
                var otherwise=choice.Else is null?null:Recur(choice.Else);
                return ReferenceEquals(operand,choice.Operand)&&arms is null&&ReferenceEquals(otherwise,choice.Else)
                    ?choice:choice with {Operand=operand,Arms=arms??choice.Arms,Else=otherwise};
            }
            case RowExpression tuple:
            {
                scope.RequiresRowValidation=true;
                var values=Expressions(db,tuple.Values,scope,aliases,depth+1);
                return ReferenceEquals(values,tuple.Values)?tuple:tuple with {Values=values};
            }
            case ExistsExpression exists:
            {
                var query=(SubqueryExpression)Recur(exists.Query);
                if(!db.SchemaNameValidation && query.PreparedQuery is {Order.Length:>0} plan)
                {
                    // select.c's SRT_Exists discards output ordering before
                    // choosing loops. Bind it first so invalid names still fail.
                    query.PreparedQuery=plan with {Order=[],AccessPaths=null,BindingState=null};
                }
                return ReferenceEquals(query,exists.Query)?exists:exists with {Query=query};
            }
            case SubqueryExpression subquery:
            {
                scope.RequiresRowValidation=true;
                scope.HasSubqueries=true;
                var tokens=new CommandTokens(subquery.Tokens);var plan=SqlCompiler.Select(ref tokens);if(!tokens.End) throw new EngineException(ResultCode.Error,"unsupported subquery form");
                // resolve.c makes the enclosing result list visible while
                // binding a subquery in ORDER/WHERE/HAVING. Store this only
                // for subqueries; common point-read preparation allocates none.
                var priorAliases=scope.SemanticState?.Aliases;
                if(aliases is not null)(scope.SemanticState??=new()).Aliases=aliases;
                SelectPlan prepared;
                try {prepared=db.OptimizeQuery(Select(db,plan,scope));}
                finally {if(aliases is not null)scope.SemanticState!.Aliases=priorAliases;}
                var resultScope=new SqlNameScope(scope);foreach(var source in prepared.Sources)AddSource(db,resultScope,source);
                subquery.ResultMetadata=prepared.Columns.Select(resultScope.Describe).ToArray();
                subquery.ResolutionWidth=scope.SelectExpanded?prepared.Columns.Length:plan.Columns.Length;
                subquery.PreparedQuery=prepared;return subquery;
            }
            case CallExpression call:
            {
                scope.HasFunctions=true;
                if(db.SchemaNameValidation)return BindSchemaFunction(db,call,scope,aliases,depth);
                int arity=call.Arguments.Count==1 && call.Arguments[0] is NameExpression {Parts:var parts} && parts.Count==1 && parts[0]=="*"?0:call.Arguments.Count;
                if(arity>db.Limits[LimitCategory.FunctionArguments]) throw new EngineException(ResultCode.Error,"too many arguments on function "+call.Name);
                if(SchemaNames.Equal(call.Name,"load_extension")) throw new EngineException(ResultCode.Error,"native extension loading is not supported");
                if(db.Authorizer is not null && !call.JoinCoalesce && !db.AuthorizingImplicitJoin)
                {
                    var authorization=db.InvokeAuthorizer(new("FUNCTION",null,call.Name,""));
                    if(authorization==AuthorizationResult.Deny || authorization==AuthorizationResult.Ignore && db.AuthorizingDefault)
                        throw new EngineException(ResultCode.Error,"not authorized to use function: "+call.Name);
                    // resolve.c prunes the complete call for SQLITE_IGNORE:
                    // its arguments must not execute or receive READ checks.
                    if(authorization==AuthorizationResult.Ignore)return new LiteralExpression(SqlValue.Null);
                }
                var function=db.FindFunction(call.Name,arity);
                if(function is not null)db.ValidateFunction(function);
                if(function is null && SchemaNames.Equal(call.Name,"likelihood") && arity==2 &&
                    (call.Arguments[1] is not LiteralExpression {Value.Type:StorageClass.Real} probability || probability.Value.Real is <0 or >1))
                    throw new EngineException(ResultCode.Error,"second argument to likelihood() must be a constant between 0.0 and 1.0");
                var definition=function is not null?new SqlFunctionCatalog.Function(function.Arity,function.Scalar is not null,function.Deterministic):SqlFunctionCatalog.Resolve(call.Name,arity);
                // resolve.c rejects a syntactically nested aggregate before
                // assigning its owner, even when its columns are correlated.
                // An outer alias is handled separately by RebaseAggregateAlias.
                if(scope.AliasAggregateRestricted && definition is {Scalar:false} && !call.IsWindow && call.Window.Count==0)
                    throw new EngineException(ResultCode.Error,"misuse of aggregate function "+call.Name+"()");
                // resolve.c clears NC_AllowWin while resolving aggregate and
                // window arguments. Check aliases before substituting their
                // expression, while the alias name is still available.
                bool previousWindowRestriction=scope.AliasWindowRestricted;
                scope.AliasWindowRestricted|=definition is {Scalar:false} || call.Window.Count!=0;
                bool previousAggregatePermission=scope.AllowsOuterAggregate;
                bool previousAggregateRestriction=scope.AliasAggregateRestricted;
                if(definition is {Scalar:false} && !call.IsWindow && call.Window.Count==0)
                {scope.AllowsOuterAggregate=false;scope.AliasAggregateRestricted=true;}
                IReadOnlyList<SqlExpression> arguments;
                try{arguments=Expressions(db,call.Arguments,scope,aliases,depth+1,allowStar:true);}
                finally{scope.AliasWindowRestricted=previousWindowRestriction;scope.AllowsOuterAggregate=previousAggregatePermission;scope.AliasAggregateRestricted=previousAggregateRestriction;}
                // The parser preserves COUNT(*)'s star for the built-in fast
                // path. A registered zero-argument replacement receives zero
                // arguments, just as sqlite3_create_function/countStep does.
                if(function is not null && arity==0 && arguments.Count!=0)arguments=[];
                scope.HasNonScalarFunctions|=definition is {Scalar:false} || call.IsWindow || call.Window.Count!=0;
                var overload=definition is {Scalar:false}?null:db.FindVirtualFunction(call.Name,arity,arguments.FirstOrDefault(),scope);
                if(overload is not null && scope.AliasAggregateRestricted)
                    throw new EngineException(ResultCode.Error,"unable to use function "+call.Name+" in the requested context");
                if(definition is null && overload is null)
                {
                    if(db.TestColumnAffinity && SchemaNames.Equal(call.Name,"affinity") && arguments is [NameExpression] &&
                        !call.IsWindow && call.Window.Count==0 && call.Filter is null && call.OrderBy.Count==0 && !call.Distinct)
                    {
                        // expr.c/INLINEFUNC_affinity reads compile-time
                        // metadata. This reviewed fixture is column-only;
                        // other internal functions/expressions stay unmapped.
                        var affinity=scope.Describe(arguments[0]).Affinity;
                        return new LiteralExpression(SqlValue.FromText(affinity?.ToString().ToLowerInvariant()??"none"));
                    }
                    throw new EngineException(ResultCode.Error,db.HasFunction(call.Name)?"wrong number of arguments to function "+call.Name+"()":"no such function: "+call.Name);
                }
                var filter=call.Filter is null?null:Recur(call.Filter);
                var bound = ReferenceEquals(arguments,call.Arguments)&&ReferenceEquals(filter,call.Filter)?call:call with {Arguments=arguments,Filter=filter};
                if(function is not null)bound=bound with {Function=function};
                bound.ResolvedFunctionInfo=definition;
                if(overload is not null)bound=bound with {VirtualFunction=overload};
                else if(!bound.IsWindow && bound.Window.Count==0 &&
                    (definition is {Scalar:true,Deterministic:true} || function is null &&
                        bound.Name.ToLowerInvariant() is "current_date" or "current_time" or "current_timestamp") &&
                    arguments.All(ConstantExpression))bound=bound with {ConstantFunction=true};
                return BindAggregateOwner(db,BindFunctionClauses(db,bound,scope,depth,definition),scope,definition);
            }
            case RaiseExpression raise:
            {
                // Name resolution visits the message before expr.c emits
                // TK_RAISE and checks the trigger-program context.
                var message=raise.Message is null?null:Recur(raise.Message);
                if(db.TriggerDepth==0)
                {
                    // SQLite resolves compound ORDER BY before generating the
                    // RAISE opcode. Retain that error ordering without delaying
                    // validation for ordinary scalar/DML expressions.
                    if(scope.SemanticState?.DeferRaiseValidation==true)scope.SemanticState.HasDeferredRaise=true;
                    else throw new EngineException(ResultCode.Error,"RAISE() may only be used within a trigger-program");
                }
                return ReferenceEquals(message,raise.Message)?raise:raise with {Message=message};
            }
            case RowValueElementExpression:
                scope.RequiresRowValidation=true;return expression;
            default:return expression;
        }
    }
    internal static bool ConstantExpression(SqlExpression e)=>e switch
    {
        LiteralExpression or ParameterExpression=>true,
        CallExpression c=>c.ConstantFunction,
        UnaryExpression u=>ConstantExpression(u.Operand),
        BinaryExpression b=>ConstantExpression(b.Left)&&ConstantExpression(b.Right),
        CastExpression c=>ConstantExpression(c.Operand),CollateExpression c=>ConstantExpression(c.Operand),
        _=>false
    };
    private static bool ContainsWindowAlias(SqlExpression expression)=>
        expression is CallExpression {IsWindow:true} || Children(expression).Any(ContainsWindowAlias);
    // Name resolution and authorization still visit every child. Reuse immutable
    // syntax when no Ignore/alias substitution changed it, instead of cloning
    // the complete expression tree during every prepare.
    private static IReadOnlyList<SqlExpression> Expressions(Database db,IReadOnlyList<SqlExpression> expressions,
        SqlNameScope scope,ProjectionAliases? aliases,int depth,bool allowStar=false)
    {
        SqlExpression[]? rewritten=null;
        for(int i=0;i<expressions.Count;i++)
        {
            SqlExpression original=expressions[i];
            SqlExpression value=allowStar&&original is NameExpression {Parts:var parts}&&parts.Count==1&&parts[0]=="*"
                ?original:Expression(db,original,scope,false,aliases,depth);
            if(!ReferenceEquals(value,original)) { rewritten??=expressions.ToArray();rewritten[i]=value; }
        }
        return rewritten??expressions;
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static AuthorizationResult Authorize(Database db,string action,string? name,string? column,string schema)
    {
        // resolve.c tests xAuth before constructing a READ authorization call.
        if (db.Authorizer is null) return AuthorizationResult.Allow;
        var result=db.InvokeAuthorizer(new(action,name,column,schema));
        if(result==AuthorizationResult.Deny) throw AuthorizationError(db,action,name,column,schema);
        return result;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static EngineException AuthorizationError(Database db,string action,string? name,string? column,string schema)
    {
        if(action!="READ")return new(ResultCode.Authorization,"not authorized");
        if(name=="sqlite_schema")name=schema=="temp"?"sqlite_temp_master":"sqlite_master";
        // auth.c/sqlite3AuthReadCol qualifies main only when an auxiliary
        // database is attached; temp and auxiliary reads are always qualified.
        string prefix=schema!="main" || db.Schemas.Keys.Any(s=>s is not ("main" or "temp"))?schema+".":"";
        return new(ResultCode.Authorization,$"access to {prefix}{name}.{column} is prohibited");
    }
}
