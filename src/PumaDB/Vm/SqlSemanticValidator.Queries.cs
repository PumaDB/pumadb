using System.Runtime.CompilerServices;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Schema;
using PumaDB.Sql;
using PumaDB.Values;

namespace PumaDB.Vm;

internal static partial class SqlSemanticValidator
{
    internal sealed class CommonScope(CommonTable[] tables, CommonScope? parent,SqlNameScope? definitionParent=null)
    {
        internal SqlNameScope? DefinitionParent {get;}=definitionParent;
        internal CommonTable? Find(string name,out CommonScope? owner)
        {
            foreach(var table in tables)if(SchemaNames.Equal(table.Name,name)){owner=this;return table;}
            if(parent is not null)return parent.Find(name,out owner);
            owner=null;return null;
        }
    }
    private static string Ordinal(int value)=>value+((value%100) is >=11 and <=13?"th":(value%10) switch{1=>"st",2=>"nd",3=>"rd",_=>"th"});
    private static bool TryOrderOrdinal(SqlExpression expression, out int value)
    {
        // expr.c/sqlite3ExprIsInteger recognizes signed small integer literals,
        // including repeated unary signs, but not an arbitrary constant term.
        int sign = 1;
        while (expression is UnaryExpression { Operator: "+" or "-" } unary)
        {
            if (unary.Operator == "-") sign = -sign;
            expression = unary.Operand;
        }
        if (expression is LiteralExpression { Value.Type: StorageClass.Integer } literal &&
            literal.Value.Integer is >= 0 and <= int.MaxValue)
        { value = (int)literal.Value.Integer * sign; return true; }
        value = 0;
        return false;
    }
    private static OrderTerm BindOrder(Database db, OrderTerm term, SqlExpression[] columns, SqlNameScope scope, ProjectionAliases aliases, SelectPlan plan, int termNumber = 1)
    {
        SqlExpression expression = term.Expression is CollateExpression collate ? collate.Operand : term.Expression;
        int ordinal = -1;
        if (TryOrderOrdinal(expression, out int value))
        {
            if (value < 1 || value > columns.Length) throw new EngineException(ResultCode.Error, $"{Ordinal(termNumber)} ORDER BY term out of range - should be between 1 and {columns.Length}");
            ordinal = value - 1;
        }
        else if (expression is NameExpression { Parts.Count: 1 } name) ordinal = aliases.FindOrdinal(name.Parts[0]);
        if (ordinal >= 0)
        {
            SqlExpression column = columns[ordinal];
            if(db.SchemaNameValidation)BindSchemaOrderName(expression,column);
            if (term.Expression is CollateExpression explicitCollation)
            { column = new CollateExpression(column, explicitCollation.Collation) {BoundCollation=db.SchemaNameValidation?BuiltinCollation.Binary:db.ResolveCollation(explicitCollation.Collation)}; }
            return term with { Expression = column, ResultColumn = ordinal };
        }
        SqlExpression bound = Expression(db, term.Expression, scope, aliases: aliases);
        // resolve.c matches an ORDER BY expression to its result expression,
        // even for volatile calls. Reuse that value instead of evaluating it
        // again for the sort key. Unary '+' remains a different expression.
        for(int i=0;i<columns.Length;i++)
            if(db.SameAggregateExpression(bound,columns[i],plan))
                return term with {Expression=columns[i],ResultColumn=i};
        return ReferenceEquals(bound, term.Expression) ? term : term with { Expression = bound };
    }
    private static SqlExpression BindGroup(Database db, SqlExpression expression, SqlExpression[] columns, SqlNameScope scope, ProjectionAliases aliases, int termNumber = 1)
    {
        if (TryOrderOrdinal(expression is CollateExpression collated ? collated.Operand : expression, out int value))
        {
            if (value < 1 || value > columns.Length) throw new EngineException(ResultCode.Error, $"{Ordinal(termNumber)} GROUP BY term out of range - should be between 1 and {columns.Length}");
            expression = expression is CollateExpression c ? c with { Operand = columns[value - 1] } : columns[value - 1];
        }
        SqlExpression bound = BindRestricted(db, expression, scope, aliases);
        if(!db.SchemaNameValidation && GroupWindow(bound) is { } window)
            throw new EngineException(ResultCode.Error,"misuse of window function "+window.Name+"()");
        if (!db.SchemaNameValidation && ContainsAggregate(bound)) throw new EngineException(ResultCode.Error, "aggregate functions are not allowed in the GROUP BY clause");
        return bound;
        static CallExpression? GroupWindow(SqlExpression expression)
        {
            if(expression is CallExpression {IsWindow:true} call)return call;
            foreach(var child in Children(expression))if(GroupWindow(child) is { } nested)return nested;
            return null;
        }
    }
    private static CommonScope? FindCommonScope(SqlNameScope? scope)
    {
        for (; scope is not null; scope = scope.Parent) if (scope.SemanticState?.Common is { } common) return common;
        return null;
    }

    private static SelectPlan Select(Database db, SelectPlan plan, SqlNameScope? parent, CommonScope? common = null, CommonTable? definition = null,bool deferRaise=false,bool sourcesBound=false,Dictionary<SqlExpression,SqlExpression>? foldOrigins=null)
    {
        int columnLimit = db.Limits[LimitCategory.Column];
        if (plan.GroupBy.Length > columnLimit) throw new EngineException(ResultCode.Error, "too many terms in GROUP BY clause");
        if (plan.Order.Length > columnLimit) throw new EngineException(ResultCode.Error, "too many terms in ORDER BY clause");
        common ??= FindCommonScope(parent);
        if (plan.With.Length != 0) common = new(plan.With, common,parent);
        if (plan.Compounds.Length == 0 && plan.Values is null)
        {
            // A simple CTE has the same ORDER BY scope as an ordinary SELECT.
            // Only compound/recursive anchors need a provisional result table.
            // Restoring an unbound ORDER BY after that anchor lost ordinals,
            // aliases and prepare-time errors before LIMIT was applied.
            SelectPlan bound;
            try {bound=ValidateQueryFunctions(db,SelectCore(db,plan,parent,common,deferRaise,sourcesBound,foldOrigins),db.SchemaNameValidation);}
            catch(EngineException error) when(error.Code==ResultCode.Error && definition?.Columns is not null && plan.Sources.Length==0)
            {CheckEmptyCteWidth(plan,definition);throw;}
            if(definition is not null)definition.Table=ResultTable(db,bound,definition.Name,definition.Columns,parent);
            if(plan.With.Length!=0)db.ValidateCteExpansion(bound);
            return bound;
        }
        int compoundLimit = db.Limits[LimitCategory.CompoundSelect];
        if (compoundLimit > 0 && plan.Compounds.Length >= compoundLimit)
            throw new EngineException(ResultCode.Error, "too many terms in compound SELECT");
        if(plan.SyntaxMetadata?.WindowValues==true)plan=ExpandWindowValues(plan);
        var terms = new CompoundTerm[plan.Compounds.Length];
        if(terms.Length!=0 && foldOrigins is null)
            foreach(var orderTerm in plan.Order)
            {
                SqlExpression lookup=orderTerm.Expression;
                while(lookup is CollateExpression collated)lookup=collated.Operand;
                if(!TryOrderOrdinal(lookup,out _)){foldOrigins=new(ReferenceEqualityComparer.Instance);break;}
            }
        bool compoundSources=terms.Length!=0 && !sourcesBound && !HasRecursiveSource(plan,definition);
        if(compoundSources)
        {
            // select.c expands sources before resolve.c binds expressions;
            // both walkers follow pPrior right-to-left. Keep those phases
            // separate, reusing each bound source exactly once. A
            // recursive CTE still needs its anchor table before its self-use.
            for(int i=terms.Length-1;i>=0;i--)
            {
                var term=plan.Compounds[i];var scope=term.Query.With.Length==0?common:new CommonScope(term.Query.With,common,parent);
                var query=BindSelectSources(db,term.Query,parent,scope);
                terms[i]=ReferenceEquals(query,term.Query)?term:term with {Query=query};
            }
            plan=BindSelectSources(db,plan,parent,common);
            if(definition?.Columns is { } declared && plan.Columns.Length!=declared.Length &&
                !Array.Exists(plan.Columns,static e=>e is NameExpression {Parts:var parts} && parts[^1]=="*"))
                throw new EngineException(ResultCode.Error,$"table {definition.Name} has {plan.Columns.Length} values for {declared.Length} columns");
            for(int i=terms.Length-1;i>=0;i--)
                terms[i]=terms[i] with {Query=Select(db,terms[i].Query,parent,common,deferRaise:true,sourcesBound:true,foldOrigins:foldOrigins)};
        }
        SelectPlan first;
        try
        {
            first = ValidateQueryFunctions(db,SelectCore(db, plan with { Compounds = [], Order = [], Limit = null, Offset = null }, parent, common,deferRaise || plan.Compounds.Length!=0,sourcesBound || compoundSources,foldOrigins),db.SchemaNameValidation);
        }
        catch(EngineException error) when(error.Code==ResultCode.Error && definition?.Columns is not null && plan.Sources.Length==0)
        {
            // select.c expands an empty FROM wildcard before checking the
            // declared CTE width, and that width diagnostic takes precedence
            // over expansion/name errors. Preserve this order on the error
            // path without a second successful binding/expansion traversal.
            CheckEmptyCteWidth(plan,definition);
            throw;
        }
        if (first.Values is not null)
        {
            var empty = new SqlNameScope(parent); if (common is not null) (empty.SemanticState??=new()).Common=common;
            first = first with { Values = first.Values.Select(r => (SqlExpression[])Expressions(db, r, empty, null, 0)).ToArray() };
        }
        if (definition is not null) definition.Table = ResultTable(db, first, definition.Name, definition.Columns, parent);
        for (int i = 0; i < terms.Length; i++)
        {
            SelectPlan right = compoundSources?terms[i].Query:Select(db,plan.Compounds[i].Query,parent,common,deferRaise:true,foldOrigins:foldOrigins);
            if (first.Columns.Length != right.Columns.Length)
                throw new EngineException(ResultCode.Error, "SELECTs to the left and right of " + plan.Compounds[i].Operator + " do not have the same number of result columns");
            if(!compoundSources)terms[i] = new(plan.Compounds[i].Operator, right);
        }
        OrderTerm[] order = plan.Order;
        if (terms.Length != 0)
        {
            order = new OrderTerm[plan.Order.Length];
            SqlNameScope?[]? orderScopes = null;
            for (int i = 0; i < order.Length; i++)
            {
                SqlExpression expression = plan.Order[i].Expression;
                SqlExpression lookup = expression;
                while(lookup is CollateExpression collated)lookup=collated.Operand;
                bool isOrdinal=TryOrderOrdinal(lookup,out int ordinal);
                if(isOrdinal && (ordinal<1 || ordinal>first.Columns.Length))
                    throw new EngineException(ResultCode.Error,$"{Ordinal(i+1)} ORDER BY term out of range - should be between 1 and {first.Columns.Length}");
                if (!isOrdinal)
                {
                    for (int arm = 0; arm <= terms.Length; arm++)
                    {
                        SelectPlan term = arm == 0 ? first : terms[arm - 1].Query;
                        if (lookup is NameExpression { Parts.Count: 1 } name && term.SyntaxMetadata?.CompoundAliasOrdinals is { } aliases)
                            foreach (int c in aliases)
                                if (SchemaNames.Equal(name.Parts[0], term.Names[c]))
                                {
                                    if(db.SchemaNameValidation)BindSchemaOrderName(lookup,term.Columns[c]);
                                    ordinal = c + 1; break;
                                }
                        if (ordinal == 0)
                        {
                            orderScopes ??= new SqlNameScope?[terms.Length + 1];
                            ordinal = BindCompoundOrder(db, lookup, term, ref orderScopes[arm],foldOrigins!);
                        }
                        if (ordinal != 0) break;
                    }
                }
                if (ordinal < 1 || ordinal > first.Columns.Length)
                {
                    ValidateCompoundOrderSources(db,expression,parent,common);
                    throw new EngineException(ResultCode.Error, $"{Ordinal(i + 1)} ORDER BY term does not match any column in the result set");
                }
                SqlExpression value = new LiteralExpression(SqlValue.FromInteger(ordinal));
                if (expression is CollateExpression cexpr) value = new CollateExpression(value, cexpr.Collation) { BoundCollation = db.SchemaNameValidation?BuiltinCollation.Binary:db.ResolveCollation(cexpr.Collation) };
                order[i] = plan.Order[i] with { Expression = value };
            }
        }
        var limitScope = new SqlNameScope(parent); if (common is not null) (limitScope.SemanticState??=new()).Common=common;
        var limit=plan.Limit is null?null:Expression(db,plan.Limit,limitScope);var offset=plan.Offset is null?null:Expression(db,plan.Offset,limitScope);
        var result=first with
        {
            // The provisional CTE/value anchor did not resolve this ORDER BY.
            // Keep the general child walk when its scalar proof does not cover
            // the restored expressions. Compound ORDER BY contains ordinals.
            OnlyScalarValues=first.OnlyScalarValues && (terms.Length!=0 || order.Length==0),
            CorrelationDepth=Math.Max(first.CorrelationDepth,Math.Max(limitScope.CorrelationDepth,terms.Select(t=>t.Query.CorrelationDepth).DefaultIfEmpty().Max())),
            Compounds = terms, Order = order,
            Limit=limit,Offset=offset
        };
        result.HasDeferredRaise=first.HasDeferredRaise || terms.Any(t=>t.Query.HasDeferredRaise);
        if(!deferRaise && result.HasDeferredRaise)
            throw new EngineException(ResultCode.Error,"RAISE() may only be used within a trigger-program");
        // The provisional anchor table is needed while resolving recursive
        // references. Nonrecursive CTEs can now describe all compound arms.
        if(definition is not null && !definition.Recursive && terms.Length!=0)
            definition.Table=ResultTable(db,result,definition.Name,definition.Columns,parent);
        if(plan.With.Length!=0)db.ValidateCteExpansion(result);
        return result;
    }

    private static void CheckEmptyCteWidth(SelectPlan plan,CommonTable definition)
    {
        int values=plan.Columns.Count(e=>e is not NameExpression {Parts:var parts} || parts[^1]!="*");
        if(values>0 && values!=definition.Columns!.Length)
            throw new EngineException(ResultCode.Error,$"table {definition.Name} has {values} values for {definition.Columns.Length} columns");
    }

    private static bool HasRecursiveSource(SelectPlan plan,CommonTable? definition)
    {
        if(definition is null)return false;
        bool recursive=false;
        string? operation=plan.Compounds.Length==0?null:plan.Compounds[^1].Operator;
        bool candidate=operation is "UNION" or "UNION ALL";
        for(int i=plan.Compounds.Length-1;i>=0;i--)
        {
            var term=plan.Compounds[i];
            int references=0;
            foreach(var source in term.Query.Sources)
                if(source.Query is null && source.Name.Schema is null && SchemaNames.Equal(source.Name.Name,definition.Name))references++;
            // select.c detects duplicate direct recursive inputs before name
            // resolution. An ambiguous expression must not hide this error.
            candidate&=term.Operator==operation;
            if(candidate && references>1)throw new EngineException(ResultCode.Error,"multiple references to recursive table: "+definition.Name);
            candidate&=references!=0;
            recursive|=references!=0;
        }
        return recursive;
    }

    private static SelectPlan ExpandWindowValues(SelectPlan plan)
    {
        // insert.c/sqlite3MultiValues ends a VALUES coroutine at a window
        // expression and appends a singleton SELECT. Each such row owns its
        // own window partition; ordinary stretches retain the compact values
        // representation and use the existing compound executor.
        var rows=plan.Values!;
        var arms=new List<SelectPlan>();
        int start=0;
        for(int i=0;i<rows.Length;i++)
        {
            if(!Array.Exists(rows[i],SqlCompiler.HasValueWindow))continue;
            if(i>start)arms.Add(Arm(rows[start],rows[start..i]));
            arms.Add(Arm(rows[i],null));
            start=i+1;
        }
        if(start<rows.Length)arms.Add(Arm(rows[start],rows[start..]));
        var terms=new CompoundTerm[arms.Count-1+plan.Compounds.Length];
        for(int i=1;i<arms.Count;i++)terms[i-1]=new("UNION ALL",arms[i]);
        plan.Compounds.CopyTo(terms,arms.Count-1);
        return arms[0] with {With=plan.With,Compounds=terms,Order=plan.Order,Limit=plan.Limit,Offset=plan.Offset};

        SelectPlan Arm(SqlExpression[] columns,SqlExpression[][]? values)
            =>new(columns,plan.Names,[],null,[],null,null,false,[],null){Values=values};
    }

    private static SelectSource BindSource(Database db, SelectSource source, SqlNameScope? parent, CommonScope? common)
    {
        if (source.Query is not null)
        {
            SelectPlan query = db.OptimizeQuery(Select(db, source.Query, parent, common));
            var resultTable=ResultTable(db,query,source.Alias,null,parent);
            SqlExpression Remap(SqlExpression e)=>e is LiteralExpression l?new NameExpression([source.Alias,resultTable.Columns[(int)l.Value.Integer].Name]):e;
            // SF_NestedFrom exports merged USING values and qualified origins
            // as separate columns. Hidden-from-star origins still take part
            // in sqlite3ColumnsFromExprList's name disambiguation.
            HashSet<string>? exported=query.NestedFrom?new(SchemaNames.Comparer):null;
            string? ExportName(SqlColumnSymbol column)
            {
                if(exported is null || column.Hidden)return column.OutputName;
                string original=column.OutputName??column.Name,unique=original;
                for(int suffix=1;!exported.Add(unique);suffix++)
                {
                    int end=unique.Length-1;
                    while(end>0 && char.IsAsciiDigit(unique[end]))end--;
                    if(end>=0 && unique[end]==':')original=unique[..end];
                    unique=original+":"+suffix;
                }
                return unique;
            }
            return source with { Query=query,ResultTable=resultTable,NestedColumns=query.NestedColumns?.Select(c=>c with
                {Binding=Remap(c.Binding!),UnqualifiedBinding=c.UnqualifiedBinding is null?null:Remap(c.UnqualifiedBinding),Labels=SqlColumnLabels.Create(source.ExplicitAlias?source.DisplayAlias??source.Alias:null,ExportName(c))}).ToArray() };
        }
        if (source.Name.Schema is null && common is not null && common.Find(source.Name.Name,out var definitionScope) is { } cte)
        {
            if(source.TableArguments is not null)throw new EngineException(ResultCode.Error,"'"+source.Name.Name+"' is not a function");
            if(!cte.Binding)cte.Uses++;
            if (cte.Binding)
            {
                if (cte.Table is null) throw new EngineException(ResultCode.Error, "circular reference: " + cte.Name);
                cte.Recursive = true;
            }
            else if (!cte.Bound)
            {
                cte.Binding = true;
                try
                {
                    // select.c resolves a CTE in its defining WITH scope.
                    // A nested consumer's same-named CTE cannot shadow that
                    // definition's dependencies or correlated outer names.
                    cte.Query = Select(db, cte.Query, definitionScope!.DefinitionParent, definitionScope, cte);
                    if (cte.Recursive)
                    {
                        ValidateRecursion(cte);
                        // select.c compiles each recursive SELECT with its
                        // own WHERE loops. Optimizing only the compound's
                        // anchor left JOIN arms in their textual source order.
                        var terms=cte.Query.Compounds;
                        for(int i=0;i<terms.Length;i++)
                        {
                            if(!terms[i].Query.Sources.Any(s=>s.RecursiveReference))continue;
                            var optimized=db.OptimizeQuery(terms[i].Query);
                            if(ReferenceEquals(optimized,terms[i].Query))continue;
                            if(ReferenceEquals(terms,cte.Query.Compounds))terms=(CompoundTerm[])terms.Clone();
                            terms[i]=terms[i] with {Query=optimized};
                        }
                        if(!ReferenceEquals(terms,cte.Query.Compounds))cte.Query=cte.Query with {Compounds=terms};
                    }
                    cte.Expansion=db.CountCteExpansion(cte.Query);
                    cte.Query=db.OptimizeQuery(cte.Query);
                    cte.Bound = true;
                }
                finally { cte.Binding = false; }
            }
            return source with { CommonTable = cte, ResultTable = cte.Table, RecursiveReference = cte.Binding };
        }
        source.Resolved??=db.ResolveTable(source.Name);
        db.CheckVirtualAccess(source.Resolved);
        return source.Resolved.ViewQuery is { } view?source with {Query=view,ResultTable=source.Resolved.Table}:source;
    }

    private static void ValidateRecursion(CommonTable cte)
    {
        bool Reference(SelectPlan query)
        {
            bool ExpressionReference(SqlExpression expression)=>expression is SubqueryExpression sub && TryGetQuery(sub,out var nested) && Reference(nested!) ||
                expression is ExistsExpression exists && ExpressionReference(exists.Query) || expression is InExpression {Query:{ } included} && ExpressionReference(included) || Children(expression).Any(ExpressionReference);
            return query.Sources.Any(s=>ReferenceEquals(s.CommonTable,cte) || s.Query is not null && Reference(s.Query)) ||
                query.Columns.Any(ExpressionReference) || query.Where is not null && ExpressionReference(query.Where) ||
                query.Order.Any(o=>ExpressionReference(o.Expression)) || query.Compounds.Any(t=>Reference(t.Query));
        }
        bool recursive = false; string? op = null;
        foreach (var term in cte.Query.Compounds)
        {
            int references = term.Query.Sources.Count(s => ReferenceEquals(s.CommonTable, cte));
            var nestedOnly=term.Query with {Sources=term.Query.Sources.Where(s=>!ReferenceEquals(s.CommonTable,cte)).ToArray()};
            if(Reference(nestedOnly))throw new EngineException(ResultCode.Error,
                (references==0?"circular reference: ":"multiple recursive references: ")+cte.Name);
            if (references != 0)
            {
                recursive = true;
                if (references != 1) throw new EngineException(ResultCode.Error, "multiple references to recursive table: " + cte.Name);
                if (term.Operator is not ("UNION" or "UNION ALL") || op is not null && term.Operator != op)
                    throw new EngineException(ResultCode.Error, "circular reference: "+cte.Name);
                op = term.Operator;
                if(term.Query.Columns.Any(ContainsWindow))
                    throw new EngineException(ResultCode.Error,"cannot use window functions in recursive queries");
                if (term.Query.GroupBy.Length != 0 || term.Query.Columns.Any(ContainsAggregate))
                    throw new EngineException(ResultCode.Error, "recursive aggregate queries not supported");
            }
            else if (recursive) throw new EngineException(ResultCode.Error, "circular reference: "+cte.Name);
        }
        if (!recursive) throw new EngineException(ResultCode.Error, "circular reference: " + cte.Name);
        static bool ContainsWindow(SqlExpression expression)=>expression is CallExpression {IsWindow:true} || Children(expression).Any(ContainsWindow);
    }
    private static bool ContainsAggregate(SqlExpression expression) =>
        expression is CallExpression call && (call.Window.Count != 0 || call.FunctionInfo is { Scalar: false }) || Children(expression).Any(ContainsAggregate);

    internal static TableDefinition ResultTable(Database db, SelectPlan query, string name, string[]? declared, SqlNameScope? parent)
    {
        if (declared is not null && declared.Length != query.Columns.Length)
            throw new EngineException(ResultCode.Error, $"table {name} has {query.Columns.Length} values for {declared.Length} columns");
        var scope = new SqlNameScope(parent);
        foreach (var source in query.Sources)
            AddSource(db,scope,source);
        SqlNameScope[]? compoundScopes=null;
        if(query.Compounds.Length!=0)
        {
            compoundScopes=new SqlNameScope[query.Compounds.Length+1];compoundScopes[0]=scope;
            for(int term=0;term<query.Compounds.Length;term++)
            {
                var termScope=new SqlNameScope(parent);foreach(var source in query.Compounds[term].Query.Sources)AddSource(db,termScope,source);
                compoundScopes[term+1]=termScope;
            }
        }
        var columns = new ColumnDefinition[query.Columns.Length]; var used = new HashSet<string>(SchemaNames.Comparer);
        for (int i = 0; i < columns.Length; i++)
        {
            string column = declared?[i] ?? query.Names[i];
            if(declared is null && query.SchemaColumnNameOrdinals is { } ordinals && Array.IndexOf(ordinals,i)>=0)
            {
                // sqlite3ColumnsFromExprList strips COLLATE for a derived
                // table's column name; the top-level result keeps its SQL span.
                SqlExpression expression=query.Columns[i];while(expression is CollateExpression collate)expression=collate.Operand;
                column=DeclaredColumnName(db,scope,expression,column);
            }
            // sqlite3ColumnsFromExprList prevents derived TRUE/FALSE labels
            // from being confused with literals in a later binding scope.
            if(SchemaNames.Equal(column,"true") || SchemaNames.Equal(column,"false"))column="column"+(i+1);
            string unique=column;
            for (int suffix = 1; !used.Add(unique); suffix++) unique = column + ":" + suffix;
            SqlExpressionMetadata metadata = scope.Describe(query.Columns[i]);
            if(compoundScopes is not null)metadata=metadata with {Affinity=CompoundColumnAffinity(query,i,compoundScopes)};
            else if(query.Values is {Length:>1} && query.Columns[i] is CastExpression && metadata.Affinity is Affinity.Integer or Affinity.Real or Affinity.Numeric)metadata=metadata with {Affinity=Affinity.Numeric};
            string type = metadata.Affinity switch { Affinity.Integer => "INT", Affinity.Text => "TEXT", Affinity.Real => "REAL", Affinity.Numeric => "NUM", Affinity.Blob => "BLOB", _ => "" };
            columns[i] = new() { Name = unique, DeclaredType = type, NoExpressionAffinity=metadata.Affinity is null,
                Collation = CollationCallbacks.Name(metadata.Collation), BoundCollation=metadata.Collation };
        }
        return new() { Name = name, Sql = "", Columns = columns, WithoutRowid = true };
    }
    private static Affinity? CompoundColumnAffinity(SelectPlan query,int column,SqlNameScope[] scopes)
    {
        // select.c sqlite3SubqueryColumnTypes / expr.c sqlite3ExprDataType:
        // find the first affinity, then weaken TEXT/numeric affinity when
        // another arm can produce the opposite storage class. This describes
        // values; it must never coerce a UNION's actual result cells.
        SqlExpression Expression(int term)=>term==0?query.Columns[column]:query.Compounds[term-1].Query.Columns[column];
        int index=0,types=0;Affinity? affinity=scopes[0].Describe(Expression(0)).Affinity;
        while(affinity is null && index+1<scopes.Length)
        {types|=ExpressionTypes(Expression(index),scopes[index]);index++;affinity=scopes[index].Describe(Expression(index)).Affinity;}
        for(int term=index+1;term<scopes.Length;term++)types|=ExpressionTypes(Expression(term),scopes[term]);
        if(affinity==Affinity.Text && (types&1)!=0 || affinity is Affinity.Integer or Affinity.Real or Affinity.Numeric && (types&2)!=0)return Affinity.Blob;
        // sqlite3SubqueryColumnTypes uses FLEXNUM for numeric CAST outputs in
        // compounds: metadata must not force INTEGER/REAL representation.
        if(affinity is Affinity.Integer or Affinity.Real or Affinity.Numeric && Expression(0) is CastExpression)return Affinity.Numeric;
        return affinity;
    }
    private static int ExpressionTypes(SqlExpression expression,SqlNameScope scope)
    {
        switch(expression)
        {
            case LiteralExpression literal:return literal.Value.Type switch {StorageClass.Null=>0,StorageClass.Text=>2,StorageClass.Blob=>4,_=>1};
            case CollateExpression collate:return ExpressionTypes(collate.Operand,scope);
            case UnaryExpression {Operator:"+"} unary:return ExpressionTypes(unary.Operand,scope);
            case BinaryExpression {Operator:"||"}:return 6;
            case ParameterExpression or CallExpression:return 7;
            case NameExpression or CastExpression or SubqueryExpression:
                return scope.Describe(expression).Affinity switch {Affinity.Integer or Affinity.Real or Affinity.Numeric=>5,Affinity.Text=>6,_=>7};
            case CaseExpression choice:
                int types=choice.Else is null?0:ExpressionTypes(choice.Else,scope);
                foreach(var arm in choice.Arms)types|=ExpressionTypes(arm.Then,scope);return types;
            default:return 1;
        }
    }
}
