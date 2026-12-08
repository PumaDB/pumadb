using System.Buffers;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Schema;
using PumaDB.Sql;
using PumaDB.Values;

namespace PumaDB.Vm;

/// <summary>Managed expression operations over unboxed SQL cells. No native execution dependency.</summary>
internal static partial class ExpressionRuntime
{
    internal static SqlValue Evaluate(Database db,SqlExpression expr,SqlRow? row,SqlValue[] bindings,IReadOnlyList<SqlRow>? group=null)
    {
        if(expr is not CallExpression && row?.AggregateValues is { } keys && keys.TryGetValue(expr,out var grouped))return grouped;
        if(row?.OmittedExpressions?.Contains(expr)==true) return SqlValue.FromInteger(1);
        group ??= row?.Group;
        // Keep recursive scalar operators out of the general switch's large
        // frame. SQLite's expression limit also applies on small Windows stacks.
        if (expr is BinaryExpression binary)
        {
            if (ValueOperator(binary.Operator) && (binary.Left is BinaryExpression || binary.Right is BinaryExpression))
                return ValueBinary(db,binary,row,bindings,group);
            return Binary(db,binary,row,bindings,group);
        }
        if (expr is UnaryExpression unary) return Unary(db,unary,row,bindings,group);
        if (expr is LikeExpression like) return Like(db,like,row,bindings,group);
        return EvaluateCore(db,expr,row,bindings,group);
    }

    private static SqlValue EvaluateCore(Database db,SqlExpression expr,SqlRow? row,SqlValue[] bindings,IReadOnlyList<SqlRow>? group)
    {
        SqlValue Eval(SqlExpression e) => Evaluate(db,e,row,bindings,group);
        switch(expr)
        {
            case LiteralExpression literal: return CheckLength(db,literal.Value.Type==StorageClass.Text?literal.Value.Reencode(db.ConnectionEncoding):literal.Value);
            case ParameterExpression parameter: return parameter.Index > 0 && parameter.Index <= bindings.Length ? bindings[parameter.Index-1] : SqlValue.Null;
            case IndexedValueExpression indexed: return row is null?SqlValue.Null:BoundExpression.ReadIndexedValue(row,indexed);
            case MutationRowidExpression identity:
                if(row is not null)foreach(var part in row.Parts)
                    if(ReferenceEquals(part.Table,identity.Table) && SchemaNames.Equal(part.Alias,identity.Alias))
                        return part.NullExtended?SqlValue.Null:SqlValue.FromInteger(part.RowId);
                throw new EngineException(ResultCode.Internal,"Missing UPDATE FROM target identity.");
            case NameExpression name:
                if(name.Parts.Count>=2 && SchemaNames.Equal(name.Parts[^2],"old")) return db.TriggerOld?.Resolve([name.Parts[^1]]) ?? throw Error("no such column: old."+name.Parts[^1]);
                if(name.Parts.Count>=2 && SchemaNames.Equal(name.Parts[^2],"new")) return db.TriggerNew?.Resolve([name.Parts[^1]]) ?? throw Error("no such column: new."+name.Parts[^1]);
                if(row is not null)
                {
                    try { return row.Resolve(name.Parts); }
                    catch(EngineException e) when(e.Message.StartsWith("no such column:",StringComparison.Ordinal) && BooleanName(name,out _)) { }
                }
                if(BooleanName(name,out bool boolean)) return Boolean(boolean);
                throw Error("no such column: "+string.Join('.',name.Parts));
            case CastExpression cast: return Eval(cast.Operand).Cast(SqliteAffinity.FromDeclaration(Encoding.UTF8.GetBytes(cast.TypeName)),db.ConnectionEncoding);
            case CollateExpression collate: _=collate.ResolvedCollation; return Eval(collate.Operand);
            case BetweenExpression between:
                var operand=Vector(db,between.Operand,row,bindings,group);
                bool? lower=CompareVectors(db,between.Operand,between.Lower,">=",row,operand,Vector(db,between.Lower,row,bindings,group));
                bool? upper=CompareVectors(db,between.Operand,between.Upper,"<=",row,operand,Vector(db,between.Upper,row,bindings,group));
                bool? within=And(lower,upper); return Boolean(between.Negated?Negate(within):within);
            case InExpression included:
                if(included.Values.Count==0 && included.Query is null)return Boolean(included.Negated);
                if(included.Query is { } inQuery && SqlSemanticValidator.TryGetQuery(inQuery,out var inPlan))
                    return QueryIn(db,included,inPlan!,row,bindings,group);
                var left=Vector(db,included.Operand,row,bindings,group); bool? match=false;
                var queryValues=included.Query is null?null:Query(db,included.Query,row,bindings);
                int candidateCount=queryValues?.Count??included.Values.Count;
                for(int candidateIndex=0;candidateIndex<candidateCount;candidateIndex++)
                {
                    var candidate=queryValues is null?Vector(db,included.Values[candidateIndex],row,bindings,group):new ValueVector(queryValues[candidateIndex]);
                    if(candidate.Length!=left.Length) throw Error("row value misused");
                    bool? equal=true;
                    for(int n=0;n<left.Length;n++)
                    {
                        var l=left[n]; var r=candidate[n];
                        // Explicit IN lists have no RHS affinity; the LHS still applies its own affinity.
                        SqlExpression source=VectorField(included.Operand,n,left.Length);
                        var rhs=included.Query is null?null:QueryField(included.Query,n);
                        if(rhs is not null)ApplyComparisonAffinity(ref l,ref r,AffinityOf(source,row),AffinityOf(rhs,row));
                        else if(AffinityOf(source,row) is Affinity affinity) r=r.ApplyAffinity(affinity is Affinity.Integer or Affinity.Real ? Affinity.Numeric:affinity);
                        equal=And(equal,l.Type==StorageClass.Null || r.Type==StorageClass.Null?null:SqlValue.Compare(l,r,rhs is null?CollationOf(source,row):ComparisonCollation(source,rhs,row),db.ConnectionEncoding)==0);
                    }
                    if(equal==true) { match=true; break; }
                    if(equal is null) match=null;
                }
                return Boolean(included.Negated?Negate(match):match);
            case CaseExpression choice:
                ValueVector caseOperand=choice.Operand is null?default:Vector(db,choice.Operand,row,bindings,group);
                for(int armIndex=0;armIndex<choice.Arms.Count;armIndex++)
                {
                    var arm=choice.Arms[armIndex];
                    bool? yes=choice.Operand is null?Truth(Eval(arm.When)):CompareVectors(db,choice.Operand,arm.When,"=",row,caseOperand,Vector(db,arm.When,row,bindings,group));
                    if(yes==true) return Eval(arm.Then);
                }
                return choice.Else is null?SqlValue.Null:Eval(choice.Else);
            case CallExpression call: return Function(db,call,row,bindings,group);
            case SubqueryExpression subquery:
                var rows=Query(db,subquery,row,bindings,first:true); if(rows.Count==0) return SqlValue.Null;
                if(rows[0].Length!=1) throw Error("sub-select returns "+rows[0].Length+" columns - expected 1"); return rows[0][0];
            case RowValueElementExpression element:
                return Vector(db,element.Operand,row,bindings,group)[element.Index];
            case ExistsExpression exists: return Boolean(Query(db,exists.Query,row,bindings,first:true,exists:true).Count>0);
            case RaiseExpression raise:
                if(db.TriggerDepth==0) throw Error("RAISE() may only be used within a trigger-program");
                string message=raise.Message is null?"":Eval(raise.Message).GetText();
                throw new EngineException(ResultCode.ConstraintTrigger,raise.Action=="IGNORE"?"RAISE(IGNORE)":message) { Data = { [RowConstraints.ConflictActionDataKey] = Enum.Parse<ConflictAction>(raise.Action,true) } };
            case RowExpression: throw Error("row value misused");
            default: throw Error("unsupported expression");
        }
    }

    internal static Dictionary<string,SqlValue> EvaluateAssignments(Database db,IReadOnlyDictionary<string,SqlExpression> assignments,SqlRow row,SqlValue[] bindings)
    {
        var values=new Dictionary<string,SqlValue>(SchemaNames.Comparer);
        Dictionary<SqlExpression,SqlValue[]>? tuples=null;
        foreach(var assignment in assignments)
        {
            if(assignment.Value is RowValueElementExpression element)
            {
                tuples??=new(ReferenceEqualityComparer.Instance);
                if(!tuples.TryGetValue(element.Operand,out var tuple))
                {
                    if(element.Operand is SubqueryExpression subquery)
                    {
                        var result=Query(db,subquery,row,bindings,first:true);
                        tuple=result.Count==0?new SqlValue[element.Count]:result[0];
                    }
                    else tuple=Vector(db,element.Operand,row,bindings,null).ToArray();
                    if(tuple.Length!=element.Count) throw Error($"{element.Count} columns assigned {tuple.Length} values");
                    tuples.Add(element.Operand,tuple);
                }
                values[assignment.Key]=tuple[element.Index];
            }
            else values[assignment.Key]=Evaluate(db,assignment.Value,row,bindings);
        }
        return values;
    }

    private static string OperatorName(string name) => name.Length == 0 || !char.IsAsciiLetter(name[0]) ? name : name.ToUpperInvariant();

    private static SqlValue Unary(Database db,UnaryExpression unary,SqlRow? row,SqlValue[] bindings,IReadOnlyList<SqlRow>? group)
    {
        SqlValue value=Evaluate(db,unary.Operand,row,bindings,group);
        // expr.c/codeReal negates a floating literal directly. OP_Subtract
        // implements other unary-minus expressions; 0.0-0.0 loses -0.0.
        if(unary.Operator=="-" && unary.Operand is LiteralExpression && value.Type==StorageClass.Real)
            return SqlValue.FromReal(-value.Real);
        return OperatorName(unary.Operator) switch
        {
            "+"=>value,"-"=>SqlValue.Subtract(SqlValue.FromInteger(0),value),"~"=>value.Type==StorageClass.Null?SqlValue.Null:SqlValue.FromInteger(~value.ToInteger()),
            "NOT"=>Boolean(Negate(Truth(value))),"ISNULL"=>Boolean(value.Type==StorageClass.Null),"NOTNULL"=>Boolean(value.Type!=StorageClass.Null),
            _=>throw Error("unsupported unary operator: "+unary.Operator)
        };
    }

    private static SqlValue Like(Database db,LikeExpression like,SqlRow? row,SqlValue[] bindings,IReadOnlyList<SqlRow>? group)
    {
        // Stored schema expressions have no SELECT binding pass.
        if(like.VirtualFunction is null && db.HasCustomFunctions && db.FindFunction(like.Operator,like.Escape is null?2:3) is {Scalar:not null} registered)
        {
            var mapped=new CallExpression(like.Operator,like.Escape is null?[like.Pattern,like.Operand]:[like.Pattern,like.Operand,like.Escape]){Function=registered};
            var result=Function(db,mapped,row,bindings,group);
            return like.Negated?Boolean(Negate(Truth(result))):result;
        }
        SqlValue target=Evaluate(db,like.Operand,row,bindings,group),pattern=Evaluate(db,like.Pattern,row,bindings,group),escape=like.Escape is null?SqlValue.Null:Evaluate(db,like.Escape,row,bindings,group);
        if(like.VirtualFunction is { } likeFunction)
        {var overloaded=InvokeVirtual(db,likeFunction,like.Escape is null?[pattern,target]:[pattern,target,escape]);return like.Negated?Boolean(Negate(Truth(overloaded))):overloaded;}
        if(like.Operator=="MATCH")throw Error("unable to use function MATCH in the requested context");
        if(target.Type==StorageClass.Null || pattern.Type==StorageClass.Null || like.Escape is not null && escape.Type==StorageClass.Null) return SqlValue.Null;
        ReadOnlySpan<byte> escaped=like.Escape is null?default:PatternText(escape,db.ConnectionEncoding).Bytes;
        if(like.Escape is not null && SqliteText.CharacterLength(escaped)!=1) throw Error("ESCAPE expression must be a single character");
        int escapeOffset=0;uint escapeCode=like.Escape is null?uint.MaxValue:SqliteText.ReadUtf8(escaped,ref escapeOffset);
        pattern=PatternText(pattern,db.ConnectionEncoding);target=PatternText(target,db.ConnectionEncoding);
        if(pattern.ByteLength>db.Limits[LimitCategory.LikePatternLength])throw Error("LIKE or GLOB pattern too complex");
        if(like.Operator is not ("LIKE" or "GLOB")) throw Error("no such function: "+like.Operator);
        bool matches=MatchPattern(pattern.Bytes,target.Bytes,like.Operator=="GLOB",escapeCode);
        return Boolean(like.Negated?!matches:matches);
    }

    private static SqlValue Binary(Database db,BinaryExpression binary,SqlRow? row,SqlValue[] bindings,IReadOnlyList<SqlRow>? group)
    {
        string op=OperatorName(binary.Operator);
        if(op is "=" or "==" or "!=" or "<>" or ">" or ">=" or "<" or "<=" or "IS" or "IS NOT")
            return Boolean(Compare(db,binary.Left,binary.Left,binary.Right,op,row,bindings,group));
        SqlValue left=Evaluate(db,binary.Left,row,bindings,group);
        if(op=="AND" && Truth(left)==false) return Boolean(false);
        if(op=="OR" && Truth(left)==true) return Boolean(true);
        SqlValue right=Evaluate(db,binary.Right,row,bindings,group);
        return BinaryValues(db,op,left,right);
    }
    private static SqlValue BinaryValues(Database db,string op,SqlValue left,SqlValue right)
    {
        if(op is "->" or "->>")return PumaDB.Json.JsonFunctions.Invoke(db,op,[left,right]);
        if(op=="AND") return Boolean(And(Truth(left),Truth(right)));
        if(op=="OR") return Boolean(Or(Truth(left),Truth(right)));
        if(left.Type==StorageClass.Null || right.Type==StorageClass.Null) return SqlValue.Null;
        return op switch
        {
            "+"=>SqlValue.Add(left,right),"-"=>SqlValue.Subtract(left,right),"*"=>SqlValue.Multiply(left,right),"/"=>SqlValue.Divide(left,right),"%"=>SqlValue.Remainder(left,right),
            "||"=>ConcatOperator(db,left,right),"&"=>SqlValue.FromInteger(left.ToInteger()&right.ToInteger()),"|"=>SqlValue.FromInteger(left.ToInteger()|right.ToInteger()),
            "<<"=>Shift(left.ToInteger(),right.ToInteger(),true),">>"=>Shift(left.ToInteger(),right.ToInteger(),false),
            _=>throw Error("unsupported binary operator: "+op)
        };
    }
    private static bool ValueOperator(string op) => op is "+" or "-" or "*" or "/" or "%" or "||" or "&" or "|" or "<<" or ">>" or "->" or "->>";

    private static SqlValue ValueBinary(Database db,BinaryExpression expression,SqlRow? row,SqlValue[] bindings,IReadOnlyList<SqlRow>? group,int depth=0)
    {
        if (CachedBinary(row,expression,out var cached)) return cached;
        // Common scalar expressions need no heap storage. Bound recursion here
        // before switching to an explicit stack for unusually deep chains.
        if (depth == 32) return DeepValueBinary(db,expression,row,bindings,group);
        SqlValue left = expression.Left is BinaryExpression lhs && ValueOperator(lhs.Operator)
            ? ValueBinary(db,lhs,row,bindings,group,depth+1)
            : Evaluate(db,expression.Left,row,bindings,group);
        SqlValue right = expression.Right is BinaryExpression rhs && ValueOperator(rhs.Operator)
            ? ValueBinary(db,rhs,row,bindings,group,depth+1)
            : Evaluate(db,expression.Right,row,bindings,group);
        return BinaryValues(db,expression.Operator,left,right);
    }

    private static SqlValue DeepValueBinary(Database db,BinaryExpression expression,SqlRow? row,SqlValue[] bindings,IReadOnlyList<SqlRow>? group)
    {
        // VDBE keeps intermediate arithmetic values in registers. Use an
        // explicit stack for deep chains, preserving left-to-right
        // callback order and the existing arithmetic/NULL implementation.
        var pending = new Stack<(BinaryExpression Node, bool Right, SqlValue Left)>();
        SqlExpression current = expression;
        while (true)
        {
            bool cached = false;
            SqlValue value = default;
            while (current is BinaryExpression binary && ValueOperator(binary.Operator))
            {
                if (CachedBinary(row,binary,out value)) { cached = true; break; }
                pending.Push((binary,false,default));
                current = binary.Left;
            }
            if (!cached) value = Evaluate(db,current,row,bindings,group);
            while (true)
            {
                if (pending.Count == 0) return value;
                var frame = pending.Pop();
                if (!frame.Right)
                {
                    pending.Push((frame.Node,true,value));
                    current = frame.Node.Right;
                    break;
                }
                value = BinaryValues(db,frame.Node.Operator,frame.Left,value);
            }
        }
    }
    private static bool CachedBinary(SqlRow? row, BinaryExpression expression, out SqlValue value)
    {
        if (row?.AggregateValues is { } keys && keys.TryGetValue(expression,out value)) return true;
        if (row?.OmittedExpressions?.Contains(expression)==true) { value=SqlValue.FromInteger(1);return true; }
        value=default;
        return false;
    }

    private static bool? Compare(Database db,SqlExpression affinitySource,SqlExpression leftExpr,SqlExpression rightExpr,string op,SqlRow? row,SqlValue[] bindings,IReadOnlyList<SqlRow>? group)
    {
        if((op is "IS" or "IS NOT") && BooleanOperand(rightExpr) is NameExpression name && BooleanName(name,out bool boolean) && !HasColumn(row,name))
        {
            bool result=Truth(Evaluate(db,leftExpr,row,bindings,group))==boolean;
            return op=="IS"?result:!result;
        }
        if(leftExpr is RowExpression || rightExpr is RowExpression)
            return CompareRows(db,affinitySource,leftExpr,rightExpr,op,row,bindings,group);
        var left=Vector(db,leftExpr,row,bindings,group); var right=Vector(db,rightExpr,row,bindings,group);
        return CompareVectors(db,affinitySource,rightExpr,op,row,left,right);
    }
    private static bool? CompareRows(Database db,SqlExpression affinitySource,SqlExpression leftExpr,SqlExpression rightExpr,string op,SqlRow? row,SqlValue[] bindings,IReadOnlyList<SqlRow>? group)
    {
        // SQLite expr.c/codeVectorCompare evaluates subqueries once, but codes
        // tuple fields only as needed. A decisive field must skip later callbacks.
        var left=leftExpr is RowExpression?default:Vector(db,leftExpr,row,bindings,group);
        var right=rightExpr is RowExpression?default:Vector(db,rightExpr,row,bindings,group);
        int width=leftExpr is RowExpression lt?lt.Values.Count:left.Length;
        if(width!=(rightExpr is RowExpression rt?rt.Values.Count:right.Length))throw Error("row value misused");
        bool unknown=false;
        for(int i=0;i<width;i++)
        {
            var l=leftExpr is RowExpression lhsTuple?Evaluate(db,lhsTuple.Values[i],row,bindings,group):left[i];
            var r=rightExpr is RowExpression rhsTuple?Evaluate(db,rhsTuple.Values[i],row,bindings,group):right[i];
            if(l.Type==StorageClass.Null || r.Type==StorageClass.Null)
            {
                if(op is "IS" or "IS NOT") { if(l.Type!=r.Type)return op=="IS NOT";continue; }
                if(op is not ("=" or "==" or "!=" or "<>"))return null;
                unknown=true;continue;
            }
            var lhs=VectorField(affinitySource,i,width);var rhs=VectorField(rightExpr,i,width);
            ApplyComparisonAffinity(ref l,ref r,AffinityOf(lhs,row),AffinityOf(rhs,row));
            int comparison=SqlValue.Compare(l,r,ComparisonCollation(lhs,rhs,row),db.ConnectionEncoding);
            if(comparison!=0)return op switch {"=" or "==" or "IS"=>false,"!=" or "<>" or "IS NOT"=>true,">" or ">="=>comparison>0,_=>comparison<0};
        }
        return unknown?null:op is "=" or "==" or "IS" or ">=" or "<=";
    }
    private static bool? CompareValue(Database db,SqlExpression affinitySource,SqlValue left,SqlExpression rightExpr,string op,SqlRow? row,SqlValue[] bindings,IReadOnlyList<SqlRow>? group)
    {
        if((op is "IS" or "IS NOT") && BooleanOperand(rightExpr) is NameExpression name && BooleanName(name,out bool boolean) && !HasColumn(row,name))
        {
            bool result=Truth(left)==boolean;
            return op=="IS"?result:!result;
        }
        return CompareVectors(db,affinitySource,rightExpr,op,row,new ValueVector(left),Vector(db,rightExpr,row,bindings,group));
    }
    private static SqlExpression BooleanOperand(SqlExpression expression)
    {
        // expr.c skips COLLATE before recognizing the TK_TRUEFALSE operand.
        while(expression is CollateExpression collate)expression=collate.Operand;
        return expression;
    }
    private static bool? CompareVectors(Database db,SqlExpression affinitySource,SqlExpression rightExpr,string op,SqlRow? row,ValueVector left,ValueVector right)
    {
        if(left.Length!=right.Length) throw Error("row value misused");
        bool unknown=false;
        for(int i=0;i<left.Length;i++)
        {
            var l=left[i]; var r=right[i];
            if(l.Type==StorageClass.Null || r.Type==StorageClass.Null)
            {
                if(op is "IS" or "IS NOT")
                { if(l.Type!=r.Type) return op=="IS NOT"; continue; }
                if(op is not ("=" or "==" or "!=" or "<>")) return null;
                unknown=true; continue;
            }
            SqlExpression lhs=VectorField(affinitySource,i,left.Length);
            SqlExpression rhs=VectorField(rightExpr,i,right.Length);
            ApplyComparisonAffinity(ref l,ref r,AffinityOf(lhs,row),AffinityOf(rhs,row));
            int comparison=SqlValue.Compare(l,r,ComparisonCollation(lhs,rhs,row),db.ConnectionEncoding);
            if(comparison!=0) return op switch {"=" or "==" or "IS"=>false,"!=" or "<>" or "IS NOT"=>true,">" or ">="=>comparison>0,_=>comparison<0};
        }
        if(unknown) return null;
        return op is "=" or "==" or "IS" or ">=" or "<=";
    }
    internal static void ApplyComparisonAffinity(ref SqlValue left,ref SqlValue right,Affinity? l,Affinity? r)
    {
        static bool Numeric(Affinity? a)=>a is Affinity.Integer or Affinity.Numeric or Affinity.Real;
        if(Numeric(l)&&!Numeric(r)) right=right.ApplyAffinity(Affinity.Numeric);
        else if(Numeric(r)&&!Numeric(l)) left=left.ApplyAffinity(Affinity.Numeric);
        else if(l==Affinity.Text && r is null) right=right.ApplyAffinity(Affinity.Text);
        else if(r==Affinity.Text && l is null) left=left.ApplyAffinity(Affinity.Text);
    }
    private static ValueVector Vector(Database db,SqlExpression expression,SqlRow? row,SqlValue[] bindings,IReadOnlyList<SqlRow>? group)
    {
        if(expression is SubqueryExpression query)
        {
            var rows=Query(db,query,row,bindings,first:true);
            int width=SqlSemanticValidator.TryGetQuery(query,out var plan)?plan!.Columns.Length:1;
            return new(rows.Count==0?new SqlValue[width]:rows[0]);
        }
        if(expression is not RowExpression tuple) return new(Evaluate(db,expression,row,bindings,group));
        var values=new SqlValue[tuple.Values.Count];
        for(int i=0;i<values.Length;i++) values[i]=Evaluate(db,tuple.Values[i],row,bindings,group);
        return new(values);
    }
    // Scalar comparisons and IN candidates use a register value directly. Only
    // actual row expressions need an array containing multiple evaluated fields.
    private readonly struct ValueVector
    {
        private readonly SqlValue _scalar;
        private readonly SqlValue[]? _values;
        internal ValueVector(SqlValue value) { _scalar=value; _values=null; }
        internal ValueVector(SqlValue[] values) { _scalar=default; _values=values; }
        internal int Length=>_values?.Length??1;
        internal SqlValue this[int index]=>_values is not null?_values[index]:index==0?_scalar:throw new IndexOutOfRangeException();
        internal SqlValue[] ToArray()=>_values??[_scalar];
    }
    private static SqlExpression QueryField(SubqueryExpression query,int index)=>new QueryColumnExpression(query.ResultMetadata is { } metadata?metadata[index]:default);
    private static SqlExpression VectorField(SqlExpression expression,int index,int width)=>expression is RowExpression tuple?tuple.Values[index]:
        // exprVectorRegister's TK_SELECT_COLUMN carries affinity but supplies
        // no collation. BINARY here must not override the other operand's
        // declared collation merely because this is a projected column.
        width>1 && expression is SubqueryExpression query?new QueryColumnExpression(query.ResultMetadata is { } metadata?metadata[index] with {Collation=BuiltinCollation.Binary,ExplicitCollation=false}:default,false):expression;
    private static List<SqlValue[]> Query(Database db,SubqueryExpression query,SqlRow? row,SqlValue[] bindings,bool first=false,bool exists=false)
    {
        if(SqlSemanticValidator.TryGetQuery(query,out var prepared)) return first?db.SelectFirst(prepared!,bindings,row,exists):db.SelectRows(prepared!,bindings,row);
        var tokens=new CommandTokens(query.Tokens); var plan=SqlCompiler.Select(ref tokens);
        if(!tokens.End) throw Error("unsupported subquery form");
        plan=SqlSemanticValidator.RuntimeQuery(db,plan,row);
        return first?db.SelectFirst(plan,bindings,row,exists):db.SelectRows(plan,bindings,row);
    }
    private static bool HasColumn(SqlRow? row,NameExpression name)
    { if(row is null) return false; try { _=row.Resolve(name.Parts); return true; } catch(EngineException e) when(e.Message.StartsWith("no such column:",StringComparison.Ordinal)) { return false; } }
    private static bool BooleanName(NameExpression name,out bool boolean)
    { boolean=name.Parts.Count==1 && SchemaNames.Equal(name.Parts[0],"true"); return boolean || name.Parts.Count==1 && SchemaNames.Equal(name.Parts[0],"false"); }
    internal static bool? Truth(SqlValue value) => value.Type==StorageClass.Null?null:value.ToReal()!=0;
    private static SqlValue Boolean(bool? value)=>value is null?SqlValue.Null:SqlValue.FromInteger(value.Value?1:0);
    private static bool? Negate(bool? value)=>value is null?null:!value.Value;
    private static bool? And(bool? a,bool? b)=>a==false || b==false?false:a is null || b is null?null:true;
    private static bool? Or(bool? a,bool? b)=>a==true || b==true?true:a is null || b is null?null:false;
    private static SqlValue Shift(long value,long count,bool left)
    {
        if(count<0) { left=!left; count=count==long.MinValue?long.MaxValue:-count; }
        return SqlValue.FromInteger(count>=64?left || value>=0?0:-1:left?value<<(int)count:value>>(int)count);
    }
    internal static Affinity? AffinityOf(SqlExpression e,SqlRow? row)=>e switch
    { NameExpression n=>n.BoundColumn is { } column?column.ExpressionAffinity:row?.GetAffinity(n.Parts),SubqueryExpression {ResultMetadata: {Length: >0} m}=>m[0].Affinity,QueryColumnExpression c=>c.Metadata.Affinity,
      RowValueElementExpression element=>AffinityOf(VectorField(element.Operand,element.Index,element.Count),row),
      IndexedValueExpression i=>AffinityOf(i.Original,row),CallExpression {JoinCoalesce:true} c=>AffinityOf(c.Arguments[0],row),
      CastExpression c=>SqliteAffinity.FromDeclaration(Encoding.UTF8.GetBytes(c.TypeName)),CollateExpression c=>AffinityOf(c.Operand,row),_=>null };
    internal static BuiltinCollation CollationOf(SqlExpression e,SqlRow? row)=>e switch
    { IndexedValueExpression i=>CollationOf(i.Original,row),CollateExpression c=>c.ResolvedCollation,QueryColumnExpression c=>c.Metadata.Collation,NameExpression n=>n.BoundColumn?.Collation??row?.GetCollation(n.Parts)??BuiltinCollation.Binary,UnaryExpression u=>CollationOf(u.Operand,row),CastExpression c=>CollationOf(c.Operand,row),CallExpression {JoinCoalesce:true} c=>CollationOf(c.Arguments[0],row),_=>ExplicitCollation(e)??BuiltinCollation.Binary };
    internal static BuiltinCollation ComparisonCollation(SqlExpression left,SqlExpression right,SqlRow? row)
    {
        var explicitLeft=ExplicitCollation(left); if(explicitLeft is not null) return explicitLeft.Value;
        var explicitRight=ExplicitCollation(right); if(explicitRight is not null) return explicitRight.Value;
        var lhs=CollationOf(left,row); return IsColumn(left)?lhs:CollationOf(right,row);
    }
    private static bool IsColumn(SqlExpression e)=>e is NameExpression or CollateExpression {Implicit:true} or QueryColumnExpression {CarriesCollation:true} or CallExpression {JoinCoalesce:true} || e is IndexedValueExpression i && IsColumn(i.Original) || e is UnaryExpression u && IsColumn(u.Operand) || e is CastExpression c && IsColumn(c.Operand);
    private static BuiltinCollation? CaseCollation(CaseExpression choice)
    {
        if(choice.Operand is { } operand && ExplicitCollation(operand) is { } first)return first;
        foreach(var arm in choice.Arms){if(ExplicitCollation(arm.When) is { } when)return when;if(ExplicitCollation(arm.Then) is { } then)return then;}
        return choice.Else is { } otherwise?ExplicitCollation(otherwise):null;
    }
    private static BuiltinCollation? CallCollation(CallExpression call)
    {foreach(var argument in call.Arguments)if(ExplicitCollation(argument) is { } collation)return collation;return null;}
    internal static BuiltinCollation FunctionComparisonCollation(IReadOnlyList<SqlExpression> arguments,SqlRow? row)
    {
        // expr.c emits OP_CollSeq using the first argument that supplies a
        // collation, unlike a binary comparison's explicit-COLLATE precedence.
        for(int i=0;i<arguments.Count;i++)
        {
            var argument=arguments[i];
            if(ExplicitCollation(argument) is { } explicitCollation)return explicitCollation;
            if(IsColumn(argument))return CollationOf(argument,row);
        }
        return BuiltinCollation.Binary;
    }
    private static BuiltinCollation? ExplicitCollation(SqlExpression e)=>e switch
    { IndexedValueExpression i=>ExplicitCollation(i.Original),CollateExpression c=>c.Implicit?null:c.ResolvedCollation,QueryColumnExpression {Metadata.ExplicitCollation:true} c=>c.Metadata.Collation,UnaryExpression u=>ExplicitCollation(u.Operand),BinaryExpression b=>ExplicitCollation(b.Left)??ExplicitCollation(b.Right),CallExpression c=>CallCollation(c),CaseExpression c=>CaseCollation(c),CastExpression c=>ExplicitCollation(c.Operand),_=>null };

    private static SqlValue InvokeVirtual(Database db,VirtualTableFunction function,SqlValue[] arguments)
        // xFindFunction supplies an ordinary SQL scalar callback. Its nested
        // writes publish last_insert_rowid(), including FTS4 optimize().
        =>db.VirtualCall(()=>function(arguments),restoreRowId:false);
    private static SqlValue EvaluateVirtual(Database db,VirtualTableFunction function,IReadOnlyList<SqlExpression> expressions,SqlRow? row,SqlValue[] bindings,IReadOnlyList<SqlRow>? group)
    {
        var arguments=new SqlValue[expressions.Count];
        for(int i=0;i<arguments.Length;i++)arguments[i]=Evaluate(db,expressions[i],row,bindings,group);
        return InvokeVirtual(db,function,arguments);
    }

    private static SqlValue Function(Database db,CallExpression call,SqlRow? row,SqlValue[] bindings,IReadOnlyList<SqlRow>? group)
    {
        // Window execution has already populated result registers. Reading a
        // register must not enter scalar invocation, normalization or caching.
        if(call.IsWindow || call.Window.Count!=0)
            return row?.WindowValues is { } windows && windows.TryGetValue(call,out var result)?result:throw Error("misuse of window function "+call.Name+"()");
        if(call.ConstantFunction && !db.PureFunctions && db.ExecutingScope is {} scope)
        {
            var cache=scope.ConstantFunctions??=new(ReferenceEqualityComparer.Instance);
            if(cache.TryGetValue(call,out var cached))return cached;
            SqlValue value=CheckLength(db,FunctionCore(db,call,row,bindings,group));cache.Add(call,value.OwnedCopy());return value;
        }
        return CheckLength(db,FunctionCore(db,call,row,bindings,group));
    }
    private static SqlValue FunctionCore(Database db,CallExpression call,SqlRow? row,SqlValue[] bindings,IReadOnlyList<SqlRow>? group)
    {
        if(call.VirtualFunction is { } function)
        {return EvaluateVirtual(db,function,call.Arguments,row,bindings,group);}
        if(call.AggregateOwnerDepth>0)for(var enclosing=row;enclosing is not null;enclosing=enclosing.Outer)
            if(enclosing.AggregateValues?.TryGetValue(call,out var owned)==true)return owned;
        if(row?.AggregateValues is { } aggregates && aggregates.TryGetValue(call,out var aggregateValue))return aggregateValue;
        // Normalize only after checking the bound aggregate's identity. Stored
        // schema expressions have no SELECT function-resolution pass.
        if(call.Arguments is [NameExpression {SingleName:"*",IsQuoted:false}])call=call with {Arguments=[]};
        if(call.Function is null && db.HasCustomFunctions && db.FindFunction(call.Name,call.Arguments.Count) is { } custom)
            call=call with {Function=custom};
        if(call.Function is {Scalar:not null}) return db.InvokeScalar(call,row,bindings,group);
        string name=call.Name.ToLowerInvariant();
        if(group is not null && (name is "count" or "sum" or "total" or "avg" or "group_concat" or "string_agg" or "json_group_array" or "json_group_object" or "jsonb_group_array" or "jsonb_group_object" or "median" or "percentile" or "percentile_cont" or "percentile_disc" || name is "min" or "max" && call.Arguments.Count==1))
            return Aggregate(db,call,bindings,group);
        SqlValue Arg(int i)=>i<call.Arguments.Count?Evaluate(db,call.Arguments[i],row,bindings,group):throw Error("wrong number of arguments to function "+call.Name+"()");
        void Arity(int min,int max) { if(call.Arguments.Count<min || call.Arguments.Count>max) throw Error("wrong number of arguments to function "+call.Name+"()"); }
        if(name is "coalesce" or "ifnull")
        { Arity(2,name=="ifnull"?2:1000); for(int i=0;i<call.Arguments.Count;i++) { var arg=Arg(i); if(arg.Type!=StorageClass.Null) return arg; } return SqlValue.Null; }
        if(name is "iif" or "if")
        { Arity(2,1000); int i=0; for(;i+1<call.Arguments.Count;i+=2) if(Truth(Arg(i))==true) return Arg(i+1); return i<call.Arguments.Count?Arg(i):SqlValue.Null; }
        if(name is "likelihood" or "likely" or "unlikely") { Arity(name=="likelihood"?2:1,name=="likelihood"?2:1); return Arg(0); }
        if(name=="nullif") { Arity(2,2); var a=Arg(0); var b=Arg(1); return SqlValue.Compare(a,b,FunctionComparisonCollation(call.Arguments,row),db.ConnectionEncoding)==0?SqlValue.Null:a; }
        if(name is "min" or "max")
        {
            Arity(2,1000); var result=Arg(0); var collation=FunctionComparisonCollation(call.Arguments,row);
            if(result.Type==StorageClass.Null) return SqlValue.Null;
            for(int i=1;i<call.Arguments.Count;i++) { var value=Arg(i); if(value.Type==StorageClass.Null) return SqlValue.Null; int compare=SqlValue.Compare(value,result,collation,db.ConnectionEncoding); if(name=="min"?compare<=0:compare>0) result=value; }
            return result;
        }
        switch(name)
        {
            case "changes": Arity(0,0); return SqlValue.FromInteger(db.Changes);
            case "total_changes": Arity(0,0); return SqlValue.FromInteger(db.TotalChanges);
            case "last_insert_rowid": Arity(0,0); return SqlValue.FromInteger(db.LastInsertRowId);
            case "sqlite_version": Arity(0,0); return SqlValue.FromText("3.54.0");
            case "current_date":case "current_time":case "current_timestamp":Arity(0,0);return SqliteDateTime.Function(db,name,[]);
            case "random": Arity(0,0); Span<byte> bytes=stackalloc byte[8]; RandomNumberGenerator.Fill(bytes); long random=System.Buffers.Binary.BinaryPrimitives.ReadInt64LittleEndian(bytes); return SqlValue.FromInteger(random==long.MinValue?0:random);
            case "randomblob": Arity(1,1); return SqlValue.FromBlob(RandomNumberGenerator.GetBytes(CheckedLength(db,Math.Max(1,Arg(0).ToInteger()))));
            case "zeroblob": Arity(1,1); return SqlValue.FromBlob(new byte[CheckedLength(db,Math.Max(0,Arg(0).ToInteger()))]);
            case "typeof": Arity(1,1); return TypeNames[(int)Arg(0).Type];
            case "length": Arity(1,1); var length=Arg(0); return length.Type==StorageClass.Null?SqlValue.Null:SqlValue.FromInteger(length.Type==StorageClass.Blob?length.ByteLength:SqliteText.CharacterLength(length.Cast(Affinity.Text).Bytes));
            case "octet_length": Arity(1,1); return OctetLength(db,Arg(0));
            case "abs":
                Arity(1,1); var abs=Arg(0); if(abs.Type==StorageClass.Null) return abs;
                if(abs.Type==StorageClass.Integer) { if(abs.Integer==long.MinValue) throw Error("integer overflow"); return SqlValue.FromInteger(Math.Abs(abs.Integer)); }
                return SqlValue.FromReal(Math.Abs(abs.ToReal()));
            case "round":
                Arity(1,2); var rounded=Arg(0); if(rounded.Type==StorageClass.Null) return SqlValue.Null;
                var precision=call.Arguments.Count==1?SqlValue.FromInteger(0):Arg(1); if(precision.Type==StorageClass.Null) return SqlValue.Null;
                int digits=(int)Math.Clamp(precision.ToInteger(),0,30); double number=rounded.ToReal();
                return SqlValue.FromReal(SqliteNumeric.Round(number,digits));
            case "lower": case "upper":
                Arity(1,1); var casing=Arg(0); if(casing.Type==StorageClass.Null) return casing;
                return AsciiCase(casing,name=="upper");
            case "hex": Arity(1,1); var hex=Arg(0); return SqlValue.FromText(Convert.ToHexString(hex.Type is StorageClass.Blob or StorageClass.Text?hex.Bytes:hex.Cast(Affinity.Text).Bytes));
            case "unhex":
                Arity(1,2);return Unhex(Arg(0),call.Arguments.Count==2?Arg(1):SqlValue.FromText(""));
            case "char": return Characters(db,call,row,bindings,group);
            case "unicode": Arity(1,1); var unicode=Arg(0).Cast(Affinity.Text); if(unicode.ByteLength==0 || unicode.Bytes[0]==0)return SqlValue.Null; int unicodeOffset=0;return SqlValue.FromInteger(SqliteText.ReadUtf8(unicode.Bytes,ref unicodeOffset));
            case "quote": Arity(1,1); return QuoteValue(Arg(0),false);
            case "replace": Arity(3,3);return ReplaceBytes(db,Arg(0),Arg(1),Arg(2));
            case "trim":case "ltrim":case "rtrim": Arity(1,2);return TrimBytes(db,name,Arg(0),call.Arguments.Count==2?Arg(1):SqlValue.FromText(" "));
            case "substr": case "substring":
                Arity(2,3); var sub=Arg(0); var start=Arg(1); var count=call.Arguments.Count==3?Arg(2):SqlValue.FromInteger(long.MaxValue);
                if(sub.Type==StorageClass.Null || start.Type==StorageClass.Null || count.Type==StorageClass.Null) return SqlValue.Null;
                return Substring(sub,start.ToInteger(),count.ToInteger());
            case "instr":Arity(2,2);return InstrBytes(Arg(0),Arg(1));
            case "like": case "glob":
                Arity(2,name=="like"?3:2); var pat=Arg(0); var operand=Arg(1); if(pat.Type==StorageClass.Null || operand.Type==StorageClass.Null) return SqlValue.Null;
                return Evaluate(db,new LikeExpression(name.ToUpperInvariant(),new LiteralExpression(operand),new LiteralExpression(pat),call.Arguments.Count==3?new LiteralExpression(Arg(2)):null),row,bindings,group);
            default:
                var arguments=new SqlValue[call.Arguments.Count];for(int i=0;i<arguments.Length;i++)arguments[i]=Arg(i);
                return ExtendedFunction(db,name,arguments);
        }
    }
    private static readonly SqlValue[] TypeNames =
    [SqlValue.FromText("null"),SqlValue.FromText("integer"),SqlValue.FromText("real"),SqlValue.FromText("text"),SqlValue.FromText("blob")];

    private static SqlValue Characters(Database db,CallExpression call,SqlRow? row,SqlValue[] bindings,IReadOnlyList<SqlRow>? group)
    {
        int capacity=checked(call.Arguments.Count*4);
        byte[]? rented=capacity>PumaDB.Memory.ScratchArena.MaximumStackBytes?ArrayPool<byte>.Shared.Rent(capacity):null;
        Span<byte> output=rented is null?stackalloc byte[capacity]:rented.AsSpan(0,capacity);
        try
        {
            int written=0;
            for(int i=0;i<call.Arguments.Count;i++)
            {
                long integer=Evaluate(db,call.Arguments[i],row,bindings,group).ToInteger();
                uint c=integer is <0 or >0x10ffff?0xfffd:(uint)integer;
                // func.c charFunc accepts surrogate code points as raw UTF-8.
                // Going through System.Text.Rune would replace those three bytes.
                if(c<0x80) output[written++]=(byte)c;
                else if(c<0x800)
                { output[written++]=(byte)(0xc0|(c>>6)); output[written++]=(byte)(0x80|(c&0x3f)); }
                else if(c<0x10000)
                { output[written++]=(byte)(0xe0|(c>>12)); output[written++]=(byte)(0x80|((c>>6)&0x3f)); output[written++]=(byte)(0x80|(c&0x3f)); }
                else
                { output[written++]=(byte)(0xf0|(c>>18)); output[written++]=(byte)(0x80|((c>>12)&0x3f)); output[written++]=(byte)(0x80|((c>>6)&0x3f)); output[written++]=(byte)(0x80|(c&0x3f)); }
            }
            return SqlValue.FromText(output[..written]);
        }
        finally { if(rented is not null) ArrayPool<byte>.Shared.Return(rented); }
    }
    internal static SqlValue Aggregate(Database db,CallExpression call,SqlValue[] bindings,IReadOnlyList<SqlRow> group)
    {
        string name=call.Name.ToLowerInvariant();
        bool countStar=name=="count" && call.Arguments.Count==1 && call.Arguments[0] is NameExpression n && n.Parts.Count==1 && n.Parts[0]=="*";
        int min=name=="count"?0:1,max=name is "group_concat" or "string_agg" or "json_group_object" or "jsonb_group_object" or "percentile" or "percentile_cont" or "percentile_disc"?2:1;
        if(call.Arguments.Count<min || call.Arguments.Count>max || name=="string_agg" && call.Arguments.Count!=2) throw Error("wrong number of arguments to function "+call.Name+"()");
        if(call.Distinct && call.Arguments.Count!=1) throw Error("DISTINCT aggregates must have exactly one argument");
        IEnumerable<SqlRow> input=group;
        if(call.Filter is not null) input=input.Where(r=>Truth(Evaluate(db,call.Filter,r,bindings))==true);
        Dictionary<SqlRow,SqlValue>? distinctValues=null;
        if(call.Distinct)
        {
            var kept=new List<SqlRow>(); distinctValues=new(ReferenceEqualityComparer.Instance);
            BuiltinCollation collation=group.Count==0?BuiltinCollation.Binary:CollationOf(call.Arguments[0],group[0]);
            var seen=new HashSet<SqlValue[]>(new QueryKeyComparer([collation]));
            foreach(var row in input)
            {
                SqlValue value=Evaluate(db,call.Arguments[0],row,bindings);
                if(seen.Add([value])) {kept.Add(row);distinctValues[row]=value;}
            }
            input=kept;
        }
        if(call.AggregateOrder is {Length:>0} order)
        {
            BuiltinCollation[] collations=order.Select(o=>CollationOf(o.Expression,group.Count==0?null:group[0])).ToArray();
            var keyed=input.Select((row,index)=>(row,index,keys:order.Select(o=>Evaluate(db,o.Expression,row,bindings)).ToArray())).ToList();
            keyed.Sort((a,b)=>{int c=Database.CompareOrderKeys(a.keys,b.keys,order,collations,db.ConnectionEncoding);return c!=0?c:a.index.CompareTo(b.index);});
            input=keyed.Select(x=>x.row);
        }
        if(name.StartsWith("json",StringComparison.Ordinal))
        {
            var json=new PumaDB.Json.JsonAggregate(name,db.Limits[LimitCategory.Length]);
            foreach(var row in input)json.Step(Evaluate(db,call.Arguments[0],row,bindings),call.Arguments.Count>1?Evaluate(db,call.Arguments[1],row,bindings):SqlValue.Null);
            return json.Value();
        }
        var accumulator=new AggregateAccumulator(name,call.Arguments.Count==0?BuiltinCollation.Binary:CollationOf(call.Arguments[0],group.Count==0?null:group[0]),db.Limits[LimitCategory.Length],db.ConnectionEncoding);
        foreach(var row in input)
        {
            SqlValue value=countStar || call.Arguments.Count==0?SqlValue.FromInteger(1):distinctValues is not null?distinctValues[row]:Evaluate(db,call.Arguments[0],row,bindings);
            accumulator.Step(value,call.Arguments.Count==2?Evaluate(db,call.Arguments[1],row,bindings):SqlValue.FromText(","));
        }
        return accumulator.Value();
    }
    private static SqlValue Substring(SqlValue value,long offset,long length)
    {
        bool blob=value.Type==StorageClass.Blob;ReadOnlySpan<byte> input=blob?value.Bytes:SqlitePrintf.ZeroTerminated(value.Cast(Affinity.Text).Bytes);
        long size=blob?input.Length:offset<0?SqliteText.CharacterLength(input):0;
        if(offset<0){offset+=size;if(offset<0){length=length<0?0:Math.Max(0,length+offset);offset=0;}}
        else if(offset>0)offset--;else if(length>0)length--;
        if(length<0){length=length < -offset?offset:-length;offset-=length;}
        int begin=blob?(int)Math.Min(offset,input.Length):SqlitePrintf.CharacterEnd(input,offset);
        int count=blob?(int)Math.Min(length,input.Length-begin):SqlitePrintf.CharacterEnd(input[begin..],length);
        return blob?SqlValue.FromBlob(input.Slice(begin,count)):SqlValue.FromText(input.Slice(begin,count),stripBom:false);
    }
    private static SqlValue PatternText(SqlValue value,TextEncoding encoding)
        // A BLOB's bytes acquire the connection encoding when SQLite's
        // value_text converts it to text; existing TEXT already owns its
        // encoding. UTF-8 inputs retain the ordinary single-conversion path.
        =>value.Type==StorageClass.Blob && encoding!=TextEncoding.Utf8
            ?value.Cast(Affinity.Text,encoding).Reencode(TextEncoding.Utf8):value.Cast(Affinity.Text);

    internal static bool MatchPattern(ReadOnlySpan<byte> pattern,ReadOnlySpan<byte> text,bool glob,uint escape)
    {
        pattern=SqlitePrintf.ZeroTerminated(pattern);text=SqlitePrintf.ZeroTerminated(text);
        int pi=0,si=0,starPattern=-1,starText=0;
        while(true)
        {
            if(pi==pattern.Length && si==text.Length)return true;
            int next=pi;
            uint token=next<pattern.Length?SqliteText.ReadUtf8(pattern,ref next):uint.MaxValue;
            if(token!=(uint)escape && token==(glob?'*':'%'))
            {pi=next;starPattern=pi;starText=si;if(pi==pattern.Length)return true;continue;}
            if(si<text.Length && token!=uint.MaxValue)
            {
                int after=si;uint character=SqliteText.ReadUtf8(text,ref after);bool match;
                if(token==escape)
                {match=next<pattern.Length && Fold(SqliteText.ReadUtf8(pattern,ref next),glob)==Fold(character,glob);}
                else if(token==(glob?'?':'_'))match=true;
                else if(glob && token=='[')
                {
                    bool invert=next<pattern.Length && pattern[next]=='^',found=false;uint previous=0;
                    if(invert)next++;
                    if(next<pattern.Length && pattern[next]==']'){found=character==']';next++;}
                    while(next<pattern.Length && pattern[next]!=']')
                    {
                        uint member=SqliteText.ReadUtf8(pattern,ref next);
                        if(member=='-' && previous!=0 && next<pattern.Length && pattern[next]!=']')
                        {uint high=SqliteText.ReadUtf8(pattern,ref next);if(character>=previous && character<=high)found=true;previous=0;}
                        else{if(member==character)found=true;previous=member;}
                    }
                    match=next<pattern.Length && found!=invert;if(next<pattern.Length)next++;
                }
                else match=Fold(token,glob)==Fold(character,glob);
                if(match){pi=next;si=after;continue;}
            }
            if(starPattern<0 || starText==text.Length)return false;
            SqliteText.ReadUtf8(text,ref starText);si=starText;pi=starPattern;
        }
        static uint Fold(uint value,bool glob)=>!glob && value is >= 'A' and <= 'Z'?value+32:value;
    }
    private static EngineException Error(string message)=>new(ResultCode.Error,message);
}
