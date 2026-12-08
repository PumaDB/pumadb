using PumaDB.Schema;
using PumaDB.Sql;
using PumaDB.Values;
using PumaDB.Api;

namespace PumaDB.Vm;

// Small VDBE-style register programs for ordinary projections. Complex
// expressions retain ExpressionRuntime; this never changes preparation checks.
internal sealed partial class ProjectionProgram
{
    private enum Code : byte { Copy, Add, Subtract, Multiply, Divide, Remainder, Equal, NotEqual, Less, LessEqual, Greater, GreaterEqual, Function, Concat, LiveColumn }
    private sealed record FunctionSpec(CallExpression Call,string Name,int[] Arguments,BuiltinCollation Collation)
    { internal readonly SqliteMath.Operation Math = Call.Function is null ? SqliteMath.Resolve(Name) : SqliteMath.Operation.None; }
    private sealed class FunctionFrame(FunctionSpec spec)
    {
        internal readonly FunctionSpec Spec=spec;
        internal readonly SqlValue[] Arguments=new SqlValue[spec.Arguments.Length];
        internal readonly Database.ScalarInvocationCache? Application=spec.Call.Function is null?null:new();
    }
    private Database? _database;
    private TextEncoding _schemaEncoding = TextEncoding.Utf8;
    private FunctionSpec[]? _functionSpecs;
    private FunctionFrame[]? _functions;
    internal bool HasApplicationFunctions { get; private set; }
    internal SqlRow? ReadRow;
    private BuiltinCollation[]? _comparisonCollations;
    private enum ComparisonAffinity : byte { None, LeftNumeric, RightNumeric, LeftText, RightText }
    private readonly struct Operation(Code code, int destination, int left, int right = 0,
        ComparisonAffinity affinity = ComparisonAffinity.None, ushort collation = 0)
    {
        internal readonly Code Code = code;
        internal readonly ComparisonAffinity Affinity = affinity;
        // Keep the hot instruction at 16 bytes even though connection-owned
        // collation identities are 32-bit. Custom slots belong to this program.
        internal readonly ushort Collation = collation;
        internal readonly int Destination = destination, Left = left, Right = right;
    }
    private readonly Operation[] _operations;
    private readonly (int Register, SqlValue Value)[] _constants;
    private readonly (int Register, int Parameter)[] _parameters;
    private readonly SqlValue[] _registers;
    private readonly int _registerCount;
    private readonly int _columnStart, _columnCount;
    private readonly int[] _outputs;
    private readonly bool _linearOutput, _singleScalar;
    internal bool[] RequiredColumns { get; }
    private readonly bool _rowid;
    private SqlValue[]? _output;
    internal Span<SqlValue> Columns => _registers.AsSpan(_columnStart, _columnCount);

    private ProjectionProgram(int[] outputs, int columns, int registers, Operation[] operations,
        (int, SqlValue)[] constants, (int, int)[] parameters, bool[] required, bool rowid,bool template=false)
    {
        _columnStart = outputs.Length; _columnCount = columns;
        _registerCount=registers;_registers = template?[]:new SqlValue[registers];
        _operations = operations; _constants = constants; _parameters = parameters;
        _outputs = outputs; _linearOutput = true;
        for(int i=0;i<outputs.Length;i++)if(outputs[i]!=i){_linearOutput=false;break;}
        _singleScalar = outputs.Length == 1 && operations.Length == 1 && outputs[0] == operations[0].Destination;
        RequiredColumns = required; _rowid = rowid;
        PrepareIntegerLane(template);
    }

    internal ProjectionProgram CloneRegisters()=>new(this);
    private ProjectionProgram(ProjectionProgram template)
    {
        _operations=template._operations;_constants=template._constants;_parameters=template._parameters;
        _registerCount=template._registerCount;_registers=new SqlValue[_registerCount];_columnStart=template._columnStart;_columnCount=template._columnCount;
        _outputs=template._outputs;_linearOutput=template._linearOutput;_singleScalar=template._singleScalar;
        RequiredColumns=template.RequiredColumns;_rowid=template._rowid;
        _database=template._database;_schemaEncoding=template._schemaEncoding;_functionSpecs=template._functionSpecs;_functions=CreateFunctionFrames(_functionSpecs);
        _comparisonCollations=template._comparisonCollations;
        HasApplicationFunctions=template.HasApplicationFunctions;
        _integerInputs=template._integerInputs;_integers=_integerInputs is null?null:new IntegerSlot[_registerCount];
    }

    private static FunctionFrame[]? CreateFunctionFrames(FunctionSpec[]? specs)
    {
        if(specs is null)return null;
        var frames=new FunctionFrame[specs.Length];
        for(int i=0;i<frames.Length;i++)frames[i]=new(specs[i]);
        return frames;
    }

    internal void Start(SqlValue[] bindings)
    {
        foreach (var constant in _constants) _registers[constant.Register] = _database is not null && constant.Value.Type==StorageClass.Text?constant.Value.Reencode(_database.ConnectionEncoding):constant.Value;
        foreach (var parameter in _parameters)
            _registers[parameter.Register] = (uint)(parameter.Parameter - 1) < (uint)bindings.Length ? bindings[parameter.Parameter - 1] : SqlValue.Null;
        StartIntegerLane();
        if(_database is not null && _database.Limits.ValueLength<1_000_000_000)
        {
            foreach(var constant in _constants)ExpressionRuntime.CheckLength(_database,_registers[constant.Register]);
            foreach(var parameter in _parameters)ExpressionRuntime.CheckLength(_database,_registers[parameter.Register]);
        }
    }
    internal void SetRowid(long rowid) { if (_rowid) _registers[_columnStart + _columnCount] = SqlValue.FromInteger(rowid); }

    internal SqlValue[] Evaluate()
    {
        if (_operations.Length != 0) ExecuteOperations();
        return MaterializeOutput();
    }

    // VDBE write expressions consume registers directly. No result-row array
    // is needed when the bound outputs already occupy one contiguous range.
    // Consume this span before loading or evaluating the program again.
    internal ReadOnlySpan<SqlValue> EvaluateValues()
    {
        if (_operations.Length != 0) ExecuteOperations();
        return _linearOutput ? _registers.AsSpan(0, _outputs.Length) : MaterializeOutput();
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)]
    internal ReadOnlySpan<SqlValue> ProjectRow(SqlValue[] values,long rowid)
    {
        if(_operations.Length==0 && _constants.Length==0 && _parameters.Length==0)
        {
            // A column-only SELECT reads source registers directly. Avoid
            // copying every logical table cell through a second register file.
            var output=_output??=new SqlValue[_outputs.Length];
            for(int i=0;i<output.Length;i++)
            {int column=_outputs[i]-_columnStart;output[i]=column==_columnCount?SqlValue.FromInteger(rowid):values[column];}
            return output;
        }
        values.AsSpan().CopyTo(Columns);SetRowid(rowid);return EvaluateValues();
    }

    private SqlValue[] MaterializeOutput()
    {
        SqlValue[] output = _output ??= new SqlValue[_outputs.Length];
        if (_linearOutput) _registers.AsSpan(0, output.Length).CopyTo(output);
        else for (int i = 0; i < output.Length; i++) output[i] = _registers[_outputs[i]];
        return output;
    }

    // Schema expressions need one value, not a projected result row. Load only
    // their bound inputs and return the register directly; a wide table should
    // not be copied in full for every default, CHECK or generated expression.
    internal SqlValue EvaluateScalar(SqlValue[] row, int[] columns, long rowid)
    {
        // A single generated/CHECK operation reads the caller's existing row
        // cells like VDBE register operands. Multi-operation expressions still
        // use their private register file for intermediate values.
        if (_singleScalar)
        {
            SetRowid(rowid);
            Operation operation = _operations[0];
            int leftColumn = operation.Left - _columnStart, rightColumn = operation.Right - _columnStart;
            ref readonly SqlValue left = ref (uint)leftColumn < (uint)_columnCount
                ? ref row[leftColumn] : ref _registers[operation.Left];
            ref readonly SqlValue right = ref (uint)rightColumn < (uint)_columnCount
                ? ref row[rightColumn] : ref _registers[operation.Right];
            return operation.Code switch
            {
                Code.Copy => left,
                Code.LiveColumn => ReadColumn(operation.Left),
                Code.Add => SqlValue.Add(left, right),
                Code.Subtract => SqlValue.Subtract(left, right),
                Code.Multiply => SqlValue.Multiply(left, right),
                Code.Divide => SqlValue.Divide(left, right),
                Code.Remainder => SqlValue.Remainder(left, right),
                Code.Function=>EvaluateFunction(operation.Left),
                Code.Concat=>ExpressionRuntime.ConcatOperator(_database!,left,right),
                _ => Compare(operation, left, right)
            };
        }
        foreach (int column in columns) _registers[_columnStart + column] = row[column];
        SetRowid(rowid); if (_operations.Length != 0) ExecuteOperations();
        return _registers[_outputs[0]];
    }

    private void ExecuteOperations()
    {
        if(_integers is not null && TryExecuteIntegers())return;
        foreach (Operation operation in _operations)
        {
            ref readonly SqlValue left = ref _registers[operation.Left];
            ref readonly SqlValue right = ref _registers[operation.Right];
            _registers[operation.Destination] = operation.Code switch
            {
                Code.Copy => left,
                Code.LiveColumn => ReadColumn(operation.Left),
                Code.Add => SqlValue.Add(left, right),
                Code.Subtract => SqlValue.Subtract(left, right),
                Code.Multiply => SqlValue.Multiply(left, right),
                Code.Divide => SqlValue.Divide(left, right),
                Code.Remainder => SqlValue.Remainder(left, right),
                Code.Function=>EvaluateFunction(operation.Left),
                Code.Concat=>ExpressionRuntime.ConcatOperator(_database!,left,right),
                _ => Compare(operation, left, right)
            };
        }
    }

    private SqlValue EvaluateFunction(int index)
    {
        var frame=_functions![index];var spec=frame.Spec;
        // OP_Function passes existing registers. Keep math specialization in
        // function dispatch so the shared instruction loop stays uniform.
        if(spec.Math!=SqliteMath.Operation.None && !spec.Call.ConstantFunction && spec.Arguments.Length is 1 or 2)
            return SqliteMath.Invoke(spec.Math,in _registers[spec.Arguments[0]],
                in _registers[spec.Arguments[spec.Arguments.Length==2?1:0]],spec.Arguments.Length);
        for(int i=0;i<frame.Arguments.Length;i++)frame.Arguments[i]=_registers[spec.Arguments[i]];
        return spec.Call.Function is not null
            ? EvaluateApplicationFunction(frame)
            : ExpressionRuntime.CompiledFunction(_database!,spec.Call,spec.Name,frame.Arguments,spec.Collation,spec.Math);
    }
    private SqlValue EvaluateApplicationFunction(FunctionFrame frame)
    {
        var spec=frame.Spec;
        long version=_database!.MaintenanceMutationVersion;
        var result=_database.InvokeScalarValues(spec.Call,frame.Arguments,frame.Application!);
        if(version!=_database.MaintenanceMutationVersion && ReadRow is { } row)
        {
            _database.RefreshLiveReads(row);
            row.Values.AsSpan().CopyTo(Columns);
            SetRowid(row.RowId);
            if(_rowid && row.Parts[0].NullExtended)_registers[_columnStart+_columnCount]=SqlValue.Null;
        }
        return result;
    }
    private SqlValue ReadColumn(int register)
    {
        if(ReadRow is {Parts.Length:>0} row)
            row.Parts[0].LiveRead?.ReadColumn(row.Parts[0],register-_columnStart==_columnCount?-1:register-_columnStart);
        return _registers[register];
    }
    internal void Clear() { ReadRow=null;SqlValue.ClearRegisters(_registers); if (_output is not null) SqlValue.ClearRegisters(_output);if(_functions is not null)foreach(var f in _functions)SqlValue.ClearRegisters(f.Arguments); }

    private SqlValue Compare(Operation operation, SqlValue left, SqlValue right)
    {
        // vdbe.c's comparison opcodes test the common integer pair before
        // NULL, affinity and collation. Affinity selection belongs to the
        // compiled operation, not to every execution of a CHECK or projection.
        int order;
        if (left.Type == StorageClass.Integer && right.Type == StorageClass.Integer)
            order = left.Integer.CompareTo(right.Integer);
        else
        {
            if (left.Type == StorageClass.Null || right.Type == StorageClass.Null) return SqlValue.Null;
            switch (operation.Affinity)
            {
                case ComparisonAffinity.LeftNumeric: SqlValue.ApplyAffinity(ref left, Affinity.Numeric); break;
                case ComparisonAffinity.RightNumeric: SqlValue.ApplyAffinity(ref right, Affinity.Numeric); break;
                case ComparisonAffinity.LeftText: SqlValue.ApplyAffinity(ref left, Affinity.Text); break;
                case ComparisonAffinity.RightText: SqlValue.ApplyAffinity(ref right, Affinity.Text); break;
            }
            var collation=operation.Collation<3?(BuiltinCollation)operation.Collation:_comparisonCollations![operation.Collation-3];
            order = SqlValue.Compare(left, right, collation,_database?.ConnectionEncoding??_schemaEncoding);
        }
        bool result = operation.Code switch
        {
            Code.Equal => order == 0, Code.NotEqual => order != 0,
            Code.Less => order < 0, Code.LessEqual => order <= 0,
            Code.Greater => order > 0, _ => order >= 0,
        };
        return SqlValue.FromInteger(result ? 1 : 0);
    }

    internal static ProjectionProgram? TryCreate(SqlExpression[] expressions, TableDefinition? table,bool template=false,Database? database=null,TextEncoding encoding=TextEncoding.Utf8,
        Dictionary<SqlExpression,IndexedValueExpression>? stored=null,int inputColumns=0)
    {
        if(table is not null && stored is null)
        {
            bool names=true;foreach(var expression in expressions)if(expression is not NameExpression){names=false;break;}
            if(names)return ColumnProjection(expressions,table,template);
        }
        List<Operation> operations = [];
        List<(int, SqlValue)> constants = [];
        List<(int, int)> parameters = [];
        List<FunctionSpec>? functions=null;
        List<BuiltinCollation>? comparisonCollations=null;
        int columns = stored is null?table?.Columns.Count??0:inputColumns;
        bool[] required = new bool[columns]; bool rowid = false;
        int[] outputs = new int[expressions.Length];
        SqlRow? metadata = null;
        int next = expressions.Length + columns + (table is null ? 0 : 1);
        int firstTemporary=next;Stack<int>? free=null;
        bool captureReads=database?.HasCustomFunctions==true && Array.Exists(expressions,ApplicationCall);
        for (int i = 0; i < expressions.Length; i++)
        {
            if (!captureReads && expressions[i] is NameExpression name && Column(name) is int ordinal && ordinal >= 0)
                outputs[i] = expressions.Length + ordinal;
            else if(stored is not null && stored.TryGetValue(expressions[i],out var indexed))
            {required[indexed.Ordinal]=true;outputs[i]=expressions.Length+indexed.Ordinal;}
            else { outputs[i] = i; if (!Emit(expressions[i], i)) return null; }
        }
        var specs=functions?.ToArray();
        return new(outputs, columns, next, operations.ToArray(), constants.ToArray(), parameters.ToArray(), required, rowid,template)
        {_database=database,_schemaEncoding=encoding,_functionSpecs=specs,_functions=template?null:CreateFunctionFrames(specs),_comparisonCollations=comparisonCollations?.ToArray(),HasApplicationFunctions=captureReads};

        static bool ApplicationCall(SqlExpression expression)=>expression switch
        {
            CallExpression call=>call.Function is not null || call.Arguments.Any(ApplicationCall),
            BinaryExpression binary=>ApplicationCall(binary.Left) || ApplicationCall(binary.Right),
            CollateExpression collate=>ApplicationCall(collate.Operand),
            _=>false
        };

        bool Emit(SqlExpression expression, int target)
        {
        Restart:
            // sqlite3IndexedExprLookup supplies an existing input register.
            // Keep the original AST for affinity, collation and public names,
            // while compiling enclosing functions through the normal program.
            if(stored is not null && stored.TryGetValue(expression,out var indexed))
            {required[indexed.Ordinal]=true;operations.Add(new(Code.Copy,target,expressions.Length+indexed.Ordinal));return true;}
            switch (expression)
            {
                case LiteralExpression literal:
                    constants.Add((target,encoding!=TextEncoding.Utf8 && literal.Value.Type==StorageClass.Text?literal.Value.Reencode(encoding):literal.Value));return true;
                case ParameterExpression parameter: parameters.Add((target, parameter.Index)); return true;
                case NameExpression name when Column(name) is int ordinal && ordinal >= 0:
                    operations.Add(new(captureReads?Code.LiveColumn:Code.Copy, target, expressions.Length + ordinal)); return true;
                // COLLATE affects the enclosing comparison's metadata, not
                // the value register. Walk postfix chains without recursion;
                // still check each node for a covering-index substitution.
                case CollateExpression collate: expression = collate.Operand; goto Restart;
                case CallExpression call when database is not null && (ExpressionRuntime.CanCompileFunction(call) || call.Function is {Scalar:not null} && call.VirtualFunction is null && !call.IsWindow && call.Window.Count==0):
                    var arguments=new int[call.Arguments.Count];for(int i=0;i<arguments.Length;i++){arguments[i]=Source(call.Arguments[i]);if(arguments[i]<0)return false;}
                    string functionName=call.Name.ToLowerInvariant();var functionCollation=BuiltinCollation.Binary;
                    // OP_CollSeq is emitted only for functions that use a
                    // collation. Other scalar calls need no copied argument AST
                    // or metadata row; preparation templates need no live frames.
                    if(call.Function is null && functionName is "min" or "max" or "nullif")
                    {
                        if(table is not null)metadata??=SqlRow.Single(table,0,[]);
                        var normalized=call with{Arguments=call.Arguments.Select(Unqualify).ToArray()};
                        functionCollation=ExpressionRuntime.FunctionCollation(normalized,metadata);
                    }
                    functions??=[];operations.Add(new(Code.Function,target,functions.Count));functions.Add(new(call,functionName,arguments,functionCollation));for(int i=0;i<arguments.Length;i++)Release(arguments[i],call.Arguments[i]);return true;
                case BinaryExpression {Operator:"->" or "->>"} binary when database is not null:
                    return Emit(new CallExpression(binary.Operator,[binary.Left,binary.Right]),target);
                case BinaryExpression {Operator:"||"} binary when database is not null:
                    int first=Source(binary.Left),second=Source(binary.Right);if(first<0 || second<0)return false;operations.Add(new(Code.Concat,target,first,second));Release(first,binary.Left);Release(second,binary.Right);return true;
                case BinaryExpression { Operator: "+" or "-" or "*" or "/" or "%" } binary:
                    int left = Source(binary.Left), right = Source(binary.Right);
                    if (left < 0 || right < 0) return false;
                    Code code = binary.Operator switch { "+" => Code.Add, "-" => Code.Subtract, "*" => Code.Multiply, "/" => Code.Divide, _ => Code.Remainder };
                    operations.Add(new(code, target, left, right));Release(left,binary.Left);Release(right,binary.Right); return true;
                case BinaryExpression { Operator: "=" or "==" or "!=" or "<>" or "<" or "<=" or ">" or ">=" } binary:
                    int lhs = Source(binary.Left), rhs = Source(binary.Right);
                    if (lhs < 0 || rhs < 0) return false;
                    if (table is not null) metadata ??= SqlRow.Single(table, 0, []);
                    Code comparison = binary.Operator switch
                    {
                        "=" or "==" => Code.Equal, "!=" or "<>" => Code.NotEqual,
                        "<" => Code.Less, "<=" => Code.LessEqual, ">" => Code.Greater, _ => Code.GreaterEqual,
                    };
                    SqlExpression leftMetadata = Unqualify(binary.Left), rightMetadata = Unqualify(binary.Right);
                    var collation=ExpressionRuntime.ComparisonCollation(leftMetadata,rightMetadata,metadata);
                    int slot=(int)collation;
                    if(slot>=3)
                    {
                        comparisonCollations??=[];int index=comparisonCollations.IndexOf(collation);
                        if(index<0){index=comparisonCollations.Count;if(index>ushort.MaxValue-3)return false;comparisonCollations.Add(collation);}
                        slot=index+3;
                    }
                    operations.Add(new(comparison, target, lhs, rhs, BindComparisonAffinity(
                        ExpressionRuntime.AffinityOf(leftMetadata, metadata), ExpressionRuntime.AffinityOf(rightMetadata, metadata)),
                        (ushort)slot));
                    Release(lhs,binary.Left);Release(rhs,binary.Right);return true;
                default: return false;
            }
        }
        int Source(SqlExpression expression)
        {
            // OP_Column captures a value when its expression is evaluated.
            // A later callback may restore the live source registers, but
            // already-evaluated arguments and result columns keep that value.
            if (!captureReads && expression is NameExpression name && Column(name) is int ordinal && ordinal >= 0) return expressions.Length + ordinal;
            if(stored is not null && stored.TryGetValue(expression,out var indexed))
            {required[indexed.Ordinal]=true;return expressions.Length+indexed.Ordinal;}
            if(expression is BinaryExpression {Operator:"+" or "-" or "*" or "/" or "%"} binary)
            {
                int left=Source(binary.Left),right=Source(binary.Right);if(left<0 || right<0)return -1;
                Release(left,binary.Left);Release(right,binary.Right);int result=free is not null && free.TryPop(out int reused)?reused:next++;
                Code code=binary.Operator switch{"+"=>Code.Add,"-"=>Code.Subtract,"*"=>Code.Multiply,"/"=>Code.Divide,_=>Code.Remainder};
                operations.Add(new(code,result,left,right));return result;
            }
            int target = expression is BinaryExpression or CallExpression && free is not null && free.TryPop(out int available)?available:next++; return Emit(expression, target) ? target : -1;
        }
        void Release(int register,SqlExpression expression)
        {
            if(register<firstTemporary)return;
            // Source describes the register's lifetime directly. Scanning every
            // constant/binding for every release made long preparation quadratic.
            while(expression is CollateExpression collate)expression=collate.Operand;
            if(expression is LiteralExpression or ParameterExpression)return;
            (free??=[]).Push(register);
        }
        int Column(NameExpression name)
        {
            if (table is null) return -1;
            int ordinal = name.ColumnIn(table);
            if (ordinal >= 0) { required[ordinal] = true; return ordinal; }
            if (!table.WithoutRowid && (SchemaNames.Equal(name.Parts[^1], "rowid") || SchemaNames.Equal(name.Parts[^1], "oid") ||
                SchemaNames.Equal(name.Parts[^1], "_rowid_"))) { rowid = true; return columns; }
            return -1;
        }
        // Resolution already proved these names belong to this one source;
        // metadata must also recognize user aliases, not just the table name.
        static SqlExpression Unqualify(SqlExpression expression) => expression switch
        {
            NameExpression name when name.Parts.Count > 1 => new NameExpression([name.Parts[^1]]),
            BinaryExpression binary => binary with { Left = Unqualify(binary.Left), Right = Unqualify(binary.Right) },
            CollateExpression collate => collate with { Operand = Unqualify(collate.Operand) },
            UnaryExpression unary=>unary with{Operand=Unqualify(unary.Operand)},
            CastExpression cast=>cast with{Operand=Unqualify(cast.Operand)},
            _ => expression,
        };
    }

    private static ProjectionProgram? ColumnProjection(SqlExpression[] expressions,TableDefinition table,bool template)
    {
        int count=table.Columns.Count;var required=new bool[count];var outputs=new int[expressions.Length];bool rowid=false;
        for(int i=0;i<expressions.Length;i++)
        {
            var expression=(NameExpression)expressions[i];string name=expression.Parts[^1];int column=expression.ColumnIn(table);
            if(column>=0)required[column]=true;
            else if(!table.WithoutRowid && (SchemaNames.Equal(name,"rowid") || SchemaNames.Equal(name,"oid") || SchemaNames.Equal(name,"_rowid_"))){column=count;rowid=true;}
            else return null;
            outputs[i]=expressions.Length+column;
        }
        return new(outputs,count,expressions.Length+count+1,[],[],[],required,rowid,template);
    }

    private static ComparisonAffinity BindComparisonAffinity(Affinity? left, Affinity? right)
    {
        static bool Numeric(Affinity? affinity) => affinity is Affinity.Integer or Affinity.Numeric or Affinity.Real;
        if (Numeric(left) && !Numeric(right)) return ComparisonAffinity.RightNumeric;
        if (Numeric(right) && !Numeric(left)) return ComparisonAffinity.LeftNumeric;
        if (left == Affinity.Text && right is null) return ComparisonAffinity.RightText;
        if (right == Affinity.Text && left is null) return ComparisonAffinity.LeftText;
        return ComparisonAffinity.None;
    }
}
