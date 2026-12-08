using PumaDB.Schema;
using PumaDB.Core;
using PumaDB.Sql;
using PumaDB.Values;

namespace PumaDB.Vm;

// Immutable operands for the general query pipeline. Like expr.c/OP_Column and
// the VDBE comparison instructions, resolve columns, affinity and collation at
// preparation. Unsupported expressions keep the interpreter (including its
// lazy function/subquery evaluation); no writable cells are shared by queries.
internal abstract class BoundExpression
{
    internal abstract SqlValue Evaluate(SqlRow row, SqlValue[] bindings);
    internal virtual bool? Truth(SqlRow row,SqlValue[] bindings)=>ExpressionRuntime.Truth(Evaluate(row,bindings));

    // Fused single-source consumers have one fixed row layout. Prove a plain
    // column once, instead of repeating alias/identity resolution per input.
    internal virtual int SingleColumn(SqlRow metadata) => -1;
    internal virtual bool TryConstant(SqlValue[] bindings, out SqlValue value) { value=default;return false; }

    internal static BoundExpression? TryCreate(SqlExpression expression, SqlRow metadata, int[]? indexColumns = null,TextEncoding encoding=TextEncoding.Utf8,bool fixedLayout=false,PumaDB.Api.Database? database=null)
    {
        PreparationDiagnostics.Count("bound-expression-visits");
        switch (expression)
        {
            case LiteralExpression literal: return new Constant(literal.Value.Type==StorageClass.Text?literal.Value.Reencode(encoding):literal.Value);
            case ParameterExpression parameter: return new Parameter(parameter.Index - 1);
            case IndexedValueExpression indexed: return new StoredIndexValue(indexed);
            case NameExpression name:
                int depth = 0;
                for (SqlRow? scope = metadata; scope is not null; scope = scope.Outer, depth++)
                {
                    Column? result = null;
                    for (int i = 0; i < scope.Parts.Length; i++)
                    {
                        var part = scope.Parts[i];
                        if (name.Parts.Count > 1 ? !SchemaNames.Equal(name.Parts[^2], part.Alias) : part.Alias == "excluded") continue;
                        int column = name.ColumnIn(part.Table);
                        if (column < 0 && (part.Table.WithoutRowid || !(SchemaNames.Equal(name.Parts[^1], "rowid") ||
                            SchemaNames.Equal(name.Parts[^1], "oid") || SchemaNames.Equal(name.Parts[^1], "_rowid_")))) continue;
                        if (result is not null) return null;
                        result = new Column(name, part.Table, part.Alias, i, column, depth, fixedLayout && depth==0);
                    }
                    if (result is not null) return indexColumns is null ? result : result.BindIndex(indexColumns);
                }
                return null;
            case CollateExpression collate: return TryCreate(collate.Operand, metadata, indexColumns,encoding,fixedLayout,database);
            // OP_Once keeps a deterministic builtin's value in execution
            // registers. Use the existing statement cache lazily: preparation
            // must not evaluate it, nor may a borrowed row reach an application
            // callback or correlated argument through this path.
            case CallExpression call when database is not null && NonRetainingConstant(call):
                return new Interpreted(database,call);
            case UnaryExpression unary:
                if(unary is {Operator:"-",Operand:LiteralExpression {Value.Type:StorageClass.Real} real})
                    return new Constant(SqlValue.FromReal(-real.Value.Real));
                if (TryCreate(unary.Operand, metadata, indexColumns,encoding,fixedLayout,database) is not { } operand) return null;
                return unary.Operator switch
                {
                    "+" => operand,
                    "-" or "NOT" or "ISNULL" or "NOTNULL" or "~" => new Unary(unary.Operator, operand),
                    _ => null
                };
            // Unsupported operators use the interpreter. Do not recursively
            // allocate operands that this binder will immediately discard.
            case BinaryExpression { Operator: "+" or "-" or "*" or "/" or "%" or "AND" or "OR" or
                "=" or "==" or "!=" or "<>" or "<" or "<=" or ">" or ">=" or "IS" or "IS NOT" } binary:
                if (TryCreate(binary.Left, metadata, indexColumns,encoding,fixedLayout,database) is not { } left || TryCreate(binary.Right, metadata, indexColumns,encoding,fixedLayout,database) is not { } right) return null;
                return binary.Operator switch
                {
                    "+" or "-" or "*" or "/" or "%" => right is Constant constant ? new ArithmeticConstant(binary.Operator[0],left,constant.Value) : new Arithmetic(binary.Operator[0], left, right),
                    "AND" or "OR" => new Logical(binary.Operator == "AND", left, right),
                    "=" or "==" or "!=" or "<>" or "<" or "<=" or ">" or ">=" or "IS" or "IS NOT" =>
                        right is Constant comparisonConstant ? new ComparisonConstant(left,comparisonConstant.Value,new ComparisonInfo(binary.Operator,binary.Left,binary.Right,metadata,encoding)) :
                        new Comparison(left, right, new ComparisonInfo(binary.Operator, binary.Left, binary.Right, metadata,encoding)),
                    _ => null
                };
            case BetweenExpression between:
                if (TryCreate(between.Operand, metadata, indexColumns,encoding,fixedLayout,database) is not { } value || TryCreate(between.Lower, metadata, indexColumns,encoding,fixedLayout,database) is not { } lower ||
                    TryCreate(between.Upper, metadata, indexColumns,encoding,fixedLayout,database) is not { } upper) return null;
                return new Between(value, lower, upper, between.Negated,
                    new ComparisonInfo(">=", between.Operand, between.Lower, metadata,encoding),
                    new ComparisonInfo("<=", between.Operand, between.Upper, metadata,encoding));
            case InExpression {Query:null} included:
                if(TryCreate(included.Operand,metadata,indexColumns,encoding,fixedLayout,database) is not { } member)return null;
                var candidates=new BoundExpression[included.Values.Count];
                for(int i=0;i<candidates.Length;i++)
                {if(TryCreate(included.Values[i],metadata,indexColumns,encoding,fixedLayout,database) is not { } candidate)return null;candidates[i]=candidate;}
                return new InList(member,candidates,included.Negated,ExpressionRuntime.AffinityOf(included.Operand,metadata),ExpressionRuntime.CollationOf(included.Operand,metadata),encoding);
            default: return null;
        }
    }

    internal static bool NonRetainingConstant(SqlExpression expression)=>expression switch
    {
        LiteralExpression or ParameterExpression=>true,
        UnaryExpression unary=>NonRetainingConstant(unary.Operand),
        BinaryExpression binary when binary.Operator is not ("->" or "->>")=>
            NonRetainingConstant(binary.Left)&&NonRetainingConstant(binary.Right),
        CallExpression {ConstantFunction:true,Function:null,VirtualFunction:null,IsWindow:false} call=>
            call.FunctionInfo is {Scalar:true,Deterministic:true} && call.Arguments.All(NonRetainingConstant),
        _=>false
    };

    private sealed class Constant(SqlValue value) : BoundExpression
    {
        internal readonly SqlValue Value=value;
        internal override SqlValue Evaluate(SqlRow row, SqlValue[] bindings) => Value;
        internal override bool TryConstant(SqlValue[] bindings,out SqlValue result){result=Value;return true;}
    }
    private sealed class Parameter(int index) : BoundExpression
    {
        internal override SqlValue Evaluate(SqlRow row, SqlValue[] bindings) => (uint)index < (uint)bindings.Length ? bindings[index] : SqlValue.Null;
        internal override bool TryConstant(SqlValue[] bindings,out SqlValue result)
        {result=(uint)index<(uint)bindings.Length?bindings[index]:SqlValue.Null;return true;}
    }
    internal static BoundExpression Interpret(PumaDB.Api.Database db,SqlExpression expression)=>new Interpreted(db,expression);
    private sealed class Interpreted(PumaDB.Api.Database db,SqlExpression expression):BoundExpression
    {
        internal override SqlValue Evaluate(SqlRow row,SqlValue[] bindings)=>ExpressionRuntime.Evaluate(db,expression,row,bindings);
    }
    private sealed class StoredIndexValue(IndexedValueExpression expression):BoundExpression
    {
        internal override SqlValue Evaluate(SqlRow row,SqlValue[] bindings)=>ReadIndexedValue(row,expression);
        internal override int SingleColumn(SqlRow metadata)=>metadata.Parts.Length==1 &&
            ReferenceEquals(metadata.Parts[0].Table,expression.Table) && SchemaNames.Equal(metadata.Parts[0].Alias,expression.Alias)?expression.Ordinal:-1;
    }
    internal static SqlValue ReadIndexedValue(SqlRow row,IndexedValueExpression expression)
    {
        for(var scope=row;scope is not null;scope=scope.Outer)
            foreach(var part in scope.Parts)
                if(ReferenceEquals(part.Table,expression.Table) && SchemaNames.Equal(part.Alias,expression.Alias))
                    return part.NullExtended || part.Values.Length<=expression.Ordinal?SqlValue.Null:part.Values[expression.Ordinal];
        throw new EngineException(ResultCode.Internal,"Missing covering expression input.");
    }
    private sealed class Column(NameExpression name, TableDefinition table, string alias, int index, int ordinal, int depth, bool fixedLayout) : BoundExpression
    {
        internal override int SingleColumn(SqlRow metadata)=>depth==0 && index==0 && metadata.Parts.Length==1 && Matches(metadata.Parts[0])?ordinal:-1;
        internal BoundExpression? BindIndex(int[] columns)
        {
            if(depth!=0 || index!=0)return null;
            int cell=ordinal<0?columns.Length-1:Array.IndexOf(columns,ordinal);
            return cell<0?null:new IndexColumn(cell,ordinal>=0 && table.Columns[ordinal].Affinity==Affinity.Real);
        }
        internal override SqlValue Evaluate(SqlRow row, SqlValue[] bindings)
        {
            // Preparation proved the source/loop layout. A joined prefix
            // retains those positions; outer-scope operands never use this.
            if (fixedLayout) return Read(row.Parts[index]);
            SqlRow? scope = row;
            for (int i = 0; i < depth; i++) scope = scope?.Outer;
            if (scope is not null)
            {
                // Join reordering and partial outer-loop contexts can change
                // the part position. Identity/alias checks keep the bound
                // ordinal valid without another schema/name lookup.
                if ((uint)index < (uint)scope.Parts.Length && Matches(scope.Parts[index])) return Read(scope.Parts[index]);
                for (int i = 0; i < scope.Parts.Length; i++) if (Matches(scope.Parts[i])) return Read(scope.Parts[i]);
            }
            return row.Resolve(name.Parts);
        }
        private bool Matches(RowPart part) => ReferenceEquals(part.Table, table) && SchemaNames.Equal(part.Alias, alias);
        private SqlValue Read(RowPart part)
        {part.LiveRead?.ReadColumn(part,ordinal);return ordinal >= 0 ? part.Values[ordinal] : part.NullExtended ? SqlValue.Null : SqlValue.FromInteger(part.RowId);}
    }
    // OP_Column can read an indexed table column without first positioning
    // the table cursor. This row is private decode scratch, never published.
    private sealed class IndexColumn(int ordinal,bool real) : BoundExpression
    {
        internal override int SingleColumn(SqlRow metadata)=>real?-1:ordinal;
        internal override SqlValue Evaluate(SqlRow row,SqlValue[] bindings)
        {
            var value=row.Values[ordinal];
            return real && value.Type==StorageClass.Integer?SqlValue.FromReal(value.Integer):value;
        }
    }
    private sealed class Unary(string op, BoundExpression operand) : BoundExpression
    {
        internal override SqlValue Evaluate(SqlRow row, SqlValue[] bindings)
        {
            SqlValue value = operand.Evaluate(row, bindings);
            return op switch
            {
                "-" => SqlValue.Subtract(SqlValue.FromInteger(0), value),
                "~" => value.Type == StorageClass.Null ? SqlValue.Null : SqlValue.FromInteger(~value.ToInteger()),
                "ISNULL" => Boolean(value.Type == StorageClass.Null),
                "NOTNULL" => Boolean(value.Type != StorageClass.Null),
                _ => Boolean(!ExpressionRuntime.Truth(value))
            };
        }
    }
    private sealed class Arithmetic(char op, BoundExpression left, BoundExpression right) : BoundExpression
    {
        internal override SqlValue Evaluate(SqlRow row, SqlValue[] bindings)
        {
            SqlValue a = left.Evaluate(row, bindings), b = right.Evaluate(row, bindings);
            return op switch { '+' => SqlValue.Add(a, b), '-' => SqlValue.Subtract(a, b), '*' => SqlValue.Multiply(a, b), '/' => SqlValue.Divide(a, b), _ => SqlValue.Remainder(a, b) };
        }
    }
    private sealed class Logical(bool and, BoundExpression left, BoundExpression right) : BoundExpression
    {
        internal override SqlValue Evaluate(SqlRow row,SqlValue[] bindings)=>Boolean(Truth(row,bindings));
        internal override bool? Truth(SqlRow row, SqlValue[] bindings)
        {
            bool? a = left.Truth(row, bindings);
            if (and ? a == false : a == true) return a;
            bool? b = right.Truth(row, bindings);
            return and ? a & b : a | b;
        }
    }
    private sealed class ArithmeticConstant(char op,BoundExpression left,SqlValue right):BoundExpression
    {
        internal override SqlValue Evaluate(SqlRow row,SqlValue[] bindings)
        {
            var a=left.Evaluate(row,bindings);
            return op switch {'+'=>SqlValue.Add(a,right),'-'=>SqlValue.Subtract(a,right),'*'=>SqlValue.Multiply(a,right),'/'=>SqlValue.Divide(a,right),_=>SqlValue.Remainder(a,right)};
        }
    }
    private readonly struct ComparisonInfo
    {
        private readonly byte _op;
        private readonly Affinity? _leftAffinity, _rightAffinity;
        private readonly BuiltinCollation _collation;
        private readonly TextEncoding _encoding;
        internal ComparisonInfo(string op, SqlExpression left, SqlExpression right, SqlRow metadata,TextEncoding encoding)
        {
            _op = op switch { "=" or "==" => 0, "!=" or "<>" => 1, "<" => 2, "<=" => 3, ">" => 4, ">=" => 5, "IS" => 6, _ => 7 };
            _leftAffinity = ExpressionRuntime.AffinityOf(left, metadata); _rightAffinity = ExpressionRuntime.AffinityOf(right, metadata);
            _collation = ExpressionRuntime.ComparisonCollation(left, right, metadata);_encoding=encoding;
        }
        internal bool? Compare(SqlValue left, SqlValue right)
        {
            int order;
            if (left.Type == StorageClass.Integer && right.Type == StorageClass.Integer) order = left.Integer.CompareTo(right.Integer);
            else
            {
                if (left.Type == StorageClass.Null || right.Type == StorageClass.Null)
                    return _op >= 6 ? (left.Type == right.Type) == (_op == 6) : null;
                ExpressionRuntime.ApplyComparisonAffinity(ref left, ref right, _leftAffinity, _rightAffinity);
                order = SqlValue.Compare(left, right, _collation,_encoding);
            }
            return _op switch { 0 or 6 => order == 0, 1 or 7 => order != 0, 2 => order < 0, 3 => order <= 0, 4 => order > 0, _ => order >= 0 };
        }
    }
    private sealed class Comparison(BoundExpression left, BoundExpression right, ComparisonInfo comparison) : BoundExpression
    {
        internal override SqlValue Evaluate(SqlRow row, SqlValue[] bindings) => Boolean(Truth(row,bindings));
        internal override bool? Truth(SqlRow row,SqlValue[] bindings)=>comparison.Compare(left.Evaluate(row,bindings),right.Evaluate(row,bindings));
    }
    private sealed class ComparisonConstant(BoundExpression left,SqlValue right,ComparisonInfo comparison):BoundExpression
    {
        internal override SqlValue Evaluate(SqlRow row,SqlValue[] bindings)=>Boolean(Truth(row,bindings));
        internal override bool? Truth(SqlRow row,SqlValue[] bindings)=>comparison.Compare(left.Evaluate(row,bindings),right);
    }
    private sealed class Between(BoundExpression value, BoundExpression lower, BoundExpression upper, bool negated, ComparisonInfo low, ComparisonInfo high) : BoundExpression
    {
        internal override SqlValue Evaluate(SqlRow row, SqlValue[] bindings)
        {
            SqlValue operand = value.Evaluate(row, bindings);
            bool? result = low.Compare(operand, lower.Evaluate(row, bindings)) & high.Compare(operand, upper.Evaluate(row, bindings));
            return Boolean(negated ? !result : result);
        }
    }
    private sealed class InList(BoundExpression operand,BoundExpression[] candidates,bool negated,Affinity? affinity,BuiltinCollation collation,TextEncoding encoding):BoundExpression
    {
        internal override SqlValue Evaluate(SqlRow row,SqlValue[] bindings)
        {
            SqlValue left=operand.Evaluate(row,bindings);bool unknown=false;
            foreach(var candidate in candidates)
            {
                SqlValue right=candidate.Evaluate(row,bindings);
                if(left.Type==StorageClass.Null || right.Type==StorageClass.Null){unknown=true;continue;}
                bool equal;
                if(affinity!=Affinity.Text && left.Type==StorageClass.Integer && right.Type==StorageClass.Integer)equal=left.Integer==right.Integer;
                else
                {
                    if(affinity is { } applied)SqlValue.ApplyAffinity(ref right,applied is Affinity.Integer or Affinity.Real?Affinity.Numeric:applied);
                    equal=SqlValue.Compare(left,right,collation,encoding)==0;
                }
                if(equal)return Boolean(!negated);
            }
            return unknown?SqlValue.Null:Boolean(negated);
        }
    }
    private static SqlValue Boolean(bool? value) => value.HasValue ? SqlValue.FromInteger(value.Value ? 1 : 0) : SqlValue.Null;
}
