using PumaDB.Schema;
using PumaDB.Sql;
using PumaDB.Values;

namespace PumaDB.Vm;

// Schema expressions are compiled once into the statement's registers, just
// as insert.c emits defaults, generated values and CHECKs into the VDBE.
// Unsupported expressions keep the general interpreter and statement undo.
internal sealed class RowWriteExpressions
{
    internal sealed record BoundExpression(ProjectionProgram? Program, int[] Columns, SqlValue Literal)
    {
        // Only this statement's schema-pure CHECK bindings share the scratch
        // file. Templates contain no values from active statements.
        internal SqlValue[]? CheckFrame;
        internal SqlValue Evaluate(SqlValue[] row, long rowid) => Program is not { } program ? Literal :
            CheckFrame is { } frame ? program.EvaluateSchemaScalar(row, Columns, rowid, frame) : program.EvaluateScalar(row, Columns, rowid);
    }
    private readonly record struct GeneratedColumn(int Column, BoundExpression Expression, Affinity Affinity);
    private readonly Dictionary<string, BoundExpression> _expressions = new(StringComparer.Ordinal);
    private readonly List<ProjectionProgram> _programs = [];
    private GeneratedColumn[] _generated = [];
    private (int Column, byte AllowedTypes)[] _inputTypes = [];
    private TableDefinition _table = null!;
    private SqlValue[]? _checkFrame;
    internal long Rowid;
    internal BoundExpression Bind(string sql) => _expressions[sql];
    internal void ComputeGenerated(SqlValue[] row)
    {
        foreach (var input in _inputTypes)
            if ((input.AllowedTypes & (1 << (int)row[input.Column].Type)) == 0)
                RowConstraints.ThrowDatatype(_table, input.Column, row[input.Column].Type);
        foreach (var generated in _generated)
        {
            row[generated.Column] = generated.Expression.Evaluate(row, Rowid);
            SqlValue.ApplyAffinity(ref row[generated.Column], generated.Affinity);
        }
    }
    internal void Start(SqlValue[] bindings)
    { foreach (var program in _programs) program.Start(bindings); }
    internal void Clear()
    { foreach (var program in _programs) program.Clear(); if (_checkFrame is not null) SqlValue.ClearRegisters(_checkFrame); Rowid = 0; }
    internal static RowWriteExpressions? TryCreate(TableDefinition table,bool[]? checkMask=null,bool cacheChecks=false,TextEncoding encoding=TextEncoding.Utf8)
    {
        var result = new RowWriteExpressions { _table = table };
        foreach (var column in table.Columns)
        {
            if (column.DefaultExpressionSql is string sql && !Add(sql,cacheChecks)) return null;
            if (column.GeneratedSql is string generated && !Add(generated,cacheChecks)) return null;
        }
        for(int i=0;i<table.Checks.Count;i++)if((checkMask is null || checkMask[i]) && !Add(table.Checks[i].ExpressionSql,cacheChecks))return null;
        if (cacheChecks)
        {
            int registers = 0;
            foreach (var expression in result._expressions.Values)
                if (expression.CheckFrame is not null) registers = Math.Max(registers, expression.Program!.SchemaRegisterCount);
            if (registers != 0)
            {
                result._checkFrame = new SqlValue[registers];
                foreach (var expression in result._expressions.Values)
                    if (expression.CheckFrame is not null) expression.CheckFrame = result._checkFrame;
            }
        }
        int[] order = RowConstraints.GeneratedOrder(table);
        if (order.Length != 0 && table.Strict)
        {
            List<(int, byte)> inputs = [];
            for (int i = 0; i < table.Columns.Count; i++)
                if (i != table.RowidAlias && table.Columns[i].GeneratedSql is null && !table.Columns[i].IsAnyType)
                    inputs.Add((i, (byte)(table.Columns[i].StrictStorageMask | 1)));
            result._inputTypes = inputs.ToArray();
        }
        result._generated = new GeneratedColumn[order.Length];
        for (int i = 0; i < order.Length; i++)
        {
            int column = order[i]; ColumnDefinition definition = table.Columns[column];
            result._generated[i] = new(column, result.Bind(definition.GeneratedSql!),
                table.Strict && definition.IsAnyType ? Affinity.Blob : definition.Affinity);
        }
        return result;

        bool Add(string sql,bool cached=false)
        {
            if (result._expressions.ContainsKey(sql)) return true;
            if(cached)
            {
                var templates=table.CheckProgramTemplates??=new(StringComparer.Ordinal);
                if(!templates.TryGetValue(sql,out var template))
                {
                    // Only schema-pure built-in operations are cached. Custom
                    // callbacks/collations retain the interpreter and runtime
                    // registration checks; mutable registers are never shared.
                    template=CompileTemplate(sql);templates.Add(sql,template);
                }
                if(template is null)return false;
                result._expressions.Add(sql,new(template.Program,template.Columns,template.Literal)
                    { CheckFrame = template.Program is null ? null : [] });
                return true;
            }
            var parsed = SqlParser.ParseForExecution("SELECT " + sql); int at = 1;
            var expression = ExpressionParser.Parse(parsed.Tokens, ref at);
            // Like insert.c's factorable literal registers, immutable literal
            // defaults need no per-row VM execution. Functions are never cached.
            if (expression is LiteralExpression literal)
            { result._expressions.Add(sql, new(null, [], literal.Value)); return true; }
            var program = ProjectionProgram.TryCreate([expression], table, encoding:encoding);
            if (program is null) return false;
            int[] columns = Enumerable.Range(0, program.RequiredColumns.Length).Where(i => program.RequiredColumns[i]).ToArray();
            result._expressions.Add(sql, new(program, columns, default)); result._programs.Add(program); return true;
        }
        BoundExpression? CompileTemplate(string sql)
        {
            if(table.Columns.Any(c=>(int)c.ResolvedCollation>=3))return null;
            var parsed=SqlParser.ParseForExecution("SELECT "+sql);int at=1;var expression=ExpressionParser.Parse(parsed.Tokens,ref at);
            if(!Pure(expression))return null;
            if(expression is LiteralExpression literal)return new(null,[],literal.Value);
            var program=ProjectionProgram.TryCreate([expression],table,template:true,encoding:encoding);if(program is null)return null;
            return new(program,Enumerable.Range(0,program.RequiredColumns.Length).Where(i=>program.RequiredColumns[i]).ToArray(),default);
        }
        static bool Pure(SqlExpression expression)=>expression switch
        {
            LiteralExpression or NameExpression=>true,
            BinaryExpression binary=>Pure(binary.Left)&&Pure(binary.Right),
            UnaryExpression unary=>Pure(unary.Operand),
            CollateExpression c when SchemaNames.Equal(c.Collation,"BINARY")||SchemaNames.Equal(c.Collation,"NOCASE")||SchemaNames.Equal(c.Collation,"RTRIM")=>Pure(c.Operand),
            _=>false
        };
    }
}
