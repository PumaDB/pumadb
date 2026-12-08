using System.Buffers;
using System.Runtime.CompilerServices;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Schema;
using PumaDB.Sql;
using PumaDB.Values;

namespace PumaDB.Vm;

// The first SQL slice preserves VDBE's program/register/cursor boundary. Complex
// schema actions remain dedicated operations; scalar programs use the same cells.
internal enum OpCode : byte { Init, Transaction, OpenRead, Rewind, Filter, Project, ResultRow, Next, ExecuteWrite, Halt, InitCoroutine, Yield, EndCoroutine, Goto }
internal readonly record struct Instruction(OpCode Code, int P1 = 0, int P2 = 0, int P3 = 0);
internal sealed record SqlProgram(SqlCommand Command, Instruction[] Instructions, string[] ColumnNames, bool ReadOnly)
{
    internal bool ScalarSelect { get; init; }
    internal TableSelect.Binding? TableRead { get; init; }
    internal bool BindingSensitive { get; init; }
}
internal abstract record SqlCommand
{
    internal bool NeedsQueryContext { get; set; }
}
internal sealed record WithCommand(SqlCommand Command, CommonTable[] Tables) : SqlCommand;
internal sealed record ExplainCommand(SqlProgram Program, bool QueryPlan) : SqlCommand;
internal sealed record SelectCommand(SelectPlan Plan) : SqlCommand;
internal sealed record InsertCommand(QualifiedName Table, string[]? Columns, List<SqlExpression[]>? Rows, SelectPlan? Select,
    ConflictAction Conflict, bool DefaultValues, SqlExpression[] Returning, string[] ReturnNames, UpsertPlan? Upsert, bool OverrideConflict = false) : SqlCommand
{
    internal InsertBinding? Binding { get; init; }
    internal Database.GeneratedTransfer? Transfer { get; init; }
    internal string? Alias { get; init; }
    internal string UpsertAlias=>Alias??Table.Name;
    internal int[]? ColumnNameOrdinals { get; init; }
}
internal sealed record UpdateCommand(QualifiedName Table, string? Alias, Dictionary<string, SqlExpression> Assignments,
    SelectSource[] From, SqlExpression? Where, ConflictAction Conflict, SqlExpression[] Returning, string[] ReturnNames, bool OverrideConflict = false) : SqlCommand
{
    internal UpdateBinding? Binding { get; init; }
    internal SelectPlan? FromPlan { get; init; }
    internal int[]? ColumnNameOrdinals { get; init; }
    internal SelectSource? TargetAccess { get; init; }
}
internal sealed record DeleteCommand(QualifiedName Table, string? Alias, SqlExpression? Where, SqlExpression[] Returning, string[] ReturnNames) : SqlCommand
{
    internal bool DisableTruncate { get; init; }
    internal int[]? ColumnNameOrdinals { get; init; }
    internal SelectSource? TargetAccess { get; init; }
}
internal record ControlCommand(string Kind, string Sql, IReadOnlyList<SqlToken> Tokens) : SqlCommand
{
    internal ResolvedTable? TemporaryTriggerTarget { get; init; }
    internal bool AuthorizationIgnored { get; init; }
}
internal sealed record AttachmentCommand(string Kind, string Sql, IReadOnlyList<SqlToken> Tokens, SqlExpression[] Arguments)
    : ControlCommand(Kind, Sql, Tokens);
internal sealed record PragmaCommand(QualifiedName Name, SqlExpression? Value) : SqlCommand
{
    internal string? ValueToken { get; init; }
}
internal readonly record struct QualifiedName(string? Schema, string Name);
internal sealed record SelectSource(QualifiedName Name, string Alias, string Join, SqlExpression? On)
{
    internal ResolvedTable? Resolved;
    internal SelectPlan? Query { get; init; }
    internal bool ExplicitAlias { get; init; }
    internal string? DisplayAlias { get; init; }
    internal SqlNameScope? OnScope { get; init; }
    internal SqlColumnSymbol[]? NestedColumns { get; init; }
    internal CommonTable? CommonTable { get; init; }
    internal bool RecursiveReference { get; init; }
    internal TableDefinition? ResultTable { get; init; }
    internal string[] Using { get; init; } = [];
    internal bool Natural { get; init; }
    internal string? IndexHint { get; init; }
    internal bool NotIndexed { get; init; }
    internal SqlExpression[]? TableArguments { get; init; }
    internal SqlExpression[]? TableArgumentConditions { get; init; }
}
internal sealed record OrderTerm(SqlExpression Expression, bool Descending, bool? NullsFirst)
{
    internal int ResultColumn { get; init; } = -1;
}
internal sealed record SelectPlan(SqlExpression[] Columns, string[] Names, SelectSource[] Sources, SqlExpression? Where,
    OrderTerm[] Order, SqlExpression? Limit, SqlExpression? Offset, bool Distinct, SqlExpression[] GroupBy, SqlExpression? Having)
{
    internal Database.QueryAccess[]? AccessPaths;
    internal SqlExpression? PostJoinFilter;
    internal ProjectionProgram? ProjectionTemplate;
    internal bool ProjectionPrepared;
    // Simple scalar/rowid programs do not use the general query bindings.
    // Keep their plan allocation small instead of reserving every cache slot.
    internal QueryBindingState? BindingState;
    internal BoundExpression? BoundPredicate {get=>BindingState?.Predicate;set=>(BindingState??=new()).Predicate=value;}
    internal BoundExpression? BoundSourceOn {get=>BindingState?.SourceOn;set=>(BindingState??=new()).SourceOn=value;}
    internal BoundExpression?[]? BoundColumns {get=>BindingState?.Columns;set=>(BindingState??=new()).Columns=value;}
    internal BoundExpression?[]? BoundGroup {get=>BindingState?.Group;set=>(BindingState??=new()).Group=value;}
    internal BoundExpression?[]? BoundOrder {get=>BindingState?.Order;set=>(BindingState??=new()).Order=value;}
    internal SmallReferenceMap<SqlExpression,BoundExpression?>? BoundOperands {get=>BindingState?.Operands;set=>(BindingState??=new()).Operands=value;}
    internal Database.PreparedAggregates? PreparedAggregates {get=>BindingState?.Aggregates;set=>(BindingState??=new()).Aggregates=value;}
    internal SelectPlan? FirstRowPlan, ExistsPlan;
    internal bool FirstRowOnly, ExistsResult;
    internal bool BindingSensitive;
    internal int CorrelationDepth;
    internal bool Aggregate;
    internal CallExpression[] OuterAggregates=[];
    internal bool ContainsFunctions;
    internal bool OnlyScalarFunctions, OnlyScalarValues;
    internal bool HasDeferredRaise;
    internal bool NestedFrom { get; init; }
    internal SqlColumnSymbol[]? NestedColumns { get; init; }
    // Uncommon source metadata shares one immutable optional owner. Ordinary
    // plans and their bound copies do not reserve a pointer for each feature.
    internal SelectSyntaxMetadata? SyntaxMetadata { get; init; }
    internal Dictionary<string, IReadOnlyList<SqlToken>>? NamedWindows => SyntaxMetadata?.Windows;
    internal int[]? SchemaColumnNameOrdinals => SyntaxMetadata?.SchemaNameOrdinals;
    internal int[]? ColumnNameOrdinals { get; init; }
    internal CompoundTerm[] Compounds { get; init; } = [];
    internal CommonTable[] With { get; init; } = [];
    internal SqlExpression[][]? Values { get; init; }
    internal bool Advanced => Compounds.Length != 0 || With.Length != 0 || Values is not null ||
        Sources.Any(s => s.Query is not null || s.CommonTable is not null);
}
internal sealed record SelectSyntaxMetadata(Dictionary<string,IReadOnlyList<SqlToken>>? Windows,int[]? SchemaNameOrdinals)
{
    internal bool WindowValues { get; init; }
    internal int[]? CompoundAliasOrdinals { get; init; }
    internal static SelectSyntaxMetadata? Create(Dictionary<string,IReadOnlyList<SqlToken>>? windows,int[]? ordinals)
        =>windows is null && ordinals is null?null:new(windows,ordinals);
}
internal sealed class QueryBindingState
{
    internal BoundExpression? Predicate,SourceOn;
    internal BoundExpression?[]? Columns,Group,Order;
    internal SmallReferenceMap<SqlExpression,BoundExpression?>? Operands;
    internal SelectSource[]? MetadataSources;
    internal SqlRow? Metadata;
    internal Database.PreparedAggregates? Aggregates;
    internal Database.AggregateShortcut? AggregateShortcut;
    internal Database.QueryProperties? Properties;
    internal Database.PreparedWindow[]? Windows;
    internal Database.PreparedCompound? Compound;
}
internal sealed record CompoundTerm(string Operator, SelectPlan Query);
internal sealed class CommonTable(string name, string[]? columns, SelectPlan query, bool? materialized)
{
    internal string Name { get; } = name;
    internal string[]? Columns { get; } = columns;
    internal SelectPlan Query { get; set; } = query;
    internal bool? Materialized { get; } = materialized;
    internal TableDefinition? Table;
    internal bool Binding, Bound, Recursive, ShareMaterialization, Synthetic;
    internal int Uses;
    internal Database.CteExpansion Expansion = new(-1,-1);
}
internal sealed record UpsertTerm(SqlExpression Expression, string ExpressionSql, string? ColumnName, string? Collation, bool Descending);
internal sealed record UpsertPlan(UpsertTerm[] Target, SqlExpression? TargetWhere, string? TargetWhereSql, bool Nothing, Dictionary<string, SqlExpression> Assignments, SqlExpression? Where, UpsertPlan? Next = null);

internal static partial class SqlCompiler
{
    // Instructions contain no per-statement operands or mutable execution state.
    // Program identity remains distinct for schema invalidation and VM reuse.
    private static readonly Instruction[] SelectInstructions =
        [new(OpCode.Init), new(OpCode.Transaction), new(OpCode.OpenRead), new(OpCode.Rewind, P2: 9), new(OpCode.Filter, P2: 8),
         new(OpCode.Project), new(OpCode.ResultRow), new(OpCode.Next, P2: 4), new(OpCode.Next, P2: 4), new(OpCode.Halt)];
    private static readonly Instruction[] CommandInstructions =
        [new(OpCode.Init), new(OpCode.ExecuteWrite), new(OpCode.ResultRow), new(OpCode.Halt)];
    private static readonly Instruction[] QueryCoroutineInstructions =
        [new(OpCode.Init),new(OpCode.Transaction),new(OpCode.InitCoroutine),new(OpCode.Yield,P2:6),new(OpCode.ResultRow),new(OpCode.Goto,P2:3),new(OpCode.EndCoroutine),new(OpCode.Halt)];

    internal static SqlProgram Compile(Database database, ParsedSqlStatement parsed,bool syntaxOnly=false)
    {
        PreparationDiagnostics.Mark("command-ast");
        var p = new CommandTokens(syntaxOnly?SyntaxOnlyTokens(parsed.Tokens):parsed.Tokens);
        if (p.Take(SqlTokenKind.EXPLAIN))
        {
            bool queryPlan=p.Take("QUERY"); if(queryPlan) p.Expect("PLAN");
            string sql=SqlText.SliceUtf8(parsed.Sql,p.Current.Start,parsed.TailOffset-p.Current.Start);
            SqlProgram inner=Compile(database,SqlParser.ParseForExecution(sql,database.Limits));
            return new(new ExplainCommand(inner,queryPlan),CommandInstructions,
                queryPlan?["id","parent","notused","detail"]:["addr","opcode","p1","p2","p3","p4","p5","comment"],true)
                {BindingSensitive=inner.BindingSensitive};
        }
        CommonTable[] commonTables=p.Is(SqlTokenKind.WITH)?CommonTables(ref p,parsed.Sql):[];
        SqlCommand command;
        bool readOnly = false; string[] names = [];
        if (p.Is(SqlTokenKind.SELECT) || p.Is(SqlTokenKind.VALUES))
        {
            SelectPlan plan = Select(ref p, parsed.Sql); if(commonTables.Length!=0)plan=plan with {With=commonTables}; command = new SelectCommand(plan); readOnly = true;
        }
        else if (p.Is(SqlTokenKind.INSERT) || p.Is(SqlTokenKind.REPLACE))
        {
            ConflictAction conflict = p.Take(SqlTokenKind.REPLACE) ? ConflictAction.Replace : ConflictAction.Abort;
            bool overrideConflict = conflict == ConflictAction.Replace;
            if (p.Take(SqlTokenKind.INSERT)) { overrideConflict = p.Is("OR"); conflict = Conflict(ref p); }
            p.Expect("INTO"); QualifiedName table = p.Name();
            string? alias = p.Take(SqlTokenKind.AS) ? p.Identifier() : null;
            string[]? columns = p.Take(SqlTokenKind.LP) ? Identifiers(ref p) : null;
            List<SqlExpression[]>? rows = null; SelectPlan? select = null; bool defaults = false;
            if (p.Take(SqlTokenKind.DEFAULT)) { p.Expect("VALUES"); defaults = true; }
            else if (p.Is(SqlTokenKind.VALUES))
            {
                select = Select(ref p, parsed.Sql);
                if(select.Compounds.Length==0 && select.Order.Length==0 && select.Limit is null && select.SyntaxMetadata?.WindowValues!=true)
                { rows = select.Values!.ToList(); select = null; }
            }
            else select = Select(ref p, parsed.Sql);
            UpsertPlan? upsert = null;
            var clauses = new List<UpsertPlan>();
            while (p.Take(SqlTokenKind.ON))
            {
                p.Expect("CONFLICT"); var target = new List<UpsertTerm>();
                if (p.Take(SqlTokenKind.LP))
                {
                    do
                    {
                        int start = p.Position; var expression = p.Expression(); int end = p.Position;
                        bool descending = p.Take("DESC"); if (!descending) p.Take("ASC");
                        if(p.Take(SqlTokenKind.NULLS))
                        {
                            string nulls=p.Take("FIRST")?"FIRST":"LAST";
                            if(nulls=="LAST")p.Expect("LAST");
                            throw new EngineException(ResultCode.Error,"unsupported use of NULLS "+nulls);
                        }
                        string? collation = expression is CollateExpression collate ? collate.Collation : null;
                        var key = expression is CollateExpression c ? c.Operand : expression;
                        target.Add(new(expression, TokenSql(p.Tokens, start, end), key is NameExpression n ? n.Parts[^1] : null, collation, descending));
                    } while (p.Take(SqlTokenKind.COMMA));
                    p.Expect(")");
                }
                SqlExpression? targetWhere = null; string? targetWhereSql = null;
                if (p.Take(SqlTokenKind.WHERE)) { int start = p.Position; targetWhere = p.Expression(); targetWhereSql = TokenSql(p.Tokens, start, p.Position); }
                p.Expect("DO"); bool nothing = p.Take(SqlTokenKind.NOTHING); var assignments = new Dictionary<string, SqlExpression>(SchemaNames.Comparer); SqlExpression? where = null;
                // parse.y applies the set-list limit to UPDATE commands,
                // not to the separate ON CONFLICT DO UPDATE production.
                if (!nothing) { p.Expect("UPDATE"); p.Expect("SET"); assignments = Assignments(ref p,int.MaxValue); if (p.Take(SqlTokenKind.WHERE)) where = p.Expression(); }
                clauses.Add(new(target.ToArray(), targetWhere, targetWhereSql, nothing, assignments, where));
            }
            for (int i = clauses.Count - 1; i >= 0; i--) upsert = clauses[i] with { Next = upsert };
            var returning = Returning(ref p, parsed.Sql);
            names = returning.Names;
            command = new InsertCommand(table, columns, rows, select, conflict, defaults, returning.Expressions, names, upsert, overrideConflict) { ColumnNameOrdinals = returning.ColumnOrdinals, Alias = alias };
        }
        else if (p.Take(SqlTokenKind.UPDATE))
        {
            bool overrideConflict = p.Is("OR"); ConflictAction conflict = Conflict(ref p); QualifiedName table = p.Name(); string? alias = p.Take(SqlTokenKind.AS) ? p.Identifier() : null;
            SelectSource? access=MutationAccess(ref p,table,alias);
            p.Expect("SET"); var assignments = Assignments(ref p,database.Limits[LimitCategory.Column]);
            SelectSource[] from = p.Take(SqlTokenKind.FROM) ? Sources(ref p,parsed.Sql) : [];
            SqlExpression? where = p.Take(SqlTokenKind.WHERE) ? p.Expression() : null;
            var returning = Returning(ref p, parsed.Sql); names = returning.Names;
            command = new UpdateCommand(table, alias, assignments, from, where, conflict, returning.Expressions, names, overrideConflict) { ColumnNameOrdinals = returning.ColumnOrdinals, TargetAccess=access };
        }
        else if (p.Take(SqlTokenKind.DELETE))
        {
            p.Expect("FROM"); QualifiedName table = p.Name(); string? alias = p.Take(SqlTokenKind.AS) ? p.Identifier() : null;
            SelectSource? access=MutationAccess(ref p,table,alias);
            SqlExpression? where = p.Take(SqlTokenKind.WHERE) ? p.Expression() : null;
            var returning = Returning(ref p, parsed.Sql); names = returning.Names;
            command = new DeleteCommand(table, alias, where, returning.Expressions, names) { ColumnNameOrdinals = returning.ColumnOrdinals, TargetAccess=access };
        }
        else if (p.Take(SqlTokenKind.PRAGMA))
        {
            QualifiedName name = p.Name(); SqlExpression? value = null; string? valueToken = null;
            bool assignment = p.Take(SqlTokenKind.EQ);
            if (assignment || p.Take(SqlTokenKind.LP))
            {
                int token = p.Position + (p.Is("+") || p.Is("-") ? 1 : 0);
                valueToken = p.Tokens[token].Text;
                value = p.PragmaValue();
                if (!assignment) p.Expect(")");
            }
            command = new PragmaCommand(name, value) { ValueToken = valueToken }; names = RuntimeCatalog.Pragma(name.Name)?.ResultColumns(value is not null)??[]; readOnly = value is null;
        }
        else
        {
            string kind = p.Current.Text.ToUpperInvariant();
            command = new ControlCommand(kind, SqlText.SliceUtf8(parsed.Sql, 0, parsed.TailOffset), parsed.Tokens);
            p.Position = p.Tokens.Count;
        }
        p.Take(SqlTokenKind.SEMI); if (!p.End) throw p.Error("This execution form is not implemented.");
        // trigger.c builds trigger-step syntax at CREATE time, including
        // UPSERT target restrictions. Names/functions remain unresolved until
        // execution; missing referenced tables are legal in a stored trigger.
        if(syntaxOnly)return new(command,[],names,readOnly);
        if (command is InsertCommand insert) database.ResolveTable(insert.Table);
        else if (command is UpdateCommand update) database.ResolveTable(update.Table);
        else if (command is DeleteCommand delete) database.ResolveTable(delete.Table);
        Instruction[] code = command is SelectCommand ? SelectInstructions : CommandInstructions;
        if (code.Length > database.Limits[LimitCategory.VdbeOperations])
            throw new EngineException(ResultCode.NoMemory, "Virtual machine program exceeds the operation limit.");
        PreparationDiagnostics.Mark("resolve-and-optimize");
        command = SqlSemanticValidator.Validate(database, command,command is SelectCommand?[]:commonTables);
        // select.c authorizes SELECT before selectPrep resolves its sources.
        // The semantic pass already resolves tables and expands stars; reuse
        // its names instead of resolving each source once more beforehand.
        if (command is SelectCommand query) names = query.Plan.Names;
        else if (command is InsertCommand inserted) names = ExpandNames(database, inserted.Returning, inserted.ReturnNames, [new(inserted.Table, inserted.Table.Name, "", null)]);
        else if (command is UpdateCommand updated) names = ExpandNames(database, updated.Returning, updated.ReturnNames, [new(updated.Table, updated.Alias ?? updated.Table.Name, "", null)]);
        else if (command is DeleteCommand deleted) names = ExpandNames(database, deleted.Returning, deleted.ReturnNames, [new(deleted.Table, deleted.Alias ?? deleted.Table.Name, "", null)]);
        if(commonTables.Length!=0 && command is not SelectCommand)command=new WithCommand(command,commonTables);
        // ALTER resolves stored names without generating executable programs
        // for trigger bodies or requiring their functions to be registered.
        if(database.SchemaNameValidation)return new(command,code,names,readOnly);
        bool scalarSelect=command is SelectCommand scalar && IsScalarSelect(scalar.Plan);
        PreparationDiagnostics.Mark("query-binding");
        TableSelect.Binding? tableRead=command is SelectCommand selected && !scalarSelect?database.PrepareQuery(selected.Plan):null;
        if(command is not SelectCommand)database.PrepareQueryOperands(command);
        if(command is SelectCommand && !scalarSelect && tableRead is null)code=QueryCoroutineInstructions;
        PreparationDiagnostics.Mark("program-finalize");
        return new(command, code, names, readOnly) { ScalarSelect = scalarSelect,TableRead=tableRead,BindingSensitive=command is SelectCommand parameterQuery && parameterQuery.Plan.BindingSensitive };
    }

    private static IReadOnlyList<SqlToken> SyntaxOnlyTokens(IReadOnlyList<SqlToken> tokens)
    {
        // parse.y accepts hexadecimal INTEGER tokens; expr.c/codeInteger
        // checks their range only when the trigger is compiled for use.
        // The syntax-only AST is discarded. Keep the stored SQL and normal
        // compilation unchanged, using a placeholder for these literal values.
        SqlToken[]? syntax=null;
        for(int i=0;i<tokens.Count;i++)
            if(tokens[i].Kind is SqlTokenKind.INTEGER or SqlTokenKind.QNUMBER &&
                tokens[i].Text.StartsWith("0x",StringComparison.OrdinalIgnoreCase))
            {
                syntax??=tokens.ToArray();
                syntax[i]=tokens[i] with {Kind=SqlTokenKind.INTEGER,Text="0"};
            }
        return syntax??tokens;
    }
    private static bool IsScalarSelect(SelectPlan plan) => !plan.Advanced && plan.Sources.Length == 0 && plan.Order.Length == 0 &&
        plan.GroupBy.Length == 0 && plan.Having is null && (plan.Where is null || ScalarExpression(plan.Where)) &&
        (plan.Limit is null || ScalarExpression(plan.Limit)) && (plan.Offset is null || ScalarExpression(plan.Offset)) &&
        plan.Columns.All(ScalarExpression);

    private static bool ScalarExpression(SqlExpression expression) => expression switch
    {
        LiteralExpression or ParameterExpression => true,
        BinaryExpression b => ScalarExpression(b.Left) && ScalarExpression(b.Right),
        UnaryExpression u => ScalarExpression(u.Operand),
        CastExpression c => ScalarExpression(c.Operand),
        CollateExpression c => ScalarExpression(c.Operand),
        CallExpression c when c.Function is {Scalar:not null} && !c.IsWindow && c.Window.Count==0 => c.Arguments.All(ScalarExpression),
        _ => false
    };
    internal static SelectPlan Select(ref CommandTokens p, string? sourceSql = null)
    {
        CommonTable[] with = p.Is(SqlTokenKind.WITH) ? CommonTables(ref p, sourceSql) : [];
        SelectPlan plan = SelectCore(ref p, sourceSql, out var firstAliases);
        List<CompoundTerm>? compounds = null;
        List<ProjectionAliasMask>? compoundAliases = null;
        while (p.Is(SqlTokenKind.UNION) || p.Is(SqlTokenKind.INTERSECT) || p.Is(SqlTokenKind.EXCEPT))
        {
            var preceding=compounds is null?plan:compounds[^1].Query;
            string op = p.Current.Text.ToUpperInvariant(); p.Position++;
            if (op == "UNION" && p.Take(SqlTokenKind.ALL)) op = "UNION ALL";
            if(preceding.Order.Length!=0)throw p.Error("ORDER BY clause should come after "+op+" not before");
            if(preceding.Limit is not null)throw p.Error("LIMIT clause should come after "+op+" not before");
            (compounds ??= []).Add(new(op, SelectCore(ref p, sourceSql, out var aliases)));
            (compoundAliases ??= []).Add(aliases);
        }
        if (compounds is null) return with.Length == 0 ? plan : plan with { With = with };
        // A compound's final core owns the parsed tail syntactically. Move it
        // to the compound result; ordinary SELECT keeps its single plan allocation.
        SelectPlan last = compounds[^1].Query;
        compounds[^1] = compounds[^1] with { Query = last with { Order = [], Limit = null, Offset = null } };
        if(last.Order.Length!=0)
        {
            plan=AliasMetadata(plan,firstAliases);
            for(int i=0;i<compounds.Count;i++)compounds[i]=compounds[i] with {Query=AliasMetadata(compounds[i].Query,compoundAliases![i])};
        }
        return plan with { With = with, Compounds = compounds.ToArray(), Order = last.Order, Limit = last.Limit, Offset = last.Offset };

        static SelectPlan AliasMetadata(SelectPlan query,ProjectionAliasMask aliases)=>query with
        {SyntaxMetadata=(query.SyntaxMetadata??new(null,null)) with
        {CompoundAliasOrdinals=aliases.Ordinals()}};
    }
    private static (OrderTerm[] Order, SqlExpression? Limit, SqlExpression? Offset) SelectTail(ref CommandTokens p)
    {
        OrderTerm[] order = p.Take(SqlTokenKind.ORDER) ? OrderBy(ref p) : [];
        SqlExpression? limit = null, offset = null;
        if (p.Take(SqlTokenKind.LIMIT))
        {
            limit = p.Expression();
            if (p.Take(SqlTokenKind.OFFSET)) offset = p.Expression();
            else if (p.Take(SqlTokenKind.COMMA)) { offset = limit; limit = p.Expression(); }
        }
        return (order, limit, offset);
    }
    private static SelectPlan SelectCore(ref CommandTokens p, string? sourceSql, out ProjectionAliasMask aliases)
    {
        aliases=default;
        if (p.Take(SqlTokenKind.VALUES))
        {
            List<SqlExpression[]> rows = [];
            do { p.Expect("("); rows.Add(Expressions(ref p, ")")); p.Expect(")"); } while (p.Take(SqlTokenKind.COMMA));
            SqlExpression[] expressions = rows[0];
            if (rows.Any(r => r.Length != expressions.Length)) throw p.Error("all VALUES must have the same number of terms");
            var tail = SelectTail(ref p);
            bool windowValues=false;
            foreach(var row in rows)
                foreach(var expression in row)
                    windowValues|=HasValueWindow(expression);
            return new(expressions, Enumerable.Range(1, expressions.Length).Select(i => "column" + i).ToArray(), [], null, tail.Order, tail.Limit, tail.Offset, false, [], null)
                { Values = rows.ToArray(), SyntaxMetadata=windowValues?new(null,null){WindowValues=true}:null };
        }
        p.Expect(SqlTokenKind.SELECT); bool distinct = p.Take(SqlTokenKind.DISTINCT); if (!distinct) p.Take(SqlTokenKind.ALL);
        var columns = Projection(ref p, sourceSql, out aliases);
        SelectSource[] sources = p.Take(SqlTokenKind.FROM) ? Sources(ref p,sourceSql) : [];
        SqlExpression? where = p.Take(SqlTokenKind.WHERE) ? p.Expression() : null;
        SqlExpression[] group = []; SqlExpression? having = null;
        if (p.Take(SqlTokenKind.GROUP)) { p.Expect("BY"); group = Expressions(ref p); }
        if (p.Take(SqlTokenKind.HAVING)) having = p.Expression();
        var windows = p.Take(SqlTokenKind.WINDOW) ? WindowDefinitions(ref p) : null;
        var ending = SelectTail(ref p);
        return new(columns.Expressions, columns.Names, sources, where, ending.Order, ending.Limit, ending.Offset, distinct, group, having)
        { ColumnNameOrdinals = columns.ColumnOrdinals, SyntaxMetadata=SelectSyntaxMetadata.Create(windows,columns.SchemaOrdinals) };
    }
    internal static bool HasValueWindow(SqlExpression expression)
    {
        if(expression is LiteralExpression or ParameterExpression or NameExpression)return false;
        if(expression is CallExpression {IsWindow:true})return true;
        foreach(var child in new SqlSemanticValidator.SemanticChildren(expression))
            if(HasValueWindow(child))return true;
        return false;
    }
    private static SelectSource[] Sources(ref CommandTokens p,string? sourceSql=null)
    {
        List<SelectSource>? sources = null; SelectSource? first = null; string join = "INNER"; bool natural = false;
        do
        {
            int sourcePosition=p.Position;
            SelectPlan? query = null;
            QualifiedName name;
            if (p.Take(SqlTokenKind.LP))
            {
                if(p.Is(SqlTokenKind.SELECT) || p.Is(SqlTokenKind.WITH) || p.Is(SqlTokenKind.VALUES))query=Select(ref p,sourceSql);
                else query=new([new NameExpression(["*"])],["*"],Sources(ref p,sourceSql),null,[],null,null,false,[],null){NestedFrom=true};
                p.Expect(SqlTokenKind.RP);name=new(null,"subquery"+p.Position);
            }
            else name = p.Name();
            SqlExpression[]? tableArguments = p.Take("(") ? Expressions(ref p,")") : null;
            if(tableArguments is not null) p.Expect(")");
            string alias = name.Name;bool explicitAlias=p.Take(SqlTokenKind.AS) || p.CanBeImplicitAlias;
            if(explicitAlias) alias=p.Identifier();
            string? indexHint = null; bool notIndexed = false;
            if (p.Take("INDEXED")) { p.Expect("BY"); indexHint = p.Identifier(); }
            else if (p.Take(SqlTokenKind.NOT)) { p.Expect("INDEXED"); notIndexed = true; }
            SqlExpression? on = p.Take(SqlTokenKind.ON) ? p.Expression() : null;
            string[] usingColumns = [];
            if (p.Take(SqlTokenKind.USING)) { p.Expect("("); usingColumns = Identifiers(ref p); }
            if(first is null && (on is not null || usingColumns.Length!=0))throw p.Error("a JOIN clause is required before "+(on is not null?"ON":"USING"));
            var source = new SelectSource(name, alias, join, on)
            { Query = query, ExplicitAlias=explicitAlias, Natural = natural, Using = usingColumns, IndexHint = indexHint, NotIndexed = notIndexed, TableArguments=tableArguments };
            if(query is null && ExpressionParser.ObservingNames)
                ObserveSource(source,p.Tokens[sourcePosition+(name.Schema is null?0:2)],null);
            if(query is {NestedFrom:true,Sources.Length:1})
            {
                source=query.Sources[0] with {Alias=explicitAlias?alias:query.Sources[0].Alias,Join=join,On=on,Using=usingColumns,Natural=natural,ExplicitAlias=explicitAlias};
                if(ExpressionParser.ObservingNames)ObserveSource(source,default,query.Sources[0]);
            }
            // parse.y folds an unaliased leading parenthesized FROM list into
            // its enclosing list. Other groups are SF_NestedFrom subqueries.
            if(first is null && !explicitAlias && query is {NestedFrom:true,Sources.Length:>1})
            {first=query.Sources[0];sources=[..query.Sources];}
            else if (first is null) first = source;
            else (sources ??= [first]).Add(source);
            if (p.Take(SqlTokenKind.COMMA)) { join = "COMMA"; natural = false; continue; }
            if (p.Take(SqlTokenKind.JOIN)) { join = "INNER"; natural = false; continue; }
            if (p.Is(SqlTokenKind.JOIN_KW)) { (join, natural) = JoinType(ref p); continue; }
            break;
        } while (true);
        return sources is null ? [first!] : sources.ToArray();
    }
    [ThreadStatic] internal static Action<SelectSource,SqlToken,SelectSource?>? SourceObserver;
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ObserveSource(SelectSource source,SqlToken token,SelectSource? original)=>SourceObserver?.Invoke(source,token,original);
    // parse.y recognizes clause boundaries by token codes. Reuse those codes
    // instead of hashing an already-tokenized keyword for each optional alias.
    // JOIN_KW combines several spellings; preserve the existing subset there.
    internal static bool EndsImplicitAlias(in SqlToken token) => token.Kind switch
    {
        SqlTokenKind.FROM or SqlTokenKind.WHERE or SqlTokenKind.ORDER or SqlTokenKind.GROUP or
        SqlTokenKind.HAVING or SqlTokenKind.LIMIT or SqlTokenKind.OFFSET or SqlTokenKind.RETURNING or
        SqlTokenKind.ON or SqlTokenKind.USING or SqlTokenKind.JOIN or SqlTokenKind.UNION or SqlTokenKind.INTERSECT or
        SqlTokenKind.EXCEPT or SqlTokenKind.SET or SqlTokenKind.DO or SqlTokenKind.WHEN or
        SqlTokenKind.END or SqlTokenKind.ASC or SqlTokenKind.DESC or SqlTokenKind.NULLS or
        SqlTokenKind.COMMA or SqlTokenKind.SEMI or SqlTokenKind.RP or SqlTokenKind.INDEXED or SqlTokenKind.NOT or SqlTokenKind.WINDOW => true,
        SqlTokenKind.JOIN_KW => true,
        _ => false
    };
    private static SelectSource? MutationAccess(ref CommandTokens p,QualifiedName table,string? alias)
    {
        if(p.Take(SqlTokenKind.INDEXED))
        {p.Expect("BY");return new(table,alias??table.Name,"",null){IndexHint=p.Identifier()};}
        if(p.Take(SqlTokenKind.NOT))
        {p.Expect("INDEXED");return new(table,alias??table.Name,"",null){NotIndexed=true};}
        return null;
    }
    private readonly record struct ProjectionEntry(SqlExpression Expression, string Name, bool ColumnName, bool SchemaColumnName, bool Alias);
    private readonly record struct ProjectionAliasMask(ulong Bits,int[]? Wide)
    {
        internal int[] Ordinals()
        {
            if(Bits==0 && Wide is null)return [];
            var result=new int[System.Numerics.BitOperations.PopCount(Bits)+(Wide?.Length??0)];
            int at=0;ulong bits=Bits;
            while(bits!=0){result[at++]=System.Numerics.BitOperations.TrailingZeroCount(bits);bits&=bits-1;}
            Wide?.CopyTo(result,at);return result;
        }
    }
    [InlineArray(16)]
    private struct ProjectionBuffer { private ProjectionEntry _first; }

    private static (SqlExpression[] Expressions, string[] Names, int[]? ColumnOrdinals, int[]? SchemaOrdinals) Projection(ref CommandTokens p, string? sourceSql,out ProjectionAliasMask aliases)
    {
        ProjectionEntry first = ProjectionItem(ref p, sourceSql);
        aliases=new(first.Alias?1UL:0,null);
        if (!p.Take(SqlTokenKind.COMMA))
            return ([first.Expression], [first.Name], first.ColumnName ? [0] : null, first.SchemaColumnName ? [0] : null);
        return ProjectionMany(ref p, sourceSql, first,out aliases);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ProjectionEntry ProjectionItem(ref CommandTokens p, string? sourceSql)
    {
        int start = p.Position; SqlExpression expression = p.Expression(); int end = p.Position;
        bool alias = p.Take(SqlTokenKind.AS) || p.CanBeImplicitAlias;
        string name = alias ? p.Identifier() : expression is NameExpression column ? column.Parts[^1] : ProjectionName(p.Tokens, start, end, sourceSql);
        bool derived = !alias && expression is NameExpression { Parts: var parts } && parts[^1] != "*";
        SqlExpression uncollated=expression;
        if(!alias)while(uncollated is CollateExpression collate)uncollated=collate.Operand;
        bool schemaColumn=!alias && !ReferenceEquals(uncollated,expression) && uncollated is NameExpression;
        return new(expression, name, derived, schemaColumn, alias);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (SqlExpression[] Expressions, string[] Names, int[]? ColumnOrdinals, int[]? SchemaOrdinals) ProjectionMany(
        ref CommandTokens p, string? sourceSql, ProjectionEntry first,out ProjectionAliasMask aliases)
    {
        // ExprList keeps each expression with its result metadata. Small lists
        // can stay in a stack buffer; only final owned arrays escape preparation.
        ProjectionBuffer initial = default;
        Span<ProjectionEntry> entries = initial;
        ProjectionEntry[]? rented = null;
        int count = 1, derivedCount = first.ColumnName ? 1 : 0, schemaCount=first.SchemaColumnName?1:0;
        ulong aliasBits=first.Alias?1UL:0;List<int>? wideAliases=null;
        entries[0] = first;
        try
        {
            do
            {
                if (count == entries.Length)
                {
                    ProjectionEntry[] next = ArrayPool<ProjectionEntry>.Shared.Rent(checked(count * 2));
                    entries.CopyTo(next);
                    if (rented is not null) ArrayPool<ProjectionEntry>.Shared.Return(rented, clearArray: true);
                    rented = next; entries = next;
                }
                ProjectionEntry entry = ProjectionItem(ref p, sourceSql);
                if(entry.Alias){if(count<64)aliasBits|=1UL<<count;else(wideAliases??=[]).Add(count);}
                entries[count++] = entry;
                if (entry.ColumnName) derivedCount++;
                if(entry.SchemaColumnName)schemaCount++;
            } while (p.Take(SqlTokenKind.COMMA));
            var expressions = new SqlExpression[count];
            var names = new string[count];
            int[]? ordinals = derivedCount == 0 ? null : new int[derivedCount];
            int[]? schemaOrdinals=schemaCount==0?null:new int[schemaCount];
            for (int i = 0, derived = 0, schema=0; i < count; i++)
            {
                ref readonly ProjectionEntry entry = ref entries[i];
                expressions[i] = entry.Expression; names[i] = entry.Name;
                if (entry.ColumnName) ordinals![derived++] = i;
                if(entry.SchemaColumnName)schemaOrdinals![schema++]=i;
            }
            aliases=new(aliasBits,wideAliases?.ToArray());
            return (expressions, names, ordinals, schemaOrdinals);
        }
        finally { if (rented is not null) ArrayPool<ProjectionEntry>.Shared.Return(rented, clearArray: true); }
    }
    private static string ProjectionName(IReadOnlyList<SqlToken> tokens, int start, int end, string? sourceSql)
    {
        // parse.y's scanpt ends at the lookahead token, so the span includes
        // trailing SQL comments. sqlite3DbSpanDup trims only ASCII whitespace.
        if (sourceSql is not null)
        {
            int first = tokens[start].Start;
            return SqlText.ExpressionSpanUtf8(sourceSql, first, end < tokens.Count ? tokens[end].Start : -1);
        }
        return TokenSql(tokens, start, end);
    }
    private static (SqlExpression[] Expressions, string[] Names, int[]? ColumnOrdinals, int[]? SchemaOrdinals) Returning(ref CommandTokens p, string sourceSql) =>
        p.Take(SqlTokenKind.RETURNING) ? Projection(ref p, sourceSql,out _) : ([], [], null, null);
    private static Dictionary<string, SqlExpression> Assignments(ref CommandTokens p,int columnLimit)
    {
        var values = new Dictionary<string, SqlExpression>(SchemaNames.Comparer);
        int count=0;
        do
        {
            string[] columns = p.Take(SqlTokenKind.LP) ? Identifiers(ref p) : [p.Identifier()];
            // Count the syntax before duplicate assignments collapse to their
            // last value, as sqlite3ExprListCheckLength does in parse.y.
            count+=columns.Length;
            if(count>columnLimit)throw new EngineException(ResultCode.Error,"too many columns in set list");
            p.Expect("="); SqlExpression expression = p.Expression();
            if (columns.Length == 1) values[columns[0]] = expression;
            else
            {
                if (expression is RowExpression row && row.Values.Count != columns.Length)
                    throw p.Error($"{columns.Length} columns assigned {row.Values.Count} values");
                if (expression is not (RowExpression or SubqueryExpression)) throw p.Error("row value misused");
                for (int i = 0; i < columns.Length; i++) values[columns[i]] = new RowValueElementExpression(expression, i, columns.Length);
            }
        } while (p.Take(SqlTokenKind.COMMA));
        return values;
    }
    private static string TokenSql(IReadOnlyList<SqlToken> tokens, int start, int end) => string.Join(" ", tokens.Skip(start).Take(end-start).Select(t=>t.Text));
    private static ConflictAction Conflict(ref CommandTokens p)
    {
        if (!p.Take("OR")) return ConflictAction.Abort;
        string action = p.Identifier(); return Enum.TryParse<ConflictAction>(action, true, out var result) ? result : throw p.Error("Invalid conflict action.");
    }
    private static string[] Identifiers(ref CommandTokens p)
    {
        List<string> names = [];
        do
        {
            string name = p.Identifier();
            if (!p.Is(",") && !p.Is(")")) throw new EngineException(ResultCode.Error, "syntax error after column name \"" + name + "\"");
            names.Add(name);
        } while (p.Take(SqlTokenKind.COMMA));
        p.Expect(")"); return names.ToArray();
    }
    private static SqlExpression[] Expressions(ref CommandTokens p, string? terminator = null)
    { List<SqlExpression> result = []; if (terminator is not null && p.Is(terminator)) return []; do { result.Add(p.Expression()); } while (p.Take(SqlTokenKind.COMMA)); return result.ToArray(); }
    internal static string[] ExpandNames(Database database, SqlExpression[] columns, string[] names, SelectSource[] sources)
    {
        bool hasStar=false;
        foreach(var expression in columns)
            if(expression is NameExpression name && name.Parts[^1]=="*") { hasStar=true; break; }
        if(!hasStar) return names;
        List<string> expanded = [];
        for (int i = 0; i < columns.Length; i++)
        {
            if (columns[i] is NameExpression name && name.Parts[^1] == "*")
            {
                foreach (var source in sources.Where(s => name.Parts.Count == 1 || SchemaNames.Equal(s.Alias, name.Parts[^2])))
                    expanded.AddRange(database.ResolveTable(source.Name).Table.Columns.Select(c => c.Name));
            }
            else expanded.Add(names[i]);
        }
        return expanded.ToArray();
    }
}

// Stack-scoped cursor over the parser's owned immutable token vector.
// Semantic actions share the position explicitly and read contiguous tokens.
internal ref struct CommandTokens(IReadOnlyList<SqlToken> tokens)
{
    private readonly ReadOnlySpan<SqlToken> _span = SqlTokenList.AsSpan(tokens);
    internal IReadOnlyList<SqlToken> Tokens => tokens;
    internal int Position;
    internal readonly bool End => Position >= _span.Length;
    internal readonly bool CanBeImplicitAlias => !End && !SqlCompiler.EndsImplicitAlias(in _span[Position]);
    internal readonly SqlToken Current => !End ? _span[Position] : default;
    internal readonly bool Is(string text) => !End && _span[Position].Is(text);
    internal readonly bool Is(SqlTokenKind kind) => !End && _span[Position].Kind == kind;
    internal bool Take(string text) { if (!Is(text)) return false; Position++; return true; }
    internal bool Take(SqlTokenKind kind) { if (!Is(kind)) return false; Position++; return true; }
    internal void Expect(SqlTokenKind kind) { if (!Take(kind)) throw Error("Expected " + kind); }
    internal void Expect(string text) { if (!Take(text)) throw Error("Expected " + text); }
    internal string Identifier() { if (End) throw Error("Expected identifier"); return SqlText.UnquoteIdentifier(_span[Position++].Text); }
    internal QualifiedName Name() { string first = Identifier(); return Take(SqlTokenKind.DOT) ? new(first, Identifier()) : new(null, first); }
    internal SqlExpression Expression() => ExpressionParser.Parse(_span, ref Position);
    internal SqlExpression PragmaValue() => Current.Kind is SqlTokenKind.INTEGER or SqlTokenKind.FLOAT || Is("+") || Is("-")
        ? Expression() : new LiteralExpression(SqlValue.FromText(Identifier()));
    internal readonly SqlParseException Error(string message) => new(message, End ? (_span.IsEmpty ? 0 : _span[^1].End) : Current.Start);
}
