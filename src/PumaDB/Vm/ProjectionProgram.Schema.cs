using PumaDB.Values;

namespace PumaDB.Vm;

internal sealed partial class ProjectionProgram
{
    internal int SchemaRegisterCount => _registerCount;

    // insert.c reuses temporary VDBE registers between CHECK expressions. The
    // immutable schema program borrows one statement-private, bounded scratch
    // file. Reinitialize its literals on entry because the preceding CHECK may
    // use those same slots. Checks still execute and fail in declaration order.
    internal SqlValue EvaluateSchemaScalar(SqlValue[] row, int[] columns, long rowid, SqlValue[] registers)
    {
        foreach (var constant in _constants) registers[constant.Register] = constant.Value;
        if (_rowid) registers[_columnStart + _columnCount] = SqlValue.FromInteger(rowid);
        if (_singleScalar)
        {
            Operation operation = _operations[0];
            int l = operation.Left - _columnStart, r = operation.Right - _columnStart;
            ref readonly SqlValue left = ref (uint)l < (uint)_columnCount ? ref row[l] : ref registers[operation.Left];
            ref readonly SqlValue right = ref (uint)r < (uint)_columnCount ? ref row[r] : ref registers[operation.Right];
            return SchemaOperation(operation, left, right);
        }
        foreach (int column in columns) registers[_columnStart + column] = row[column];
        foreach (Operation operation in _operations)
            registers[operation.Destination] = SchemaOperation(operation, registers[operation.Left], registers[operation.Right]);
        return registers[_outputs[0]];
    }

    private SqlValue SchemaOperation(Operation operation, in SqlValue left, in SqlValue right) => operation.Code switch
    {
        Code.Copy => left,
        Code.Add => SqlValue.Add(left, right),
        Code.Subtract => SqlValue.Subtract(left, right),
        Code.Multiply => SqlValue.Multiply(left, right),
        Code.Divide => SqlValue.Divide(left, right),
        Code.Remainder => SqlValue.Remainder(left, right),
        // CompileTemplate admits only pure schema operations, no functions,
        // concatenation or connection-owned callback/collation state.
        _ => Compare(operation, left, right)
    };
}
